using System;
using System.Collections.Generic;

namespace FrcRl.Online
{
    /// <summary>
    /// A pretend network inside one program, with as much delay and loss as wanted. Tests use it to put a host and
    /// players side by side.
    /// </summary>
    public class PracticeLink : ILink
    {
        /// <summary>One-way delay in seconds, how much it varies, and the share of unreliable packets that vanish.</summary>
        public class Conditions
        {
            public float delay, jitter, loss;
            public Func<float> clock;
            public readonly Random random = new Random(7);
        }

        class Letter { public float due; public int from; public byte[] data; public bool joined, left; }

        readonly Conditions conditions;
        readonly List<Letter> mail = new List<Letter>();
        readonly Dictionary<int, (PracticeLink link, int me)> peers = new Dictionary<int, (PracticeLink, int)>();
        float lastReliable;
        int lastPeer;

        public event Action<int> Joined;
        public event Action<int> Left;
        public event Action<int, ArraySegment<byte>> Received;

        public int Sent { get; private set; }
        public long SentBytes { get; private set; }
        public int LongestUnreliable { get; private set; }

        public PracticeLink(Conditions like) => conditions = like;

        /// <summary>A new player's link to this host.</summary>
        public PracticeLink Join()
        {
            var player = new PracticeLink(conditions);
            int id = ++lastPeer;
            peers[id] = (player, 0);
            player.peers[0] = (this, id);
            Post(this, id, null, true, joined: true);
            Post(player, 0, null, true, joined: true);
            return player;
        }

        void Post(PracticeLink to, int from, byte[] data, bool reliable, bool joined = false, bool left = false)
        {
            if (!reliable && conditions.random.NextDouble() < conditions.loss) return;
            float due = conditions.clock() + conditions.delay + conditions.jitter * (float)conditions.random.NextDouble();
            // Reliable packets keep their order, and a lost one holds up the rest for a while.
            if (reliable)
            {
                if (conditions.random.NextDouble() < conditions.loss) due += 2f * conditions.delay + 0.06f;
                due = to.lastReliable = Math.Max(due, to.lastReliable);
            }
            to.mail.Add(new Letter { due = due, from = from, data = data, joined = joined, left = left });
        }

        public void Poll()
        {
            while (true)
            {
                Letter next = null;
                foreach (Letter l in mail) if (l.due <= conditions.clock() && (next == null || l.due < next.due)) next = l;
                if (next == null) return;
                mail.Remove(next);
                if (next.joined) Joined?.Invoke(next.from);
                else if (next.left) { peers.Remove(next.from); Left?.Invoke(next.from); }
                else if (peers.ContainsKey(next.from)) Received?.Invoke(next.from, new ArraySegment<byte>(next.data));
            }
        }

        public void Send(int peer, Packet packet, bool reliable)
        {
            if (!peers.TryGetValue(peer, out var to)) return;
            Sent++;
            SentBytes += packet.Length;
            if (!reliable) LongestUnreliable = Math.Max(LongestUnreliable, packet.Length);
            Post(to.link, to.me, new ArraySegment<byte>(packet.Bytes, 0, packet.Length).ToArray(), reliable);
        }

        public void Flush() { }

        public void Drop(int peer)
        {
            if (!peers.TryGetValue(peer, out var to)) return;
            peers.Remove(peer);
            Post(to.link, to.me, null, true, left: true);
            Left?.Invoke(peer);
        }

        public void Dispose()
        {
            foreach (var (link, me) in peers.Values) Post(link, me, null, true, left: true);
            peers.Clear();
        }
    }
}
