using PS3.Core.IO;
using PS3.Core.Models;
using System.Buffers;

namespace PS3.Core.Services;

public static class Ps3EdatDecryptor
{
    private const int CopyChunkSize = 1024 * 1024;

    public static void CopyTo(Stream source, Ps3EdatHeader header, byte[] key, Stream destination, Action<long>? onProgress)
    {
        using var plain = new Ps3EdatStream(source, header, key, true);
        var buffer = ArrayPool<byte>.Shared.Rent(CopyChunkSize);

        try
        {
            int read;

            while ((read = plain.Read(buffer, 0, CopyChunkSize)) > 0)
            {
                destination.Write(buffer, 0, read);
                onProgress?.Invoke(read);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}