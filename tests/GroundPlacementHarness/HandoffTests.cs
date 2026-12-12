using UnityEngine;
using UnityEngine.AI;
using Orbit.Systems;
using Orbit.Brain;

internal static class HandoffTests
{
    internal static void Run(Action<bool,string> check)
    {
        foreach(var position in new[]{new Vector3(-106.95f,.60f,-30.76f),new(-108.95f,.60f,-28.31f),
            new(44.65f,6.86f,-118),new(51.73f,9,-134.73f),new(49.09f,9,-125),new(54.07f,4.5f,-134.36f),new(0,0,0)})
        foreach(var history in new[]{"spawn","ghost","stale"})
        {
            Physics.Reset();BotLandingGuard.Clear();Time.time=0;NavMesh.Available=true;
            var agent=new HandoffAgent();var recovery=agent.Stuck.Recovery;var mover=agent.Bot.Mover;
            if(history!="spawn")
            {
                agent.Bot.GetPlayer.Position=new(100,0,200);recovery.Observe(agent.Position,mover);
                Time.time=.6f;recovery.Observe(agent.Position,mover);check(recovery.HasAnchor,"prior stable history exists");
                if(history=="ghost")recovery.Suspend();
            }
            Physics.FloorY=position.y;agent.Bot.GetPlayer.Position=position;Time.time=10;
            mover.Pause=true;var layer=new OrbitBrainLayer(agent);layer.Handoff();
            check((agent.Position-position).sqrMagnitude==0,$"handoff preserves body position: {history} {position.x}");
            check(mover.NativePlacements==0 && agent.Bot.GetPlayer.Teleports==0,"handoff never invokes native relocation or teleport fallback");
            check(agent.PatrolCare.Releases==1,"patrol treatment releases ownership before the combat layer starts");
            check(!agent.IsActive && !mover.Pause && mover.Stops==1,"native layer gets released movement and a cleared old route");
            check((mover.PositionOnWayInner-position).sqrMagnitude<.01f,"native path starts at current local navigation point");
            check(!recovery.HasAnchor,"handoff cannot certify a stable recovery anchor");
            layer.Handoff("Other native layer");check(mover.Stops==1,"subsequent native layer changes keep their path");
            layer.Handoff(OrbitBrainLayer.LayerName);check(agent.IsActive,"ORBIT can regain control");
        }
        foreach(var mode in new[]{"airborne","no-floor","no-navmesh","nan"})
        {
            Physics.Reset();BotLandingGuard.Clear();Time.time=20;NavMesh.Available=true;
            var agent=new HandoffAgent();agent.Bot.GetPlayer.Position=new(51,9,-134);Physics.FloorY=9;
            if(mode=="airborne")agent.Bot.GetPlayer.MovementContext.IsGrounded=false;
            if(mode=="no-floor")Physics.Floor=false;
            if(mode=="no-navmesh")NavMesh.Available=false;
            if(mode=="nan")agent.Bot.GetPlayer.Position=new(float.NaN,9,-134);
            var layer=new OrbitBrainLayer(agent);layer.Handoff();
            check(agent.Bot.Mover.NativePlacements==0 && agent.Bot.GetPlayer.Teleports==0,"unsafe handoff never moves body: "+mode);
            check(!agent.IsActive && agent.Bot.Mover.Stops==1,"unsafe handoff still releases control");
            check(!agent.Stuck.Recovery.HasAnchor,"unsafe handoff never certifies anchor");
        }
        Physics.Reset();NavMesh.Available=true;BotLandingGuard.Clear();
    }
}
