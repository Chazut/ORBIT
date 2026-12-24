#nullable disable
using System.IO.Compression;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using Orbit.Debugging;
using Orbit.Helpers;
using Orbit.Server.Debugging;

if (args.Contains("--runtime-local")) { await RuntimeTests.RunLocal(); return; }
if (args.Contains("--runtime")) { await RuntimeTests.Run(); return; }
if (args.Contains("--notifications")) { NotificationTests.Run(); return; }

var root = Path.Combine(Path.GetTempPath(), "orbit-debug-relay-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
var now = DateTime.UtcNow;
var server = new DebugRelayStore(Path.Combine(root, "server"), () => now);
var owner = new string('a', 24); var player = new string('b', 24); var stranger = new string('c', 24);
var host = new DebugRaidLink { Session = Guid.NewGuid().ToString("N"), Host = owner, Map = "Interchange@rework", Authority = true, Headless = true };
var client = new DebugRaidLink { Session = host.Session, Host = owner, Map = host.Map, Headless = true };
int checks = 0, uploads = 0;
void Check(bool ok, string name) { checks++; if (!ok) throw new Exception(name); }
DebugRelayReply Call(string who, string op, DebugRaidLink link = null, string ticket = null) => server.Handle(who,
    new DebugRelayRequest { Operation = op, Raid = link ?? client, Ticket = ticket });
Task<DebugRelayReply> HostSend(DebugRelayRequest q, CancellationToken ct) { ct.ThrowIfCancellationRequested(); if (q.Operation == "chunk") uploads++; return Task.FromResult(server.Handle(owner, q)); }
Task<DebugRelayReply> ClientSend(DebugRelayRequest q, CancellationToken ct) { ct.ThrowIfCancellationRequested(); return Task.FromResult(server.Handle(player, q)); }
Task Delay(int ms, CancellationToken ct) => Task.Delay(Math.Min(5, ms), ct);
var uploader = new DebugRelayTransfer(HostSend, Delay);
var downloader = new DebugRelayTransfer(ClientSend, Delay);
Check(Call(player, "request").State == "error", "unregistered client cannot request data");
Check(Call(player, "join").State == "idle", "client announces metadata");
Check(Call(player, "join", host).State == "error", "client cannot impersonate authority");
Check(Call(owner, "join", host).State == "idle", "host announces metadata");
Check(Call(player, "request").State == "unavailable", "host not serving gives usable reason");
Check(Call(owner, "poll", host).State == "idle", "poll does not authorize a transfer");
Check(uploads == 0 && Directory.GetFiles(Path.Combine(root, "server"), "*.zip*").Length == 0, "no payload transferred before click");
Check(Call(stranger, "status").State == "error", "unrelated profile denied");
Check(Call(player, "poll").State == "error", "client cannot claim host heartbeat");
var hostRoot = Path.Combine(root, "headless"); Directory.CreateDirectory(hostRoot);
File.WriteAllText(Path.Combine(hostRoot, "LogOutput.log"), "headless log, exact raid");
var archive = new DebugArchive(hostRoot, "test"); archive.BeginRaid(host.Map); archive.SetFika(host);
archive.FinishRaid(Task.CompletedTask, () => null);
var hostZip = await archive.Create(Task.CompletedTask, () => null);
// Include a representative RR replay to check it survives the complete relay.
using (var z = ZipFile.Open(hostZip, ZipArchiveMode.Update))
using (var w = new StreamWriter(z.CreateEntry("RaidReview/positions.json").Open())) w.Write("[{\"position\":123}]");
byte[] portable;
using (var memory = new MemoryStream())
{
    using (var z = new ZipArchive(memory, ZipArchiveMode.Create, true))
    using (var w = new StreamWriter(z.CreateEntry("manifest.json").Open())) w.Write("{\"format\":\"raid-review\",\"version\":1}");
    portable = memory.ToArray();
}
using (var z = ZipFile.Open(hostZip, ZipArchiveMode.Update))
using (var stream = z.CreateEntry("RaidReview/raid-export.zip").Open()) stream.Write(portable);
using (var z = ZipFile.Open(hostZip, ZipArchiveMode.Update))
using (var w = new StreamWriter(z.CreateEntry("ORBIT/diagnostics/performance-large.jsonl").Open()))
    w.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { payload = Convert.ToBase64String(RandomNumberGenerator.GetBytes(450000)) }));
