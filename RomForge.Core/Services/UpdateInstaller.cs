using RomForge.Core.Models;
using RomForge.Core.Services.PSVita;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;

namespace RomForge.Core.Services;

public static class UpdateInstaller
{
    private const string AssetName = "RomForge.zip";
    private const string ExecutableName = "RomForge.exe";

    private const string ScriptText = """
        @echo off
        set /a n=0
        :wait
        tasklist /FI "PID eq %RF_PID%" /NH 2>nul | find "%RF_PID%" >nul
        if errorlevel 1 goto go
        set /a n+=1
        if %n% GEQ 120 exit /b 1
        ping 127.0.0.1 -n 2 >nul
        goto wait
        :go
        robocopy "%RF_SRC%" "%RF_DST%" /E /IS /IT /R:20 /W:1 /NFL /NDL /NJH /NJS /NP >nul
        cd /d "%RF_DST%"
        start "" "%RF_EXE%"
        (goto) 2>nul & rmdir /s /q "%RF_STAGE%"
        """;

    private static readonly HttpClient _httpClient = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };

        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("RomForge", "1.0.0"));

        return client;
    }

    public static GitHubAsset? FindAsset(GitHubRelease release)
    {
        var assets = release.Assets.Where(a => !string.IsNullOrEmpty(a.BrowserDownloadUrl)).ToList();

        return assets.FirstOrDefault(a => string.Equals(a.Name, AssetName, StringComparison.OrdinalIgnoreCase))
            ?? assets.FirstOrDefault(a => a.Name?.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) == true);
    }

    public static bool CanInstall(GitHubRelease release) => FindAsset(release) != null && IsWritable(AppContext.BaseDirectory);

    public static async Task<PreparedUpdate> PrepareAsync(GitHubRelease release, IProgress<UpdateProgress> progress, CancellationToken ct)
    {
        var asset = FindAsset(release) ?? throw new FileNotFoundException(AssetName);
        var stageDir = Path.Combine(Path.GetTempPath(), "RomForgeUpdate_" + Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(stageDir);

        try
        {
            var zipPath = Path.Combine(stageDir, AssetName);
            long received = 0;
            long total = asset.Size;

            progress.Report(new UpdateProgress(UpdateStage.Downloading, 0));

            await HttpFileDownloader.DownloadAsync(
                _httpClient,
                asset.BrowserDownloadUrl!,
                zipPath,
                read =>
                {
                    received += read;

                    if (total > 0)
                        progress.Report(new UpdateProgress(UpdateStage.Downloading, Math.Min(100.0, received * 100.0 / total)));
                },
                length => total = length,
                ct);

            progress.Report(new UpdateProgress(UpdateStage.Preparing, 100));

            var extractDir = Path.Combine(stageDir, "extracted");

            await Task.Run(() => ZipFile.ExtractToDirectory(zipPath, extractDir, true), ct);

            File.Delete(zipPath);

            var exePath = Directory.EnumerateFiles(extractDir, ExecutableName, SearchOption.AllDirectories).FirstOrDefault()
                ?? throw new FileNotFoundException(ExecutableName);

            return new PreparedUpdate(stageDir, Path.GetDirectoryName(exePath)!);
        }
        catch
        {
            TryDeleteDirectory(stageDir);

            throw;
        }
    }

    public static void Launch(PreparedUpdate update)
    {
        var scriptPath = Path.Combine(update.StageDir, "update.cmd");

        File.WriteAllText(scriptPath, ScriptText.ReplaceLineEndings("\r\n"), Encoding.ASCII);

        var appDir = TrimSeparator(AppContext.BaseDirectory);

        var psi = new ProcessStartInfo("cmd.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };

        psi.ArgumentList.Add("/c");
        psi.ArgumentList.Add(scriptPath);

        psi.Environment["RF_PID"] = Environment.ProcessId.ToString();
        psi.Environment["RF_SRC"] = TrimSeparator(update.SourceDir);
        psi.Environment["RF_DST"] = appDir;
        psi.Environment["RF_EXE"] = Path.Combine(appDir, ExecutableName);
        psi.Environment["RF_STAGE"] = update.StageDir;

        Process.Start(psi);
    }

    private static string TrimSeparator(string path) => path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    private static bool IsWritable(string directory)
    {
        try
        {
            var probe = Path.Combine(directory, ".update_probe_" + Guid.NewGuid().ToString("N"));

            File.WriteAllBytes(probe, []);
            File.Delete(probe);

            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void TryDeleteDirectory(string directory)
    {
        try
        {
            Directory.Delete(directory, true);
        }
        catch
        {
        }
    }
}
