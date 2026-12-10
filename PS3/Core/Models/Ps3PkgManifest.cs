using PS3.Core.Services;
using System.Text.Json.Serialization;

namespace PS3.Core.Models;

public sealed record Ps3PkgManifest(ushort Revision, ushort Type, string ContentId, byte[] Digest, byte[] Iv, byte[] HeaderTrailer, byte[] Metadata, uint MetadataCount, byte[] MetadataTrailer, byte[] Tail, IReadOnlyList<Ps3PkgManifestEntry> Entries)
{
    private const ushort DebugRevision = 0x0000;
    private const ushort RetailRevision = 0x8000;
    private const ushort Ps3Type = 1;
    private const int TrailerLength = 0x40;
    private const int TailLength = 0x60;

    [JsonIgnore]
    public bool IsDebug => Revision == DebugRevision;

    [JsonIgnore]
    public bool IsRetail => Revision == RetailRevision && Type == Ps3Type && Iv?.Length == 16 && HeaderTrailer?.Length == TrailerLength && MetadataTrailer?.Length == TrailerLength && Tail?.Length == TailLength;

    [JsonIgnore]
    public bool IsPatchPackage => Ps3PkgMetadata.IsPatchPackage(Metadata);

    [JsonIgnore]
    public bool IsBuildable => IsDebug || IsRetail;
}