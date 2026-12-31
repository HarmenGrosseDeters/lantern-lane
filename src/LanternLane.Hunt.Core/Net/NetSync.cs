using System.Text;

namespace LanternLane.Hunt.Core;

/// <summary>
/// One walk over a set of values that both writes and reads them, so that the two directions cannot drift apart:
/// <c>Time = s.D(Time)</c> sends Time when writing and replaces it when reading. Everything read comes from the network,
/// so lengths are capped, numbers must be finite and indexes in range; anything else throws <see cref="InvalidDataException"/>.
/// </summary>
public sealed class NetSync
{
    private readonly BinaryWriter? w;
    private readonly BinaryReader? r;

    public NetSync(BinaryWriter writer) => w = writer;
    public NetSync(BinaryReader reader) => r = reader;

    public bool Reading => r != null;

    public bool B(bool v)
    {
        if (w != null) { w.Write(v); return v; }
        return r!.ReadBoolean();
    }

    public int I(int v)
    {
        if (w != null) { w.Write(v); return v; }
        return r!.ReadInt32();
    }

    public uint U(uint v)
    {
        if (w != null) { w.Write(v); return v; }
        return r!.ReadUInt32();
    }

    public double D(double v)
    {
        if (w != null) { w.Write(v); return v; }
        double x = r!.ReadDouble();
        if (!double.IsFinite(x) || Math.Abs(x) > 1e9) throw new InvalidDataException("number out of range");
        return x;
    }

    /// <summary>A whole number from <paramref name="min"/> to <paramref name="max"/>, both included.</summary>
    public int Range(int v, int min, int max)
    {
        v = I(v);
        if (v < min || v > max) throw new InvalidDataException($"value {v} not in {min}..{max}");
        return v;
    }

    public T E<T>(T v) where T : struct, Enum
    {
        var x = (T)Enum.ToObject(typeof(T), Range(Convert.ToInt32(v), 0, 255));
        if (!Enum.IsDefined(x)) throw new InvalidDataException("unknown " + typeof(T).Name);
        return x;
    }

    public string S(string v, int maxBytes = 600)
    {
        if (w != null)
        {
            var bytes = Encoding.UTF8.GetBytes(v);
            int n = Math.Min(bytes.Length, maxBytes);
            w.Write((ushort)n);
            w.Write(bytes, 0, n);
            return v;
        }
        int len = r!.ReadUInt16();
        if (len > maxBytes) throw new InvalidDataException("text too long");
        var data = r.ReadBytes(len);
        if (data.Length != len) throw new EndOfStreamException();
        return Encoding.UTF8.GetString(data);
    }
}
