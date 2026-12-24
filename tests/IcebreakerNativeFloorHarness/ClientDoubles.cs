#nullable disable
namespace Orbit {
 public static class Log { public static List<string> Lines=new();public static void Info(string s)=>Lines.Add(s);public static void Warning(string s)=>Lines.Add(s); }
}
namespace SPTushonka.Common.Http {
 public static class RequestHandler {
  public static List<string> Requests=new();public static Action<string> Send;public static bool Fail;
  public static Task PostJsonAsync(string route,string json) { if(route!="/orbit/zones/native-floors")throw new Exception(route);Requests.Add(json);Send?.Invoke(json);return Fail?Task.FromException(new IOException("simulated disconnect")):Task.CompletedTask; }
 }
}
namespace Orbit.Systems {
 public record struct Position(float x,float y,float z);
 public class Point {public Position Position;public Point[] Sub=[];public int SubPointsCount=>Sub.Length;public Point GetSubPoint(int i)=>Sub[i];}
 public class Way {public Point[] Points=[];}
 public class Zone {public string name="BotZoneTest";public bool ForbidPointRead;public Point[] Spawns=[];public Point[] SpawnPoints=>ForbidPointRead?throw new Exception("unsupported scene geometry was scanned"):Spawns;public Way[] PatrolWays=[];}
 public class Spawner {public Zone[] _allBotZones=[];}
 public class Controller {public Spawner BotSpawner=new();}
 public partial class WaypointSystem {
  private string _mapId;private Controller _botsController=new();
  public Dictionary<string,string> Collect(string map,params Zone[] zones) {_mapId=map;_botsController.BotSpawner._allBotZones=zones;return CollectNativeZoneFloors();}
 }
}
