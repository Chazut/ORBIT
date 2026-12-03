using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using Orbit.Helpers;
using Orbit.Settings;
using UnityEngine;
using UnityEngine.AI;
using EFT.Interactive;

int checks=0;
void Check(bool ok,string message) {checks++;if(!ok)throw new Exception(message);}
void Near(float actual,float expected,string message)=>Check(Math.Abs(actual-expected)<.0001f,message+$" got {actual}, expected {expected}");
OperationDefinition Definition(float power=100,float door=200,float exit=210) => new() {Steps=new() {
 new(){Kind=OperationStepKind.Switch,Object=new WorldInteractiveObject(),Position=new(power,0,0)},
 new(){Kind=OperationStepKind.Access,Object=new Door{DoorState=EDoorState.Locked},Position=new(door,0,0)},
 new(){Kind=OperationStepKind.Extract,Exit=new Waypoint(),Position=new(exit,0,0)} }};
(WaypointSystem w,Squad s) Scenario(string map="bigmap",float ordinary=100,float roll=.2f,OperationDefinition def=null) {
 ServerConfig.MultiStep=new();ServerConfig.Loot=new();UnityEngine.Random.Next=roll;UnityEngine.Random.Reads=0;Time.time=0;Time.frameCount=0;Log.Lines.Clear();NavMeshPath.CornerReads=0;
 var w=new WaypointSystem{_mapId=map};var s=new Squad();w._operations.Operations.Add(def??Definition());
 if(ordinary>=0)w.Add(new Waypoint{Id=1,Position=new(ordinary,0,0)},NavMeshPathStatus.PathComplete,new(0,0,0),new(ordinary,0,0));return(w,s);
}
void Settle(WaypointSystem w,Squad s) {for(int i=0;i<30&&!s.OperationExtractRolled;i++){Time.frameCount++;Time.time+=.02f;w.TickOperation(s,false);}Check(s.OperationExtractRolled,"selection settles within bounded frames");}

Near(PreparedExtractionChoice.Chance(.5f,.5f,50,200,150),.25f,"ordinary base 50% becomes at most25%");
Near(PreparedExtractionChoice.Chance(.5f,.5f,50,100,1000),.0875f,"distant detour keeps positive chance");
Near(PreparedExtractionChoice.Chance(.5f,.5f,50,15,400),0,"near usable exit wins");
Near(PreparedExtractionChoice.Chance(.5f,.5f,50,15,20),.1875f,"prepared exit close enough remains possible");
Near(PreparedExtractionChoice.Chance(.5f,.5f,0,15,400),.0875f,"distance setting zero disables proximity veto");
Near(PreparedExtractionChoice.Chance(.5f,.5f,50,float.PositiveInfinity,400),.25f,"partial or missing ordinary path never vetoes");
Near(PreparedExtractionChoice.Chance(.5f,0,50,200,150),0,"explicit multiplier zero");
Near(PreparedExtractionChoice.Chance(0,.5f,50,200,150),0,"personality zero");

var (w,s)=Scenario(ordinary:10);Settle(w,s);Check(s.Operation==null,"nearby exit avoids distant power chain");
var reads=UnityEngine.Random.Reads;for(var i=0;i<30;i++){Time.frameCount++;w.TickOperation(s,false);}Check(UnityEngine.Random.Reads==reads,"no chance retries every tick");
(w,s)=Scenario(ordinary:300);Settle(w,s);Check(s.Operation!=null,"reasonable ZB chain remains selected with roll20%");
(w,s)=Scenario(ordinary:300,roll:.3f);Settle(w,s);Check(s.Operation==null,"50% old acceptance now rejects30% roll");
(w,s)=Scenario(ordinary:-1,roll:.2f);Settle(w,s);Check(s.Operation!=null,"no usable ordinary exit does not invoke proximity veto");
(w,s)=Scenario(ordinary:10,roll:.2f);w.Routes[1]=(NavMeshPathStatus.PathPartial,new[]{new Vector3(0,0,0),new Vector3(5,0,0)});Settle(w,s);Check(s.Operation!=null,"near partial path is not usable shortcut");
(w,s)=Scenario(ordinary:10,roll:.2f);w.Routes[1]=(NavMeshPathStatus.PathComplete,new[]{new Vector3(0,0,0),new Vector3(0,0,100),new Vector3(10,0,100),new Vector3(10,0,0)});Settle(w,s);Check(s.Operation!=null,"10m away but210m walk is not nearby");
Near(w.CompleteExfilRouteLength(s,s.NearestExfilCached),210,"uses summed complete route length");
(w,s)=Scenario(ordinary:10,roll:.2f);var direct=w.FindNearestEligibleExfil(s);Check(direct!=null,"short search can complete within shared budget");direct.Usable=false;Settle(w,s);Check(s.Operation!=null,"rechecks vanished exit before roll");
(w,s)=Scenario(ordinary:10);s.CompletedPoiIds.Add(1);Settle(w,s);Check(s.Operation!=null,"failed/blacklisted direct exit cannot veto");
(w,s)=Scenario(ordinary:10);ServerConfig.MultiStep.Weights["zb013"]=0;Settle(w,s);Check(s.Operation==null&&w.Queries==0,"disabled chain has no lookup cost");
(w,s)=Scenario();ServerConfig.MultiStep.CustomsExtractionMultiplier=0;Settle(w,s);Check(s.Operation==null&&w.Queries==0,"multiplier zero avoids lookup and selection");
(w,s)=Scenario();s.ExtractRequested=false;w.TickOperation(s,false);Check(!s.OperationExtractRolled&&w.Queries==0,"not departing means no extraction comparison");
(w,s)=Scenario();w.TickOperation(s,true);Check(!s.OperationExtractRolled&&w.Queries==0,"combat does not roll extraction");
(w,s)=Scenario();s.Leader.Bot.Profile.PlayerScav=true;s.Leader.BotCategory="PlayerScav";ServerConfig.MultiStep.PlayerScavStyle.ExtractionChance=1;Settle(w,s);Check(s.Operation==null,"scav cannot use key-dependent chain");
(w,s)=Scenario();((ExfiltrationPoint)w._operations.Operations[0].Steps[^1].Exit.Target).Entry=false;Settle(w,s);Check(s.Operation==null,"prepared exit honors spawn side");
(w,s)=Scenario();((ExfiltrationPoint)w._operations.Operations[0].Steps[^1].Exit.Target).Status=EFT.EExfiltrationStatus.Hidden;Settle(w,s);Check(s.Operation==null,"hidden prepared exit stays excluded");
(w,s)=Scenario();ServerConfig.Loot.ExtractAllowedFor.Enabled=false;Settle(w,s);Check(s.Operation==null,"faction extraction disabled");

