using Orbit.Entities;
using Orbit.Systems;
using UnityEngine;

namespace Orbit.Systems
{
 public partial class MovementSystem
 {
    internal bool ProgressTick(Agent a)=>CheckTravelProgress(a);
    internal bool ShortHop(Agent a)=>TryStuckEscape(a,2f);
 }
}
static class TravelProgressTests
{
 internal static void Run(Action<bool,string> check)
 {
#if SPT5
  var oldWall = Physics.RescueWall;
  try
  {
   int rays = 0;
   Physics.RescueWall = (from, to) => { rays++; return from.y > 1.3f; };
   check(MovementSystem.HopCrossesWall(default, new(5f, 0, 0)) && rays == 2,
       "local rescues reject head-height obstructions above a clear waist-level line");
   check(!MovementSystem.HopCrossesWall(default, new(10f, 0, 0))
       && !MovementSystem.HopCrossesWall(default, new(5f, 1.1f, 0)) && rays == 2,
       "long and cross-floor rescues skip local-only wall probes");
  }
  finally { Physics.RescueWall = oldWall; }
#endif
  foreach (float height in new[] { -.3f, .3f, 0f })
  {
      var (walker, bot) = SprintTests.Create(new Vector3(0, 0, 5));
      bot.Movement.Path = [Vector3.zero, new Vector3(0,height,.55f), bot.Movement.Target];
      UnityEngine.AI.NavMesh.Edge = true;
      walker.Awake(bot);
      check(bot.Movement.CurrentCorner == 1 && Mathf.Abs(bot.Player.InputDirection.y-1f) < .001f
          && bot.Player.CharacterController.Direction.y == 0f && bot.Player.Teleports == 0,
          "a small height change keeps planar input and preserves the corner");
  }
  UnityEngine.AI.NavMesh.Edge = false;
  var watch=new TravelProgressWatch();int retries=0,failures=0;
  // Customs, Factory Storage. Short reversals around an unchanged target
  // must not buy another four jump attempts on each repath.
  var target = new Vector3(476.40f, 2.81f, -52.60f);
  for (int tick = 0; tick < 140; tick++)
  {
      var here = new Vector3(479.5f, 1.05f, -39.38f + (tick % 40) * .06f);
      var stage = watch.Observe(here, tick * .1f, target);
      if (stage == 1) retries++;
      if (stage == 2) failures++;
      if (tick % 12 == 0) watch.TryAssist();
  }
  check(retries == 1 && failures == 1 && watch.Assists == 4, "a 2.3 m backstep cannot renew assists");
  watch.Observe(default, 14f, new Vector3(0,0,20));
  check(watch.Seconds == 0 && watch.Assists == 0, "a fresh destination resets the episode");
  for(int tick = 1; tick < 200; tick++)
      check(watch.Observe(new Vector3(tick*.08f,0,0), 14f+tick*.1f, new Vector3(0,0,20)) == 0,
          "continuous lateral detour can initially move away from the destination");
  watch.Reset(); retries = failures = 0;
  var stair = new Vector3(108.03f, -1.4f, -73.25f);
  var origin = stair + new Vector3(.54f, 0, 0);
  var exit = stair + new Vector3(-3f, 0, 0);
  var ladder = stair + new Vector3(.17f, 2.76f, 0);
  var excluded = new AvoidPoints();
  excluded.AddClimb(stair);
  check(!excluded.Touches([origin, exit], out _), "walk away across the foot of the stairs");
  check(excluded.Touches([origin, ladder], out _), "reject the vertical link");
  check(excluded.Touches([exit, stair, ladder], out _), "reject returning to the vertical link");
  check(!excluded.Touches([exit, stair, stair + new Vector3(4, 2.76f, 0)],out _), "ordinary stairs remain routable");
  excluded.Add(stair);
  excluded.AddClimb(stair);
  check(excluded.Touches([origin, exit], out _), "a real fall overrides the climb exception");
  // Raid399: little horizontal displacement, repeated jumps and path changes.
  for(int i=0;i<160;i++)
  {
   int stage=watch.Observe(new((i%2)*.1f,(i%15)*.08f,0),i*.1f);
   if(stage==1)retries++;if(stage==2)failures++;
   if(i%20==0)watch.TryAssist();
  }
  check(retries==1&&failures==1,"wobbling and repeated vertical motion cannot reset recovery forever");
  check(watch.Assists==4&&!watch.TryAssist(),"bounded physical assist attempts until real progress");
  watch.Observe(new(5,0,0),16);check(watch.Assists==0&&watch.Seconds==0,"real movement restores ordinary assistance");
  watch.Reset();for(int i=0;i<500;i++)check(watch.Observe(new(i*.1f,0,0),i*.1f)==0,"ordinary slow forward walking never fails");
  watch.Reset();watch.Observe(default,0);watch.Observe(default,1);check(watch.Seconds==0,"a pause or long hitch is not attempted travel");
  watch.Observe(default,5);check(watch.Seconds==0,"long intentional stop resets episode");
  var owner=new EFT.BotOwner{Position=new(-245.876f,-4.051f,-302.9f)};owner.Mover=new(){_owner=owner};
  var a=new Agent{Bot=owner,Player=new(){Owner=owner},IsActive=true};
  a.Movement.Target=new(-251.28f,4.13f,-327.08f);a.Movement.Status=MovementStatus.Moving;
  var system=new MovementSystem();int revised=0;
  for(int i=0;i<135;i++)
  {
   Time.time=20+i*.1f;Time.frameCount++;
   if(system.ProgressTick(a))revised++;
  }
  check(revised==2&&a.Movement.Status==MovementStatus.Failed,"actual adapter retries then fails stalled route");
  check(a.Player.Teleports==0,"watchdog does not bypass safe landing checks");
  check(a.Stuck.IdleRescueIntent&&Time.time-a.Stuck.IdleRescueSince>=25,"existing bounded escape search is eligible");
  check(Log.Lines.Any(x=>x.Contains("MOVEMENT PROGRESS:")&&x.Contains("failed-route")),"failure evidence emitted");
  foreach(var status in new[]{ObjectiveStatus.Looting,ObjectiveStatus.Finished,ObjectiveStatus.Extracting})
  {
   a.Objective.Status=status;
   for(int i=0;i<150;i++){Time.time+=.1f;check(!system.ProgressTick(a),"intentional "+status+" protected");}
  }
  a.Objective.Status=ObjectiveStatus.Moving;owner.Memory.IsUnderFire=true;
  for(int i=0;i<150;i++){Time.time+=.1f;check(!system.ProgressTick(a),"combat protected");}
 }
}

