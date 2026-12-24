using System.IO.Compression;
using Newtonsoft.Json.Linq;
using Orbit.Helpers;

if (args.Contains("--rr")) { await RaidReviewTests.Run(); return; }
if (args.Contains("--rr-archive")) { await RaidReviewArchiveTests.Run(); return; }
if (args.Contains("--rr-archive-http")) { await RaidReviewArchiveTests.RealServer(args[1]); return; }
if (args.Contains("--rr-transfer")) { await RaidReviewTransferTests.Run(args.Length>1?args[1]:null); return; }
if (args.Length == 3 && args[0] == "--rr-data") { await RealRaidExport.Run(args[1], args[2]); return; }
if (args.Length == 2 && args[0] == "--rr-live")
{
    var live = new DebugArchive(args[1], "candidate");
    var path = await live.Create(Task.CompletedTask, () => null,
        new RaidReviewDebug.Context { Server = "http://127.0.0.1:7829" });
    using var zip = ZipFile.OpenRead(path);
    using var reader = new StreamReader(zip.GetEntry("report.json").Open());
    var report = JObject.Parse(reader.ReadToEnd());
    Console.WriteLine(report["RaidReview"]);
    if ((string)report["RaidReview"]["Status"] != "Included") throw new Exception("Live RR export incomplete");
    Console.WriteLine($"PASS live RR export: {path}; {new FileInfo(path).Length} bytes");
    return;
}

if(args.Length>0)
{
    var inputRoot=Path.GetFullPath(args[0]);
    var real=new DebugArchive(inputRoot,"candidate");real.BeginRaid("Woods");
    var files=Directory.GetFiles(Path.Combine(inputRoot,"ORBIT","diagnostics"));
    foreach(var path in files)real.RegisterDiagnostic(path);
    real.FinishRaid(Task.CompletedTask,()=>null);
    var result=await real.Create(Task.CompletedTask,()=>null);
    using var archiveCheck=ZipFile.OpenRead(result);
    foreach(var source in files.Append(Path.Combine(inputRoot,"LogOutput.log")))
    {
        var name=Path.GetFileName(source);var entry=archiveCheck.Entries.Single(e=>e.Name==name);
        using var stream=entry.Open();using var original=File.OpenRead(source);
        if(!System.Security.Cryptography.SHA256.HashData(stream).SequenceEqual(System.Security.Cryptography.SHA256.HashData(original)))
            throw new Exception("Archive mismatch: "+name);
    }
    Console.WriteLine($"PASS real raid export: {files.Length} diagnostic files + BepInEx log verified byte-for-byte; {new FileInfo(result).Length} bytes; {result}");return;
}

