using Common.Localization;
using System.Text;
using WiiGC.Core.Models.Wii;

namespace WiiGC.Core.Services.Wii;

public static class IsoUnpacker
{
    private const int CopyChunkSize = 0x100000;

    public static int Unpack(string inputPath, string outputFolder, Action<double>? progress = null, CancellationToken ct = default)
    {
        using var input = RvzInputSource.Open(inputPath);

        var target = WiiDiscLayout.FindTarget(input);

        using var reader = new PartitionReader(input, target);

        var layout = WiiDiscLayout.Read(input, reader, target);
        string root = Path.GetFullPath(outputFolder);
        string sysFolder = Path.Combine(root, FolderLayout.Sys);
        string metaFolder = Path.Combine(root, FolderLayout.Meta);
        string filesFolder = Path.Combine(root, FolderLayout.Files);
        var files = layout.Files;
        var reporter = new ProgressReporter(files.Sum(f => f.Size) + layout.DolSize, progress);
        byte[] buffer = new byte[CopyChunkSize];
        bool rootExisted = Directory.Exists(root);
        bool completed = false;

        try
        {
            Directory.CreateDirectory(sysFolder);
            Directory.CreateDirectory(metaFolder);
            File.Delete(FolderInfo.GetPath(root));
            Directory.CreateDirectory(filesFolder);
            File.WriteAllBytes(Path.Combine(sysFolder, FolderLayout.Boot), layout.Boot);
            File.WriteAllBytes(Path.Combine(sysFolder, FolderLayout.Bi2), layout.Bi2);
            File.WriteAllBytes(Path.Combine(sysFolder, FolderLayout.Apploader), layout.Apploader);
            CopyRange(reader, layout.DolOffset, layout.DolSize, Path.Combine(sysFolder, FolderLayout.Dol), buffer, reporter, ct);
            File.WriteAllBytes(Path.Combine(metaFolder, FolderLayout.Disc), layout.Disc);
            File.WriteAllBytes(Path.Combine(metaFolder, FolderLayout.Partition), layout.Partition);
            File.WriteAllBytes(Path.Combine(metaFolder, FolderLayout.Tmd), layout.Tmd);
            File.WriteAllBytes(Path.Combine(metaFolder, FolderLayout.Cert), layout.Cert);

            string boundary = Path.GetFullPath(filesFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

            foreach (var file in files)
            {
                ct.ThrowIfCancellationRequested();

                string destination = Path.GetFullPath(Path.Combine(filesFolder, file.Path.TrimStart('/').Replace('/', Path.DirectorySeparatorChar)));

                if (!destination.StartsWith(boundary, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(Loc.S.ErrUnsafePathInDisc(file.Path));

                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                CopyRange(reader, file.Offset, file.Size, destination, buffer, reporter, ct);
            }

            string gameId = Encoding.ASCII.GetString(layout.Boot, 0, 6);
            string title = Encoding.ASCII.GetString(layout.Boot, 0x20, 0x40).TrimEnd('\0').Trim();

            new FolderInfo(FolderInfo.CurrentVersion, target.ContainerOffset, input.Length, gameId, title).Write(root);

            completed = true;

            return files.Count;
        }
        finally
        {
            if (!completed)
                DeleteOutput(root, rootExisted, sysFolder, metaFolder, filesFolder);
        }
    }

    private static void DeleteOutput(string root, bool rootExisted, params string[] folders)
    {
        foreach (string folder in folders)
        {
            try
            {
                if (Directory.Exists(folder))
                    Directory.Delete(folder, true);
            }
            catch { }
        }

        try
        {
            if (!rootExisted && Directory.Exists(root) && !Directory.EnumerateFileSystemEntries(root).Any())
                Directory.Delete(root);
        }
        catch { }
    }

    private static void CopyRange(PartitionReader reader, long offset, long size, string destination, byte[] buffer, ProgressReporter reporter, CancellationToken ct)
    {
        using var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, CopyChunkSize);
        long remaining = size;

        while (remaining > 0)
        {
            ct.ThrowIfCancellationRequested();

            int count = (int)Math.Min(buffer.Length, remaining);
            var span = buffer.AsSpan(0, count);

            reader.Read(offset, span);
            output.Write(span);

            offset += count;
            remaining -= count;

            reporter.Add(count);
        }
    }
}