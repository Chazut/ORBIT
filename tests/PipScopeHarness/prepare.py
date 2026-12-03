from pathlib import Path
import subprocess

root = Path(__file__).resolve().parents[2]
out = Path(__file__).parent

def method(source, name):
    start = source.index('    private void ' + name + '(')
    pos = source.index('{', start)
    depth = 1
    end = pos + 1
    while depth:
        depth += (source[end] == '{') - (source[end] == '}')
        end += 1
    return source[start:end]

fields = '''
 public GameWorld _gameWorld;
 public bool _scopedWakeEnabled = true;
 public float _wakeDistanceSqr = 10000, _scopedWakeMax = 1500, _unscopedFovDeg = 65;
 private const float ScopedWakeConeMarginDeg = 15;
 public struct ScopeSource {public Vector3 Pos,Fwd;public float DistSqr,ConeCos;}
 public List<ScopeSource> _scopeSources = new();
 public void Tick()=>UpdateScopeState();
'''
current = (root / 'Orbit/Systems/DormancySystem.cs').read_text(encoding='utf-8-sig')
previous = subprocess.check_output(['git', 'show', '4b8951f:Orbit/Systems/DormancySystem.cs'], cwd=root).decode('utf-8-sig')
generated = 'using UnityEngine;using EFT;using EFT.CameraControl;using EFT.InventoryLogic;using Orbit.Api;\n'
for name, source in [('Current', current), ('Legacy', previous)]:
    generated += f'public class {name} {{\n{fields}\n' + method(source, 'UpdateScopeState') + '\n}\n'
(out / 'Scopes.Generated.cs').write_text(generated, encoding='utf-8')

# Reuse the established door/world doubles so the real negotiation and door bridge also execute.
base = (root / 'tests/FikaDoorHarness/Doubles.cs').read_text(encoding='utf-8-sig')
base = base.replace('public struct Vector3 {', 'public partial struct Vector3 {')
base = base.replace('public class Transform {public Vector3 position;}', 'public class Transform {public Vector3 position,forward=new(0,0,1);}')
base = base.replace('public static class Mathf {', 'public static partial class Mathf {')
base = base.replace('public class GameWorld {', 'public partial class GameWorld {')
base = base.replace('public enum DeliveryMethod { ReliableOrdered }', 'public enum DeliveryMethod { ReliableOrdered,Unreliable }')
base = base.replace('public class NetPeer {public int Id;}', 'public class NetPeer {public int Id;public object Tag;}')
base = base.replace('public static int Subscribers=>', 'public static void DispatchTo(object target,FikaEvent e){foreach(var d in OnFikaEvent?.GetInvocationList()??Array.Empty<Delegate>())if(ReferenceEquals(d.Target,target))((Action<FikaEvent>)d)(e);}public static int Subscribers=>')
start = base.index(' internal class FakeNetwork:')
end = base.index(' internal class FikaServer:', start)
base = base[:start] + '''
 internal class FakeNetwork:IFikaNetworkManager {
  internal List<(object packet,NetPeer peer,DeliveryMethod method)> Sent=new();
  internal Dictionary<Type,Delegate> Receivers=new();
  public void RegisterPacket<T,U>(Action<T,U> r) where T:INetSerializable,new()=>Receivers[typeof(T)]=r;
  public void UnregisterPacket<T>()=>Receivers.Remove(typeof(T));
  public void SendDataToPeer<T>(ref T p,DeliveryMethod m,NetPeer peer) where T:INetSerializable=>Sent.Add((p,peer,m));
  public void SendData<T>(ref T p,DeliveryMethod m,bool b=false) where T:INetSerializable=>Sent.Add((p,null,m));
  internal void Receive<T>(T p,NetPeer peer=null) {if(Receivers.TryGetValue(typeof(T),out var r))r.DynamicInvoke(p,peer);}
 }
''' + base[end:]
(out / 'Doors.Generated.cs').write_text(base, encoding='utf-8')

# The pre-existing door harness does not exercise scope sync; keep its minimal contract double.
stub = out.parent / 'FikaDoorHarness/ScopeDouble.cs'
stub.write_text('''namespace Orbit.Fika;
internal sealed class ScopeSyncBridge {
 internal const ulong Capability=1;
 internal void HostReady(global::Fika.Core.Networking.LiteNetLib.NetPeer peer,string session,bool supported){}
 internal void ClientReady(string session,bool supported){}
}
''', encoding='utf-8')