// Raid294: the nearby wrong-side exit never replaces the authorized distant one.
foreach(var status in new[]{NavMeshPathStatus.PathPartial,NavMeshPathStatus.PathInvalid}) {
 (w,s)=Scenario(ordinary:-1);s.Leader.Squad=s;
 var wrong=new Waypoint{Id=908,Name="SE_Exfil",Position=new(9,0,0)};((ExfiltrationPoint)wrong.Target).Entry=false;
 var allowed=new Waypoint{Id=909,Name="NW_Exfil",Position=new(1057,0,0)};
 w.Add(wrong,NavMeshPathStatus.PathComplete,new(0,0,0),wrong.Position);
 w.Add(allowed,status,new(0,0,0),new(100,0,0));
 Waypoint selected=null;
 for(int i=0;i<30&&selected==null;i++){Time.frameCount++;Time.time+=.02f;selected=w.FindNearestEligibleExfil(s);}
 Check(selected==allowed,"raid294 retains allowed NW despite incomplete global path");
 Check(w.Queries==1,"wrong-side exit never path-tested");
 Check(float.IsPositiveInfinity(w.CompleteExfilRouteLength(s,selected)),"staged choice cannot claim complete route");
 Check(!w.CanUseExfil(s.Leader,wrong)&&w.CanUseExfil(s.Leader,allowed),"travel validates spawn eligibility");
 ((ExfiltrationPoint)allowed.Target).Entry=false;
 selected=w.FindNearestEligibleExfil(s);
 for(int i=0;i<30&&w.ExfilSearchPending(s);i++){Time.frameCount++;Time.time+=.02f;selected=w.FindNearestEligibleExfil(s);}
 Check(selected==null,"cached result rejects newly ineligible spawn restriction");
}
(w,s)=Scenario(ordinary:-1);
var denied=new Waypoint{Id=1,Position=new(9,0,0)};((ExfiltrationPoint)denied.Target).Entry=false;
w.Add(denied,NavMeshPathStatus.PathComplete,new(0,0,0),denied.Position);
Waypoint none=null;for(int i=0;i<10;i++){Time.frameCount++;none=w.FindNearestEligibleExfil(s);}
Check(none==null&&w.Queries==0,"no allowed exits does not broaden eligibility");

// Many ineligible/partial candidates require several frames. There must be no early roll or retry bias.
(w,s)=Scenario(ordinary:-1,roll:.2f);for(int i=1;i<=40;i++)w.Add(new Waypoint{Id=i,Position=new(i,0,0)},NavMeshPathStatus.PathPartial,new(0,0,0),new(i-.5f,0,0));
var pending=w.TickOperation(s,false);Check(pending&&!s.OperationExtractRolled&&UnityEngine.Random.Reads==0,"pending search holds operation selection without consuming randomness");
var before=w.Queries;for(int i=0;i<10;i++)w.TickOperation(s,false);Check(w.Queries==before,"repeated callers cannot exceed same-frame budget");
for(int i=0;i<30&&!s.OperationExtractRolled;i++){Time.frameCount++;Time.time+=.02f;before=w.Queries;w.TickOperation(s,false);Check(w.Queries-before<=4,"bounded path queries per frame");}
Check(s.Operation!=null&&s.OperationExtractRolled,"partial candidates finish then allow prepared route");

