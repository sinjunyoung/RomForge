using Common.Localization;
using Common.Models;
using Common.Services;
using PS3.Core.Models;
using System.Globalization;

namespace PS3.Core.Services;

public static class Ps3IsoBuilder
{
    public const string GameFolderName = "PS3_GAME";
    public const string ParamSfoName = "PARAM.SFO";
    public const string DiscSfbName = "PS3_DISC.SFB";

    private const int CopyChunkSize = 1024 * 1024;
    private const int SystemAreaSectors = 16;
    private const int PrimaryDescriptorSector = 16;
    private const int VolumeDateOffset = 813;
    private const int VolumeDateLength = 14;
    private const string TitleIdKey = "TITLE_ID";
    private const string IsoFormatName = "PS3 ISO";

    public static bool LooksLikeGameFolder(string folder) => File.Exists(Path.Combine(folder, DiscSfbName)) && File.Exists(Path.Combine(folder, GameFolderName, ParamSfoName));

    public static long CountBytes(string folder, CancellationToken ct) => Ps3IsoTreeScanner.CountBytes(Ps3IsoTreeScanner.Scan(folder, ct));

    public static void Build(string folder, string isoPath, IReadOnlyList<string> patchPaths, Action<long>? onProgress, IProgress<ProgressInfo>? progress, Action<string, LogLevel>? log, CancellationToken ct) => Build(folder, isoPath, patchPaths, onProgress, progress, log, Ps3IsoLayoutPlanner.MaxPartLength, ct);

    public static void Build(string folder, string isoPath, IReadOnlyList<string> patchPaths, Action<long>? onProgress, IProgress<ProgressInfo>? progress, Action<string, LogLevel>? log, uint maxPartLength, CancellationToken ct)
    {
        string sfoPath = Path.Combine(folder, GameFolderName, ParamSfoName);

        if (!File.Exists(sfoPath))
            throw new InvalidDataException(Loc.S.ErrPs3IsoNotGameFolder(folder));

        string titleId = Ps3Sfo.ReadString(File.ReadAllBytes(sfoPath), TitleIdKey) ?? string.Empty;
        var root = Ps3IsoTreeScanner.Scan(folder, ct);

        Write(root, titleId, null, DateTime.UtcNow, new Ps3IsoFolderSource(), isoPath, patchPaths, onProgress, progress, log, maxPartLength, ct);
    }

    public static void BuildFromIso(string sourceIsoPath, string isoPath, IReadOnlyList<string> patchPaths, Action<long>? onProgress, IProgress<ProgressInfo>? progress, Action<string, LogLevel>? log, CancellationToken ct) => BuildFromIso(sourceIsoPath, isoPath, patchPaths, onProgress, progress, log, Ps3IsoLayoutPlanner.MaxPartLength, ct);

    public static void BuildFromIso(string sourceIsoPath, string isoPath, IReadOnlyList<string> patchPaths, Action<long>? onProgress, IProgress<ProgressInfo>? progress, Action<string, LogLevel>? log, uint maxPartLength, CancellationToken ct)
    {
        using var reader = IsoReader.Open(new FileStream(sourceIsoPath, FileMode.Open, FileAccess.Read, FileShare.Read, CopyChunkSize, FileOptions.RandomAccess), IsoFormatName, true);
        var root = Ps3IsoTreeScanner.ScanImage(reader, ct);
        var systemArea = reader.ReadSectors(0, SystemAreaSectors);
        string titleId = Ps3IsoHeaderWriter.IsUsableSystemArea(systemArea) ? string.Empty : ReadTitleId(reader);

        Write(root, titleId, systemArea, ReadVolumeCreation(reader), new Ps3IsoImageSource(reader), isoPath, patchPaths, onProgress, progress, log, maxPartLength, ct);
    }


    private static void Write(Ps3IsoNode root, string titleId, byte[]? systemArea, DateTime creationUtc, IPs3IsoSource source, string isoPath, IReadOnlyList<string> patchPaths, Action<long>? onProgress, IProgress<ProgressInfo>? progress, Action<string, LogLevel>? log, uint maxPartLength, CancellationToken ct)
    {
        using var patcher = Ps3IsoPatchSession.Apply(root, source, patchPaths, Path.GetDirectoryName(Path.GetFullPath(isoPath))!, progress, log, ct);
        var layout = Ps3IsoLayoutPlanner.Plan(root, maxPartLength);
        var header = Ps3IsoHeaderWriter.Write(layout, titleId, systemArea, creationUtc);
        bool completed = false;

        try
        {
            using (var output = new FileStream(isoPath, FileMode.Create, FileAccess.Write, FileShare.None, CopyChunkSize))
            {
                output.Write(header);

                foreach (var file in layout.Files)
                {
                    ct.ThrowIfCancellationRequested();
                    WriteFile(output, file, source, onProgress, ct);
                }

                output.SetLength(layout.TotalSectors * Ps3IsoRecords.SectorSize);
            }

            completed = true;
        }
        finally
        {
            if (!completed)
                TryDelete(isoPath);
        }
    }

    private static void WriteFile(FileStream output, Ps3IsoNode file, IPs3IsoSource source, Action<long>? onProgress, CancellationToken ct)
    {
        long start = file.Parts[0].Lba * Ps3IsoRecords.SectorSize;

        if (output.Position != start)
            throw new InvalidOperationException(file.Name);

        if (file.OpenReplacement is { } open)
        {
            using var replacement = open();

            Ps3IsoStreamCopier.Copy(replacement, file.Size, output, onProgress, file.Name, ct);
        }
        else
            source.Copy(file, output, onProgress, ct);

        if (output.Position - start != file.Size)
            throw new EndOfStreamException(file.Name);

        long padding = (Ps3IsoRecords.SectorSize - file.Size % Ps3IsoRecords.SectorSize) % Ps3IsoRecords.SectorSize;

        if (padding > 0)
            output.Write(new byte[padding]);
    }

    private static string ReadTitleId(IsoReader reader)
    {
        string path = GameFolderName + "/" + ParamSfoName;
        var entry = reader.Entries.FirstOrDefault(e => e.Path.Equals(path, StringComparison.OrdinalIgnoreCase));

        if (entry is null)
            return string.Empty;

        using var memory = new MemoryStream();

        reader.CopyTo(entry, memory, null);

        return Ps3Sfo.ReadString(memory.ToArray(), TitleIdKey) ?? string.Empty;
    }

    private static DateTime ReadVolumeCreation(IsoReader reader)
    {
        var sector = reader.ReadSectors(PrimaryDescriptorSector, 1);

        if (sector.Length < VolumeDateOffset + VolumeDateLength)
            return DateTime.UtcNow;

        string text = System.Text.Encoding.ASCII.GetString(sector, VolumeDateOffset, VolumeDateLength);

        return DateTime.TryParseExact(text, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed) ? parsed : DateTime.UtcNow;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch { }
    }
}