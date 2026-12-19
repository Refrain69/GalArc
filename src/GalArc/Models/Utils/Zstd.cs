using System.IO;
using System.IO.Compression;

namespace GalArc.Models.Utils;

internal static class Zstd
{
    public static byte[] Decompress(byte[] data)
    {
        using MemoryStream input = new(data);
        using MemoryStream output = new();
        using (ZstandardStream dec = new(input, CompressionMode.Decompress))
        {
            dec.CopyTo(output);
        }
        return output.ToArray();
    }

    public static byte[] Compress(byte[] data)
    {
        using MemoryStream output = new();
        using (
            ZstandardStream enc = new(output, new ZstandardCompressionOptions(), leaveOpen: true)
        )
        {
            enc.Write(data);
        }
        return output.ToArray();
    }
}
