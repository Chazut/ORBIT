using Fika.Core.Networking.LiteNetLib.Utils;
using Orbit.Fika;
int checks=0;
void Check(bool good,string why){checks++;if(!good)throw new Exception(why);}
var start=new OrbitGhostFightPacket{FightId=new string('a',32),Duration=120,Shots=90,ProfileA="p",ProfileB="q",Shooters=new(){new(){ProfileId="p",Shots=45,Position=new(){x=1,y=2,z=3},ShotTimes=new(){.3f,3.1f,17.9f}},new(){ProfileId="q",Shots=45,ShotTimes=new(){2,8,30}}}};
var stop=new OrbitGhostFightPacket{FightId=start.FightId,Shots=-1,ProfileA="p"};
var sender=new NetPacketProcessor();var receiver=new NetPacketProcessor();var received=new List<OrbitGhostFightPacket>();receiver.SubscribeNetSerializable<OrbitGhostFightPacket>(received.Add);
var w=new NetDataWriter();sender.WriteNetSerializable(w,ref start);sender.WriteNetSerializable(w,ref stop);var data=w.CopyData();var reader=new NetDataReader(data);receiver.ReadAllPackets(reader);
Check(received.Count==2&&reader.AvailableBytes==0,"real Fika start+stop consume exactly two packets");
Check(received[0].Shooters[0].ShotTimes.SequenceEqual(start.Shooters[0].ShotTimes)&&received[0].Shooters[0].Position.z==3,"roundtrip host schedule and source position");
Check(received[1].Shots==-1&&received[1].FightId==start.FightId&&received[1].ProfileA=="p","roundtrip shooter cancellation");
void Legacy(NetDataWriter writer,bool members){writer.PutUnmanaged(start.PosA);writer.PutUnmanaged(start.PosB);writer.Put("p");writer.Put("q");writer.PutUnmanaged(8);writer.PutUnmanaged(15f);if(members){writer.PutUnmanaged(1);writer.Put("p");writer.PutUnmanaged(start.PosA);writer.PutUnmanaged(8);}}
foreach(var members in new[]{false,true}){w.Reset();Legacy(w,members);var old=new OrbitGhostFightPacket();reader=new(w.CopyData());old.Deserialize(reader);Check(reader.AvailableBytes==0&&old.FightId==null&&old.Shots==8,"new reader accepts legacy host");Check(old.Shooters.Count==(members?1:0)&&(!members||old.Shooters[0].ShotTimes==null),"legacy requests scheduler fallback");}
start.Shooters[0]=new(){ProfileId="p",Shots=45,ShotTimes=new()};w.Reset();start.Serialize(w);var empty=new OrbitGhostFightPacket();empty.Deserialize(new(w.CopyData()));Check(empty.Shooters[0].ShotTimes?.Count==0,"intentional silence differs from legacy null schedule");
w.Reset();Legacy(w,true);w.PutUnmanaged(123456789);reader=new(w.CopyData());var prefixed=new OrbitGhostFightPacket();prefixed.Deserialize(reader);Check(reader.GetUnmanaged<int>()==123456789,"legacy packet does not consume the following data");
foreach(var invalid in new[]{new List<float>{float.NaN},new(){float.PositiveInfinity},new(){-1},new(){2,1},new(){1,1},new(){120},Enumerable.Range(0,91).Select(i=>(float)i).ToList()}){
 start.Shooters[0]=new(){ProfileId="p",Shots=90,ShotTimes=invalid};w.Reset();start.Serialize(w);bool rejected=false;try{var p=new OrbitGhostFightPacket();p.Deserialize(new(w.CopyData()));}catch(FormatException){rejected=true;}Check(rejected,"invalid remote schedule rejected");
}
start.Shooters[0]=new(){ProfileId="p",Shots=2,ShotTimes=new(){1,2,3}};w.Reset();start.Serialize(w);try{var p=new OrbitGhostFightPacket();p.Deserialize(new(w.CopyData()));throw new Exception("excess budget accepted");}catch(FormatException){checks++;}
start.Duration=float.NaN;w.Reset();start.Serialize(w);try{var p=new OrbitGhostFightPacket();p.Deserialize(new(w.CopyData()));throw new Exception("invalid duration accepted");}catch(FormatException){checks++;}
Console.WriteLine($"PASS {checks} real Fika wire checks; start+stop {data.Length} bytes; updated receivers required for schedule extension");
namespace UnityEngine {public struct Vector3 {public float x,y,z;}}
