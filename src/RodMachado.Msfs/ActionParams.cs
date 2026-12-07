using System.Buffers.Binary;
using System.Text;

namespace RodMachado.Msfs;

/// <summary>
/// Packs parameters for SimConnect_ExecuteAction exactly as the SDK documents:
/// values written in order with no padding, booleans as 1 byte, floats as 4 bytes,
/// strings as fixed 256-byte zero-terminated blocks.
/// </summary>
public sealed class ActionParams
{
    public const int StringSize = 256;

    private readonly MemoryStream _buffer = new();

    public ActionParams String(string value)
    {
        var block = new byte[StringSize];
        var bytes = Encoding.UTF8.GetBytes(value);
        if (bytes.Length >= StringSize)
            throw new ArgumentException($"Action string longer than {StringSize - 1} bytes.", nameof(value));
        bytes.CopyTo(block, 0);
        _buffer.Write(block);
        return this;
    }

    public ActionParams Bool(bool value)
    {
        _buffer.WriteByte(value ? (byte)1 : (byte)0);
        return this;
    }

    public ActionParams Float(float value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(bytes, value);
        _buffer.Write(bytes);
        return this;
    }

    public ActionParams Int32(int value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        _buffer.Write(bytes);
        return this;
    }

    /// <summary>A GUID in its native in-memory layout (as the GUID struct in C++).</summary>
    public ActionParams Guid(Guid value)
    {
        _buffer.Write(value.ToByteArray());
        return this;
    }

    public byte[] ToArray() => _buffer.ToArray();
}
