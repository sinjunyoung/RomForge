using Common.Localization;
using PS3.Core.Models;
using System.Text.Json;

namespace PS3.Core.Services;

public static class Ps3PkgManifestStore
{
    private const string Extension = ".pkginfo.json";

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static string PathOf(string folder) => Path.TrimEndingDirectorySeparator(folder) + Extension;

    public static bool Exists(string folder) => File.Exists(PathOf(folder));

    public static Ps3PkgManifest Create(Ps3PkgReader reader) => new(
        reader.Header.Revision, reader.Header.Type, reader.Header.ContentId, reader.Header.Digest, reader.Header.DataIv, reader.HeaderTrailer,
        reader.Metadata, reader.Header.MetadataCount, reader.MetadataTrailer, reader.Tail,
        [.. reader.Entries.Select(e => new Ps3PkgManifestEntry(e.RawName, e.Path, e.Flags))]);

    public static void Save(string folder, Ps3PkgManifest manifest) => File.WriteAllText(PathOf(folder), JsonSerializer.Serialize(manifest, Options));

    public static Ps3PkgManifest Load(string folder)
    {
        string path = PathOf(folder);

        return JsonSerializer.Deserialize<Ps3PkgManifest>(File.ReadAllText(path), Options) ?? throw new InvalidDataException(Loc.S.ErrNotFormatFile(Path.GetFileName(path)));
    }
}