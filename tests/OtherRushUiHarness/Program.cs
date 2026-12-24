using System.Reflection;using Microsoft.AspNetCore.Components;using Microsoft.AspNetCore.Components.Rendering;using MudBlazor;using Orbit.Server.Config;using Orbit.Server.Web.Pages;using Orbit.Server.Web.Shared;using Orbit.Settings;using SPTarkov.Common.Models.Logging;
int checks=0;void Check(bool c,string m){if(!c)throw new Exception(m);checks++;}
var config=new ConfigService(DispatchProxy.Create<ISptLogger<ConfigService>,Quiet>());
var point=new RushPoint{Id="ui-other",Name="Other",Kind="Custom"};config.Config.Rush.Maps["bigmap"].Add(point);
var page=new Page(config,point.Id);
foreach(var mode in new[]{"Search","Camp","Loot","CampThenLoot"}){
 point.CustomMode=mode;var tree=Inspect.Read(page.Render());
 var select=tree.Controls.Single(c=>c.Type==typeof(MudSelect<string>)&&Equals(c.Attrs.GetValueOrDefault("Label"),"On arrival"));
 Check(Equals(select.Attrs["Value"],mode),"current mode selected");
 bool Has(string label)=>tree.Controls.Any(c=>Equals(c.Attrs.GetValueOrDefault("Label"),label));
 Check(Has("Search duration")== (mode=="Search"),"search field mode visibility");
 Check(Has("Camp duration after arrival")== (mode is "Camp" or "CampThenLoot"),"camp field mode visibility");
 Check(Has("Loot radius around this point")== (mode is "Loot" or "CampThenLoot"),"loot field mode visibility");
 if(mode=="Camp"){
  var slider=tree.Controls.Single(c=>Equals(c.Attrs.GetValueOrDefault("Label"),"Camp duration after arrival"));
  await ((EventCallback<float>)slider.Attrs["ValueChanged"]!).InvokeAsync(80);Check(point.CampSeconds==80,"camp edit bound to saved point");
 }
 if(mode=="Loot"){
  var slider=tree.Controls.Single(c=>Equals(c.Attrs.GetValueOrDefault("Label"),"Loot radius around this point"));
  await ((EventCallback<float>)slider.Attrs["ValueChanged"]!).InvokeAsync(31);Check(point.LootRadius==31,"loot radius edit bound to saved point");
 }
 await ((EventCallback<string>)select.Attrs["ValueChanged"]!).InvokeAsync("Search");Check(point.CustomMode=="Search","mode selector edits point");
}
var woods=new RushPoint{Id="woods",Kind="Custom",X=50,Y=-3.56f,Z=-100,LootY=-2.56f};
config.Config.Rush.Maps["Woods"].Add(woods);
var editor=new Page(config,woods.Id);
const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
void Set(string name,object value)=>typeof(RushObjectives).GetField(name,flags)!.SetValue(editor,value);
object? Call(string name,params object[] args)=>typeof(RushObjectives).GetMethod(name,flags)!.Invoke(editor,args);
(float x,float z) Pixel(float x,float z)=>((float,float))Call("ToMap",x,z)!;
Microsoft.AspNetCore.Components.Web.PointerEventArgs Pointer((float x,float z) p)=>
 new(){OffsetX=p.x,OffsetY=p.z,IsPrimary=true,PointerId=1,Buttons=1,Button=0};
Set("_map","Woods");
var start=Pixel(woods.X,woods.Z);
var end=Pixel(286.75772f,-515.12415f);
Call("PointerDown",Pointer(start)); Call("PointerUp",Pointer(start));
Check(woods.Y==-3.56f,"click preserves manually edited height");
Call("PointerDown",Pointer(start)); Call("PointerMove",Pointer(end));
Check(woods.Y==-3.56f,"drag does not recompute the height on every pointer event");
Call("PointerUp",Pointer(end));
Check(Math.Abs(woods.X-286.75772f)<.01f && woods.Y!=-3.56f && Math.Abs(woods.LootY-woods.Y-1)<.01f,
 "dragging a Woods point updates its height and keeps the relative offset");
Console.WriteLine($"Woods editor estimate {woods.Y}m");
woods.Y=-34;
Set("_moving",true);Call("MapClick",Pointer(start));
Check(woods.Y!=-34 && Math.Abs(woods.X-50)<.01f,"move by click also refreshes height");
woods.Y=-36;
var xField=Inspect.Read(editor.Render()).Controls.Single(c=>Equals(c.Attrs.GetValueOrDefault("Label"),"X"));
await ((EventCallback<float>)xField.Attrs["ValueChanged"]!).InvokeAsync(275);
Check(woods.X==275 && woods.Y!=-36,"numeric coordinate edit also refreshes height");
var upper=new RushPoint{Kind="Custom",X=181,Y=0,Z=182,FloorId="3rd-floor"};
Orbit.Server.Web.RushPointPlacement.RefreshMovedHeight(upper,"bigmap","base",0,0);
Check(Orbit.Zones.FloorCatalog.Matches("bigmap","3rd-floor",upper.X,upper.Y,upper.Z),"explicit floor wins over display floor");
foreach(var kind in new[]{"Marked","Sniper","Boss","Spawn"}){
 var authored=new RushPoint{Kind=kind,X=100,Y=-34,Z=100};
 Orbit.Server.Web.RushPointPlacement.RefreshMovedHeight(authored,"Woods","base",0,0);
 Check(authored.Y==-34,"keep authored "+kind+" height");
}
Console.WriteLine($"PASS {checks} compiled Other UI rendering/binding checks");
class Page:RushObjectives,IHandleEvent {
 public Page(ConfigService config,string id){Configs=config;typeof(RushObjectives).GetField("_tab",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(this,4);typeof(RushObjectives).GetField("_selected",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(this,id);}
 Task IHandleEvent.HandleEventAsync(EventCallbackWorkItem item,object? arg)=>item.InvokeAsync(arg);
 public RenderTreeBuilder Render(){var b=new RenderTreeBuilder();BuildRenderTree(b);return b;}
}
