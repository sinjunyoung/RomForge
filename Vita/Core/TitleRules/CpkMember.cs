namespace Vita.Core.TitleRules;

internal sealed record CpkMember(string Path, int Archive, long Offset, long SourceBytes, string SourceSha256, long TargetBytes, string TargetSha256, string? Delta, string? DeltaSha256);