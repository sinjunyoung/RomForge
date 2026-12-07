using Common;
using Common.Localization;
using Common.Services;
using Markdig;
using RomForge.Core;
using RomForge.Core.Models;
using RomForge.Core.Services;
using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;

namespace RomForge.Views;

public partial class UpdateWindow : Window
{
    private readonly GitHubRelease _release;
    private readonly bool _canInstall;
    private CancellationTokenSource? _cts;

    public UpdateWindow(GitHubRelease release)
    {
        InitializeComponent();

        _release = release;
        _canInstall = UpdateInstaller.CanInstall(release);
        DataContext = release;

        UpdateButtonText.Text = _canInstall ? Loc.S.ButtonUpdate : Loc.S.ButtonDownload;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        IntPtr hWnd = new WindowInteropHelper(this).Handle;
        int value = 1;

        _ = Win32API.DwmSetWindowAttribute(hWnd, 20, ref value, sizeof(int));
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _cts?.Cancel();

        base.OnClosing(e);
    }

    private void ReleaseNotesBrowser_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var pipeline = new MarkdownPipelineBuilder()
                .UseAdvancedExtensions()
                .Build();
            var markdown = Markdown.ToHtml(_release.Body ?? Loc.S.NoUpdateNotes, pipeline);

            ReleaseNotesBrowser.NavigateToString(CreateHtml(markdown));
        }
        catch (Exception ex)
        {
            MessageBox.Show(Loc.S.ErrUpdateNotesDisplayFailed(ex.Message));
        }
    }

    private static string CreateHtml(string markdown)
    {
        return $$"""
            <!DOCTYPE html>
            <html>
            <head>
                <meta charset="UTF-8">
                <style>
                    body {
                        background: #252526;
                        color: #DDDDDD;
                        font-family: "Segoe UI Emoji", "Segoe UI Symbol", "Apple Color Emoji", "Segoe UI", sans-serif;
                        font-size: 20px;
                        line-height: 1.6;
                        margin: 14px;
                        overflow-wrap: break-word;
                    }
                    p, li, span, div, ul, ol, strong, em {
                        font-family: inherit;
                        font-size: 20px !important;
                        color: #DDDDDD !important;
                    }
                    strong, b {
                        font-weight: 600 !important;
                        color: #FFFFFF !important;
                    }
                    h1, h2, h3, h4 {
                        color: #FFFFFF !important;
                        border-bottom: 1px solid #444444;
                        padding-bottom: 6px;
                        font-size: 24px !important;
                        font-weight: 600;
                        margin-top: 18px;
                        margin-bottom: 10px;
                    }
                    a { color: #4DA6FF; text-decoration: none; }
                    a:hover { text-decoration: underline; }
                    code {
                        background: #333337;
                        padding: 3px 6px;
                        border-radius: 4px;
                        font-family: Consolas, monospace;
                        font-size: 18px;
                    }
                    pre {
                        background: #1E1E1E;
                        padding: 14px;
                        border-radius: 6px;
                        overflow-x: auto;
                    }
                    pre code { padding: 0; background: transparent; }
                    ul, ol { padding-left: 26px; margin: 10px 0; }
                    li { margin-bottom: 8px; }
                </style>
            </head>
            <body>
                {{markdown}}
            </body>
            </html>
            """;
    }

    private async void UpdateButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_canInstall)
        {
            OpenReleasePage();
            DialogResult = true;

            return;
        }

        UpdateButton.IsEnabled = false;
        LaterButton.Content = Loc.S.ButtonCancel;
        ProgressPanel.Visibility = Visibility.Visible;

        _cts = new CancellationTokenSource();

        try
        {
            var prepared = await UpdateInstaller.PrepareAsync(_release, new Progress<UpdateProgress>(OnProgress), _cts.Token);

            StatusText.Text = Loc.S.UpdateRestarting;

            UpdateInstaller.Launch(prepared);

            Application.Current.Shutdown();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            MessageBoxHelper.ShowError(Loc.S.ErrUpdateInstallFailed(ex.Message));

            ProgressPanel.Visibility = Visibility.Collapsed;
            UpdateButton.IsEnabled = true;
            LaterButton.Content = Loc.S.ButtonLater;
            _cts = null;
        }
    }

    private void OnProgress(UpdateProgress progress)
    {
        DownloadProgress.Value = progress.Percent;

        StatusText.Text = progress.Stage == UpdateStage.Downloading
            ? $"{Loc.S.UpdateDownloading} {progress.Percent:0}%"
            : Loc.S.UpdatePreparing;
    }

    private void OpenReleasePage()
    {
        try
        {
            (_release.HtmlUrl ?? "https://github.com/sinjunyoung/RomForge/releases/latest").OpenUrl();
        }
        catch (Exception ex)
        {
            MessageBoxHelper.ShowError(Loc.S.ErrOpenDownloadPageFailed(ex.Message));
        }
    }
}
