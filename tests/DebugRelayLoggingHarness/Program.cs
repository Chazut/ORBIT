using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Orbit.Debugging;
using Orbit.Server.Debugging;
using SPTarkov.Common.Logger;
using SPTarkov.Common.Models.Logging;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Services.Locales;
using SPTarkov.Server.Core.Utils.Json;
using SPTarkov.Server.Middleware;

var checks = 0;
void Check(bool ok, string name) { checks++; if (!ok) throw new Exception(name); }
var handler = new CaptureHandler();
var locales = new MemoryLocales();
var config = new SptLoggerConfiguration { Loggers = [new ConsoleSptLoggerReference {
    Type = LoggerType.Console, LogLevel = LogLevel.Debug, Format = "%message%" }] };
var services = new ServiceCollection();
services.AddSingleton(config);
services.AddSingleton<ILogHandler>(handler);
services.AddSingleton<SPTLoggerDispatcher>();
services.AddTransient(typeof(ISptLogger<>), typeof(SptLogger<>));
services.AddSingleton<ServerLocalisationService>(locales);
await DebugRelayLogging.OnDIConstructAsync(services, CancellationToken.None);
var registrations = services.Count;
await DebugRelayLogging.OnDIConstructAsync(services, CancellationToken.None);
Check(services.Count == registrations, "registration is idempotent");
await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
var logger = provider.GetRequiredService<ISptLogger<SptLoggerMiddleware>>();
var other = provider.GetRequiredService<ISptLogger<Program>>();
var accessor = provider.GetRequiredService<IHttpContextAccessor>();
var httpConfig = JsonSerializer.Deserialize<HttpConfig>(File.ReadAllText(OrbitTestPaths.Spt("SPT_Runtime/SPT_Data/configs/http.json")))!;
httpConfig.LogRequests = true;
async Task Request(string path, string ip, string method = "POST", int response = 200, bool throws = false)
{
    var http = new DefaultHttpContext();
    http.Request.Path = path; http.Request.Method = method;
    http.Connection.RemoteIpAddress = IPAddress.Parse(ip);
    accessor.HttpContext = http;
    var middleware = new SptLoggerMiddleware(ctx => {
        ctx.Response.StatusCode = response;
        return throws ? Task.FromException(new InvalidOperationException("relay failure")) : Task.CompletedTask;
    }, locales, httpConfig, logger);
    try { await middleware.InvokeAsync(http); }
    finally { accessor.HttpContext = null; }
}

foreach (var language in new[] { "en", "ru", "fr" })
{
    locales.SetServerLocaleByKey(language);
    foreach (var ip in new[] { "127.0.0.1", "192.168.1.5", "8.8.8.8", "::1" })
    {
        handler.Messages.Clear();
        await Request(DebugRelayProtocol.Route, ip);
        Check(handler.Messages.Count == 1 && handler.Messages[0].LogLevel == LogLevel.Debug, $"{language}/{ip}: relay demoted");
        Check(handler.Messages[0].Logger == typeof(SptLoggerMiddleware).FullName, "original category retained");
    }
}
foreach (var path in new[] { "/client/game/start", "/orbit/config", "/orbit/debug/relay/extra", "/other/orbit/debug/relay", "/ORBIT/debug/relay" })
{
    handler.Messages.Clear(); await Request(path, "127.0.0.1");
    Check(handler.Messages.Single().LogLevel == LogLevel.Information, "other/exact-prefix routes stay Info: " + path);
}
handler.Messages.Clear(); await Request(DebugRelayProtocol.Route, "127.0.0.1", "GET");
Check(handler.Messages.Single().LogLevel == LogLevel.Information, "non-POST requests stay Info");
var requestContext = new DefaultHttpContext();
requestContext.Request.Path = DebugRelayProtocol.Route; requestContext.Request.Method = "POST";
accessor.HttpContext = requestContext;
var announcement = locales.GetText("client_request", DebugRelayProtocol.Route);
var error = new IOException("still visible");
handler.Messages.Clear();
logger.Info("another info containing " + DebugRelayProtocol.Route);
logger.Info(announcement, error);
other.Info(announcement);
logger.Warning(announcement); logger.Error(announcement); logger.Critical(announcement);
logger.Log(LogLevel.Information, announcement);
logger.Log(LogLevel.Error, announcement, ex: error);
logger.LogWithColor(announcement); logger.Success(announcement);
Check(handler.Messages.Select(m => m.LogLevel).SequenceEqual(new[] { LogLevel.Information, LogLevel.Information,
    LogLevel.Information, LogLevel.Warning, LogLevel.Error, LogLevel.Critical, LogLevel.Debug, LogLevel.Error,
    LogLevel.Information, LogLevel.Information }), "only routine Info announcement changed; every other method/category/exception retained");
Check(ReferenceEquals(handler.Messages[1].Exception, error) && ReferenceEquals(handler.Messages[7].Exception, error), "exception objects preserved");
accessor.HttpContext = null;
handler.Messages.Clear(); logger.Info(announcement);
Check(handler.Messages.Single().LogLevel == LogLevel.Information, "same text outside request stays Info");

handler.Messages.Clear(); await Request(DebugRelayProtocol.Route, "127.0.0.1", response: 404);
Check(handler.Messages.Any(m => m.LogLevel == LogLevel.Error), "actual middleware 404 remains visible");
handler.Messages.Clear(); await Request(DebugRelayProtocol.Route, "127.0.0.1", throws: true);
Check(handler.Messages.Any(m => m.LogLevel == LogLevel.Critical && m.Message.Contains("relay failure")), "actual middleware exception remains visible");

// Actual dispatcher, normal Info threshold: hide the poll, retain unrelated Info and errors.
config.Loggers[0] = new ConsoleSptLoggerReference { Type = LoggerType.Console, LogLevel = LogLevel.Information, Format = "%message%" };
handler.Messages.Clear();
await Request(DebugRelayProtocol.Route, "127.0.0.1");
await Request("/client/game/start", "127.0.0.1");
other.Info("ordinary mod info");
await Request(DebugRelayProtocol.Route, "127.0.0.1", response: 404);
Check(handler.Messages.Count == 3 && handler.Messages.Count(m => m.LogLevel == LogLevel.Information) == 2
    && handler.Messages.Count(m => m.LogLevel == LogLevel.Error) == 1, "normal Info threshold hides only the relay announcements");
Console.WriteLine($"PASS {checks} logging checks through SPT middleware and dispatcher");

sealed class CaptureHandler : ILogHandler
{
    public LoggerType LoggerType => LoggerType.Console;
    public List<SptLogMessage> Messages { get; } = [];
    public void Log(SptLogMessage message, BaseSptLoggerReference reference) => Messages.Add(message);
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
sealed class MemoryLocales : ServerLocalisationService
{
    public MemoryLocales() : base(null!, null!, new LocaleService(null!, null!, new LocaleConfig {
        GameLocale = "en", ServerLocale = "en", ServerSupportedLocales = ["en", "fr", "ru"], Fallbacks = []
    }), null!, null!) { }
    protected override void LoadLocales()
    {
        if (LocalesHydrated) return;
        foreach (var language in new[] { "en", "ru", "fr" })
        {
            var path = OrbitTestPaths.Spt($"SPT_Runtime/SPT_Data/database/locales/server/{language}.json");
            LoadedLocales.Add(language, new LazyLoad<Dictionary<string, string>>(() =>
                JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))!, true));
        }
        LocalesHydrated = true;
    }
}
