using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;

internal static class CustomsCorpseSight
{
    // Positions, yaw, victims and assignments from Satellite/ORBIT, Customs 20261201-194750.
    // Translate X into the harness grid. The replay has no colliders or head pitch.
    internal static void Run(Action<bool, string> check)
    {
        var squad = new Squad();
        var bullet = squad.Members[0];
        var thicc = squad.Members[1];
        bullet.Squad = thicc.Squad = squad;
        Waypoint Body(int id, Vector3 pos) => new(id, WaypointCategory.Corpse, pos)
            { Target = new EFT.Interactive.Corpse { Physical = pos } };
        void Place(Agent bot, Vector3 feet, float yaw)
        {
            bot.Position = feet;
            bot.Bot.LookSensor.HeadPoint = feet + Vector3.up * 1.6f;
            bot.Bot.LookDirection = new(MathF.Sin(yaw * MathF.PI / 180), 0, MathF.Cos(yaw * MathF.PI / 180));
        }

        var split = new WaypointSystem();
        var anchor = Body(1000163, new(57.76f, .32f, 20.59f));
        var scav = Body(1000003, new(44.93f, .55f, 31.65f));
        split.Add(scav);
        Place(bullet, new(65.29f, 6.68f, -59.87f), -100.92f);
        Place(thicc, new(64.65f, 6.68f, -60.11f), -94.32f);
        Waypoint Pick() => split.FindLootSplinterForFollower(anchor, squad, null, 25);
        check(Pick() == null, "20:25 ThiccChad99: Bot2 close to anchor but outside both surviving PMCs' detection range");
        split.SquadKills.Add(scav.Id);
        check(Pick() == scav, "a squad kill remains known even when nobody sees it");

        split = new();
        anchor = Body(1000107, new(62.63f, 2.58f, -45.89f));
        scav = Body(1000020, new(64.89f, 13.79f, -51.26f));
        split.Add(scav);
        Place(bullet, new(65.96f, 2.65f, -64.16f), 50.75f);
        Place(thicc, new(65.73f, 2.66f, -63.46f), -95.84f);
        Physics.PartitionZ = -56;
        check(Pick() == null, "22:36 BulletM: a one-sided partition blocks Bot3 for both squad members");
        Physics.PartitionZ = null;
        check(Pick() == scav, "22:36 same positions: opening the sightline makes Bot3 eligible");
        Place(bullet, bullet.Position, 180);
        Place(thicc, thicc.Position, 180);
        check(Pick() == null, "a clear ray behind both PMCs is insufficient");
        Place(thicc, thicc.Position, 0);
        check(Pick() == scav, "a squadmate looking at the body can spot it for the looter");
        thicc.Bot.IsDead = true;
        check(Pick() == null, "a dead squadmate cannot spot a body");
        thicc.Bot.IsDead = false;

        squad.Members.Remove(bullet); // BulletM has already left the raid.
        var sweep = new WaypointSystem();
        var next = Body(1000076, new(15.41f, 3.73f, -2.24f));
        sweep.Add(next);
        Place(thicc, new(18.73f, 4.18f, -.19f), 114.62f);
        Waypoint Chain() => sweep.FindNearbySweepTarget(thicc.Position, thicc, 15);
        check(Chain() == null, "33:54 ThiccChad99: no blind chain from txmazing331_ to LSP-JIJI");
        thicc.Bot.LookDirection = (((EFT.Interactive.Corpse)next.Target).Physical - thicc.Bot.LookSensor.HeadPoint).normalized;
        Physics.PartitionZ = -1;
        check(Chain() == null, "nearby body ahead but behind a closed partition");
        Physics.PartitionZ = null;
        check(Chain() == next, "visible nearby body can still chain");
        thicc.IsDormant = true;
        thicc.Bot.LookSensor.HeadPoint = new(1000, 0, 1000);
        thicc.Movement.Path = [next.Position];
        check(Chain() == next, "moving ghost uses its simulated eyes and route");
        thicc.Movement.Path = [thicc.Position + Vector3.right * 5];
        check(Chain() == null, "moving ghost cannot see behind its route");
        thicc.Movement.CurrentCorner = thicc.Movement.Path.Length;
        thicc.Bot.LookDirection = default;
        check(Chain() == null, "a completed path and unknown facing do not reveal a corpse");
        ServerConfig.Loot.CorpseRequiresSightOrSquadKill = false;
        check(Chain() == next, "opting out still permits proximity-based assignment");
        ServerConfig.Loot.CorpseRequiresSightOrSquadKill = true;
    }
}

namespace Orbit.Entities
{
    public partial class Bot
    {
        public Vector3 LookDirection;
        public Sensor LookSensor = new();
        public sealed class Sensor
        {
            public Vector3 HeadPoint;
            public float VISIBLE_ANGLE = -.342f, VISIBLE_ANGLE_LIGHT = .5f, VISIBLE_ANGLE_NIGHTVISION = .5f;
        }
        public Lamp BotLight = new(); public Goggles NightVision = new();
        public sealed class Lamp { public bool IsEnable; }
        public sealed class Goggles { public bool UsingNow; }
    }
    public enum MovementStatus { Moving }
    public partial class Agent
    {
        public bool IsDormant;
        public Walk Movement = new();
        public sealed class Walk
        {
            public Vector3[] Path = []; public int CurrentCorner; public MovementStatus Status;
            public bool HasPath => Path.Length > 0;
        }
    }
}
namespace EFT.Interactive
{
    public class Corpse : InteractableObject { }
    public class LootItem : InteractableObject { public object Item; }
}
namespace UnityEngine
{
    public enum QueryTriggerInteraction { Ignore }
    public static class Physics
    {
        internal static float? PartitionZ;
        public static bool Linecast(Vector3 from, Vector3 to, int mask, QueryTriggerInteraction triggers)
            => PartitionZ is float z && from.z > z && to.z < z && (mask & (1 << LayersMaskController.DoorLayer)) != 0;
    }
}
internal static class LayersMaskController
{
    internal const int HighPolyWithTerrainMask = 1, LowPolyColliderLayerMask = 2, DoorLayer = 3;
}
namespace Orbit.Systems
{
    public partial class WaypointSystem
    {
        private static int ZoneFloorForCell(Squad squad, Vector2Int cell) => 0;
        private static bool MatchesDestinationFloor(int floor, Waypoint point) => true;
        private static bool IsLootCategory(WaypointCategory category) => category != WaypointCategory.Synthetic;
    }
}
