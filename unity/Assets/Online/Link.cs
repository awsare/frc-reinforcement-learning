using System;

namespace FrcRl.Online
{
    /// <summary>
    /// A way to reach other copies of the game. The host sees one peer per player, numbered from 1.
    /// A player only sees the host, as peer 0.
    /// </summary>
    public interface ILink : IDisposable
    {
        /// <summary>A peer can now be talked to.</summary>
        event Action<int> Joined;
        /// <summary>A peer is gone, whoever ended it.</summary>
        event Action<int> Left;
        event Action<int, ArraySegment<byte>> Received;

        /// <summary>Raises the events for everything that happened since the last call.</summary>
        void Poll();

        /// <summary>Reliable packets arrive once and in order. The others may be lost, late or doubled, but never wait.</summary>
        void Send(int peer, Packet packet, bool reliable);

        /// <summary>Sends what is waiting. Called at the end of a frame.</summary>
        void Flush();

        void Drop(int peer);
    }
}
