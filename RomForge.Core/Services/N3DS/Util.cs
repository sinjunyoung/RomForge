using System.Buffers.Binary;
using System.IO;
using N3DS.Core.Enums;
using N3DS.Core.Models;
using N3DS.Core.Crypto;
using N3DS.Core.Services;
using N3DS.Core.IO;
using RomForge.Core.Models.N3DS;

namespace RomForge.Core.Services.N3DS;

public static class Util
{
    public static async Task<TitleParseResult> ParseFile(string path)
    {
        if (BundleFormat.IsBundleExtension(path))
            return await ParseBundleEntryAsync(path, await BundleExtractor.FindMainEntryAsync(path));

        await using var file = File.OpenRead(path);

        return await ParseStreamAsync(file, Path.GetExtension(path).ToLowerInvariant(), path, file.Length);
    }

    public static async Task<TitleParseResult> ParseBundleEntryAsync(string bundlePath, BundleEntry entry)
    {
        await using var stream = BundleExtractor.OpenEntry(bundlePath, entry);

        return await ParseStreamAsync(stream, Path.GetExtension(entry.Name).ToLowerInvariant(), bundlePath, entry.Size);
    }

    private static async Task<TitleParseResult> ParseStreamAsync(Stream stream, string ext, string path, long size)
    {
        InstalledTitle? title = null;
        SmdhInfo? smdhInfo = null;
        NcchHeader? ncchHeader = null;
        KeyStore keyStore = KeyStoreProvider.Instance.KeyStore;

        switch (ext)
        {
            case ".cia":
                {
                    var reader = new CiaReader(keyStore);
                    var ciaSource = await reader.ParseAsync(stream);

                    await ciaSource.LoadGameInfoAsync();

                    smdhInfo = ciaSource.SmdhInfo;
                    ncchHeader = ciaSource.MainNcchHeader;
                    title = new InstalledTitle
                    {
                        Contents = [.. ciaSource.Contents],
                        TitleId = ciaSource.TmdHeader.TitleId.ToString("x16"),
                        Version = ciaSource.TmdHeader.Version,
                        ContentSize = (ulong)size,
                        ContentPath = path,
                        Type = (TitleType)(ciaSource.TmdHeader.TitleId >> 32)
                    };
                    break;
                }
            case ".cci":
            case ".3ds":
                {
                    (ncchHeader, smdhInfo) = await ParseNcchFromCciStreamAsync(stream, keyStore);
                    title = TitleFromNcch(ncchHeader!, path, size);
                    break;
                }
            case ".zcci":
                {
                    var z3dsHeader = Z3dsFormat.ParseZ3dsHeader(stream);
                    await using var decompStream = new ZcciDecompressStream(stream, z3dsHeader);

                    (ncchHeader, smdhInfo) = await ParseNcchFromCciStreamAsync(decompStream, keyStore);
                    title = TitleFromNcch(ncchHeader!, path, size);
                    break;
                }
        }

        return new TitleParseResult
        {
            Title = title!,
            FilePath = path,
            ProductCode = ncchHeader?.ProductCodeString ?? string.Empty,
            ShortDescription = smdhInfo?.ShortDescription ?? string.Empty,
            Publisher = smdhInfo?.Publisher ?? string.Empty,
            Crypto = ncchHeader != null && !ncchHeader.NoCrypto,
            IconPixels = smdhInfo?.IconPixels,
            AvailableLanguages = smdhInfo?.AvailableLanguages ?? []
        };
    }

    public static InstalledTitle TitleFromNcch(NcchHeader h, string path, long? size = null) => new()
    {
        TitleId = h.ProgramId.ToString("x16"),
        Version = h.Version,
        ContentSize = (ulong)(size ?? new FileInfo(path).Length),
        ContentPath = path,
        Type = (TitleType)(h.ProgramId >> 32)
    };

    public static async Task<(NcchHeader ncchHeader, SmdhInfo? smdhInfo)> ParseNcchFromCciStreamAsync(Stream stream, KeyStore keyStore)
    {
        byte[] ncsdBuf = new byte[0x200];

        stream.Position = 0x100;

        await stream.ReadExactlyAsync(ncsdBuf);

        uint partOffset = BinaryPrimitives.ReadUInt32LittleEndian(ncsdBuf.AsSpan(0x20, 4));
        uint partSize = BinaryPrimitives.ReadUInt32LittleEndian(ncsdBuf.AsSpan(0x24, 4));
        long ncchOffset = partOffset * 0x200L;
        long ncchSize = partSize * 0x200L;
        byte[] ncchHeaderBuf = new byte[0x200];

        stream.Position = ncchOffset;

        await stream.ReadExactlyAsync(ncchHeaderBuf);

        var ncchHeader = NcchHeader.Parse(ncchHeaderBuf, 0);
        Stream ncchStream = new SubStream(stream, ncchOffset, ncchSize);

        if (!ncchHeader.NoCrypto)
            ncchStream = new NcchDecryptionStream(ncchStream, 0, keyStore);

        SmdhInfo? smdhInfo;
        await using (ncchStream)
            smdhInfo = await NcchGameInfoReader.LoadAsync(ncchStream);

        return (ncchHeader, smdhInfo);
    }
}