static class CustomsNavigationTests
{
    internal static void Run(Action<bool,string> check)
    {
        var oldTime = Time.time;
        var oldSource = MovementSystem.SourceSafe;
        var oldSample = UnityEngine.AI.NavMesh.Sample;
        var oldPath = UnityEngine.AI.NavMesh.PathResult;
        var oldSupport = BotGroundPlacement.Supported;
        var oldLane = SquadTravel.OpenLane;
        var oldBlocked = Physics.Blocked;
        try
        {
            UnityEngine.AI.NavMesh.Sample = (p,r) => p;
            UnityEngine.AI.NavMesh.PathResult = (a,b) => UnityEngine.AI.NavMeshPathStatus.PathComplete;
            BotGroundPlacement.Supported = p => true;
            SquadTravel.Override = null;
            Physics.Blocked = true;
            MovementSystem.SourceSafe = true;
            RepeatedEscape(check);
            Edge(check);
            Door(check);
        }
        finally
        {
            Time.time = oldTime;
            MovementSystem.SourceSafe = oldSource;
            UnityEngine.AI.NavMesh.Sample = oldSample;
            UnityEngine.AI.NavMesh.PathResult = oldPath;
            BotGroundPlacement.Supported = oldSupport;
            SquadTravel.OpenLane = oldLane;
            Physics.Blocked = oldBlocked;
            MovementSystem.DoorsNearby = MovementSystem.DoorOpen = false;
        }
    }

