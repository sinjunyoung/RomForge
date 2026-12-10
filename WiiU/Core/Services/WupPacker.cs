using System.Security.Cryptography;
using Common.Localization;
using WiiU.Core.Models;
using WiiU.Core.Wup;

namespace WiiU.Core.Services;

public static class WupPacker
{
    private const string AppXmlPath = "code/app.xml";
    private const string TmdFileName = "title.tmd";
    private const string TicketFileName = "title.tik";
    private const string CertFileName = "title.cert";
    private const int TitleKeySize = 16;

    public static void Pack(string outputFolder, ulong titleId, ushort titleVersion, IReadOnlyList<WupFileEntry> files, Action<ulong, ulong, string>? onProgress = null, CancellationToken ct = default)
    {
        Directory.CreateDirectory(outputFolder);

        WupFstNode root = WupFstTreeBuilder.Build(files, ct);
        WupTitleInfo info = ReadTitleInfo(titleId, titleVersion, files);
        List<WupPackContent> contents = WupContentAssigner.Assign(root, WupContentRule.CreateCommon(info.GroupId, info.ContentOwnerTitleId));
        WupFstLayout layout = WupFstLayout.Build(root, contents);
        byte[] titleKey = RandomNumberGenerator.GetBytes(TitleKeySize);
        var unhashedWriter = new WupUnhashedContentWriter(titleKey);
        var hashedWriter = new WupHashedContentWriter(titleKey);
        var progress = new ByteProgress(files.Sum(f => f.Length), onProgress is null ? null : (done, total, label) => onProgress((ulong)done, (ulong)total, label));

        progress.Advance(0, Loc.S.ProgressPacking);

        foreach (var content in contents)
        {
            if (content.IsFst)
                continue;

            ct.ThrowIfCancellationRequested();

            string label = $"{Loc.S.ProgressPacking} {content.AppFileName}";

            progress.Advance(0, label);
            WriteContent(outputFolder, content, hashedWriter, unhashedWriter, bytes => progress.Advance(bytes, label), ct);
        }

        WriteFst(outputFolder, layout, contents, unhashedWriter, ct);

        File.WriteAllBytes(Path.Combine(outputFolder, TmdFileName), WupTmdBuilder.Build(info, contents));
        File.WriteAllBytes(Path.Combine(outputFolder, TicketFileName), WupTicketBuilder.Build(info.TitleId, titleKey, Constants.WiiUCommonKey));
        File.WriteAllBytes(Path.Combine(outputFolder, CertFileName), WupCertBuilder.Build());

        progress.Complete(Loc.S.StatusDone);
    }

    private static WupTitleInfo ReadTitleInfo(ulong titleId, ushort titleVersion, IReadOnlyList<WupFileEntry> files)
    {
        WupFileEntry? appXml = files.FirstOrDefault(f => string.Equals(WupFstTreeBuilder.NormalizePath(f.RelativePath), AppXmlPath, StringComparison.Ordinal));

        if (appXml is null)
            return WupTitleInfo.Create(titleId, titleVersion, null);

        using Stream stream = appXml.OpenRead();

        return WupTitleInfo.Create(titleId, titleVersion, stream);
    }

    private static void WriteContent(string outputFolder, WupPackContent content, WupHashedContentWriter hashedWriter, WupUnhashedContentWriter unhashedWriter, Action<long> onData, CancellationToken ct)
    {
        using var source = new WupContentStream(content.Files);
        using var output = File.Create(Path.Combine(outputFolder, content.AppFileName));

        if (!content.IsHashed)
        {
            unhashedWriter.Write(source, content.DataSize, content, output, onData, ct);
            return;
        }

        byte[] h3 = hashedWriter.Write(source, content.DataSize, content, output, onData, ct);

        File.WriteAllBytes(Path.Combine(outputFolder, content.H3FileName), h3);
    }

    private static void WriteFst(string outputFolder, WupFstLayout layout, List<WupPackContent> contents, WupUnhashedContentWriter unhashedWriter, CancellationToken ct)
    {
        WupPackContent fstContent = contents[0];
        byte[] fst = WupFstWriter.Build(layout, contents);

        using var source = new MemoryStream(fst, writable: false);
        using var output = File.Create(Path.Combine(outputFolder, fstContent.AppFileName));

        unhashedWriter.Write(source, fst.Length, fstContent, output, null, ct);
    }
}