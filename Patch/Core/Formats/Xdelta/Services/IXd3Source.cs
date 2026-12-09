namespace Patch.Core.Formats.Xdelta.Services;

public interface IXd3Source
{
    long Length { get; }

    ReadOnlySpan<byte> GetSpan(long offset, int length);
}
