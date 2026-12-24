using Comfort.Common;
using EFT;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Settings;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class VoronRaidChecks
{
    public static void Run()
    {
        Vector3 facade = new(-234.54f,-41.02f,198.63f), wrong = new(-238.97f,-41.02f,197.81f),
            ext = new(-223.50f,-40.9f,182.5f), hall = new(-223.875f,-40.65f,184.875f), handle = new(-241,-40.66f,197.625f);
        foreach (var direct in new[]{false,true})
        {
            var site = new RushPoint {Id="Voron", Name="VoronHideout", Kind="Marked", DoorId="door_Shoreline_Middle_00030",
                X=-238.97f, Y=-40.47f, Z=198.81f, LootX=-241.81f,LootY=-40.65f,LootZ=196.99f,Radius=7.28f};
            var w = new WaypointSystem(); w.Setup([site]);w.RecordedMap="Shoreline";
            var marked = new Door{ Id=site.DoorId,transform=new(){position=direct?handle:wrong} };
            var access = new Door{Id="door_Shoreline_Middle_00037",DoorState=EDoorState.Shut,transform=new(){position=ext}};
            w.Door(marked);w.Door(access);
            Time.time = 1;Time.frameCount=0;ServerConfig.Rush=new();Singleton<AbstractGame>.Instance=new();
            var s=new Squad();var a=new Agent{Squad=s,BotCategory="PMC",Position=facade};s.Members.Add(a);
            var plan = new RushPlan("Marked",[site],1);plan.Main=new(){Rush=plan,Type=MainObjectiveType.Rush};s.MainObjectives=[plan.Main];
            var visits=new List<Vector3>();int opened=0;
            bool Near(Vector3 a,Vector3 b)=>(a-b).sqrMagnitude<.09f;
            marked.Standing = feet => direct || Near(feet,handle) || Near(feet,hall) ? handle : wrong;
            NavMesh.SampleQuery=(p,r)=>(true,p);
            NavMesh.PathQuery=(from,to,path)=>{
                bool ok=direct || Near(to,ext) || Near(from,ext)&&Near(to,hall)&&access.DoorState==EDoorState.Open
                    || (Near(from,hall)||Near(from,handle))&&Near(to,handle);
                path.status=ok?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathPartial;
                path.corners=ok?[from,to]:[from,facade];return true;};
            w.OpenRushDoor=(actor,door)=>{
                if(door==access){if(!Near(actor.Position,ext))throw new Exception("remote entrance");opened++;}
                else if(!Near(actor.Position,handle))throw new Exception("remote marked open");
                door.DoorState=EDoorState.Open;return true;};
            for(int i=0;i<300 && marked.DoorState!=EDoorState.Open && !plan.Main.Completed;i++)
            {
                Time.frameCount++;Time.time+=.25f;plan.Tick(s,w,false);w.PumpWork();
                if(a.Objective.Location is {} order && !Near(a.Position,order.Position)){
                    visits.Add(order.Position);a.Position=order.Position;a.Objective.Status=ObjectiveStatus.Finished;}
                if(marked.UnlockCalls>0 && !Near(a.Position,handle))throw new Exception("unlocked outside");
            }
            if(marked.DoorState!=EDoorState.Open || marked.UnlockCalls!=1 || opened!=(direct?0:1)
                || !direct && !visits.SequenceEqual(new[]{ext,hall,handle}))
                throw new Exception($"Voron direct={direct} status={plan.Status} unlocks={marked.UnlockCalls} entrance={opened} legs={string.Join(",",visits)}");
            Console.WriteLine($"PASS full Voron marked rush: direct={direct}, entrance opens={opened}, marked unlocks={marked.UnlockCalls}");
        }
    }
}
