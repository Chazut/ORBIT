using Orbit.Navigation;
using Orbit.Systems;
using Orbit.Entities;
using UnityEngine;
using UnityEngine.AI;

internal static class GeometryCoverTests
{
    internal static void Run()
    {
        int checks=0;void Check(bool ok,string why){checks++;if(!ok)throw new Exception(why);}
        var samples=new List<Vector3>();
        for(var i=0;AmbushCoverProbe.Sample(default,112.5f,i,out var point);i++)samples.Add(point);
        foreach(var radius in new[]{15f,35f,60f,90f,112f})
            for(var angle=0;angle<360;angle+=5)
            {var point=new Vector3(MathF.Cos(angle*MathF.PI/180)*radius,0,MathF.Sin(angle*MathF.PI/180)*radius);Check(samples.Any(s=>Vector3.Distance(s,point)<15),"probe disk has no unsearched gaps between rings");}
        NavMesh.SampleOk=true;NavMesh.SampleOffset=default;NavMesh.Reachable=true;NavMesh.Route=null;
        foreach(var soft in new[]{false,true})
        {
            Physics.GeometryQuery=(origin,direction)=>(true,new RaycastHit{point=origin+direction*8,normal=direction*-1,collider=new(){gameObject=new(){layer=soft?1:0}}});
            Check(AmbushCoverProbe.Geometry(default,0,out var cover),"physical shelter found without baked cover hints");
            Check(cover.Category==(soft?CoverCategory.Soft:CoverCategory.Hard),"foliage remains soft cover");
            Check(cover.Position.x==7,"standing point stays outside the obstacle");
        }
        Physics.GeometryQuery=(a,b)=>(true,new RaycastHit{normal=Vector3.up,collider=new()});
        Check(!AmbushCoverProbe.Geometry(default,0,out _),"horizontal floor is not wall cover");
        Physics.GeometryQuery=null;
        Check(!AmbushCoverProbe.Geometry(default,0,out _),"empty terrain is not invented cover");
        Console.WriteLine($"PASS {checks} full-area and physical cover checks");
    }
}
