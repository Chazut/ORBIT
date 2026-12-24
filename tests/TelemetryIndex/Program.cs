using Orbit.Entities;
using EFT;

var checks=0;
void Check(bool ok) { if (!ok) throw new Exception("Profile index lifecycle mismatch"); checks++; }
BotOwner Bot(string id) => new BotOwner { Player = new Player { ProfileId=id } };
var data=new AgentData();
var first=data.AddEntity(Bot("first"),1);
var second=data.AddEntity(Bot("second"),1);
Check(data.GetByProfileId("first")==first);
Check(data.GetByProfileId("second")==second);
Check(data.GetByProfileId(null)==null && data.GetByProfileId("missing")==null);
Dataset<Agent,AgentArray> asBase=data;
asBase.RemoveEntity(first);
Check(data.GetByProfileId("first")==null && data.GetByProfileId("second")==second);
var third=data.AddEntity(Bot("third"),1);
Check(data.GetByProfileId("third")==third && third.Id==first.Id);
var replacement=data.AddEntity(Bot("second"),1);
data.RemoveEntity(second);
Check(data.GetByProfileId("second")==replacement);
data.RemoveEntity(replacement);data.RemoveEntity(third);
Check(data.GetByProfileId("third")==null && data.GetByProfileId("second")==null);
var nextRaid=new AgentData();
Check(nextRaid.GetByProfileId("first")==null);
var members=Enumerable.Range(0,100).Select(i=>nextRaid.AddEntity(Bot(i.ToString()),1)).ToArray();
for(int i=0;i<10000;i++) Check(ReferenceEquals(members[i%100],nextRaid.GetByProfileId((i%100).ToString())));
foreach(var member in members) nextRaid.RemoveEntity(member);
Check(nextRaid.Entities.Values.Count==0 && nextRaid.GetByProfileId("99")==null);
Console.WriteLine($"PASS {checks} telemetry index checks");

namespace EFT
{
    public class Player { public string ProfileId; }
    public class BotOwner { public Player Player; }
}
namespace UnityEngine { public static class Random { public static float Range(float a,float b)=>a; } }
namespace Orbit.Entities
{
    public class Entity(int id) { public int Id=id; }
    public class Agent(int id, BotOwner bot, float[] scores) : Entity(id) { public Player Player=bot.Player; public float[] Scores=scores; }
    public class Squad(int id,float[] scores,int count) : Entity(id) { public float[] Scores=scores; public int Count=count; public float ExtractValueRandomization; }
}
