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