    private static void RepeatedEscape(Action<bool,string> check)
    {
        // Customs, 12:39 to 13:19. After a short hop the escort never left its
        // landing. The six-metre fallback then sent it back through the same area.
        var first = new Vector3(346.79f, 7.65f, 144.90f);
        var origin = new Vector3(345.69f, 7.64f, 145.77f);
        var back = new Vector3(341.45f, 7.64f, 150.02f);
        var side = new Vector3(345.69f, 7.64f, 138.81f);
        var target = new Vector3(354.20f, 8.40f, 142.90f);
        var previousCalls = UnityEngine.AI.NavMesh.PathCalls;
        foreach (var mode in new[] { "only-back", "choice", "stale", "ghost", "unsupported", "retarget", "backoff", "nearby-goal" })
        {
            var (system, bot) = SprintTests.Create(target);
            Time.time = 759.244f;
            bot.Stuck.Recovery.RecordLocalRescue(first, origin);
            bot.Bot.Position = origin;
            bot.Objective.Location.Position = target;
            bot.IsDormant = mode == "ghost";
            Time.time += mode == "stale" ? 31f : 12.19f;
            var other = new Vector3(331.8f,7.83f,156.3f);
            UnityEngine.AI.NavMesh.Sample = (p,r) =>
            {
                if ((p-target).sqrMagnitude < .01f) return target;
                if ((p-other).sqrMagnitude < .01f) return other;
                if ((p-back).sqrMagnitude < .01f) return back;
                if (mode is not ("only-back" or "backoff" or "nearby-goal") && (p-side).sqrMagnitude < 1f) return side;
                return null;
            };
            BotGroundPlacement.Supported = p => mode != "unsupported" || (p-side).sqrMagnitude > .01f;
            if (mode == "retarget")
            {
                MovementSystem.SourceSafe = false;
                system.NearbyOnly(bot);
                check(bot.Player.Teleports == 0, "a visible repeat cannot relocate");
                MovementSystem.SourceSafe = true;
                bot.Objective.Location.Position = other;
            }
            int queries = UnityEngine.AI.NavMesh.PathCalls;
            system.NearbyOnly(bot);
            check(bot.Player.Teleports == 1 && (bot.Position - (mode == "choice" ? side : back)).sqrMagnitude < .01f,
                "same-ring landing honors onward progress, safety and first-attempt rules: " + mode);
            check(UnityEngine.AI.NavMesh.PathCalls - queries <= 2, "ranking reuses the candidate path checks");
            if (mode is not ("only-back" or "backoff" or "nearby-goal")) continue;
            bot.Movement.Path = new[] { bot.Position, target };
            bot.Movement.CurrentCorner = 1;
            var progress = bot.Stuck.Recovery.Progress;
            system.Verify(bot);
            void Walk(Vector3 to, int frames)
            {
                var start = bot.Position;
                for (int i = 1; i <= frames; i++)
                {
                    Time.time += .1f;
                    bot.Bot.Position = Vector3.Lerp(start,to,(float)i/frames);
                    system.Verify(bot);
                }
            }
            Walk(new(344.36f,7.86f,149.86f), 18);
            Walk(new(348.20f,8.18f,148.39f), 24);
            check(progress.Pending && progress.Distance > 6, "a walk back into the failed area stays provisional");
            Time.time = 789.368f;
            UnityEngine.AI.NavMesh.Sample = (p,r) => p;
            Physics.Blocked = false;
            check(!system.ShortHop(bot) && bot.Player.Teleports == 1, "short hop cannot bypass the pending repeat check");
            if (mode == "backoff")
            {
                for (int i = 0; i < 320; i++) { Time.time += .1f; system.Verify(bot); }
                check(progress.Failures == 1 && !system.ShortHop(bot), "a new hop respects local failure backoff");
                Time.time = progress.RetryAt + .1f;
                check(system.ShortHop(bot), "the local failure backoff expires");
                continue;
            }
            bot.Objective.Location.Id++;
            var next = mode == "nearby-goal" ? origin : new Vector3(358.75f, 8.79f, 134.39f);
            bot.Objective.Location.Position = bot.Movement.Target = bot.Movement.Path[1] = next;
            Walk(next, 62);
            check(!progress.Tracking, "walking clear or reaching a new objective confirms recovery");
            check(system.ShortHop(bot), "a new obstacle outside the area retains normal recovery");
        }
        UnityEngine.AI.NavMesh.PathCalls = previousCalls;
        UnityEngine.AI.NavMesh.Sample = (p,r) => p;
        BotGroundPlacement.Supported = p => true;
        Physics.Blocked = true;
    }

