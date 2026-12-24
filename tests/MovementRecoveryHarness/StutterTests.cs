using EFT;
using Orbit.Entities;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class StutterTests
{
    sealed class Scenario
    {
        internal readonly MovementSystem System = new();
        internal readonly Agent Bot;
        internal float Now;
        internal readonly float Step;
        internal Scenario(int fps=60)
        {
            Step=1f/fps;Time.time=0;NavMesh.Edge=false;MovementSystem.SprintAllowed=true;MovementSystem.DoorsNearby=false;
            var owner=new BotOwner();owner.Mover=new(){_owner=owner};
            Bot=new(){Bot=owner,Player=new(){Owner=owner},IsActive=true};
            Route();
        }
        internal void Route()
        {
            Bot.Movement.Path=new[]{Vector3.zero,new Vector3(0,0,1000)};Bot.Movement.CurrentCorner=1;
            Bot.Movement.Target=Bot.Movement.Path[1];Bot.Movement.Status=MovementStatus.Moving;Bot.Movement.Sprint=true;
        }
        internal void Tick()
        {
            Now+=Step;Time.time=Now;Time.frameCount++;
            System.Awake(Bot);
        }
        internal void Ticks(float seconds)
        {
            int frames=(int)MathF.Ceiling(seconds/Step);
            for(int i=0;i<frames;i++)Tick();
        }
        internal void Start()
        {
            for(int i=0;i<600 && !Bot.Player.Physical.Sprinting;i++)Tick();
            if(!Bot.Player.Physical.Sprinting)throw new Exception("fixture sprint did not start");
            Tick(); // Observe the actual native start after ORBIT's request.
        }
        internal void ShortRun(Action<Scenario> beforeDrop=null)
        {
            Start();Ticks(.25f);Bot.Player.Physical.Sprinting=false;beforeDrop?.Invoke(this);Tick();
        }
    }

    internal static void Run(Action<bool,string> check)
    {
        foreach (bool debug in new[] { false, true })
        {
            Log.DebugEnabled = debug;
            Log.Lines.Clear();
            var scenario = new Scenario();
            scenario.ShortRun();
            scenario.ShortRun();
            scenario.ShortRun();
            var bot = scenario.Bot;
            check(bot.Movement.SprintControl.Stutter.Activations == 1, "sprint recovery works at either log level");
            bot.Movement.AwakeMotion.Observe(bot, true, false, EPlayerState.Run);
            bot.Movement.AwakeMotion.Observe(bot, false, false, EPlayerState.Run);
            bot.Movement.AwakeMotion.TraceStop(bot, "test");
            foreach (var marker in new[] { "phase=begin", "phase=end", "SPRINT STOP:", "SPRINT LOOP:", "SPRINT RECOVERY:" })
                check(Log.Lines.Any(line => line.StartsWith("SPRINT ") && line.Contains(marker)) == debug,
                    $"sprint diagnostic {marker} respects Debug={debug}");
        }
        foreach(int fps in new[]{30,60,144,240})
        {
            Log.Lines.Clear();var s=new Scenario(fps);var a=s.Bot;var path=a.Movement.Path;
            s.ShortRun();s.ShortRun();check(a.Movement.SprintControl.Stutter.Activations==0,"two interrupted runs cannot activate recovery");
            s.ShortRun();var triggeredAt=s.Now;var requests=a.Player.SprintRequests;
            check(a.Movement.SprintControl.Reason==SprintReason.StutterRecovery,"third eligible short run activates walking recovery");
            check(Log.Lines.Count(x=>x.StartsWith("SPRINT RECOVERY:"))==1,"one debug log per activation");
            while(s.Now-triggeredAt<1.95f)
            {
                s.Tick();check(!a.Player.Physical.Sprinting && a.Player.SprintRequests==requests,"two-second interval contains no restart request");
                check(a.Player.InputDirection.y>0 && a.Movement.Path==path && a.Player.Teleports==0,"recovery keeps walking the same route without teleporting");
            }
            s.Start();check(s.Now-triggeredAt>=2 && s.Now-triggeredAt<2.5f,"sprint resumes after bounded walk and ordinary stable-start interval");
            check(Log.Lines.Count(x=>x.StartsWith("SPRINT RECOVERY:"))==1,"no per-frame recovery log spam");
            s.Ticks(1.3f);a.Player.Physical.Sprinting=false;s.Tick();s.ShortRun();s.ShortRun();
            check(a.Movement.SprintControl.Stutter.Activations==1,"a sustained sprint breaks the short-run sequence");
            s.ShortRun();check(a.Movement.SprintControl.Stutter.Activations==2,"guard remains available after a genuine new sequence");
            check(Log.Lines.Count(x=>x.StartsWith("SPRINT RECOVERY:"))==2,"later activations also get a log");
        }

        // The prior controller resumes after its 350 ms settle, with no walking recovery.
        var old=new BaselineSprintControl();var current=new SprintControl();
        bool oldPhysical=false,newPhysical=false;float oldRun=-1,newRun=-1,trigger=-1;int oldStartsDuringWalk=0;
        for(int frame=0;frame<600;frame++)
        {
            float now=frame/60f;
            if(oldPhysical && now-oldRun>=.3f)oldPhysical=false;
            if(newPhysical && now-newRun>=.3f)newPhysical=false;
            bool oldNext=old.Evaluate(true,true,oldPhysical,10000,1,now);
            bool next=current.Evaluate(true,true,newPhysical,10000,1,now);
            if(current.Stutter.Triggered && trigger<0)trigger=now;
            if(oldNext&&!oldPhysical){oldRun=now;if(trigger>=0 && now-trigger<2)oldStartsDuringWalk++;}
            if(next&&!newPhysical)newRun=now;
            oldPhysical=oldNext;newPhysical=next;
            if(trigger>=0 && now-trigger<2)check(!newPhysical,"baseline comparison preserves continuous walk after activation");
        }
        check(trigger>=0 && oldStartsDuringWalk>=2,"prior production controller reproduces repeated restarts during the new recovery interval");

        // Normal stop reasons clear both accumulated bursts and any active walking recovery.
        var normalStops=new (string Name,Action<Scenario> Stop,Action<Scenario> Resume)[]{
            ("personality walk",s=>s.Bot.Movement.Sprint=false,s=>s.Bot.Movement.Sprint=true),
            ("turn",s=>s.Bot.Player.Rotation=new(90,0),s=>s.Bot.Player.Rotation=Vector2.zero),
            ("look/indoor/native restriction",s=>MovementSystem.SprintAllowed=false,s=>MovementSystem.SprintAllowed=true),
            ("door nearby",s=>MovementSystem.DoorsNearby=true,s=>MovementSystem.DoorsNearby=false),
            ("stamina",s=>s.Bot.Player.Physical.CanSprint=false,s=>s.Bot.Player.Physical.CanSprint=true),
            ("cannot walk",s=>s.Bot.Player.MovementContext.CanWalk=false,s=>s.Bot.Player.MovementContext.CanWalk=true),
            ("crouch",s=>s.Bot.Movement.Pose=.5f,s=>s.Bot.Movement.Pose=1),
            ("prone",s=>s.Bot.Movement.Prone=true,s=>s.Bot.Movement.Prone=false),
            ("under fire",s=>s.Bot.Bot.Memory.IsUnderFire=true,s=>s.Bot.Bot.Memory.IsUnderFire=false),
            ("combat enemy",s=>s.Bot.Bot.Memory.GoalEnemy=new(),s=>s.Bot.Bot.Memory.GoalEnemy=null),
            ("approach",s=>s.Bot.Movement.Target=new(0,0,3),s=>s.Bot.Movement.Target=new(0,0,1000)),
            ("door hold",s=>s.Bot.Movement.DoorInteractHoldUntil=s.Now+10,s=>s.Bot.Movement.DoorInteractHoldUntil=0),
            ("route reset/voluntary pause",s=>MovementSystem.ClearPath(s.Bot),s=>s.Route()),
            ("native interaction",s=>s.Bot.Player.CurrentManagedState.Name=EPlayerState.None,s=>s.Bot.Player.CurrentManagedState.Name=EPlayerState.Run),
        };
        foreach(var stop in normalStops)foreach(bool duringRecovery in new[]{false,true})
        {
            var s=new Scenario();s.ShortRun();s.ShortRun();if(duringRecovery)s.ShortRun();
            var activations=s.Bot.Movement.SprintControl.Stutter.Activations;
            stop.Stop(s);s.Tick();stop.Resume(s);s.Bot.Player.Physical.Sprinting=false;
            float resumed=s.Now;s.Start();
            check(s.Now-resumed<.6f,stop.Name+": no stale walking penalty after normal activity");
            s.ShortRun();s.ShortRun();
            check(s.Bot.Movement.SprintControl.Stutter.Activations==activations,stop.Name+": no counter inherited across normal activity");
        }
        foreach(var state in new[]{EPlayerState.Jump,EPlayerState.FallDown,EPlayerState.JumpLanding,
            EPlayerState.ClimbOver,EPlayerState.ClimbUp,EPlayerState.VaultingFallDown,EPlayerState.VaultingLanding})
        foreach(bool grounded in new[]{true,false})
        {
            var s=new Scenario();s.ShortRun();s.ShortRun();s.ShortRun();var a=s.Bot;
            a.Player.CurrentManagedState.Name=state;a.Player.MovementContext.IsGrounded=grounded;
            int moves=a.Player.MoveCalls,starts=a.Player.SprintRequests,stops=a.Player.SprintStops;
            s.Ticks(.1f);
            check(a.Player.MoveCalls==moves && a.Player.SprintRequests==starts && a.Player.SprintStops==stops,"active recovery cannot override jump/vault/landing state");
            a.Player.CurrentManagedState.Name=EPlayerState.Run;a.Player.MovementContext.IsGrounded=true;
            float resumed=s.Now;s.Start();check(s.Now-resumed<.6f,"native traversal cancels outstanding walking recovery");
        }
        foreach(bool ghost in new[]{true,false})
        {
            var s=new Scenario();s.ShortRun();s.ShortRun();s.ShortRun();var a=s.Bot;
            a.IsDormant=ghost;a.IsActive=ghost;int moves=a.Player.MoveCalls;
            MovementSystem.ClearPath(a);check(a.Player.MoveCalls==moves,"reset during Ghost/SAIN handoff leaves their input alone");
            a.IsActive=true;a.IsDormant=false;s.Route();float resumed=s.Now;s.Start();
            check(s.Now-resumed<.6f,"handoff clears recovery instead of delaying next owned travel");
        }
        {
            var s=new Scenario();s.Bot.Player.RejectSprint=true;s.Ticks(15);
            check(s.Bot.Movement.SprintControl.Stutter.Activations==0,"rejected requests without an actual sprint are not short bursts");
        }
        {
            var s=new Scenario();s.ShortRun();s.ShortRun();s.Now+=1;Time.time=s.Now;s.ShortRun();
            check(s.Bot.Movement.SprintControl.Stutter.Activations==0,"missing observation interval invalidates burst history");
        }
        {
            var s=new Scenario();s.ShortRun();s.ShortRun();
            // A genuine long run ends between samples at >1 s and must not count as short.
            s.Start();s.Ticks(.8f);s.Now+=.3f;s.Bot.Player.Physical.Sprinting=false;s.Tick();
            s.ShortRun();s.ShortRun();check(s.Bot.Movement.SprintControl.Stutter.Activations==0,"long run ending between observations resets the sequence");
        }
        {
            var guard=new SprintStutterGuard();float now=0;
            void Tick(bool physical){now+=.1f;guard.Update(true,physical,now);}
            void Burst(){Tick(false);guard.Requested();Tick(true);Tick(true);Tick(false);}
            Burst();Burst();for(int i=0;i<65;i++)Tick(false);Burst();
            check(guard.Activations==0,"six-second window expires even with continuous observations");
            guard.Reset();
            for(int i=0;i<5;i++){Tick(true);Tick(false);}
            check(guard.Activations==0,"native sprints without our own start requests do not accumulate");
        }
        System.IO.File.WriteAllLines(System.IO.Path.Combine(AppContext.BaseDirectory, "synthetic-recovery.log"),
            Log.Lines.Where(x=>x.StartsWith("SPRINT RECOVERY:")));
        Console.WriteLine("Production guard and UpdateMovement exercised with engine doubles; real raid effect remains unverified.");
    }
}
