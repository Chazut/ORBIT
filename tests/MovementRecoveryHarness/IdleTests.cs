using Orbit.Entities;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;
internal static class IdleTests
{
    static Agent Bot(float x=0,float y=0,float z=0)
    {
        var b=new EFT.BotOwner{Position=new(x,y,z)};b.Mover=new(){_owner=b};
        return new(){Bot=b,Player=new(){Owner=b},IsActive=true};
    }
    internal static void Run(Action<bool,string> check,bool baseline)
    {
        Physics.Blocked=true;MovementSystem.SourceSafe=true;NavMesh.PathStatus=NavMeshPathStatus.PathComplete;
        NavMesh.Sample=(p,r)=>new(p.x,0,p.z);
        var bot=Bot();var system=new MovementSystem();
        for(int tick=0;tick<=104;tick++)
        {
            Time.time=tick*.25f;
            bot.Objective.Status=tick%2==0?ObjectiveStatus.Moving:tick%4==1?ObjectiveStatus.Failed:ObjectiveStatus.None;
            system.Idle(bot);
        }
        check(bot.Player.Teleports==(baseline?0:1),"Leonid fast retry loop reaches physical-stall recovery only after fix");
        if(baseline){Console.WriteLine("Baseline reproduced: fast path failures indefinitely reset idle recovery.");return;}
        var firstLanding=bot.Position;
        for(int tick=105;tick<=220;tick++){Time.time=tick*.25f;bot.Objective.Status=ObjectiveStatus.Moving;system.Idle(bot);}
        check(bot.Player.Teleports==1,"a failed landing cannot immediately trigger another teleport");
        for(int tick=221;tick<=500;tick++){Time.time=tick*.25f;bot.Objective.Status=ObjectiveStatus.Moving;system.Idle(bot);}
        check(bot.Player.Teleports==2,"a later stall can retry after failed-travel backoff, no lifetime lockout");
        check(Vector3.Distance(bot.Position,firstLanding)>=5.999f,"second rescue avoids prior destination within float precision");
        foreach(var mode in new[]{ObjectiveStatus.Finished,ObjectiveStatus.Looting,ObjectiveStatus.Extracting})
        {
            bot=Bot();system=new();
            for(int i=0;i<150;i++){Time.time=i*.25f;bot.Objective.Status=i<80?ObjectiveStatus.Moving:mode;system.Idle(bot);}
            check(bot.Player.Teleports==0,"idle and deliberate work never accumulate a travel rescue: "+mode);
            check(bot.Stuck.IdleRescueSince<0,"pause clears stale timer: "+mode);
        }
        bot=Bot();system=new();
        for(int i=0;i<150;i++){Time.time=i*.25f;bot.Bot.Position=new(i*.2f,0,0);system.Idle(bot);}
        check(bot.Player.Teleports==0,"normal walking renews stall anchor");
        bot=Bot(195);bot.Objective.Status=ObjectiveStatus.Finished;system=new();
        for(int i=0;i<150;i++){Time.time=i*.25f;system.Idle(bot);}
        check(bot.Player.Teleports==0,"arrival proximity cannot trigger rescue");
        bot=Bot();system=new();Time.time=0;system.Idle(bot);Time.time=100;system.Idle(bot);
        check(bot.Player.Teleports==0 && bot.Stuck.IdleRescueSince==100,"missed updates cannot count time in combat or Ghost fight");
        Time.time=0;bot=Bot();system=new();
        foreach(var point in new[]{new Vector3(152,0,0),new(4,9,0),new(float.NaN,0,0)})
            check(!system.Point(bot,point),"reject far, other-floor or nonfinite local destination");
        NavMesh.Sample=(p,r)=>p;
        check(!system.Point(bot,new(4,9,0)),"valid mesh on another floor is still rejected");
        NavMesh.Sample=(p,r)=>new(p.x,0,p.z);
        check(system.Point(bot,new(4,0,0)),"nearby connected surface remains available");
        var human=Bot(50).Player;system._humanPlayers.Add(human);Physics.Blocked=false;
        check(!system.Point(bot,new(4,0,0)),"visible destination rejected");
        Physics.Blocked=true;human.Owner.Position=new(5,0,0);
        check(!system.Point(bot,new(4,0,0)),"near-human destination rejected even behind a wall");
        system._humanPlayers.Clear();MovementSystem.SourceSafe=false;
        check(!system.Connected(bot) && !system.SquadRescue(bot),"visible source remains protected");
        MovementSystem.SourceSafe=true;NavMesh.PathStatus=NavMeshPathStatus.PathPartial;
        check(!system.Connected(bot),"local rescue requires complete onward route");
        var mate=Bot(200);bot.Squad.Members.Add(mate);
        check(!system.SquadRescue(bot),"squadmate cannot cause cross-map teleport");
        mate.Bot.Position=new(20,8,0);NavMesh.Sample=(p,r)=>p;
        check(!system.SquadRescue(bot),"squadmate cannot cause cross-floor teleport");
        mate.Bot.Position=new(20,0,0);
        check(system.SquadRescue(bot) && bot.PathReset,"bounded squadmate fallback remains functional");
        check(bot.Stuck.Recovery.RecentlyRescuedAt(default) && bot.Stuck.Recovery.RecentlyRescuedAt(new(20,0,0)),"fallback remembers both ends to prevent oscillation");
        Time.time=121;
        check(!bot.Stuck.Recovery.RecentlyRescuedAt(default),"old rescue exclusions expire for changed world geometry");
        foreach(var corner in new[]{new Vector3(152,0,0),new(4,9,0),new(20,0,0)})
        {
            Time.time+=10;bot=Bot();system=new();bot.Movement.Path=new[]{corner};
            NavMesh.PathStatus=NavMeshPathStatus.PathInvalid;NavMesh.Sample=(p,r)=>p;
            var hard=new MovementSystem.HardStuckRemediation(system,system._humanPlayers);
            for(int probe=0;probe<8&&bot.Player.Teleports==0;probe++){Time.time+=.25f;hard.Attempt(bot);}
            check(bot.Player.Teleports==(corner.x==20?1:0),"actual hard-stuck fallback obeys local and floor checks");
        }
        Time.time+=10;bot=Bot();system=new();
        new MovementSystem.HardStuckRemediation(system,system._humanPlayers).Attempt(bot);
        check(bot.Player.Teleports==0,"missing path cannot crash hard-stuck fallback");
        var history=new OrbitMovementRecovery();
        for(int i=0;i<100;i++){Time.time=i;history.RecordLocalRescue(new(i*10,0,0),new(i*10+4,0,0));}
        check(!history.RecentlyRescuedAt(default) && history.RecentlyRescuedAt(new(994,0,0)),"bounded rescue history retains recent positions");
        NavMesh.Sample=(p,r)=>null;NavMesh.PathCalls=0;NavMesh.Calls=0;bot=Bot();system=new();
        for(int i=0;i<2400;i++){Time.time=200+i*.25f;system.Idle(bot);}
        check(bot.Player.Teleports==0 && NavMesh.Calls<700,"persistent failed searches use bounded retries over ten minutes");
    }
}
