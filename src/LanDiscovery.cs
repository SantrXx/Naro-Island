using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Naro
{
    internal sealed class LanDiscovery : IDisposable
    {
        private readonly UdpClient socket;
        private readonly IPAddress group=IPAddress.Parse("224.0.0.167");
        private readonly LanDevice self;
        private readonly bool receiving;
        private readonly IPAddress[] interfaces;
        private readonly Action<LanDevice> found;
        private volatile bool closed;
        internal static IPAddress[] Interfaces(bool onlyPrivate)
        {
            var indices=new HashSet<int>();
            if(onlyPrivate){
                using(var query=new ManagementObjectSearcher(@"root\StandardCimv2","SELECT InterfaceIndex, NetworkCategory FROM MSFT_NetConnectionProfile"))
                using(var profiles=query.Get())
                foreach(ManagementObject profile in profiles)
                    if(Convert.ToInt32(profile["NetworkCategory"])==1)indices.Add(Convert.ToInt32(profile["InterfaceIndex"]));
            }
            var result=new List<IPAddress>();
            foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()){
                if(nic.OperationalStatus!=OperationalStatus.Up || nic.NetworkInterfaceType==NetworkInterfaceType.Loopback ||
                    !nic.Supports(NetworkInterfaceComponent.IPv4))continue;
                var info=nic.GetIPProperties();
                if(onlyPrivate && !indices.Contains(info.GetIPv4Properties().Index))continue;
                result.AddRange(info.UnicastAddresses.Select(x=>x.Address).Where(x=>LanProtocol.Local(x)));
            }
            return result.Distinct().ToArray();
        }
        internal LanDiscovery(LanDevice description,IPAddress[] addresses,bool receive,Action<LanDevice> onFound)
        {
            self=description;interfaces=addresses;receiving=receive;found=onFound;
            socket=new UdpClient(AddressFamily.InterNetwork);
            try{
                socket.ExclusiveAddressUse=false;
                socket.Client.SetSocketOption(SocketOptionLevel.Socket,SocketOptionName.ReuseAddress,true);
                socket.Client.Bind(new IPEndPoint(IPAddress.Any,LanProtocol.Port));
                foreach(var ip in interfaces)try{socket.JoinMulticastGroup(group,ip);}catch(SocketException){}
                socket.MulticastLoopback=false;
                Task.Run((Action)Read);
            }catch{socket.Close();throw;}
        }
        internal void Announce(bool request)
        {
            lock(socket){
                if(closed)return;
                self.announce=request;
                byte[] data=Encoding.UTF8.GetBytes(LanProtocol.Json.Serialize(self));
                self.announce=false;
                foreach(var ip in interfaces){
                    try{
                        socket.Client.SetSocketOption(SocketOptionLevel.IP,SocketOptionName.MulticastInterface,ip.GetAddressBytes());
                        socket.Send(data,data.Length,new IPEndPoint(group,LanProtocol.Port));
                    }catch(SocketException){}
                }
            }
        }
        private void Read()
        {
            var last=DateTime.MinValue;
            while(!closed){
                try{
                    IPEndPoint from=null;
                    var bytes=socket.Receive(ref from);
                    if(bytes.Length>8192 || !LanProtocol.Local(from.Address))continue;
                    var peer=LanProtocol.Json.Deserialize<LanDevice>(Encoding.UTF8.GetString(bytes));
                    if(peer==null || peer.fingerprint==self.fingerprint || peer.protocol!="https" ||
                        peer.port<1 || peer.port>65535 || string.IsNullOrWhiteSpace(peer.alias) || peer.alias.Length>80 ||
                        peer.alias.Any(char.IsControl))continue;
                    peer.Address=from.Address.ToString();
                    if(found!=null)found(peer);
                    if(receiving && peer.announce && (DateTime.UtcNow-last).TotalMilliseconds>500){
                        last=DateTime.UtcNow;
                        Announce(false);
                    }
                }catch(ObjectDisposedException){return;}catch(SocketException){return;}
                catch(Exception){if(closed)return;}
            }
        }
        public void Dispose(){lock(socket){closed=true;socket.Close();}}
    }
}
