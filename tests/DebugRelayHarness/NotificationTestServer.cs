using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Orbit.Server.Debugging;
using Orbit.Server.Routers;
using Spectre.Console;
using SPTarkov.Common.Models.Logging;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Servers.Ws;

internal sealed class NotificationTestServer : IAsyncDisposable
{
    private WebApplication _app;
    private Observer _observer;
    private X509Certificate2 _certificate;
    internal string Address => _app.Urls.Single();
    internal int Subscriptions => Volatile.Read(ref _observer.Subscriptions);
    internal void Disconnect() => _observer.Socket?.Abort();
    internal static async Task<NotificationTestServer> Start(DebugRelayStore store)
    {
        var result = new NotificationTestServer();
        using var key = RSA.Create(2048);
        var csr = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var created = csr.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        result._certificate = X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pfx), null);
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(o => o.Listen(IPAddress.Loopback, 0, l => l.UseHttps(https => {
            https.ServerCertificate = result._certificate;
            https.SslProtocols = System.Security.Authentication.SslProtocols.Tls12;
        })));
        result._app = builder.Build();
        result._app.UseWebSockets();
        result._observer = new Observer(new DebugRelaySocket(new DebugRelayService { Store = store }));
        var server = new WebSocketServer([result._observer], new SilentLogger<WebSocketServer>());
        result._app.Run(ctx => server.OnConnectionAsync(ctx));
        await result._app.StartAsync();
        return result;
    }
    public async ValueTask DisposeAsync()
    {
        Disconnect();
        await _app.StopAsync(); await _app.DisposeAsync(); _certificate.Dispose();
    }
    private sealed class Observer(IWebSocketConnectionHandler inner) : IWebSocketConnectionHandler
    {
        internal int Subscriptions;
        internal WebSocket Socket;
        public string GetHookUrl() => inner.GetHookUrl();
        public string GetSocketId() => inner.GetSocketId();
        public Task OnConnectionAsync(WebSocket ws, HttpContext context, string id)
        { Socket = ws; return inner.OnConnectionAsync(ws, context, id); }
        public async Task OnMessageAsync(byte[] bytes, WebSocketMessageType type, WebSocket ws, HttpContext context)
        { await inner.OnMessageAsync(bytes, type, ws, context); Interlocked.Increment(ref Subscriptions); }
        public Task OnCloseAsync(WebSocket ws, HttpContext context, string id) => inner.OnCloseAsync(ws, context, id);
    }
    private sealed class SilentLogger<T> : ISptLogger<T>
    {
        public void LogWithColor(string data, Color? textColor = null, Color? backgroundColor = null, Exception ex = null) { }
        public void Success(string data, Exception ex = null) { }
        public void Error(string data, Exception ex = null) { }
        public void Warning(string data, Exception ex = null) { }
        public void Info(string data, Exception ex = null) { }
        public void Debug(string data, Exception ex = null) { }
        public void Critical(string data, Exception ex = null) { }
        public void Log(LogLevel level, string data, Color? textColor = null, Color? backgroundColor = null, Exception ex = null) { }
        public bool IsLogEnabled(LogLevel level) => false;
    }
}