var root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "raid224-followup/archive-tests", Guid.NewGuid().ToString("N")));
Directory.CreateDirectory(Path.Combine(root,"ORBIT","diagnostics"));
var log=Path.Combine(root,"LogOutput.log");
var diagnostic=Path.Combine(root,"ORBIT","diagnostics");
var checks=0;
void Check(bool condition,string why){checks++;if(!condition)throw new Exception(why);}
string Entry(string path,string name){using var z=ZipFile.OpenRead(path);var e=z.GetEntry(name);if(e==null)return null;using var r=new StreamReader(e.Open());return r.ReadToEnd();}
int Diagnostics(string path){using var z=ZipFile.OpenRead(path);return z.Entries.Count(e=>e.FullName.StartsWith("ORBIT/diagnostics/"));}
Func<string> flush=()=>null;
var archive=new DebugArchive(root,"test");
File.WriteAllText(log,"startup without raid");
File.WriteAllText(Path.Combine(diagnostic,"performance-old.jsonl"),"old");
var noRaid=await archive.Create(Task.CompletedTask,flush);
Check(Entry(noRaid,"BepInEx/LogOutput.log")=="startup without raid","no raid includes available log");
Check(Diagnostics(noRaid)==0,"no raid does not guess old perf files");
archive.BeginRaid("Woods");
File.WriteAllText(log,"raid A session log");
var perf=Path.Combine(diagnostic,"performance-a.jsonl");var capture=Path.Combine(diagnostic,"capture-a.json");
File.WriteAllText(perf,"batch1\n");File.WriteAllText(capture,"{}");
archive.RegisterDiagnostic(perf);archive.RegisterDiagnostic(perf);archive.RegisterDiagnostic(capture);
var pending=new TaskCompletionSource();
var exporting=archive.Create(pending.Task,flush);
await Task.Delay(60);Check(!exporting.IsCompleted,"export awaits diagnostic writers asynchronously");
File.AppendAllText(perf,"final\n");pending.SetResult();var first=await exporting;
Check(Entry(first,"BepInEx/LogOutput.log")=="raid A session log","raid A log copied");
Check(Diagnostics(first)==2,"only A diagnostics, no duplicates");
Check(Entry(first,"ORBIT/diagnostics/performance-a.jsonl")=="batch1\nfinal\n","final writer batch present");
Check(JObject.Parse(Entry(first,"report.json"))["Raid"]["Map"].ToString()=="Woods","manifest identifies map");
archive.FinishRaid(Task.CompletedTask,flush);
var finished=await archive.Create(Task.CompletedTask,flush);
Check(JObject.Parse(Entry(finished,"report.json"))["Raid"]["EndedUtc"].Type!=JTokenType.Null,"finished raid metadata");
File.WriteAllText(log,"fresh startup after restart");
var restarted=new DebugArchive(root,"test-new");var recovered=await restarted.Create(Task.CompletedTask,flush);
Check(Entry(recovered,"BepInEx/LogOutput.log")=="raid A session log","restart preserves last raid log");
Check(Diagnostics(recovered)==2,"restart recovers exact diagnostic list");
Check(recovered!=finished,"unique repeated exports");
restarted.BeginRaid("Customs");File.WriteAllText(log,"raid B perf disabled");
restarted.FinishRaid(Task.CompletedTask,flush);var second=await restarted.Create(Task.CompletedTask,flush);
Check(Diagnostics(second)==0,"new raid perf OFF excludes A diagnostics");
Check(Entry(second,"BepInEx/LogOutput.log")=="raid B perf disabled","new raid replaces preserved log");
Check(Directory.GetFiles(Path.Combine(root,"ORBIT","debug","last-raid"),"*.log").Length==1,"only one automatic log copy retained");
restarted.BeginRaid("Reserve");restarted.RegisterDiagnostic(Path.Combine(diagnostic,"capture-missing.json"));
var missing=await restarted.Create(Task.CompletedTask,flush);
Check(Entry(missing,"report.json").Contains("Could not fully include"),"missing diagnostic disclosed, ZIP usable");
File.Delete(log);var noLog=await new DebugArchive(root,"test").Create(Task.CompletedTask,flush);
Check(Entry(noLog,"report.json")!=null,"previous snapshot export works without live log");
var blocker=new TaskCompletionSource();
var queued=new DebugArchive(root,"test");File.WriteAllText(log,"C log");queued.BeginRaid("A");queued.RegisterDiagnostic(perf);
queued.FinishRaid(blocker.Task,flush);queued.BeginRaid("B");
var fresh=queued.Create(Task.CompletedTask,flush);blocker.SetResult();var sequential=await fresh;
Check(Diagnostics(sequential)==0,"new raid cannot inherit prior pending writer diagnostics");
Check(JObject.Parse(Entry(sequential,"report.json"))["Raid"]["Map"].ToString()=="B","serial checkpoints preserve newest raid");
// Logs can remain open for writing, as BepInEx does throughout the game session.
using(var held=new FileStream(log,FileMode.Open,FileAccess.Write,FileShare.ReadWrite))
 Check(Entry(await queued.Create(Task.CompletedTask,flush),"BepInEx/LogOutput.log")!=null,"shared live log readable");
var gate=new ManualResetEventSlim();var started=new ManualResetEventSlim();var written=new List<string>();
var logger=new BufferedLogWriter(s=>{started.Set();gate.Wait();lock(written)written.Add(s);});
logger.Enqueue("first");started.Wait();
Check(!logger.Drain(30),"debug log drain times out on blocked sink");
logger.Enqueue("second");gate.Set();Check(logger.Drain(2000),"drain waits for accepted messages");
Check(written.SequenceEqual(new[]{"first","second"}),"drain preserves ordering and contents");
logger.Enqueue("third");Check(logger.Drain(2000),"export does not stop logger");Check(logger.Stop(2000),"logger stops normally");
Check(!Directory.GetFiles(Path.Combine(root,"ORBIT","debug"),"*.tmp").Any(),"no unfinished ZIP/manifest after success");
Console.WriteLine($"PASS {checks} archive and log-drain checks; artifacts {root}");
