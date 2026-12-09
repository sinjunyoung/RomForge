namespace PS3.Core.IO;

public interface IPs3PkgKeystream : IDisposable
{
    void Generate(long firstBlock, int blockCount, Memory<byte> destination);
}
