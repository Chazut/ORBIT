using EFT;
using Orbit.Entities;
using UnityEngine;
namespace Orbit.Systems;
public partial class DormancySystem {
    private const float SkirmishReachCap = 400f;
    private const float NightBlindReach = 35f;
    private float _darkness;
    private sealed class GhostUnit
    {
        public string Key;
        public string Label;
        public bool IsSavage;
        public float Reach;
        public float SniperReach; // horizontal detection only; ordinary combat reach stays unchanged
        public float KillRange; // best member weapon's effective kill distance (bEffDist, buckshot capped)
        public bool NightCapable; // at least one member sees in the dark (NVG, thermal goggles, thermal / NV scope)
        public Squad Squad;          // ORBIT units
        public object VanillaKey;    // vanilla units
        public readonly List<Agent> Agents = new();        // ORBIT members (empty for vanilla units)
        public readonly List<BotOwner> VanillaBots = new(); // vanilla members (empty for ORBIT units)
        public int Count => Agents.Count + VanillaBots.Count;
    }
    private void ApplyNightReach(GhostUnit unit)
    {
        if (_darkness <= 0f || unit.NightCapable) return;
        unit.Reach = Mathf.Lerp(unit.Reach, Mathf.Min(unit.Reach, NightBlindReach), _darkness);
        unit.SniperReach = Mathf.Lerp(unit.SniperReach, Mathf.Min(unit.SniperReach, NightBlindReach), _darkness);
    }
}
