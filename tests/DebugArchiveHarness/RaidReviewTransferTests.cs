using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;
using Orbit.Helpers;

internal static class RaidReviewTransferTests
{
    internal static async Task Run(string realPositions = null)
    {
        var checks=0;
        void Check(bool value,string why){checks++;if(!value)throw new Exception(why);}
        var root=Path.Combine(AppContext.BaseDirectory, "remains-jump-export-fix/exports", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);File.WriteAllText(Path.Combine(root,"LogOutput.log"),"test raid log\n");
        var large=realPositions ?? Path.Combine(root,"large-positions.json");
        // Representative position samples, streamed from disk rather than materialized in memory.
        if(realPositions==null)using(var writer=new StreamWriter(large,false,new UTF8Encoding(false)))
        {
            writer.Write("{\"bot-id\":[");
            var row="{\"time\":123,\"x\":1,\"y\":7.49,\"z\":3,\"ghost\":false,\"orientation\":72}";
            for(var i=0;i<1100000;i++){if(i>0)writer.Write(',');writer.Write(row);}
            writer.Write("]}");
        }
        var handler=new RaidReviewTests.FakeServer{Start=DateTimeOffset.UtcNow};
        using var client=new HttpClient(handler);
        var context=new RaidReviewDebug.Context{Server="http://fixture",ProfileId="owner"};
        var logs=new List<string>();
        void Trace(string text){logs.Add(text);File.AppendAllText(Path.Combine(root,"LogOutput.log"),text+"\n");}
        var archive=new DebugArchive(root,"test",client,Trace);
        archive.BeginRaid("Shoreline",context,"quiet=True configured=[Info, Debug, Warning, Error] effective=[Warning, Error] performance=False");
        handler.PositionsResponse=async token=>{
            await Task.Delay(5300,token);
            return new(HttpStatusCode.OK){Content=new StreamContent(File.OpenRead(large))};
        };
        var zip=await archive.Create(Task.CompletedTask,()=>null,logging:"quiet=False configured=[Debug] effective=[Debug] performance=True");
        using(var z=ZipFile.OpenRead(zip))
        {
            using var positions=z.GetEntry("RaidReview/positions.json").Open();using var original=File.OpenRead(large);
            Check(SHA256.HashData(positions).SequenceEqual(SHA256.HashData(original)),"large positions preserved byte for byte after >5s server preparation");
            using var r=new StreamReader(z.GetEntry("report.json").Open());var report=JObject.Parse(r.ReadToEnd());
            Check((string)report["RaidReview"]["Positions"]=="Included","explicit position inclusion status");
            Check(report["RaidReview"]["Transfers"].Any(t=>(string)t["Phase"]=="complete" && (long)t["Bytes"]==new FileInfo(large).Length),"bytes/duration recorded for large transfer");
            Check(((string)report["Raid"]["LoggingAtStart"]).Contains("quiet=True") && ((string)report["ExportLogging"]).Contains("quiet=False"),"raid and export settings detached separately");
            using var l=new StreamReader(z.GetEntry("BepInEx/LogOutput.log").Open());
            Check(l.ReadToEnd().Contains("positions=Included"),"current export result included in archived log");
        }
        var record=archive.Snapshot();
        var budget=new RaidReviewDebug.Budget{Headers=TimeSpan.FromMilliseconds(100),Idle=TimeSpan.FromMilliseconds(60),Total=TimeSpan.FromSeconds(3)};
        var exporter=new RaidReviewDebug(Path.Combine(root,"direct"),client,Trace,budget);
        var attempts=0;
        handler.PositionsResponse=async token=>{
            if(++attempts==1)await Task.Delay(1000,token);
            return new(HttpStatusCode.OK){Content=new StringContent(handler.Positions)};
        };
        var result=await exporter.Capture(record,context);
        Check(attempts==2 && result.Positions=="Included","one bounded retry recovers slow response headers");
        Check(result.Transfers.Any(t=>t.Error=="headers timeout" && t.Attempt==1),"recovered timeout remains visible in diagnostics");
        attempts=0;
        handler.PositionsResponse=token=>{attempts++;return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StreamContent(new SlowStream(handler.Positions,true))});};
        result=await exporter.Capture(record,context);
        Check(attempts==2 && result.Positions=="Cached","read stall retries once then retains valid cached positions");
        Check(result.Transfers.Count(t=>t.Error=="body timeout" && t.Bytes>0)==2,"failure phase and partial received bytes recorded");
        Check(File.ReadAllText(exporter.FilePath(record.Id,"positions.json"))==handler.Positions,"partial download never corrupts cache");
        record.Id=Guid.NewGuid().ToString("N");
        result=await exporter.Capture(record,context);
        Check(result.Positions=="Missing" && result.Warnings.Any(w=>w.Contains("MISSING")),"missing positions explicitly flagged without cache");
        handler.PositionsResponse=token=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StreamContent(new SlowStream(handler.Positions,false))});
        result=await exporter.Capture(record,context);
        Check(result.Positions=="Included","steady progress resets the network inactivity deadline");
        budget.Total=TimeSpan.FromMilliseconds(40);budget.Headers=TimeSpan.FromSeconds(1);
        result=await exporter.Capture(record,context);
        Check(result.Transfers.Any(t=>t.Error=="total export deadline"),"overall deadline differs from stalled connection");
        Check(!Directory.GetFiles(root,"*.part",SearchOption.AllDirectories).Any(),"all partial downloads cleaned up");
        Check(logs.Any(l=>l.Contains("phase=body success=False")) && logs.Any(l=>l.Contains("positions=Missing")),"failure diagnostics emitted independently of verbosity filters");
        Console.WriteLine($"PASS {checks} slow/large RR transfer checks; sourceBytes={new FileInfo(large).Length}; ZIP={zip}");
    }
    private sealed class SlowStream(string json,bool stall) : MemoryStream(Encoding.UTF8.GetBytes(json))
    {
        private int reads;
        public override async Task<int> ReadAsync(byte[] buffer,int offset,int count,CancellationToken token)
        {
            if(reads++>0)await Task.Delay(stall?1000:20,token);
            return await base.ReadAsync(buffer,offset,Math.Min(count,10),token);
        }
    }
}
