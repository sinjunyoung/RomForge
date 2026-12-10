using Common.Localization;
using Common.Services;
using PS3.Core.Models;
using System.Text;

namespace PS3.Core.Services;

public static class Ps3IsoTreeScanner
{
    private const string UpdateFolderName = "PS3_UPDATE";

    public static Ps3IsoNode Scan(string folder, CancellationToken ct)
    {
        var root = new Ps3IsoNode(string.Empty, folder, true, 0, Directory.GetLastWriteTimeUtc(folder), null);
        Fill(root, ct);
        return root;
    }

    public static Ps3IsoNode ScanImage(IsoReader reader, CancellationToken ct)
    {
        var root = new Ps3IsoNode(string.Empty, string.Empty, true, 0, reader.RootModified, null);
        var nodes = new Dictionary<string, Ps3IsoNode>(StringComparer.Ordinal) { [string.Empty] = root };
        var dates = new Dictionary<string, DateTime>(StringComparer.Ordinal);

        foreach (var directory in reader.Directories)
            dates[directory.Path] = directory.Modified;

        foreach (var directory in reader.Directories)
        {
            ct.ThrowIfCancellationRequested();
            EnsureDirectory(directory.Path, nodes, dates, root);
        }

        foreach (var entry in reader.Entries)
        {
            ct.ThrowIfCancellationRequested();

            int slash = entry.Path.LastIndexOf('/');
            var parent = EnsureDirectory(slash < 0 ? string.Empty : entry.Path[..slash], nodes, dates, root);

            if (IsUpdateFolder(parent))
                continue;

            AddNode(parent, new Ps3IsoNode(entry.Path[(slash + 1)..], entry.Path, false, entry.Size, entry.Modified, parent) { SourceEntry = entry });
        }

        return root;
    }

    public static Ps3IsoNode AddChild(Ps3IsoNode parent, string name, bool isDirectory, string sourcePath, long size, DateTime modified)
    {
        var node = new Ps3IsoNode(name, sourcePath, isDirectory, size, modified, parent);
        AddNode(parent, node);
        return node;
    }

    public static long CountBytes(Ps3IsoNode node) => node.IsDirectory ? node.Children.Sum(CountBytes) : node.Size;

    private static Ps3IsoNode EnsureDirectory(string path, Dictionary<string, Ps3IsoNode> nodes, Dictionary<string, DateTime> dates, Ps3IsoNode root)
    {
        if (nodes.TryGetValue(path, out var existing))
            return existing;

        int slash = path.LastIndexOf('/');
        var parent = EnsureDirectory(slash < 0 ? string.Empty : path[..slash], nodes, dates, root);
        var node = new Ps3IsoNode(path[(slash + 1)..], path, true, 0, dates.TryGetValue(path, out var modified) ? modified : root.Modified, parent);

        AddNode(parent, node);

        nodes[path] = node;

        return node;
    }

    private static void Fill(Ps3IsoNode directory, CancellationToken ct)
    {
        foreach (var info in new DirectoryInfo(directory.SourcePath).EnumerateFileSystemInfos())
        {
            ct.ThrowIfCancellationRequested();

            if (info is DirectoryInfo subDirectory)
            {
                var node = new Ps3IsoNode(subDirectory.Name, subDirectory.FullName, true, 0, subDirectory.LastWriteTimeUtc, directory);

                AddNode(directory, node);
                Fill(node, ct);
            }
            else if (info is FileInfo file && !IsUpdateFolder(directory))
                AddNode(directory, new Ps3IsoNode(file.Name, file.FullName, false, file.Length, file.LastWriteTimeUtc, directory));
        }
    }

    private static bool IsUpdateFolder(Ps3IsoNode directory) => directory.Name.Equals(UpdateFolderName, StringComparison.OrdinalIgnoreCase);

    private static void AddNode(Ps3IsoNode parent, Ps3IsoNode node)
    {
        node.PrimaryId = BuildPrimaryId(node);
        node.JolietId = BuildJolietId(node);

        if (Ps3IsoRecords.RecordLength(node.PrimaryId.Length) > Ps3IsoRecords.MaxRecordLength || Ps3IsoRecords.RecordLength(node.JolietId.Length) > Ps3IsoRecords.MaxRecordLength)
            throw new InvalidDataException(Loc.S.ErrPs3IsoNameTooLong(node.Name));

        parent.Children.Add(node);
    }

    private static byte[] BuildPrimaryId(Ps3IsoNode node)
    {
        var builder = new StringBuilder(node.Name.Length + 2);

        foreach (char c in node.Name)
            builder.Append(c < 0x80 ? char.ToUpperInvariant(c) : '_');

        if (!node.IsDirectory)
            builder.Append(";1");

        return Encoding.ASCII.GetBytes(builder.ToString());
    }

    private static byte[] BuildJolietId(Ps3IsoNode node) => Encoding.BigEndianUnicode.GetBytes(node.IsDirectory ? node.Name : node.Name + ";1");
}