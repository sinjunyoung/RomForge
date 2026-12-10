using PS3.Core.Models;

namespace PS3.Core.Services;

public static class Ps3IsoNodeContent
{
    public static Func<Stream> OpenerOf(Ps3IsoNode node, IPs3IsoSource source) => node.OpenReplacement ?? (() => source.OpenRead(node));

    public static byte[] ReadAll(Ps3IsoNode node, IPs3IsoSource source, CancellationToken ct)
    {
        if (node.OpenReplacement is not { } open)
            return source.ReadAll(node, ct);

        using var stream = open();
        using var memory = new MemoryStream(checked((int)node.Size));

        Ps3IsoStreamCopier.Copy(stream, node.Size, memory, null, node.Name, ct);

        return memory.ToArray();
    }
}