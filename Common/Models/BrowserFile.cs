namespace Common.Models;

public sealed record BrowserFile(string Path, long Size, long RawSize, bool IsEncrypted);
