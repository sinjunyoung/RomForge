using Common.Models;
using Common.Services;
using RomForge.Core.Services.Browser;
using System.Windows;

namespace RomForge.Core.ViewModels.Browser;

public sealed class BrowserItemViewModel(Action<BrowserItemViewModel, bool> onChecked) : ViewModelBase
{
    private bool _suppress;

    public required string Name { get; init; }

    public required string FullPath { get; init; }

    public bool IsDirectory { get; init; }

    public BrowserFile? File { get; init; }

    public string IconSource => IsDirectory ? "/Assets/Images/Folder.png" : "/RomForge.Core;component/Assets/Images/AddFile.png";

    public string SizeText => File is null ? string.Empty : FileSize.FormatSize(File.Size);

    public bool IsEncrypted => File?.IsEncrypted == true;

    public Visibility LockIconVisibility => File is null ? Visibility.Collapsed : Visibility.Visible;

    public bool IsChecked
    {
        get;
        set
        {
            if (!SetProperty(ref field, value))
                return;

            if (!_suppress)
                onChecked(this, value);
        }
    }

    public bool IsCheckEnabled { get; private set { SetProperty(ref field, value); } } = true;

    public void SetCheckState(bool isChecked, bool isEnabled)
    {
        _suppress = true;

        IsChecked = isChecked;
        IsCheckEnabled = isEnabled;

        _suppress = false;
    }

    public static BrowserItemViewModel From(BrowserListEntry entry, Action<BrowserItemViewModel, bool> onChecked)
        => new(onChecked) { Name = entry.Name, FullPath = entry.FullPath, IsDirectory = entry.IsDirectory, File = entry.File };
}
