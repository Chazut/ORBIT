using System;
using Orbit.Api;
using Orbit.Systems;
using RAID_REVIEW;
using UnityEngine;
partial class Program {
 static int checks;
 static void Check(bool test,string name){if(!test)throw new Exception(name);checks++;}
 static Hearing Start(){OrbitTelemetry.ClearGhostFights();NativeGhostNavigation.QueryAvailable=true;Time.time=200;Time.realtimeSinceStartup=1000;UnityEngine.Random.Calls=0;UnityEngine.Random.Next=0;return new Hearing();}
 static void Main(){
  var h=Start();var s=new Squad();h.Noise(new Vector3(0),350,false,3);h.Tick(s);
  Check(OrbitTelemetry.DrainGhostHearing()==null,"three real shots insufficient");
  Check(UnityEngine.Random.Calls==0,"no extra random roll for telemetry");
  h.Noise(new Vector3(0),350,false);Time.time+=2;h.Tick(s);
  Check(s.InvestigateNoisePosition.HasValue,"investigation still assigned");
  Check(UnityEngine.Random.Calls==1,"exactly one curiosity roll");
  s.Members[0].Position=new Vector3(999);s.Members.Clear();
  Time.realtimeSinceStartup=1002;
  var data=Orbit_Integration.GetGhostHearing("session",8000);
  Check(data.Count==1,"one actual decision");
  var e=data[0];
  Check(e.time==6000,"poll delay removed from RR timestamp");
  Check(e.listenerX==100,"listener position captured at decision");
  Check(e.memberProfileIds.Length==2 && e.profileId=="leader","membership captured before mutation");
  Check(e.investigate==1 && e.simulated==0 && e.shots==4,"outcome and source retained");
  Check(e.range==350 && e.minimumDistance==40 && e.distance==100,"hearing ranges exact");
  Check(Orbit_Integration.GetGhostHearing("session",9000)==null,"drain empties queue");
  h=Start();s=new Squad();UnityEngine.Random.Next=1;h.Noise(new Vector3(0),120,true);h.Tick(s);
  var ignored=OrbitTelemetry.DrainGhostHearing();
  Check(ignored.Count==1 && !ignored[0].Investigate && ignored[0].Simulated,"ignored simulated fight recorded");
  Check(!s.InvestigateNoisePosition.HasValue && s.LastNoiseReactionAt==-999,"ignore preserves original state");
  Time.time+=2;h.Tick(s);Check(OrbitTelemetry.DrainGhostHearing()==null && UnityEngine.Random.Calls==1,"no repeat roll per noise");
  foreach(var mode in new[]{"awake","extract","rush","operation","camp","corpse-escort","fighting","cooldown","busy","incurious","near","far","height","own","disabled"}){
   h=Start();s=new Squad();
   switch(mode){
    case "awake":s.Dormant=false;break;case "extract":s.ExtractRequested=true;break;
    case "rush":s.MainObjectives.Add(new MainObjective { ActiveRush=true });break;
    case "operation":s.Operation=new Activity { Active=true };break;
    case "camp":s.Camp.Active=true;break;
    case "corpse-escort":s.CorpseEscort.Active=true;break;
    case "fighting":s.GhostFightUntil=300;break;case "cooldown":s.LastNoiseReactionAt=199;break;
    case "busy":s.InvestigateNoisePosition=new Vector3(55);break;case "incurious":s.Members[0].Bot.Category=GhostHearingCategory.None;break;
    case "near":s.Members[0].Position=new Vector3(39);break;case "far":s.Members[0].Position=new Vector3(351);break;
    case "height":s.Members[0].Position=new Vector3(100,340);break;case "disabled":h._hearingEnabled=false;break;
   }
   h.Noise(new Vector3(0),350,true,source:mode=="own"?12:-1);h.Tick(s);
   Check(OrbitTelemetry.DrainGhostHearing()==null && UnityEngine.Random.Calls==0,mode+" produces no fake decision");
  }
  h=Start();s=new Squad();h.Noise(new Vector3(0),350,true);Time.time+=46;h.Tick(s);
  Check(OrbitTelemetry.DrainGhostHearing()==null,"expired noise not heard");
  h=Start();s=new Squad();h.Noise(new Vector3(0),350,true);h.Tick(s);
  Time.realtimeSinceStartup=1005;
  Check(Orbit_Integration.GetGhostHearing("session",1000)[0].time==0,"timestamp cannot precede raid");
  Start();
  for(int i=0;i<700;i++)OrbitTelemetry.PushGhostHearing(new OrbitGhostHearing{NoiseId=i});
  var bounded=OrbitTelemetry.DrainGhostHearing();
  Check(bounded.Count==512,"queue bounded without RR");
  Check(bounded[0].NoiseId==0 && bounded[511].NoiseId==511,"queue retains order");
  OrbitTelemetry.PushGhostHearing(new OrbitGhostHearing());
  OrbitTelemetry.PushGhostFight(new OrbitGhostFight());
  OrbitTelemetry.ClearGhostFights();
  Check(OrbitTelemetry.DrainGhostHearing()==null && OrbitTelemetry.DrainGhostFights()==null,"raid reset clears both queues");
  SourceTests();
  NativeTests();
  RangeTests();
  RuleTests();
  RaiderRogueTests();
  Console.WriteLine($"PASS: {checks} production hearing/API/client checks using engine doubles.");
 }
}
