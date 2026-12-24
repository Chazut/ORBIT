using System.Reflection;
using Microsoft.Extensions.FileProviders;
using MudBlazor.Services;
using Orbit.Server.Config;
using Orbit.Server.Presets;
using Orbit.Server.Zones;
using SPTarkov.Common.Models.Logging;
using PresetReviewUiHarness;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseStaticWebAssets();
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddMudServices();
var folder = Path.GetFullPath("../../work/preset-entry-map-20261030/visual-data");
Directory.CreateDirectory(folder);
var config = new ConfigService(DispatchProxy.Create<ISptLogger<ConfigService>, Quiet>()) { ModDirectory = folder };
var zones = new ZoneStoreService(DispatchProxy.Create<ISptLogger<ZoneStoreService>, Quiet>()) { ModDirectory = folder };
var history = new EditHistoryService(config, zones);
var presets = new PresetService(config, zones, history, DispatchProxy.Create<ISptLogger<PresetService>, Quiet>());
presets.Initialize();
File.WriteAllText(Path.Combine(presets.AddonDirectory, "example.json"), """
{"Format":"orbit-preset/1","Name":"Example: fast raids","Config":{"loot":{"detect_distance":125},"general":{"squad_rally":false},"rush":{"average":{"chance":0.85}},"ai_limiter":{"wake_distance":180}}}
""");
foreach (var dir in Directory.GetDirectories(OrbitTestPaths.Spt("SPT_Runtime/user/mods/ORBIT/addon"))) { var dest = Path.Combine(presets.AddonDirectory, Path.GetFileName(dir)); Directory.CreateDirectory(dest); foreach (var file in Directory.GetFiles(dir, "*.json")) File.Copy(file, Path.Combine(dest, Path.GetFileName(file)), true); }
presets.RefreshAddons(true);
builder.Services.AddSingleton(config); builder.Services.AddSingleton(zones); builder.Services.AddSingleton(history); builder.Services.AddSingleton(presets);
var app = builder.Build();
app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(OrbitTestPaths.Spt("SPT_Runtime/SPT_Data/wwwroot/_content/MudBlazor")), RequestPath = "/_content/MudBlazor" });
app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode().AddAdditionalAssemblies(typeof(Orbit.Server.Web.Pages.Home).Assembly);
app.Run();
public class Quiet : DispatchProxy
{
    protected override object? Invoke(MethodInfo? target, object?[]? args) => target?.ReturnType == typeof(void) ? null
        : target?.ReturnType.IsValueType == true ? Activator.CreateInstance(target.ReturnType) : null;
}
