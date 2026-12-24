var probe=new PriceProbe();
void Check(bool ok) { if(!ok)throw new Exception("price policy"); }
Check(probe.Read()==123);var bot=new Agent();Singleton<BotRoster>.Instance.Bot=bot;
Check(probe.Read()==10000);bot.Squad.Rush=new(){Owns=true};Check(probe.Read()==0);
bot.Squad.Rush.Owns=false;Check(probe.Read()==10000);
bot.Squad.Rush=null;Check(probe.Read()==10000);
Console.WriteLine("PASS 5 production marked price policy checks");
class Singleton<T> where T:new() { public static T Instance=new(); }
class BotRoster { public Agent Bot;public Agent GetAgent(object b)=>Bot; }
class Agent { public Squad Squad=new(); public Objective Objective=new(); }
class Squad { public Rush Rush; }
class Objective { public object Location; }
class Rush { public bool Owns;public bool OwnsMarkedLoot(Agent a,object p)=>Owns; }
namespace Orbit.Tasks.Actions { class LootContainerAction { public static float GetOrResolveAgentMiniLootThreshold(Agent a)=>10000; } }
