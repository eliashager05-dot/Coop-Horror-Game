using System;
using System.IO;
using System.Text;

namespace Nachtwache.Core.Net
{
    /// <summary>Compact binary writer for network messages.</summary>
    public sealed class PacketWriter
    {
        private readonly MemoryStream _ms;
        private readonly BinaryWriter _w;

        public PacketWriter(int capacity = 256)
        {
            _ms = new MemoryStream(capacity);
            _w = new BinaryWriter(_ms, Encoding.UTF8);
        }

        public void Byte(byte v) => _w.Write(v);
        public void Bool(bool v) => _w.Write(v);
        public void Int(int v) => _w.Write(v);
        public void UInt(uint v) => _w.Write(v);
        public void Float(float v) => _w.Write(v);
        public void Double(double v) => _w.Write(v);

        /// <summary>Nullable string.</summary>
        public void Str(string v)
        {
            _w.Write(v != null);
            if (v != null) _w.Write(v);
        }

        public void Count(int n) => _w.Write((ushort)n);

        /// <summary>Byte blob with a 16-bit length (null is written as empty).</summary>
        public void Bytes(byte[] v)
        {
            int n = v?.Length ?? 0;
            _w.Write((ushort)n);
            if (n > 0) _w.Write(v);
        }

        public byte[] ToArray()
        {
            _w.Flush();
            return _ms.ToArray();
        }
    }

    /// <summary>Binary reader with sanity limits (malformed packets throw and are dropped).</summary>
    public sealed class PacketReader
    {
        public const int MaxListLength = 4096;
        public const int MaxStringLength = 4000;
        private readonly BinaryReader _r;

        public PacketReader(byte[] data)
        {
            _r = new BinaryReader(new MemoryStream(data, false), Encoding.UTF8);
        }

        public byte Byte() => _r.ReadByte();
        public bool Bool() => _r.ReadBoolean();
        public int Int() => _r.ReadInt32();
        public uint UInt() => _r.ReadUInt32();
        public double Double() => _r.ReadDouble();

        public float Float()
        {
            float v = _r.ReadSingle();
            if (float.IsNaN(v) || float.IsInfinity(v)) throw new InvalidDataException("non-finite float");
            return v;
        }

        public string Str()
        {
            if (!_r.ReadBoolean()) return null;
            string s = _r.ReadString();
            if (s.Length > MaxStringLength) throw new InvalidDataException("string too long");
            return s;
        }

        public const int MaxBytesLength = 2048;

        public byte[] Bytes()
        {
            int n = _r.ReadUInt16();
            if (n > MaxBytesLength) throw new InvalidDataException("blob too long");
            var b = _r.ReadBytes(n);
            if (b.Length != n) throw new EndOfStreamException();
            return b;
        }

        public int Count()
        {
            int n = _r.ReadUInt16();
            if (n > MaxListLength) throw new InvalidDataException("list too long");
            return n;
        }
    }
}