    private static void Edge(Action<bool,string> check)
    {
        // Two real searches 11.326s apart. The intervening member dispatches
        // have already released the objective by the next movement tick.
        var start = new Vector3(323.55f,9.45f,-62.61f);
        var end = new Vector3(323.28f,9.44f,-63.27f);
        var (replay,bot) = SprintTests.Create(new(331.21f,9.45f,-66.30f));
        Physics.Blocked = false;
        foreach (var first in new[]{true,false})
        {
            Time.time = first ? 1323.028f : 1334.354f;
            bot.Bot.Position = first ? start : end;
            var probe = first ? new Vector3(323.52f,9.45f,-63.06f) : new Vector3(323.30f,9.44f,-63.12f);
            bot.Stuck.Recovery.LedgeRepeated(probe);
            bot.Stuck.Recovery.Avoid.AddHint(probe);
            replay.Retry(bot,first ? new(331.21f,9.45f,-66.30f) : new(434.25f,1.09f,50.25f));
            var job = replay._moveJobs.Peek().Job;
            job.Path = [job.Origin,job.Target];
            job.Status = UnityEngine.AI.NavMeshPathStatus.PathComplete;
            UnityEngine.AI.NavMesh.PathResult = (a,b)=>UnityEngine.AI.NavMeshPathStatus.PathPartial;
            Time.frameCount++;
            replay.Jobs();
            check(bot.Movement.Status==MovementStatus.Failed,"a complete route over the local edge is refused");
            bot.Objective.Location = null;
            bot.Objective.Status = ObjectiveStatus.None;
            UnityEngine.AI.NavMesh.PathResult = (a,b)=>UnityEngine.AI.NavMeshPathStatus.PathComplete;
            replay.Idle(bot);
            check(bot.Player.Teleports==(first?0:1),"fresh detour failures survive expiry of ordinary failure history");
        }
        foreach (var mode in new[]{"clear","new-origin","stale","cached","combat","visible","contact",
            "moving","looting","danger","suspended","no-floor","other-floor","blocked-route","wall","grenade","airborne"})
        {
            var (system,agent) = SprintTests.Create(new(331.21f,9.45f,-66.30f));
            var recovery = agent.Stuck.Recovery;
            agent.Bot.Position = start;
            agent.Movement.Path = null;
            agent.Movement.Status = MovementStatus.Failed;
            agent.Objective.Location = null;
            agent.Objective.Status = ObjectiveStatus.None;
            Time.time = 1323.028f;
            var edge = new Vector3(323.52f,9.45f,-63.06f);
            recovery.LedgeRepeated(edge);
            recovery.DetourFailed(start,edge,Time.time+10);
            recovery.RefusedDestination(agent.Movement.Target);
            system.Idle(agent);
            check(agent.Player.Teleports == 0,"one ledge refusal cannot move a body");
            if(mode=="suspended") recovery.Suspend();
            Time.time = mode=="stale" ? 1340 : 1334.354f;
            agent.Bot.Position = mode=="new-origin" ? end+Vector3.up*3 : end;
            edge = new(323.30f,9.44f,-63.12f);
            recovery.LedgeRepeated(edge);
            if(mode!="cached") recovery.DetourFailed(agent.Position,edge,Time.time+10);
            recovery.Avoid.AddHint(edge);
            recovery.RefusedDestination(new(434.25f,1.09f,50.25f));
            agent.Bot.Memory.IsUnderFire = mode=="combat";
            if(mode=="contact") agent.Bot.Memory.GoalEnemy = new object();
            if(mode=="grenade") agent.GrenadeInterruptions = new(){Active=true};
            agent.Player.MovementContext.IsGrounded = mode!="airborne";
            Physics.Blocked = mode=="wall";
            if(mode=="looting") agent.Objective.Status = ObjectiveStatus.Looting;
            if(mode=="moving") agent.Movement.Status = MovementStatus.Moving;
            MovementSystem.SourceSafe = mode!="visible";
            BotGroundPlacement.Supported = p=>mode!="no-floor";
            Orbit.Navigation.DangerZones.Contains = p=>mode=="danger";
            UnityEngine.AI.NavMesh.Sample = (p,r)=>mode=="other-floor" ? p+Vector3.up*1.25f : p;
            UnityEngine.AI.NavMesh.PathResult = (a,b)=>mode=="blocked-route"
                ? UnityEngine.AI.NavMeshPathStatus.PathPartial : UnityEngine.AI.NavMeshPathStatus.PathComplete;
            system.Idle(agent);
            check(agent.Player.Teleports == (mode=="clear"?1:0),"ledge recovery guard: "+mode);
            if(mode=="clear")
            {
                var delta = agent.Position-end;
                check(delta.magnitude<=4.1f && Mathf.Abs(delta.y)<.6f && agent.Objective.Location==null,
                    "the closest connected ring keeps the same floor and does not restore an abandoned objective");
                check(agent.Stuck.Recovery.Progress.Tracking,"a local landing still needs proof of travel");
            }
            Orbit.Navigation.DangerZones.Contains = _=>false;
            MovementSystem.SourceSafe = true;
            BotGroundPlacement.Supported = p=>true;
            UnityEngine.AI.NavMesh.Sample = (p,r)=>p;
            UnityEngine.AI.NavMesh.PathResult = (a,b)=>UnityEngine.AI.NavMeshPathStatus.PathComplete;
        }
    }

