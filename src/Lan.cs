using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace InterdimensionalLink
{
    // One socket per game, shared by every world and building. No worker thread touches Unity.
    internal sealed class Lan : IDisposable
    {
        public const int Port = 45741;
        readonly int port;
        readonly byte[] buffer = new byte[1200];
        Socket socket;
        double nextBind;
        public string Error { get; private set; }
        public string Address { get; private set; }
        readonly List<IPAddress> broadcasts = new List<IPAddress>();

        public Lan(int listen = Port)
        {
            port = listen;
            RefreshAddresses();
            Bind();
        }

        void RefreshAddresses()
        {
            broadcasts.Clear();
            Address = "UDP " + port;
            int best = -1;
            try
            {
                foreach (NetworkInterface card in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (card.OperationalStatus != OperationalStatus.Up || card.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    var kind = card.NetworkInterfaceType;
                    if (kind == NetworkInterfaceType.Tunnel || kind == NetworkInterfaceType.Ppp) continue;
                    bool lan = kind == NetworkInterfaceType.Ethernet || kind == NetworkInterfaceType.Wireless80211 ||
                        kind == NetworkInterfaceType.GigabitEthernet || kind == NetworkInterfaceType.FastEthernetT;
                    var props = card.GetIPProperties();
                    foreach (var item in props.UnicastAddresses)
                    {
                        if (item.Address.AddressFamily != AddressFamily.InterNetwork || item.IPv4Mask == null) continue;
                        byte[] ip = item.Address.GetAddressBytes(), mask = item.IPv4Mask.GetAddressBytes();
                        if (ip[0] == 127 || (ip[0] == 169 && ip[1] == 254) ||
                            (ip[0] == 198 && (ip[1] == 18 || ip[1] == 19))) continue;
                        bool privateIp = ip[0] == 10 || (ip[0] == 172 && ip[1] >= 16 && ip[1] <= 31) ||
                            (ip[0] == 192 && ip[1] == 168);
                        int rank = (lan ? 4 : 0) + (privateIp ? 2 : 0) + (props.GatewayAddresses.Count > 0 ? 1 : 0);
                        if (rank > best) { best = rank; Address = item.Address + ":" + port; }
                        if (!lan || !privateIp || (mask[3] >= 254 && mask[2] == 255)) continue;
                        for (int i = 0; i < 4; i++) ip[i] |= (byte)~mask[i];
                        var dest = new IPAddress(ip);
                        if (!broadcasts.Contains(dest)) broadcasts.Add(dest);
                    }
                }
            }
            catch (Exception) { /* A missing adapter must not disable manual IP lookup. */ }
            if (broadcasts.Count == 0) broadcasts.Add(IPAddress.Broadcast);
        }

        void Bind()
        {
            try
            {
                socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                socket.ExclusiveAddressUse = true;
                socket.EnableBroadcast = true;
                socket.Blocking = false;
                socket.Bind(new IPEndPoint(IPAddress.Any, port));
                Error = null;
            }
            catch (SocketException e)
            {
                Error = L.ListenError + " UDP " + port + " (" + e.ErrorCode + ")";
                Dispose();
            }
        }

        public static IPEndPoint Parse(string input)
        {
            string[] parts = (input ?? "").Trim().Split(':');
            int p = Port;
            if (parts.Length > 2 || (parts.Length == 2 && (!int.TryParse(parts[1], out p) || p < 1 || p > 65535))) return null;
            string[] segments = parts[0].Split('.');
            if (segments.Length != 4) return null;
            var bytes = new byte[4];
            for (int i = 0; i < 4; i++)
                if (!byte.TryParse(segments[i], out bytes[i])) return null;
            if (bytes[0] == 0 || bytes[0] >= 224) return null;
            return new IPEndPoint(new IPAddress(bytes), p);
        }

        public void Dispose() { socket?.Close(); socket = null; }

        public void Broadcast(byte[] bytes, int count)
        {
            RefreshAddresses();
            foreach (var ip in broadcasts) Send(new IPEndPoint(ip, Port), bytes, count);
        }

        public void Send(IPEndPoint to, byte[] bytes, int count)
        {
            if (socket == null || count > buffer.Length) return;
            try { socket.SendTo(bytes, count, SocketFlags.None, to); }
            catch (SocketException) { /* The unacknowledged message will be retried. */ }
        }

        public void Pump(double now, System.Action<IPEndPoint, byte[], int> receive)
        {
            if (socket == null && now >= nextBind) { nextBind = now + 5; Bind(); }
            if (socket == null) return;
            EndPoint ep = new IPEndPoint(IPAddress.Any, 0);
            for (int n = 0; n < 192; n++)
            {
                int size;
                try
                {
                    if (!socket.Poll(0, SelectMode.SelectRead)) break;
                    size = socket.ReceiveFrom(buffer, ref ep);
                }
                catch (SocketException) { break; }
                receive((IPEndPoint)ep, buffer, size);
            }
        }
    }
}
