using System.Globalization;
using System.Xml;

namespace WiiU.Core.Wup;

internal sealed record WupTitleInfo(ulong TitleId, ushort TitleVersion, ulong OsVersion, uint AppType, ushort GroupId)
{
    private const ulong DefaultOsVersion = 0x000500101000400AUL;
    private const uint DefaultAppType = 0x80000000;
    private const ulong TitleTypeVariantMask = 0x0000000F00000000UL;

    public ulong ContentOwnerTitleId => TitleId & ~TitleTypeVariantMask;

    public static WupTitleInfo Create(ulong titleId, ushort titleVersion, Stream? appXml)
    {
        ulong osVersion = DefaultOsVersion;
        uint appType = DefaultAppType;
        ushort groupId = (ushort)((titleId >> 8) & 0xFFFF);
        XmlDocument? document = appXml is null ? null : TryLoad(appXml);

        if (document is not null)
        {
            if (TryReadHex(document, "os_version", out ulong value))
                osVersion = value;

            if (TryReadHex(document, "app_type", out value))
                appType = (uint)value;

            if (TryReadHex(document, "group_id", out value))
                groupId = (ushort)value;
        }

        return new WupTitleInfo(titleId, titleVersion, osVersion, appType, groupId);
    }

    private static XmlDocument? TryLoad(Stream stream)
    {
        try
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Ignore,
                XmlResolver = null
            };

            using var reader = XmlReader.Create(stream, settings);
            var document = new XmlDocument();

            document.Load(reader);

            return document;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static bool TryReadHex(XmlDocument document, string element, out ulong value)
    {
        value = 0;

        XmlNodeList nodes = document.GetElementsByTagName(element);

        if (nodes.Count == 0)
            return false;

        string text = nodes[0]!.InnerText.Trim();

        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            text = text[2..];

        return text.Length > 0 && ulong.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
    }
}