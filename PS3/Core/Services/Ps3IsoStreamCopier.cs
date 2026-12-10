namespace PS3.Core.Services;

public static class Ps3IsoStreamCopier
{
    private const int CopyChunkSize = 1024 * 1024;

    public static void Copy(Stream source, long length, Stream output, Action<long>? onProgress, string name, CancellationToken ct)
    {
        var buffer = new byte[CopyChunkSize];
        long remaining = length;

        while (remaining > 0)
        {
            ct.ThrowIfCancellationRequested();

            int read = source.Read(buffer, 0, (int)Math.Min(CopyChunkSize, remaining));

            if (read <= 0)
                throw new EndOfStreamException(name);

            output.Write(buffer, 0, read);

            remaining -= read;

            onProgress?.Invoke(read);
        }
    }
}