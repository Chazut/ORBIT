using EFT;
using Orbit.Entities;
using UnityEngine;
namespace Orbit.Systems;
public partial class DormancySystem {
    private const float SkirmishReachCap = 400f;
    private float _darkness;
    private sealed class GhostUnit
    {
        public string Key, Label;
        public bool IsSavage, Committed;
        public Squad Squad;
        public object VanillaKey;
        public float SniperReach; // horizontal detection only; ordinary combat reach stays unchanged
        public HashSet<BotOwner> ExtractCampers;
        public readonly List<Agent> Agents = new();        // ORBIT members (empty for vanilla units)
        public readonly List<BotOwner> VanillaBots = new(); // vanilla members (empty for ORBIT units)
        public int Count => Agents.Count + VanillaBots.Count;
    }
    private readonly HashSet<BotOwner> _vanillaDormant = new();
    private static float UnitMemberReach(BotOwner bot) => bot.GetPlayer.WeaponRange;
    private static float WeaponKillRange(Player player) => player.WeaponRange;
    private static bool HasNightVision(BotOwner bot) => bot.NightVision;
    private bool _blocked;
    private float? _hiddenX;
    private bool ClearFightLos(Vector3 from, Vector3 to) => !_blocked && to.x != _hiddenX;
}
