using System;
using System.Collections.Generic;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Entities
{
    public partial class Agent { internal Queue<UnlockedRoomSearch> UnlockedRooms; }
}
namespace Orbit.Systems
{
    internal sealed class RoomVolume(Func<Vector3,bool> contains)
    { internal bool Contains(Vector3 point) => contains(point); }

    internal sealed class UnlockedRoomSearch
    {
        internal Door Door;
        internal Vector3 Center, Toward;
        internal Waypoint Current;
        internal RoomVolume Area;
        internal List<Waypoint> Remaining = new();
        internal readonly UnlockedDoorEntry Entry = new();
    }
}

internal static class ShorelineEntryTests
{
    internal static void Run(Action<bool,string> check)
    {
        void Room(string id, Vector3 center, Vector3 normal, Vector3 start, bool disconnected, bool ghost)
        {
            var scene = new Scenario();
            var actor = scene.Add(false, start, ObjectiveStatus.None);
            actor.IsDormant = ghost; actor.IsActive = !ghost;
            var order = actor.Objective;
            var job = new UnlockedRoomSearch { Door = new Door { Id = id, DoorState = EDoorState.Open },
                Current = order.RoomLootTarget = order.Location, Center = center, Toward = normal,
                Area = new(p => Vector3.Dot(p-center, normal) > -.1f) };
            actor.UnlockedRooms = new(); actor.UnlockedRooms.Enqueue(job);
            order.RoomLootStand = _ => true;
            Vector3? crossedTo = null;
            scene.Waypoints.CrossOpenDoor = (_,_,stand) => {
                if (!disconnected) return false;
                crossedTo = stand; return true;
            };
            NavMesh.Sampler = (p,_) => p;
            NavMesh.Route = (a,b,path) => {
                path.corners = new[]{a,b};
                path.status = disconnected ? NavMeshPathStatus.PathPartial : NavMeshPathStatus.PathComplete;
                return true;
            };
            bool Hold() => scene.Waypoints.WaitForUnlockedDoorEntry(actor, scene.Movement);
            check(Hold() && !job.Entry.Entered, id+" cannot loot from the approach side");
            var target = crossedTo ?? scene.Movement.Destination;
            check((target-center).sqrMagnitude < 4f && Vector3.Dot(target-center,normal) > .45f
                && crossedTo.HasValue == disconnected, id+" reached an interior stand through the correct doorway");
            Time.time += .5f;
            check(Hold(), id+" an issued move is not proof of arrival");
            actor.Position = target; Time.time += .5f;
            check(!Hold() && job.Entry.Entered, id+" actual feet unlock the normal loot search");
            actor.Position = start; order.Status = ObjectiveStatus.None; Time.time+=3;
            check(Hold() && !job.Entry.Entered, id+" combat displacement back outside re-arms entry");
        }
        Room("door_Shoreline_Middle_00026",new(-219.867f,-39.68f,193.938f),new(-.999f,0,-.034f),
            new(-219.42f,-40.61f,193.77f),true,true);
        Room("door_indoor_00151",new(-323.109f,-2.724f,-79.996f),new(0,0,1),
            new(-321.84f,-3.71f,-80.46f),false,false);

        var failed = new UnlockedDoorEntry();
        var pivot = new Vector3(12,1,7);
        NavMesh.Sampler = (p,_) => pivot - new Vector3(2f,1f,0);
        int orders = 0;
        var result = UnlockedDoorEntry.Result.Working;
        for(int i=0; i<12; i++)
            result = failed.Tick(pivot - new Vector3(.3f,1f,0),pivot,new(1,0,0),null,i*2,false,
                _=>orders++,_=>{orders++; return true;});
        check(result == UnlockedDoorEntry.Result.Unavailable && orders==0,
            "a NavMesh sample snapping back across the plane cannot authorize entry");

        var s = new Scenario();
        s.Car.Settings.ExfiltrationType = EExfiltrationType.Individual;
        s.Car.Status = EExfiltrationStatus.RegularMode;
        var feet = new Vector3(-273.39f,-49.38f,326.66f);
        var bot = s.Add(true, feet, ObjectiveStatus.None);
        var route = new ExfilApproach(bot,s.Movement,s.Waypoints);
        var edge = feet + new Vector3(0,0,5);
        var far = new Vector3(-291.59f,-54.27f,400.19f);
        NavMesh.Sampler = (p,_) => p;
        NavMesh.Route = (a,b,path) => { path.corners = new[]{a,edge,b}; path.status = NavMeshPathStatus.PathComplete; return true; };
        void Tick(int seconds)
        {
            for(int i=0;i<seconds*10;i++)
            {
                if (bot.Movement.Status==MovementStatus.Moving)
                    bot.Movement.Path = new[]{feet,edge,s.Movement.Destination};
                Time.time+=.1f;
                route.Tick(true);
            }
        }
        Tick(4);
        bot.Movement.Status=MovementStatus.Failed; Tick(1);
        check(!bot.Stuck.Recovery.Avoid.Active,"one 3_Reyh stall does not veto an exit approach");
        Tick(7); bot.Movement.Status=MovementStatus.Failed; Tick(1);
        check(bot.Stuck.Recovery.Avoid.Touches(new[]{feet,edge,far},out var avoided)
            && (feet-avoided).sqrMagnitude <= 10f,"repeat stall vetoes the local edge, regardless of distant leg");
        check(!bot.Stuck.Recovery.Avoid.Touches(new[]{feet,feet+new Vector3(7,0,0),far},out _)
            && bot.Objective.Location==s.Exit && bot.Bot.LeaveData.Removals==0,
            "a different local departure stays available and the actual exit remains pinned");
        foreach (var endpoint in new[] {
            new Vector3(-337.95f,-52.31f,428.31f), far, new Vector3(-342.45f,-51.22f,367.04f),
            new Vector3(-268.07f,-53.03f,366.12f), new Vector3(-253.21f,-54.15f,361.17f),
            new Vector3(-352.64f,-51.50f,337.54f) })
            check(bot.Stuck.Recovery.Avoid.Touches(new[]{feet,edge,endpoint}, out _),
                "changing only the endpoint of a recorded stalled 3_Reyh leg does not bypass the block");
        check(!s.Movement.TryFollowPreparedPath(bot, far, new[]{feet, edge, far}, false),
            "lookahead cannot reissue the known blocked segment");
        check(s.Movement.TryFollowPreparedPath(bot, far, new[]{feet,feet+new Vector3(7,0,0),far},false),
            "a connected local bypass can be walked with the exit still assigned");
        var progress = new OperationProgress();
        progress.BeginLeg(new[]{feet,edge,far},0);
        check(!progress.TryBlockedStep(feet+new Vector3(0,8,0),out _),"different floor cannot poison a leg");
    }
}
