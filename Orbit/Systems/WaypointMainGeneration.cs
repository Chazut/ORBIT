using System.Collections.Generic;
using System.Diagnostics;
using Orbit.Entities;
using Orbit.Sain;

namespace Orbit.Systems;

public partial class WaypointSystem
{
    private readonly Dictionary<Squad, MainGeneration> _mainGeneration = new();

    internal bool MainObjectivesPending(Squad squad) => _mainGeneration.ContainsKey(squad);

    internal void CancelMainGeneration(Squad squad)
    {
        if (!_mainGeneration.TryGetValue(squad, out var work)) return;
        CancelOperationWork(work);
        work.Close();
        _mainGeneration.Remove(squad);
    }

    internal void QueueMainObjectives(Squad squad)
    {
        CancelMainGeneration(squad);
        var work = new MainGeneration(this, squad);
        _mainGeneration.Add(squad, work);
        ContinueOperationWork(work);
    }

    // Route checks run only for drawn objectives. Quest and zone probes share
    // the same per-frame budget and no partial list is exposed to the squad.
    private sealed class MainGeneration : IObjectiveWork
    {
        private readonly WaypointSystem _owner;
        private readonly Squad _squad;
        private int _questPointRevision;
        private bool _checkQuests;
        private IEnumerator<bool> _steps;
        internal void Close() { _steps?.Dispose(); _steps = null; }

        internal MainGeneration(WaypointSystem owner, Squad squad) { _owner = owner; _squad = squad; }

        public void ResumeObjectiveWork()
        {
            if (!_owner._mainGeneration.TryGetValue(_squad, out var current) || current != this) return;
            if (_squad.Leader?.Bot == null || _squad.Leader.Bot.IsDead || _squad.ExtractRequested)
            { _owner.CancelMainGeneration(_squad); return; }
            if (_steps == null || _checkQuests && _questPointRevision != _owner._questPointRevision)
            {
                Close();
                _checkQuests = MainObjectiveBuilder.NeedsQuestReachability(_squad);
                if (_checkQuests && (_owner._scanAfterStart || _owner._lateTriggers != null))
                { _owner.ContinueOperationWork(this); return; }
                _questPointRevision = _owner._questPointRevision;
                _steps = MainObjectiveBuilder.GenerateSteps(_squad, _owner, null).GetEnumerator();
            }
            var start = Stopwatch.GetTimestamp();
            for (var probe = 0; ; probe++)
            {
                if (!_steps.MoveNext()) break;
                if (probe >= 1 || Stopwatch.GetTimestamp() - start >= Stopwatch.Frequency / 500)
                {
                    _owner.ContinueOperationWork(this);
                    return;
                }
            }
            _owner.CancelMainGeneration(_squad);
        }
    }
}
