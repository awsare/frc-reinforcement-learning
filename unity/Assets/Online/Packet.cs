using System;
using System.Text;
using UnityEngine;

namespace FrcRl.Online
{
    /// <summary>Thrown when bytes from another computer do not make sense.</summary>
    public class BadPacketException : Exception
    {
        public BadPacketException(string why) : base(why) { }
    }

    /// <summary>
    /// Bytes to send or bytes that arrived. Numbers that do not need to be exact are squeezed into two bytes.
    /// Reading past the end throws, so a broken or hostile packet is dropped instead of half used.
    /// </summary>
    public class Packet
    {
        public const int Largest = 4096;

        readonly byte[] bytes = new byte[Largest];
        int at;

        public byte[] Bytes => bytes;
        public int Length { get; private set; }
        public bool AtEnd => at >= Length;

        /// <summary>Starts a new packet to write.</summary>
        public Packet Start(Kind kind)
        {
            at = Length = 0;
            Byte((byte)kind);
            return this;
        }

        /// <summary>Copies in something that arrived, ready to read.</summary>
        public Packet Load(ArraySegment<byte> data)
        {
            if (data.Count > Largest) throw new BadPacketException("too long");
            Buffer.BlockCopy(data.Array, data.Offset, bytes, 0, data.Count);
            at = 0;
            Length = data.Count;
            return this;
        }

        // ---- Writing ----

        public void Byte(int v)
        {
            if (at >= Largest) throw new InvalidOperationException("Packet is full");
            bytes[at++] = (byte)v;
            Length = at;
        }

        public void Bool(bool v) => Byte(v ? 1 : 0);
        public void Short(int v) { Byte(v); Byte(v >> 8); }
        public void Int(int v) { Short(v); Short(v >> 16); }
        public void Float(float v) => Int(BitConverter.SingleToInt32Bits(v));

        /// <summary>A number between plus and minus a limit, in two bytes.</summary>
        public void Small(float v, float limit) => Short(Mathf.RoundToInt(Mathf.Clamp(float.IsNaN(v) ? 0f : v / limit, -1f, 1f) * 32767f));

        /// <summary>The same in one byte, for things nobody looks at closely.</summary>
        public void Tiny(float v, float limit) => Byte((sbyte)Mathf.RoundToInt(Mathf.Clamp(float.IsNaN(v) ? 0f : v / limit, -1f, 1f) * 127f));

        /// <summary>Degrees, any number of turns.</summary>
        public void Angle(float degrees) => Short(Mathf.RoundToInt(Mathf.Repeat(degrees, 360f) / 360f * 65536f));

        public void Vector(Vector3 v, float limit) { Small(v.x, limit); Small(v.y, limit); Small(v.z, limit); }

        public void Text(string words, int most = 200)
        {
            byte[] b = Encoding.UTF8.GetBytes(words ?? "");
            int count = Mathf.Min(b.Length, most);
            while (count > 0 && count < b.Length && (b[count] & 0xC0) == 0x80) count--; // never cut a letter in half
            Byte(count);
            for (int i = 0; i < count; i++) Byte(b[i]);
        }

        // ---- Reading ----

        public int Byte()
        {
            if (at >= Length) throw new BadPacketException("too short");
            return bytes[at++];
        }

        public bool Bool() => Byte() != 0;
        public int Short() => Byte() | Byte() << 8;
        public int Int() => Short() | Short() << 16;

        public float Float()
        {
            float v = BitConverter.Int32BitsToSingle(Int());
            if (float.IsNaN(v) || float.IsInfinity(v)) throw new BadPacketException("not a number");
            return v;
        }

        public float Small(float limit) => (short)Short() / 32767f * limit;
        public float Tiny(float limit) => (sbyte)Byte() / 127f * limit;
        public float Angle() => Short() / 65536f * 360f;

        public Vector3 Vector(float limit)
        {
            float x = Small(limit), y = Small(limit), z = Small(limit);
            return new Vector3(x, y, z);
        }

        public string Text()
        {
            int count = Byte();
            if (at + count > Length) throw new BadPacketException("too short");
            string words = Encoding.UTF8.GetString(bytes, at, count);
            at += count;
            return words;
        }

        /// <summary>A byte that has to be one of an enum's values, or an index below a count.</summary>
        public int Below(int count)
        {
            int v = Byte();
            return v < count ? v : throw new BadPacketException($"{v} should be below {count}");
        }
    }

    /// <summary>What a packet is about. The first byte of each one.</summary>
    public enum Kind : byte
    {
        // From a player to the host.
        Hello, Spot, Loaded, Commands,
        // From the host to players.
        Welcome, Refused, Lobby, Start, Go, Snapshot, Happening, ToLobby, Closing,
    }
}
