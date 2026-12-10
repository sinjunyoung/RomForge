namespace PS3.Core.Models;

public sealed class Ps3IsoLayout(Ps3IsoNode root, IReadOnlyList<Ps3IsoNode> primaryDirectories, IReadOnlyList<Ps3IsoNode> jolietDirectories, IReadOnlyList<Ps3IsoNode> files, int primaryPathTableSize, int jolietPathTableSize, long primaryLPathLba, long primaryMPathLba, long jolietLPathLba, long jolietMPathLba, long dataStartLba, long totalSectors)
{
    public Ps3IsoNode Root { get; } = root;

    public IReadOnlyList<Ps3IsoNode> PrimaryDirectories { get; } = primaryDirectories;

    public IReadOnlyList<Ps3IsoNode> JolietDirectories { get; } = jolietDirectories;

    public IReadOnlyList<Ps3IsoNode> Files { get; } = files;

    public int PrimaryPathTableSize { get; } = primaryPathTableSize;

    public int JolietPathTableSize { get; } = jolietPathTableSize;

    public long PrimaryLPathLba { get; } = primaryLPathLba;

    public long PrimaryMPathLba { get; } = primaryMPathLba;

    public long JolietLPathLba { get; } = jolietLPathLba;

    public long JolietMPathLba { get; } = jolietMPathLba;

    public long DataStartLba { get; } = dataStartLba;

    public long TotalSectors { get; } = totalSectors;

    public IReadOnlyList<Ps3IsoNode> DirectoriesOf(bool joliet) => joliet ? JolietDirectories : PrimaryDirectories;

    public long PathTableSizeOf(bool joliet) => joliet ? JolietPathTableSize : PrimaryPathTableSize;

    public long LPathLbaOf(bool joliet) => joliet ? JolietLPathLba : PrimaryLPathLba;

    public long MPathLbaOf(bool joliet) => joliet ? JolietMPathLba : PrimaryMPathLba;
}