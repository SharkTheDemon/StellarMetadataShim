using System;
using System.Collections.Generic;
using System.Text;

namespace StellarMetadataShim;

public interface IMemory
{
    IEnumerable<(long Address, long Size)> Regions();
    bool Read(long address, byte[] buffer, int count);
}

public static class Metadata
{
    private const uint Magic = 0xFAB11BAF;
    private const int MaxSize = 512 * 1024 * 1024;
    private const int Chunk = 1024 * 1024;

    public static byte[]? Find(IMemory memory)
    {
        var buffer = new byte[Chunk];
        foreach (var (start, size) in memory.Regions())
        {
            for (long done = 0; done < size; done += Chunk)
            {
                var count = (int)Math.Min(Chunk, size - done);
                if (!memory.Read(start + done, buffer, count)) continue;
                for (var i = 0; i + 4 <= count; i += 4)
                {
                    if (BitConverter.ToUInt32(buffer, i) != Magic) continue;
                    var blob = TryCopy(memory, start + done + i);
                    if (blob != null) return blob;
                }
            }
        }
        return null;
    }

    // Header: magic, version, then (offset, size) int pairs. The first offset is the header length.
    private static byte[]? TryCopy(IMemory memory, long address)
    {
        var head = new byte[16];
        if (!memory.Read(address, head, head.Length)) return null;
        var version = BitConverter.ToInt32(head, 4);
        var headerSize = BitConverter.ToInt32(head, 8);
        if (version < 24 || version > 31 || headerSize < 0x80 || headerSize > 0x200 || headerSize % 4 != 0) return null;

        var header = new byte[headerSize];
        if (!memory.Read(address, header, headerSize)) return null;
        long total = headerSize;
        for (var i = 8; i + 8 <= headerSize; i += 8)
        {
            long offset = BitConverter.ToInt32(header, i);
            long length = BitConverter.ToInt32(header, i + 4);
            if (offset < 0 || length < 0 || offset + length > MaxSize) return null;
            total = Math.Max(total, offset + length);
        }
        if (total <= headerSize) return null;

        var blob = new byte[total];
        if (!memory.Read(address, blob, blob.Length)) return null;
        // Every real metadata file names the core library in its string table; rejects false hits.
        return blob.AsSpan().IndexOf(Encoding.ASCII.GetBytes("mscorlib")) >= 0 ? blob : null;
    }
}
