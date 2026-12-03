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
Console.WriteLine($"PASS {checks} compiled Other UI rendering/binding checks");
class Page:RushObjectives,IHandleEvent {
 public Page(ConfigService config,string id){Configs=config;typeof(RushObjectives).GetField("_tab",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(this,4);typeof(RushObjectives).GetField("_selected",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(this,id);}
 Task IHandleEvent.HandleEventAsync(EventCallbackWorkItem item,object? arg)=>item.InvokeAsync(arg);
 public RenderTreeBuilder Render(){var b=new RenderTreeBuilder();BuildRenderTree(b);return b;}
}