async Task<string> Local()
{
    var folder = Path.Combine(root, "player-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
    File.WriteAllText(Path.Combine(folder, "LogOutput.log"), "player log");
    var a = new DebugArchive(folder, "test"); a.BeginRaid(host.Map); a.SetFika(client);
    return await a.Create(Task.CompletedTask, () => null);
}
string Entry(string path, string name) { using var z = ZipFile.OpenRead(path); var e = z.GetEntry(name); if (e == null) return null; using var r = new StreamReader(e.Open()); return r.ReadToEnd(); }
var local = await Local(); var progress = new List<DebugTransferProgress>();
var collecting = downloader.Collect(local, client, p => progress.Add(p), CancellationToken.None);
var pending = Call(owner, "poll", host);
Check(pending.State == "pending", "click delivers request to headless");
Check(Call(player, "request").Ticket == pending.Ticket, "simultaneous requests share one upload");
Check(server.Handle(player, new DebugRelayRequest { Operation = "begin", Raid = client, Ticket = pending.Ticket }).State == "error", "only owner uploads");
var uploadTimer = System.Diagnostics.Stopwatch.StartNew();
await new DebugRelayTransfer(HostSend).Upload(host, pending.Ticket, hostZip, CancellationToken.None);
Check(uploadTimer.Elapsed.TotalSeconds >= new FileInfo(hostZip).Length / (double)DebugRelayProtocol.BytesPerSecond * 0.95, "real upload respects throughput limit");
Check(uploads > 3, "multi-block upload exercised");
Check(await collecting == null, "complete transfer succeeds");
Check(Entry(local, "BepInEx/LogOutput.log") == "player log", "player log retained");
Check(Entry(local, "Host/BepInEx/LogOutput.log") == "headless log, exact raid", "matching host log included");
Check(Entry(local, "Host/RaidReview/positions.json") == "[{\"position\":123}]", "RR replay included from other root");
using (var z = ZipFile.OpenRead(local))
using (var stream = z.GetEntry("Host/RaidReview/raid-export.zip").Open())
using (var memory = new MemoryStream())
{
    stream.CopyTo(memory);
    Check(memory.ToArray().SequenceEqual(portable), "importable RR ZIP survives headless relay without changing bytes");
    memory.Position = 0;
    using var nested = new ZipArchive(memory, ZipArchiveMode.Read);
    Check(nested.GetEntry("manifest.json") != null, "relayed RR export remains a readable nested ZIP");
}
Check(progress.Any(p => p.Total > 0) && progress.Last().Stage == "Adding host files to ZIP", "byte progress and merge stage reported");
Check(JObject.Parse(Entry(local, "report.json"))["HostDebug"]["Status"].ToString() == "Included", "manifest includes host result");
var count = uploads;
now = now.AddMinutes(2);
Check(Call(player, "request").Cached, "completed cache works after host disconnects");
server = new DebugRelayStore(Path.Combine(root, "server"), () => now);
local = await Local();
Check(await downloader.Collect(local, client, _ => { }, CancellationToken.None) == null, "cache survives server restart");
Check(uploads == count, "cached export does not retransmit host payload");
Check(JObject.Parse(Entry(local, "report.json"))["HostDebug"]["Cached"].Value<bool>(), "cache reuse disclosed");
var other = new DebugRaidLink { Session = Guid.NewGuid().ToString("N"), Host = owner, Map = host.Map };
Check(Call(player, "status", other).State == "error", "same map different raid cannot read old data");
var invalid = new DebugRaidLink { Session = "../escape", Host = owner, Map = host.Map };
Check(Call(player, "join", invalid).State == "error", "path traversal rejected");
local = await Local();
Check(await downloader.Collect(local, other, _ => { }, CancellationToken.None) != null && Entry(local, "BepInEx/LogOutput.log") == "player log", "unavailable host preserves local ZIP");
var tampered = new DebugRelayTransfer(async (q, ct) => {
    var r = await ClientSend(q, ct); if (q.Operation == "read") r.Data = Convert.ToBase64String(new byte[10]); return r;
}, Delay);
local = await Local();
Check(await tampered.Collect(local, client, _ => { }, CancellationToken.None) != null && Entry(local, "Host/report.json") == null, "corrupt transfer excluded");
// A valid transport checksum is not enough: reject mismatched raid metadata inside ZIP.
var wrong = new DebugRaidLink { Session = Guid.NewGuid().ToString("N"), Host = owner, Map = host.Map, Authority = true };
bool rejected = false;
try { await uploader.Upload(wrong, pending.Ticket, hostZip, CancellationToken.None); } catch (InvalidDataException) { rejected = true; }
Check(rejected, "host cannot upload a snapshot of another raid");
// An active snapshot must be refreshed on the next click; finalized snapshots stay reusable.
host.Session = client.Session = Guid.NewGuid().ToString("N");
Call(player, "join"); Call(owner, "join", host); Call(owner, "poll", host);
var activeArchive = new DebugArchive(hostRoot, "test"); activeArchive.BeginRaid(host.Map); activeArchive.SetFika(host);
var activeZip = await activeArchive.Create(Task.CompletedTask, () => null);
pending = Call(player, "request");
await uploader.Upload(host, pending.Ticket, activeZip, CancellationToken.None);
Check(!Call(player, "request").Cached && Call(owner, "poll", host).State == "pending", "active raid cache is refreshed at next click");
var badChunk = server.Handle(owner, new DebugRelayRequest { Operation = "chunk", Raid = host, Ticket = pending.Ticket, Data = "AA==" });
Check(badChunk.State == "error", "stale ticket cannot append to next upload");
pending = Call(owner, "poll", host);
Call(stranger, "join"); Call(stranger, "request");
Check(Call(player, "cancel", ticket: pending.Ticket).State == "pending", "cancelling one requester retains another's transfer");
Check(Call(stranger, "cancel", ticket: pending.Ticket).State == "cancelled", "last requester cancellation stops host work");
pending = Call(player, "request");
Check(pending.State == "pending", "cancelled collection can be retried");
var oversized = server.Handle(owner, new DebugRelayRequest { Operation = "begin", Raid = host, Ticket = pending.Ticket,
    Length = DebugRelayProtocol.MaxArchiveBytes + 1, Hash = new string('d', 64) });
Check(oversized.State == "error", "oversized archive rejected before upload");
server.Handle(owner, new DebugRelayRequest { Operation = "begin", Raid = host, Ticket = pending.Ticket,
    Length = 3, Hash = new string('d', 64) });
Check(server.Handle(owner, new DebugRelayRequest { Operation = "complete", Raid = host, Ticket = pending.Ticket }).State == "error", "truncated archive cannot become ready");
server.Handle(owner, new DebugRelayRequest { Operation = "chunk", Raid = host, Ticket = pending.Ticket, Data = "AQID" });
Check(server.Handle(owner, new DebugRelayRequest { Operation = "complete", Raid = host, Ticket = pending.Ticket }).State == "error", "bad checksum rejected by server");
now = now.AddSeconds(30);
Check(Call(player, "status").State != "unavailable", "missed heartbeat tolerates more than the old 20-second timeout");
now = now.AddSeconds(30);
Check(Call(player, "status").State != "unavailable", "host remains available at 60 seconds");
now = now.AddSeconds(1);
Check(Call(player, "status").State == "unavailable", "disconnected host stops waiting with reason");
server = new DebugRelayStore(Path.Combine(root, "server"), () => now);
Check(Directory.GetFiles(Path.Combine(root, "server"), "*.part").Length == 0, "restart removes incomplete upload files");
Call(owner, "poll", host);
local = await Local();
using (var cancelled = new CancellationTokenSource())
{
    var warning = await downloader.Collect(local, client, p => { if (p.Stage.StartsWith("Host:")) cancelled.Cancel(); }, cancelled.Token);
    Check(warning != null && Call(owner, "poll", host).State == "cancelled", "client cancellation propagates to host mailbox");
    Check(Entry(local, "BepInEx/LogOutput.log") == "player log", "cancelled download preserves player log");
}
now = now.AddDays(2);
Check(Call(player, "status").State == "error", "cache expires");
Check(Directory.GetFiles(Path.Combine(root, "server"), "*.zip*").Length == 0, "expired payloads removed");
// Starting a collection uses the same host timeout as an in-progress collection.
var timeoutStore = new DebugRelayStore(Path.Combine(root, "timeout"), () => now);
DebugRelayReply TimeoutCall(string who, string operation, DebugRaidLink raid, string ticket = null) =>
    timeoutStore.Handle(who, new DebugRelayRequest { Operation = operation, Raid = raid, Ticket = ticket });
TimeoutCall(owner, "join", host); TimeoutCall(player, "join", client); TimeoutCall(owner, "poll", host);
now = now.AddSeconds(45);
var lateRequest = TimeoutCall(player, "request", client);
Check(lateRequest.State == "pending", "request survives two missed 15-second polls");
TimeoutCall(player, "cancel", client, lateRequest.Ticket);
now = now.AddSeconds(15);
lateRequest = TimeoutCall(player, "request", client);
Check(lateRequest.State == "pending", "new request accepted at 60-second boundary");
TimeoutCall(player, "cancel", client, lateRequest.Ticket);
now = now.AddSeconds(1);
Check(TimeoutCall(player, "request", client).State == "unavailable", "new request rejected after 60-second timeout");
Console.WriteLine($"PASS {checks} relay checks. Evidence: {root}");
