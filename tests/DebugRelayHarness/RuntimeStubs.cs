#nullable disable
using System.IO.Compression;
using System.Net.Http;
namespace BepInEx
{
    public static class Paths { public static string BepInExRootPath = Path.Combine(Path.GetTempPath(), "orbit-relay-runtime-" + Guid.NewGuid().ToString("N")); }
}
namespace BepInEx.Bootstrap
{
    public sealed class PluginInfo { public object Instance; }
    public static class Chainloader { public static Dictionary<string, PluginInfo> PluginInfos = new(); }
}
namespace Comfort.Common { public static class Singleton<T> { public static T Instance; } }
namespace EFT
{
    public readonly record struct OptionalProfile(string Value)
    {
        public bool HasValue => !string.IsNullOrEmpty(Value);
        public static implicit operator OptionalProfile(string id) => new(id);
    }
    public class GameWorld { public string LocationId = "Woods"; public OptionalProfile CurrentProfileId; public Player MainPlayer; }
    public class Player { public string ProfileId; }
}
namespace Orbit
{
    public static class Plugin { public const string ReleaseVersion = "test"; }
    public static class Log
    {
        public static Func<string> DebugFlush() => () => null;
        public static string ReportSettings(string reason) => "quiet=True configured=[Info] effective=[Warning, Error] performance=False";
        public static void Always(string s) => Console.WriteLine(s);
        public static void Warning(string s) => Console.WriteLine(s);
        public static void Error(string s) => throw new Exception(s);
    }
}
namespace Orbit.Helpers
{
    public static class MapVariants { public static string ZoneKey(string map, string variant) => map; public static string Detect(string map) => ""; }
    public static class DiagnosticCapture { public static Task PrepareExport() => Task.CompletedTask; }
}
namespace Fika.Core.Main.Utils
{
    public sealed class FakePlugin { }
    public static class FikaBackendUtils
    {
        public static Guid ServerGuid { get; set; }
        public static string GroupId { get; set; }
        public static bool IsServer { get; set; }
        public static bool IsHeadlessGame { get; set; }
        public static bool IsHeadless { get; set; }
    }
}
namespace SPTushonka.Common.Http
{
    public enum ZlibCompression { Maximum }
    public static class Zlib
    {
        public static byte[] Compress(byte[] data, ZlibCompression level = ZlibCompression.Maximum)
        {
            using var output = new MemoryStream();
            using (var zip = new ZLibStream(output, CompressionLevel.SmallestSize, true)) zip.Write(data);
            return output.ToArray();
        }
        public static bool IsCompressed(byte[] data) => data.Length > 1 && data[0] == 0x78;
        public static byte[] Decompress(byte[] data)
        {
            using var input = new ZLibStream(new MemoryStream(data), CompressionMode.Decompress);
            using var output = new MemoryStream(); input.CopyTo(output); return output.ToArray();
        }
    }
}
namespace SPTushonka.Common.Http
{
    public static class RequestHandler { public static Client HttpClient; public static string SessionId => HttpClient?.Profile; }
    public sealed class Client
    {
        public HttpClient HttpClient;
        public string Profile;
        public string Address = "https://spt.example";
        public HttpRequestMessage CreateNewHttpRequest(HttpMethod method, string path)
        {
            var request = new HttpRequestMessage(method, Address + path);
            request.Headers.Add("Cookie", "PHPSESSID=" + Profile); return request;
        }
    }
}
