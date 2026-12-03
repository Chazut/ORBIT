using Fika.Core.Networking.LiteNetLib.Utils;
using Orbit.Fika;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
int checks=0;
void Check(bool value,string message){checks++;if(!value)throw new Exception(message);}
var packet=new OrbitDoorPacket {Protocol=1,Kind=DoorMessage.State,Session=new string('a',32),DoorId="door/clé",Revision=123456789012345,Token=123,State=2,Angle=-87.25f,Broken=true};
var sender=new NetPacketProcessor();var receiver=new NetPacketProcessor();OrbitDoorPacket result=default;int received=0;
receiver.SubscribeNetSerializable<OrbitDoorPacket>(p=>{result=p;received++;});
var writer=new NetDataWriter();sender.WriteNetSerializable(writer,ref packet);var data=writer.CopyData();
var reader=new NetDataReader(data);receiver.ReadAllPackets(reader);
Check(received==1&&reader.AvailableBytes==0,"one complete Fika wire packet");
Check(result.Session==packet.Session&&result.DoorId==packet.DoorId&&result.Kind==packet.Kind,"real UTF8/id/kind serializer roundtrip");
Check(result.Revision==packet.Revision&&result.Token==123&&result.Angle==packet.Angle&&result.Broken,"real numeric and bool serializer roundtrip");
foreach(var kind in Enum.GetValues<DoorMessage>()) {
 packet.Kind=kind;writer.Reset();sender.WriteNetSerializable(writer,ref packet);receiver.ReadAllPackets(new NetDataReader(writer.CopyData()));Check(result.Kind==kind,"message kind "+kind);
}
string ReadAssembly(string path,Action<MetadataReader> inspect){using var file=File.OpenRead(path);using var pe=new PEReader(file);var md=pe.GetMetadataReader();inspect(md);return path;}
ReadAssembly(OrbitTestPaths.Spt("EscapeFromTarkov_Data/Managed/Assembly-CSharp.dll"),md=>{
 var w=md.TypeDefinitions.Select(h=>md.GetTypeDefinition(h)).Single(t=>md.GetString(t.Name)=="WorldInteractiveObject");
 Check(w.GetFields().Any(f=>md.GetString(md.GetFieldDefinition(f).Name)=="_interaction"),"actual engine interaction field");
 var interaction=w.GetNestedTypes().Select(h=>md.GetTypeDefinition(h)).Single(t=>md.GetString(t.Name)=="InteractionState");
 foreach(var property in new[]{"Break","ResultState"}) Check(interaction.GetProperties().Any(p=>md.GetString(md.GetPropertyDefinition(p).Name)==property),"actual engine property "+property);
 Check(w.GetNestedTypes().Any(h=>md.GetString(md.GetTypeDefinition(h).Name)=="InteractiveObjectStatusInfo"),"actual sync DTO available");
});
ReadAssembly(OrbitTestPaths.FikaDll,md=>{
 foreach(var name in new[]{"FikaPlayer","ObservedPlayer"}) {
  var t=md.TypeDefinitions.Select(h=>md.GetTypeDefinition(h)).Single(t=>md.GetString(t.Name)==name);
  foreach(var pair in new[]{("StartInteraction","interactiveObject"),("ExecuteInteraction","door")}) {
   var method=t.GetMethods().Select(h=>md.GetMethodDefinition(h)).Single(m=>md.GetString(m.Name)==pair.Item1);
   Check(method.GetParameters().Any(h=>md.GetString(md.GetParameter(h).Name)==pair.Item2),"actual Harmony argument "+name+"."+pair.Item1);
  }
 }
});
var scope=new OrbitScopePacket {Protocol=1,Session=new string('s',32),ProfileId="human",SightId="optic",Sequence=123456789012345,Active=true,Zoom=4.25f,FieldOfView=11.875f};
OrbitScopePacket scopeResult=default;int scopeReceived=0;
receiver.SubscribeNetSerializable<OrbitScopePacket>(p=>{scopeResult=p;scopeReceived++;});
writer.Reset();sender.WriteNetSerializable(writer,ref scope);var scopeBytes=writer.CopyData();
receiver.ReadAllPackets(new NetDataReader(scopeBytes));
Check(scopeReceived==1&&scopeResult.Protocol==1&&scopeResult.Session==scope.Session&&scopeResult.ProfileId==scope.ProfileId&&scopeResult.SightId==scope.SightId,"real PiP identity wire");
Check(scopeResult.Sequence==scope.Sequence&&scopeResult.Active&&scopeResult.Zoom==scope.Zoom&&scopeResult.FieldOfView==scope.FieldOfView,"real PiP numeric wire");
scope.Active=false;writer.Reset();sender.WriteNetSerializable(writer,ref scope);receiver.ReadAllPackets(new NetDataReader(writer.CopyData()));
Check(scopeReceived==2&&!scopeResult.Active,"real PiP stop wire");
packet.Kind=DoorMessage.Hello;packet.Token=1;writer.Reset();sender.WriteNetSerializable(writer,ref packet);receiver.ReadAllPackets(new NetDataReader(writer.CopyData()));
Check(result.Token==1&&result.Kind==DoorMessage.Hello,"capability uses existing door packet fields");
Console.WriteLine($"PASS: {checks} real Fika serializer / assembly contract checks; door {data.Length} bytes, PiP {scopeBytes.Length} bytes");
// Actual Fika serializer, including the new optional wire type and snapshot float representation.
var world=new OrbitWorldPacket{Protocol=1,Kind=WorldMessage.DeathPose,Session=new string('w',32),Id="bot/profile",Revision=ulong.MaxValue-1,NetId=37,Position=new(2.125f,-50,9),Rotation=new(0,1,0,0)};
OrbitWorldPacket worldResult=default;receiver.SubscribeNetSerializable<OrbitWorldPacket>(p=>worldResult=p);
foreach(var kind in Enum.GetValues<WorldMessage>()) {
 world.Kind=kind;writer.Reset();sender.WriteNetSerializable(writer,ref world);var bytes=writer.CopyData();var rr=new NetDataReader(bytes);receiver.ReadAllPackets(rr);
 Check(rr.AvailableBytes==0&&worldResult.Kind==kind&&worldResult.Session==world.Session&&worldResult.Id==world.Id,"world identity wire "+kind);
 Check(worldResult.Revision==world.Revision&&worldResult.NetId==37&&worldResult.Position.x==2.125f&&worldResult.Position.y==-50&&worldResult.Rotation.y==1,"world numeric wire "+kind);
 for(int size=0;size<bytes.Length;size++) {
  bool rejected=false;try {receiver.ReadAllPackets(new NetDataReader(bytes[..size]));}catch {rejected=true;}
  Check(size==0||rejected,"truncated world packet rejected "+size);
 }
}
writer.Reset();writer.Put(45.25f);Check(new NetDataReader(writer.CopyData()).GetInt()>1000000,"real Fika float/int corruption reproduced");Check(new NetDataReader(writer.CopyData()).GetFloat()==45.25f,"correct native timestamp reader");
ReadAssembly(typeof(NetDataReader).Assembly.Location,md=>{
 foreach(var pair in new[]{("FikaPlayer","SetupCorpseSyncPacket"),("ObservedPlayer","OnDead"),("ExfiltrationRequest","HandleResponse")}) {
  var t=md.TypeDefinitions.Select(h=>md.GetTypeDefinition(h)).Single(t=>md.GetString(t.Name)==pair.Item1);
  Check(t.GetMethods().Any(h=>md.GetString(md.GetMethodDefinition(h).Name)==pair.Item2),"real patched API "+pair);
 }
 Check(md.TypeDefinitions.Select(h=>md.GetTypeDefinition(h)).Any(t=>new[]{"ExfilCountdown","ExfilCountdownPacket"}.Contains(md.GetString(t.Name))&&t.GetMethods().Any(h=>md.GetString(md.GetMethodDefinition(h).Name)=="Execute")),"native countdown patch target exists");
});
Console.WriteLine($"PASS: {checks} total wire/contract checks using {typeof(NetDataReader).Assembly.Location}");
