using PS3.Core.Models;

namespace PS3.Core.Services;

public static class Ps3IsoLayoutPlanner
{
    public const uint MaxPartLength = 0xFFFFF800;

    private const int FirstTableLba = 20;
    private const int MinDirectoryLba = 32;
    private const int PathTableFixedLength = 8;

    public static Ps3IsoLayout Plan(Ps3IsoNode root, uint maxPartLength = MaxPartLength)
    {
        var primaryDirectories = OrderDirectories(root, false);
        var jolietDirectories = OrderDirectories(root, true);

        for (int i = 0; i < primaryDirectories.Count; i++)
            primaryDirectories[i].PrimaryNumber = i + 1;

        for (int i = 0; i < jolietDirectories.Count; i++)
            jolietDirectories[i].JolietNumber = i + 1;

        int primaryTableSize = PathTableSize(primaryDirectories, false);
        int jolietTableSize = PathTableSize(jolietDirectories, true);

        long primaryL = FirstTableLba;
        long primaryM = primaryL + SectorsOf(primaryTableSize);
        long jolietL = primaryM + SectorsOf(primaryTableSize);
        long jolietM = jolietL + SectorsOf(jolietTableSize);
        long next = Math.Max(MinDirectoryLba, jolietM + SectorsOf(jolietTableSize));

        next = AssignDirectories(primaryDirectories, false, maxPartLength, next);
        next = AssignDirectories(jolietDirectories, true, maxPartLength, next);

        long dataStart = next;
        var files = new List<Ps3IsoNode>();

        AssignFiles(root, maxPartLength, ref next, files);

        return new Ps3IsoLayout(root, primaryDirectories, jolietDirectories, files, primaryTableSize, jolietTableSize, primaryL, primaryM, jolietL, jolietM, dataStart, next);
    }

    private static long SectorsOf(long bytes) => (bytes + Ps3IsoRecords.SectorSize - 1) / Ps3IsoRecords.SectorSize;

    private static List<Ps3IsoNode> OrderDirectories(Ps3IsoNode root, bool joliet)
    {
        var list = new List<Ps3IsoNode> { root };

        for (int i = 0; i < list.Count; i++)
            list.AddRange(Ps3IsoRecords.Ordered(list[i], joliet).Where(c => c.IsDirectory));

        return list;
    }

    private static int PathTableSize(IReadOnlyList<Ps3IsoNode> directories, bool joliet)
    {
        int size = 0;

        for (int i = 0; i < directories.Count; i++)
        {
            int idLength = i == 0 ? 1 : directories[i].IdOf(joliet).Length;

            size += PathTableFixedLength + idLength + (idLength & 1);
        }

        return size;
    }

    private static long AssignDirectories(IReadOnlyList<Ps3IsoNode> directories, bool joliet, uint maxPartLength, long next)
    {
        foreach (var directory in directories)
        {
            int sectors = MeasureDirectory(directory, joliet, maxPartLength);

            if (joliet)
            {
                directory.JolietLba = next;
                directory.JolietSectors = sectors;
            }
            else
            {
                directory.PrimaryLba = next;
                directory.PrimarySectors = sectors;
            }

            next += sectors;
        }

        return next;
    }

    private static int MeasureDirectory(Ps3IsoNode directory, bool joliet, uint maxPartLength)
    {
        int position = Ps3IsoRecords.DotRecordLength * 2;

        foreach (var child in Ps3IsoRecords.Ordered(directory, joliet))
        {
            int length = Ps3IsoRecords.RecordLength(child.IdOf(joliet).Length);
            int records = Ps3IsoRecords.RecordsOf(child, maxPartLength);

            for (int i = 0; i < records; i++)
            {
                position = Ps3IsoRecords.Fit(position, length);
                position += length;
            }
        }

        return (position + Ps3IsoRecords.SectorSize - 1) / Ps3IsoRecords.SectorSize;
    }

    private static void AssignFiles(Ps3IsoNode directory, uint maxPartLength, ref long next, List<Ps3IsoNode> files)
    {
        var ordered = Ps3IsoRecords.Ordered(directory, false);

        foreach (var file in ordered.Where(c => !c.IsDirectory))
        {
            long remaining = file.Size;

            do
            {
                uint length = (uint)Math.Min(remaining, maxPartLength);

                file.Parts.Add(new Ps3IsoPart(next, length));
                next += (length + Ps3IsoRecords.SectorSize - 1) / Ps3IsoRecords.SectorSize;
                remaining -= length;
            }
            while (remaining > 0);

            files.Add(file);
        }

        foreach (var subDirectory in ordered.Where(c => c.IsDirectory))
            AssignFiles(subDirectory, maxPartLength, ref next, files);
    }
}