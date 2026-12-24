using System.Reflection;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.RenderTree;
using MudBlazor;
using Orbit.Server.Config;
using Orbit.Server.Presets;
using Orbit.Server.Zones;
using Orbit.Server.Web.Pages;
using Orbit.Server.Web.Shared;
using SPTarkov.Common.Models.Logging;

var checks=0;
void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
T Logger<T>() where T:class=>DispatchProxy.Create<T,Quiet>();
var folder=OrbitTestPaths.Repo("work/raid267-fixes/ui-data-")+Guid.NewGuid().ToString("N");
Directory.CreateDirectory(folder);
var config=new ConfigService(Logger<ISptLogger<ConfigService>>()){ModDirectory=folder};
var zones=new ZoneStoreService(Logger<ISptLogger<ZoneStoreService>>()){ModDirectory=folder};
var store=new PresetService(config,zones,new(config,zones),Logger<ISptLogger<PresetService>>());store.Initialize();
store.Duplicate("First");store.Duplicate("Second");
var preset=new PresetPage(store);var rows=Inspect.Read(preset.Render());
Check(rows.Controls.Count(c=>c.Type==typeof(MudIconButton)&&Equals(c.Attrs.GetValueOrDefault("Icon"),Icons.Material.Filled.Edit))==2,"rename appears on each personal preset only");
var rush=new RushPage(config);var initial=Inspect.Read(rush.Render());
Check(!initial.Text.Contains("does not guarantee"),"warning limited to sniper tab");
rush.Sniper();var sniper=Inspect.Read(rush.Render());
Check(sniper.Text.Contains("does not guarantee")&&sniper.Text.Contains("scripted fallback")&&sniper.Text.Contains("ORBIT Discord"),"sniper UI explains limits and suggestions");
var rename=new RenamePage{Name="Existing"};rename.Init();var form=Inspect.Read(rename.Render());
var input=form.Controls.Single(c=>c.Type==typeof(MudTextField<string>));
Check(Equals(input.Attrs["Value"],"Existing"),"rename dialog prefills original name");
await ((EventCallback<string>)input.Attrs["ValueChanged"]!).InvokeAsync(" New name ");
Check(Equals(Inspect.Read(rename.Render()).Controls.Single(c=>c.Type==typeof(MudTextField<string>)).Attrs["Value"]," New name "),"rename field accepts edits through compiled binding");
await ((EventCallback<string>)input.Attrs["ValueChanged"]!).InvokeAsync(" ");
Check(Inspect.Read(rename.Render()).Controls.Any(c=>c.Type==typeof(MudButton)&&Equals(c.Attrs.GetValueOrDefault("Disabled"),true)),"blank name cannot be submitted");
Console.WriteLine($"PASS {checks} compiled Razor UI checks");

class PresetPage:Presets
{
 public PresetPage(PresetService store)=>typeof(Presets).GetProperty("Store",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(this,store);
 public RenderTreeBuilder Render(){var b=new RenderTreeBuilder();BuildRenderTree(b);return b;}
}
class RushPage:RushObjectives
{
 public RushPage(ConfigService c)=>Configs=c;
 public void Sniper()=>typeof(RushObjectives).GetField("_tab",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(this,3);
 public RenderTreeBuilder Render(){var b=new RenderTreeBuilder();BuildRenderTree(b);return b;}
}
class RenamePage:PresetRenameDialog,IHandleEvent
{
 public void Init()=>OnInitialized();
 Task IHandleEvent.HandleEventAsync(EventCallbackWorkItem item,object? arg)=>item.InvokeAsync(arg);
 public RenderTreeBuilder Render(){var b=new RenderTreeBuilder();BuildRenderTree(b);return b;}
}
static class Inspect
{
 public record Control(Type Type,Dictionary<string,object?> Attrs);
 public static (string Text,List<Control> Controls) Read(RenderTreeBuilder tree)
 {
  string text="";var controls=new List<Control>();
  void Walk(RenderTreeBuilder b){var fs=b.GetFrames();for(int i=0;i<fs.Count;i++)
  {var f=fs.Array[i];if(f.FrameType==RenderTreeFrameType.Text)text+=f.TextContent;
   if(f.FrameType==RenderTreeFrameType.Markup)text+=f.MarkupContent;
   if(f.FrameType==RenderTreeFrameType.Component){var attrs=new Dictionary<string,object?>();for(int j=i+1;j<fs.Count&&fs.Array[j].FrameType==RenderTreeFrameType.Attribute;j++)attrs[fs.Array[j].AttributeName]=fs.Array[j].AttributeValue;controls.Add(new(f.ComponentType,attrs));}
   if(f.FrameType==RenderTreeFrameType.Attribute&&f.AttributeValue is RenderFragment fragment){using var nested=new RenderTreeBuilder();fragment(nested);Walk(nested);}
  }}
  using(tree)Walk(tree);return(text,controls);
 }
}
public class Quiet:DispatchProxy
{
 protected override object? Invoke(MethodInfo? method,object?[]? args)=>method?.ReturnType==typeof(void)?null:method?.ReturnType.IsValueType==true?Activator.CreateInstance(method.ReturnType):null;
}