    private static void Door(Action<bool,string> check)
    {
        foreach(var mode in new[]{"left","right","blocked","unsafe","shut","contact","grenade",
            "ordinary","resume","lost-support","aborted","timeout","new-route"})
        {
            var (system,agent) = SprintTests.Create(new(0,0,20));
            Time.time = 765.98f;
            MovementSystem.DoorsNearby = true;
            MovementSystem.DoorOpen = mode!="shut";
            agent.Stuck.Soft.Timer = mode=="ordinary" ? .2f : .85f;
            agent.Stuck.Soft.LastUpdate = Time.time;
            if(mode=="contact") agent.Bot.Memory.GoalEnemy = new object();
            if(mode=="grenade") agent.GrenadeInterruptions = new(){Active=true};
            SquadTravel.OpenLane = (_,end)=>mode!="blocked" && (mode!="right" || end.x>0);
            BotGroundPlacement.Supported = p=>mode!="unsafe" || Mathf.Abs(p.x)<.1f;
            system.Awake(agent);
            var walking = mode is "left" or "right" or "resume" or "timeout" or "lost-support" or "aborted" or "new-route";
            check((Mathf.Abs(agent.Player.InputDirection.x)>.7f)==walking,"local walk gate: "+mode);
            check(agent.Player.Teleports==0 && agent.Player.MovementContext.JumpRequests==0
                && agent.Player.MovementContext.VaultRequests==0,"door recovery never warps or climbs: "+mode);
            if(!walking) continue;
            check((agent.Player.InputDirection.x>0)==(mode=="right"),"only the unobstructed side is used");
            var watch = agent.Stuck.TravelProgress;
            if(mode=="resume") agent.Bot.Position=watch.DoorStepTarget;
            if(mode=="aborted") agent.Bot.Memory.IsUnderFire=true;
            if(mode=="lost-support") BotGroundPlacement.Supported = p=>Mathf.Abs(p.x)<.1f;
            if(mode=="new-route") agent.Movement.PathRevision++;
            Time.time += mode=="timeout" ? 1f : .05f;
            system.Awake(agent);
            if(mode=="resume")
                check(system._moveJobs.Count==1 && system._moveJobs.Peek().Job.Target.z==20 &&
                    agent.Movement.Status==MovementStatus.Moving,"replan the same objective from the new stand");
            else if(mode is "aborted" or "timeout" or "new-route" or "lost-support")
                check(watch.DoorStepUntil==0 && system._moveJobs.Count==0,"stop the lateral input promptly: "+mode);
        }
    }
}
