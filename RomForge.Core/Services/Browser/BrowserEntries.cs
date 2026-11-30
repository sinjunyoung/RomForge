using Common.Models;

namespace RomForge.Core.Services.Browser;

public sealed record BrowserFolder(string Name, string Path, string ParentPath);

public sealed record BrowserListEntry(string Name, string FullPath, BrowserFile? File)
{
    public bool IsDirectory => File is null;
}
