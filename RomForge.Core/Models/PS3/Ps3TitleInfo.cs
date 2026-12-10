namespace RomForge.Core.Models.PS3;

public sealed record Ps3TitleInfo(string? TitleId, string? TitleName, string? Version, string? Category, bool HasParamSfo, byte[]? IconData);