var def=Definition(power:500,door:10,exit:20);Near(OperationPlan.RemainingDistance(def,new(0,0,0)),1000,"unpowered chain includes trip out and back");
def.Steps[0].Object.DoorState=EDoorState.Open;Near(OperationPlan.RemainingDistance(def,new(0,0,0)),20,"already powered skips remote switch");
var access=(Door)def.Steps[1].Object;access.DoorState=EDoorState.Open;access.CurrentAngle=45;def.Steps[1].Position=new(30,0,0);
Near(OperationPlan.RemainingDistance(def,new(0,0,0)),40,"unfinished door animation still part of plan");
access.CurrentAngle=90;Near(OperationPlan.RemainingDistance(def,new(0,0,0)),20,"fully open door skipped");
(w,s)=Scenario(ordinary:15,roll:.15f,def:def);Settle(w,s);Check(s.Operation!=null,"already prepared nearby ZB is still viable");

// Other maps retain their personality roll, including the Reserve no-exit safeguard.
(w,s)=Scenario(map:"interchange",ordinary:10,roll:.4f);Settle(w,s);Check(s.Operation!=null&&w.Queries==0,"Interchange unchanged");
(w,s)=Scenario(map:"RezervBase",ordinary:10,roll:.4f);w._operations.Operations[0].Id="d2";Settle(w,s);Check(s.Operation!=null,"Reserve positive personality roll unchanged");
(w,s)=Scenario(map:"RezervBase",ordinary:-1,roll:.9f);w._operations.Operations[0].Id="hermetic";ServerConfig.MultiStep.Average.ExtractionChance=0;Settle(w,s);for(int i=0;i<5&&s.Operation==null;i++){Time.frameCount++;w.TickOperation(s,false);}Check(s.Operation!=null,"Reserve fallback overrides zero roll when no usable exit");
(w,s)=Scenario(map:"RezervBase",ordinary:10,roll:.9f);ServerConfig.MultiStep.Average.ExtractionChance=0;Settle(w,s);Check(s.Operation==null,"Reserve ordinary exit still has priority after rejected roll");Check(NavMeshPath.CornerReads==0,"other maps add no complete-path corner allocation");
(w,s)=Scenario(map:"BIGMAP",ordinary:10);Settle(w,s);Check(s.Operation==null,"map matching ignores case");

// Old presets gain the new defaults; both JSON implementations persist explicit settings.
var old=System.Text.Json.JsonSerializer.Deserialize<MultiStepSettings>("{\"Weights\":{\"zb013\":0.5}}");
Near(old.CustomsExtractionMultiplier,.5f,"old preset gets multiplier default");Near(old.CustomsNearbyExitDistance,50,"old preset gets nearby default");Near(old.Weight("zb013"),.5f,"existing weight preserved");old.Validate();
old.CustomsExtractionMultiplier=.7f;old.CustomsNearbyExitDistance=80;
var copy=System.Text.Json.JsonSerializer.Deserialize<MultiStepSettings>(System.Text.Json.JsonSerializer.Serialize(old));Near(copy.CustomsExtractionMultiplier,.7f,"custom multiplier roundtrip");Near(copy.CustomsNearbyExitDistance,80,"custom distance roundtrip");
var clientCopy=Newtonsoft.Json.JsonConvert.DeserializeObject<MultiStepSettings>(System.Text.Json.JsonSerializer.Serialize(copy));
Near(clientCopy.CustomsExtractionMultiplier,.7f,"client reads server multiplier");Near(clientCopy.CustomsNearbyExitDistance,80,"client reads server distance");
var clientOld=Newtonsoft.Json.JsonConvert.DeserializeObject<MultiStepSettings>("{}");Near(clientOld.CustomsExtractionMultiplier,.5f,"client old settings default");
old.CustomsExtractionMultiplier=2;bool rejected=false;try{old.Validate();}catch(ArgumentException){rejected=true;}Check(rejected,"reject invalid multiplier");old.CustomsExtractionMultiplier=.5f;old.CustomsNearbyExitDistance=-1;rejected=false;try{old.Validate();}catch(ArgumentException){rejected=true;}Check(rejected,"reject invalid distance");
foreach(var scenario in new[]{(ordinary:300f,estimate:210f,expected:250),(ordinary:100f,estimate:1000f,expected:88),(ordinary:10f,estimate:210f,expected:0)}) {
 int selected=0;
 for(int i=0;i<1000;i++) {
  (w,s)=Scenario(ordinary:scenario.ordinary,roll:(i+.1f)/1000,def:Definition(scenario.estimate/3,scenario.estimate*2/3,scenario.estimate));
  Settle(w,s);if(s.Operation!=null)selected++;
 }
 Check(selected==scenario.expected,$"1000 evenly spaced rolls: expected{scenario.expected}, got{selected}");
 Console.WriteLine($"Selection distribution: ordinary route={scenario.ordinary}m, prepared estimate={scenario.estimate}m: {selected}/1000");
}
Console.WriteLine($"PASS {checks} prepared extraction checks using production selection, exfil search, frame budget and route estimation.");
