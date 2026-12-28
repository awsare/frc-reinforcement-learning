using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Relay;
using Unity.Networking.Transport.Utilities;

namespace FrcRl.Online
{
    /// <summary>The real thing: UDP through Unity Transport, straight to an address or through Unity Relay.</summary>
    public class TransportLink : ILink
    {
        // Loading a match freezes the game for a few seconds, so silence has to last a while before it means anything.
        const int GiveUpAfter = 20000, ConnectTries = 10;

        readonly Dictionary<int, NetworkConnection> peers = new Dictionary<int, NetworkConnection>();
        readonly Dictionary<int, Queue<byte[]>> waiting = new Dictionary<int, Queue<byte[]>>();
        readonly byte[] inbox = new byte[Packet.Largest];
        readonly bool hosting;
        NetworkDriver driver;
        NetworkPipeline reliablePipe;
        int lastPeer;

        public event Action<int> Joined;
        public event Action<int> Left;
        public event Action<int, ArraySegment<byte>> Received;

        /// <summary>The port this computer listens on, when hosting without a relay.</summary>
        public ushort Port { get; private set; }

        TransportLink(NetworkSettings settings, bool host)
        {
            hosting = host;
            settings.WithNetworkConfigParameters(connectTimeoutMS: 1000, maxConnectAttempts: ConnectTries, disconnectTimeoutMS: GiveUpAfter);
            settings.WithFragmentationStageParameters(payloadCapacity: Packet.Largest);
            driver = NetworkDriver.Create(settings);
            reliablePipe = driver.CreatePipeline(typeof(FragmentationPipelineStage), typeof(ReliableSequencedPipelineStage));
        }

        public static TransportLink Host(ushort port)
        {
            var link = new TransportLink(new NetworkSettings(Allocator.Temp), true);
            link.Listen(NetworkEndpoint.AnyIpv4.WithPort(port), $"Port {port} is already in use on this computer.");
            link.Port = link.driver.GetLocalEndpoint().Port;
            return link;
        }

        public static TransportLink Host(RelayServerData relay)
        {
            var settings = new NetworkSettings(Allocator.Temp);
            settings.WithRelayParameters(ref relay);
            var link = new TransportLink(settings, true);
            link.Listen(NetworkEndpoint.AnyIpv4, "The connection to the relay could not be opened.");
            return link;
        }

        public static TransportLink Join(NetworkEndpoint address)
        {
            var link = new TransportLink(new NetworkSettings(Allocator.Temp), false);
            link.peers[0] = link.driver.Connect(address);
            return link;
        }

        public static TransportLink Join(RelayServerData relay)
        {
            var settings = new NetworkSettings(Allocator.Temp);
            settings.WithRelayParameters(ref relay);
            var link = new TransportLink(settings, false);
            link.driver.Bind(NetworkEndpoint.AnyIpv4);
            link.peers[0] = link.driver.Connect(relay.Endpoint);
            return link;
        }

        void Listen(NetworkEndpoint on, string problem)
        {
            if (driver.Bind(on) == 0 && driver.Listen() == 0) return;
            driver.Dispose();
            throw new OnlineException(problem);
        }

        public void Poll()
        {
            if (!driver.IsCreated) return;
            driver.ScheduleUpdate().Complete();
            if (hosting)
                for (NetworkConnection c = driver.Accept(); c != default; c = driver.Accept())
                {
                    peers[++lastPeer] = c;
                    Joined?.Invoke(lastPeer);
                }

            foreach (int peer in new List<int>(peers.Keys))
            {
                NetworkEvent.Type what;
                while (driver.IsCreated && peers.TryGetValue(peer, out NetworkConnection c) && (what = driver.PopEventForConnection(c, out DataStreamReader reader)) != NetworkEvent.Type.Empty)
                {
                    if (what == NetworkEvent.Type.Connect) Joined?.Invoke(peer);
                    else if (what == NetworkEvent.Type.Disconnect) Forget(peer);
                    else if (what == NetworkEvent.Type.Data && reader.Length <= inbox.Length)
                    {
                        int length = reader.Length;
                        reader.ReadBytes(new Span<byte>(inbox, 0, length));
                        Received?.Invoke(peer, new ArraySegment<byte>(inbox, 0, length));
                    }
                }
                if (!driver.IsCreated) return;
            }
        }

        void Forget(int peer)
        {
            peers.Remove(peer);
            waiting.Remove(peer);
            Left?.Invoke(peer);
        }

        public void Send(int peer, Packet packet, bool reliable)
        {
            if (!peers.TryGetValue(peer, out NetworkConnection c)) return;
            if (!reliable) { TrySend(NetworkPipeline.Null, c, packet.Bytes, packet.Length); return; }
            if (!waiting.TryGetValue(peer, out Queue<byte[]> queue)) waiting[peer] = queue = new Queue<byte[]>();
            // Only so many reliable packets may be on their way at once. The rest wait their turn.
            if (queue.Count == 0 && TrySend(reliablePipe, c, packet.Bytes, packet.Length)) return;
            queue.Enqueue(new ReadOnlySpan<byte>(packet.Bytes, 0, packet.Length).ToArray());
        }

        bool TrySend(NetworkPipeline pipe, NetworkConnection to, byte[] data, int length)
        {
            if (driver.BeginSend(pipe, to, out DataStreamWriter writer, length) != 0) return false;
            for (int i = 0; i < length; i++) writer.WriteByte(data[i]);
            if (writer.HasFailedWrites) { driver.AbortSend(writer); return false; }
            return driver.EndSend(writer) >= 0;
        }

        public void Flush()
        {
            if (!driver.IsCreated) return;
            foreach (var (peer, queue) in waiting)
                while (queue.Count > 0 && peers.TryGetValue(peer, out NetworkConnection c) && TrySend(reliablePipe, c, queue.Peek(), queue.Peek().Length)) queue.Dequeue();
            driver.ScheduleFlushSend().Complete();
        }

        public void Drop(int peer)
        {
            if (!peers.TryGetValue(peer, out NetworkConnection c)) return;
            driver.Disconnect(c);
            Forget(peer);
        }

        public void Dispose()
        {
            if (!driver.IsCreated) return;
            foreach (NetworkConnection c in peers.Values) driver.Disconnect(c);
            driver.ScheduleUpdate().Complete(); // lets the goodbyes out
            driver.Dispose();
            peers.Clear();
        }
    }
}
