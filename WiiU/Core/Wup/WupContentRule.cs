using System.Text.RegularExpressions;

namespace WiiU.Core.Wup;

internal sealed record WupContentRule(string Pattern, bool IsHashed, ushort GroupId, ulong OwnerTitleId, ushort EntryFlags, bool OnePerFile)
{
    private const ushort CodeGroupId = 0x0000;
    private const ushort MetaGroupId = 0x0400;
    private const ushort CodeEntryFlags = 0x0000;
    private const ushort MetaEntryFlags = 0x0040;
    private const ushort ContentEntryFlags = 0x0400;

    private readonly Regex _regex = new("^(?:" + Pattern + ")$", RegexOptions.Singleline | RegexOptions.CultureInvariant);

    public bool IsMatch(string rulePath) => _regex.IsMatch(rulePath);

    public WupPackContent CreateContent(ushort index) => new(index, IsHashed, GroupId, OwnerTitleId, EntryFlags, false);

    public static IReadOnlyList<WupContentRule> CreateCommon(ushort contentGroupId, ulong contentOwnerTitleId) =>
    [
        Code("/code/app.xml"),
        Code("/code/cos.xml"),
        Meta("/meta/meta.xml"),
        Meta("/meta/.*[^.xml)]+"),
        Meta("/meta/bootMovie.h264"),
        Meta("/meta/bootLogoTex.tga"),
        Meta("/meta/Manual.bfma"),
        Meta("/meta/.*.jpg"),
        Code("/code/.*(.rpx|.rpl)", onePerFile: true),
        new("/code/preload.txt", true, CodeGroupId, 0, CodeEntryFlags, false),
        Code("/code/fw.img"),
        Code("/code/fw.tmd"),
        Code("/code/htk.bin"),
        Code("/code/rvlt.tik"),
        Code("/code/rvlt.tmd"),
        new("/content/.*", true, contentGroupId, contentOwnerTitleId, ContentEntryFlags, false),
    ];

    private static WupContentRule Code(string pattern, bool onePerFile = false) => new(pattern, false, CodeGroupId, 0, CodeEntryFlags, onePerFile);

    private static WupContentRule Meta(string pattern) => new(pattern, true, MetaGroupId, 0, MetaEntryFlags, false);
}