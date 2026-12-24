namespace Orbit.Fika;
internal sealed class WorldSyncBridge {
 internal const ulong Capability=2;
 internal bool HostSupported, ClientSupported;
 internal void HostReady(global::Fika.Core.Networking.LiteNetLib.NetPeer peer,string session,bool supported){HostSupported=supported;}
 internal void ClientReady(string session,bool supported){ClientSupported=supported;}
}
