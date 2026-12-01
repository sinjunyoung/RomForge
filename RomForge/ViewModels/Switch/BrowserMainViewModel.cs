using Common.Localization;
using Common.Services;
using NSW.Core;
using NSW.Core.Services;
using RomForge.Core.Models.Switch;
using System.IO;

namespace RomForge.ViewModels.Switch;

public class BrowserMainViewModel : FileBrowserViewModelBase
{
    protected override string FormatName => "Switch";

    protected override string OpenFileFilter => SwitchFileTypes.OpenFileFilter;

    protected override bool AllowMultiple => true;

    protected override bool IsSupported(string path) => SwitchFileTypes.Extensions.Contains(Path.GetExtension(path));

    protected override Task<IBrowserSession> OpenSessionAsync(string path) => OpenAsync([path]);

    protected override Task<IBrowserSession> OpenSessionAsync(IReadOnlyList<string> paths) => OpenAsync(paths);

    private static Task<IBrowserSession> OpenAsync(IReadOnlyList<string> paths)
    {
        var keySet = KeySetProvider.Instance.KeySet ?? throw new InvalidOperationException(Loc.S.MainErrNoKeys);

        return Task.Run<IBrowserSession>(() => SwitchBrowserSession.Open(paths, keySet));
    }
}
