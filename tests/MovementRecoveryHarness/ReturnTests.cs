using Orbit.Entities;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;
internal static class ReturnTests
{
    internal static void Run(Action<bool,string> check)
    {
        foreach(var mode in new[]{"safe","source-visible","destination-visible","near-destination","combat","under-fire","busy","stale","carved"})
        {
            var bot=new EFT.BotOwner{Position=new(10,0,10)};
            bot.Mover=new(){_owner=bot};
            var agent=new Agent{Bot=bot,IsActive=true,Player=new(){Owner=bot}};
            var system=new MovementSystem();
            MovementSystem.SourceSafe=mode!="source-visible";Physics.Blocked=mode!="destination-visible";
            NavMesh.Sample=(p,r)=>MathF.Abs(p.y)<=r?new(p.x,0,p.z):null;
            Time.time=0;agent.Stuck.Recovery.Observe(bot.Position,bot.Mover);Time.time=.6f;agent.Stuck.Recovery.Observe(bot.Position,bot.Mover);
            bot.Position=new(10,5,10);Time.time=1;agent.Stuck.Recovery.Observe(bot.Position,bot.Mover);
            Time.time=mode=="stale"?40:3.1f;
            if(mode=="combat")bot.Memory.GoalEnemy=new();
            if(mode=="under-fire")bot.Memory.IsUnderFire=true;
            if(mode=="busy")agent.Player.Busy=true;
            if(mode=="carved")NavMesh.Sample=(p,r)=>null;
            if(mode is "near-destination" or "destination-visible")
                system._humanPlayers.Add(new(){Owner=new(){Position=new(mode=="near-destination"?11:50,0,10)}});
            system.TryReturn(agent);
            check(agent.Player.Teleports==(mode=="safe"?1:0),"production anchor-return safety: "+mode);
            if(mode=="safe")check(bot.Position.y==.05f && agent.PathReset && agent.Stuck.Recovery.HasAnchor && Vector3.Distance(agent.Stuck.Recovery.Anchor,new Vector3(bot.Position.x,0,bot.Position.z)) < .01f,"return resets route and validates actual final position");
        }
    }
}
