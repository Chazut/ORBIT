using EFT;
using Orbit.Entities;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class SprintTests
{
    internal static (MovementSystem System, Agent Bot) Create(Vector3 target)
    {
        Time.time=0;NavMesh.Edge=false;MovementSystem.SprintAllowed=true;MovementSystem.DoorsNearby=false;
        var owner=new BotOwner();owner.Mover=new(){_owner=owner};
        var a=new Agent{Bot=owner,Player=new(){Owner=owner},IsActive=true};
        a.Movement.Path=new[]{Vector3.zero,target};a.Movement.CurrentCorner=1;
        a.Movement.Target=target;a.Movement.Status=MovementStatus.Moving;a.Movement.Sprint=true;
        return(new MovementSystem(),a);
    }

    internal static void Run(Action<bool,string> check,bool baseline)
    {
        // Execute the extracted production UpdateMovement. The physical double records requests;
        // rejection models native cancellation, not Unity animation or a recorded player's raid.
        foreach(var target in new[]{new Vector3(0,0,3),new Vector3(20,0,0),new Vector3(0,0,-20)})
        {
            var(s,a)=Create(target);a.Player.RejectSprint=true;
            for(int f=0;f<120;f++){Time.time=f/60f;s.Awake(a);}
            check(a.Player.SprintRequests==(baseline?120:0),"short/sideways/backwards travel must not repeatedly request native sprint");
            check(a.Player.MoveCalls==120 && a.Movement.HasPath,"walking input and the same route remain available");
        }
        {
            var(s,a)=Create(new(0,0,20));a.Player.Physical.CanSprint=false;
            for(int f=0;f<120;f++){Time.time=f/60f;s.Awake(a);}
            check(a.Player.SprintRequests==(baseline?120:0),"native start restriction prevents repeated rejected requests");
        }
        {
            var(s,a)=Create(new(0,0,20));NavMesh.Edge=true;
            a.Movement.Path=new[]{Vector3.zero,new Vector3(0,0,.5f),new Vector3(0,0,20)};
            a.Player.Physical.Sprinting=true;a.Bot.Mover.Sprinting=false;s.Awake(a);
            check(a.Movement.CurrentCorner==(baseline?1:2),"corner capture follows actual sprint, not stale paused mover state");
        }
        if(baseline){Console.WriteLine("Baseline reproduced repeated short/sideways/refused sprint requests and stale sprint corner radius.");return;}

        foreach(var fps in new[]{30,60,144,240})
        {
            var(s,a)=Create(new(0,0,35));var started=false;var stoppedNear=false;
            for(int f=0;f<fps*20 && a.Movement.HasPath;f++)
            {
                Time.time=f/(float)fps;s.Awake(a);
                var distance=(a.Movement.Target-a.Position).sqrMagnitude;
                if(a.Player.Physical.Sprinting)started=true;
                if(started && distance<25f && !a.Player.Physical.Sprinting)stoppedNear=true;
                if(distance<25f)check(!a.Player.Physical.Sprinting,"final approach stays walking at all frame rates");
                if(a.Movement.HasPath)a.Bot.Position+=a.Player.CharacterController.Direction*((a.Player.Physical.Sprinting?5.3f:2.5f)/fps);
            }
            check(started && stoppedNear && !a.Movement.HasPath,"long route still sprints, brakes, and reaches destination");
            check(a.Player.SprintRequests==1,"no repeated starts on a stable straight route");
        }
        foreach(var fps in new[]{30,60,144,240})
        {
            var(s,a)=Create(new(0,0,30));a.Player.RejectSprint=true;
            for(int f=0;f<fps*3;f++){Time.time=f/(float)fps;s.Awake(a);}
            check(a.Player.SprintRequests<=8,"native refusal is rate limited independently of frame rate");
        }
        {
            var(s,a)=Create(new(0,0,30));
            for(int f=0;f<120;f++){Time.time=f/60f;MovementSystem.SprintAllowed=f%8<4;s.Awake(a);}
            check(a.Player.SprintRequests==0,"alternating turn/indoor/look permission cannot cause repeated starts");
            MovementSystem.SprintAllowed=true;
            for(int f=120;f<150;f++){Time.time=f/60f;s.Awake(a);}
            check(a.Player.SprintRequests==1 && a.Player.Physical.Sprinting,"sprint resumes after a sustained valid stretch");
            MovementSystem.DoorsNearby=true;s.Awake(a);
            check(!a.Player.Physical.Sprinting,"doors stop sprint immediately, no hold delay");
        }
        {
            var(s,a)=Create(new(0,0,30));a.Movement.Sprint=false;
            for(int f=0;f<90;f++){Time.time=f/60f;s.Awake(a);}
            check(a.Player.SprintRequests==0,"walking faction/personality intent preserved");
        }
        {
            var(s,a)=Create(new(0,0,30));a.Player.Physical.Sprinting=true;
            a.Player.Rotation=new(90,0);s.Awake(a);
            check(!a.Player.Physical.Sprinting,"large steering turn brakes immediately");
            check(a.Movement.HasPath && a.Movement.CurrentCorner==1,"braking does not replan, teleport, or discard the route");
        }
        {
            var(s,a)=Create(new(0,0,30));a.Player.Physical.Sprinting=true;
            a.Player.Physical.CanSprint=false;s.Awake(a);
            check(a.Player.Physical.Sprinting,"native start threshold does not prematurely stop an existing sprint");
        }
        foreach(var target in new[]{new Vector3(30,0,0),new Vector3(0,15,30)})
        {
            var(s,a)=Create(target);a.Player.Rotation=new(target.x>0?90:0,0);
            for(int f=0;f<90;f++){Time.time=f/60f;s.Awake(a);}
            check(a.Player.SprintRequests==1 && a.Player.Physical.Sprinting,"heading uses actual local input, ignoring terrain pitch");
        }
        {
            var (system, bot) = Create(new(0,0,30));
            bot.Player.Physical.Sprinting = true;
            bot.PatrolCare.OwnsTreatment = true;
            var route = bot.Movement.Path;
            for (int frame = 0; frame < 60; frame++) { Time.time = frame / 60f; system.Awake(bot); }
            check(bot.Player.InputDirection.y > 0 && bot.Movement.Path == route && !bot.Player.Physical.Sprinting,
                "patrol medicine keeps forward movement on the same route at walking speed");
            bot.PatrolCare.OwnsTreatment = false;
            for (int frame = 60; frame < 100; frame++) { Time.time = frame / 60f; system.Awake(bot); }
            check(bot.Player.Physical.Sprinting, "the route may sprint again when the treatment is complete");
        }
        // Geometry hysteresis: a small fluctuation around the start angle cannot interrupt a run;
        // a real turn still stops it, and an approach cannot restart below the start distance.
        var c=new SprintControl();
        check(!c.Evaluate(true,true,false,900,1,0),"initial stable window");
        check(c.Evaluate(true,true,false,900,1,.4f),"aligned start");
        check(c.Evaluate(true,true,true,900,.85f,.5f),"moderate heading fluctuation while running");
        check(!c.Evaluate(true,true,true,900,.5f,.6f),"sharp turn stops");
        check(!c.Evaluate(true,true,false,36,1,10),"do not restart in final approach");
        check(!c.Evaluate(false,true,true,900,1,11),"request removed stops immediately");

        var loops=new SprintControl();var reports=0;
        for(int i=0;i<1000;i++)
        {
            loops.Evaluate(true,true,i%2==0,900,1,i*.1f);
            if(loops.ReportLoop)reports++;
        }
        check(reports==3,"residual churn diagnostic is capped at three reports per bot");
        Console.WriteLine("Source integration plus deterministic locomotion doubles; real Unity/raid validation still required.");
    }
}
