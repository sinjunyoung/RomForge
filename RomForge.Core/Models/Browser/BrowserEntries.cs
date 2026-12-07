using Common.Models;

namespace RomForge.Core.Models.Browser;

public sealed record BrowserListEntry(string Name, string FullPath, BrowserFile? File)
{
    public bool IsDirectory => File is null;
}