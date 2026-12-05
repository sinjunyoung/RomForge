using RomForge.Core.UI.Command;
using RomForge.Core.UI.Guide;
using Common.Localization;
using System.Buffers.Binary;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RomForge.Core.Services;
using N3DS.Core.Crypto;
using N3DS.Core.IO;
using N3DS.Core.Services;
using RomForge.Core.Models.N3DS;
using RomForge.Core.ViewModels;
using Common.Models;
using Common.Services;

namespace RomForge.ViewModels.N3DS;

public class DecryptorMainViewModel : ToolTabViewModel
{
    private CancellationTokenSource _cts = new();

    public ObservableCollection<DecryptorFileItem> FileItems { get; } = [];

    public bool IsDecrypting { get; set { SetPropertyAndRequery(ref field, value); } }

    public override string? HelpPageKey => "3ds-decrypt";

    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("N3DS.Decryptor.List", () => Loc.S.Guide3dsDecryptorList, this, () => FileItems.Count > 0, () => IsGuideDemoVisible = FileItems.Count == 0, () => IsGuideDemoVisible = false),
        new GuideStep("N3DS.Decryptor.Buttons", () => Loc.S.Guide3dsDecryptorButtons),
        new GuideStep("N3DS.Decryptor.Start", () => Loc.S.Guide3dsDecryptorStart)
    ];

    public bool IsGuideDemoVisible
    {
        get;
        private set
        {
            SetProperty(ref field, value);
            OnPropertyChanged(nameof(HintVisibility));
        }
    }

    public Visibility HintVisibility => FileItems.Count == 0 && !IsGuideDemoVisible ? Visibility.Visible : Visibility.Collapsed;

    public ICommand RunCommand { get; }

    public event Action<DecryptorFileItem>? ScrollToItemRequested;

    public DecryptorMainViewModel()
    {
        RunCommand = new RelayCommand(async _ => await RunAsync(), _ => !IsDecrypting && FileItems.Count > 0);
        CancelCommand = new RelayCommand(_ => _cts.Cancel(), _ => IsDecrypting);
    }

    public async Task AddPaths(IEnumerable<string> paths)
    {
        var existing = FileItems.Select(f => f.FilePath).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var path in Utils.ExpandPaths(paths))
        {
            string ext = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();

            if (ext is not ("3ds" or "cci" or "cia"))
                continue;

            if (!existing.Add(path))
                continue;

            try
            {
                var result = await Task.Run(() => Core.Services.N3DS.Util.ParseFile(path));
                var vm = new DecryptorFileItem(path)
                {
                    TitleId = result.Title!.TitleId,
                    ProductCode = result.ProductCode,
                    ShortDescription = result.ShortDescription,
                    Publisher = result.Publisher,
                    Crypto = result.Crypto
                };

                if (result?.IconPixels is not null)
                {
                    var bitmap = BitmapSource.Create(48, 48, 96, 96, PixelFormats.Bgr32, null, result.IconPixels, 48 * 4);

                    bitmap.Freeze();

                    vm.Icon = bitmap;
                }

                FileItems.Add(vm);

                for (int i = 0; i < FileItems.Count; i++)
                    FileItems[i].No = i + 1;
            }
            catch (Exception ex)
            {
                AppendLog(Loc.S.LogError(ex.Message), LogLevel.Error);
                await SoundPlayer.PlayErrorAsync();
            }
        }

        OnPropertyChanged(nameof(HintVisibility));
        CommandManager.InvalidateRequerySuggested();
    }

    public void RemoveItems(IEnumerable<DecryptorFileItem> items)
    {
        foreach (var item in items.ToList())
            FileItems.Remove(item);

        for (int i = 0; i < FileItems.Count; i++)
            FileItems[i].No = i + 1;

        OnPropertyChanged(nameof(HintVisibility));
    }

    public void ClearItems()
    {
        FileItems.Clear();
        OnPropertyChanged(nameof(HintVisibility));
    }

    private async Task RunAsync()
    {
        IsDecrypting = true;

        _cts.Dispose();

        _cts = new CancellationTokenSource();

        ClearLog();

        using (BeginWork())
        {
            try
            {
                int totalCount = FileItems.Count;

                AppendLog(Loc.S.LogJobsStartingDecrypt(totalCount), LogLevel.Highlight);

                int cnt = 0;

                foreach (var item in FileItems)
                {
                    _cts.Token.ThrowIfCancellationRequested();

                    if (item.State is ItemStatus.Done or ItemStatus.Unsupported)
                        continue;

                    if (!item.Crypto)
                    {
                        AppendLog(Loc.S.LogAlreadyDecrypted(item.FileName), LogLevel.Info);

                        item.State = ItemStatus.Unsupported;

                        continue;
                    }

                    item.Progress = 0;
                    item.State = ItemStatus.Decrypting;

                    ScrollToItemRequested?.Invoke(item);

                    string outputPath = Path.Combine(item.Directory, $"{item.FileName}_dec.{item.Extension}");
                    outputPath = Utils.GetUniqueFilePath(outputPath);

                    try
                    {
                        await DecryptAsync(item, outputPath, _cts.Token);
                        MainViewModel.SetTaskbarProgress(100);

                        item.Progress = 100;
                        item.State = ItemStatus.Done;
                        cnt++;
                    }
                    catch (OperationCanceledException)
                    {
                        DeletePartialOutput(outputPath);
                        MainViewModel.SetTaskbarProgress(0);
                        throw;
                    }
                    catch (Exception ex)
                    {
                        AppendLog(Loc.S.LogDecryptFailed(item.FileName, ex.Message), LogLevel.Error);
                        await SoundPlayer.PlayErrorAsync();
                        MainViewModel.SetTaskbarProgress(100, System.Windows.Shell.TaskbarItemProgressState.Error);

                        item.State = ItemStatus.Failed;                        
                        item.Progress = 0;

                        DeletePartialOutput(outputPath);
                    }
                }

                if (cnt > 0)
                {
                    AppendLog(Loc.S.LogJobsCompleted(cnt), LogLevel.Ok);
                    await SoundPlayer.PlayCompleteAsync();
                    MainViewModel.SetTaskbarProgress(100);
                }
                else
                    AppendLog(Loc.S.LogNoSuccessfulJobs, LogLevel.Error);
            }
            catch (OperationCanceledException)
            {
                AppendLog(Loc.S.LogJobCancelled, LogLevel.Error);
                await SoundPlayer.PlayCancelAsync();

                foreach (var item in FileItems.Where(i => i.State is ItemStatus.Waiting or ItemStatus.Decrypting))
                    item.State = ItemStatus.Cancelled;
            }
            catch (Exception ex)
            {
                AppendLog(Loc.S.LogError(ex.Message), LogLevel.Error);
                await SoundPlayer.PlayErrorAsync();

                foreach (var item in FileItems.Where(i => i.State is ItemStatus.Decrypting))
                    item.State = ItemStatus.Failed;
            }
            finally
            {
                IsDecrypting = false;

                CleanupTask();
            }
        }
    }

    private void DeletePartialOutput(string outputPath)
    {
        try
        {
            if (File.Exists(outputPath))
                File.Delete(outputPath);
        }
        catch (Exception ex)
        {
            AppendLog(Loc.S.LogDeleteIncompleteFailed(ex.Message), LogLevel.Error);
        }
    }

    private static async Task DecryptAsync(DecryptorFileItem item, string outputPath, CancellationToken ct)
    {
        KeyStore keyStore = new();
        const int bufferSize = 1024 * 1024;
        long written = 0;

        string ext = item.Extension;

        if (ext is "3ds" or "cci")
        {
            long totalBytes = item.FileSizeBytes;
            await using var inputStream = new FileStream(item.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize, useAsync: true);
            byte[] ncsdBuf = new byte[0x200];

            await inputStream.ReadExactlyAsync(ncsdBuf, ct);

            await using var outputStream = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize, useAsync: true);

            await outputStream.WriteAsync(ncsdBuf, ct);

            written += ncsdBuf.Length;

            const int MediaUnit = 0x200;
            var partitionMap = new (uint offset, uint size)[8];

            for (int i = 0; i < 8; i++)
            {
                int off = 0x120 + i * 8;

                partitionMap[i] = (BinaryPrimitives.ReadUInt32LittleEndian(ncsdBuf.AsSpan(off)), BinaryPrimitives.ReadUInt32LittleEndian(ncsdBuf.AsSpan(off + 4)));
            }

            long firstPartOffset = partitionMap.Where(p => p.offset > 0).Min(p => (long)p.offset) * MediaUnit;

            if (firstPartOffset > ncsdBuf.Length)
            {
                byte[] gap = new byte[firstPartOffset - ncsdBuf.Length];

                inputStream.Position = ncsdBuf.Length;

                await inputStream.ReadExactlyAsync(gap, ct);
                await outputStream.WriteAsync(gap, ct);

                written += gap.Length;
            }

            for (int i = 0; i < 8; i++)
            {
                var (partOffset, partSize) = partitionMap[i];

                if (partOffset == 0 || partSize == 0)
                    continue;

                long byteOffset = (long)partOffset * MediaUnit;
                long byteSize = (long)partSize * MediaUnit;

                if (outputStream.Position < byteOffset)
                {
                    long gapSize = byteOffset - outputStream.Position;
                    byte[] gap = new byte[Math.Min(gapSize, bufferSize)];
                    long remaining = gapSize;

                    inputStream.Position = outputStream.Position;

                    while (remaining > 0)
                    {
                        int toRead = (int)Math.Min(gap.Length, remaining);

                        await inputStream.ReadExactlyAsync(gap.AsMemory(0, toRead), ct);
                        await outputStream.WriteAsync(gap.AsMemory(0, toRead), ct);

                        remaining -= toRead;
                        written += toRead;
                        item.Progress = totalBytes > 0 ? (int)(written * 100 / totalBytes) : 0;
                        MainViewModel.SetTaskbarProgress(item.Progress);
                    }
                }

                await using var partStream = new SubStream(inputStream, byteOffset, byteSize);
                await using Stream decStream = new NcchDecryptionStream(partStream, 0, keyStore);
                byte[] buf = new byte[bufferSize];
                int bytesRead;

                while ((bytesRead = await decStream.ReadAsync(buf, ct)) > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    await outputStream.WriteAsync(buf.AsMemory(0, bytesRead), ct);

                    written += bytesRead;
                    item.Progress = totalBytes > 0 ? (int)(written * 100 / totalBytes) : 0;

                    MainViewModel.SetTaskbarProgress(item.Progress);
                }
            }
        }
        else if (ext == "cia")
        {
            var unpacker = new CiaReader(keyStore);
            await using var ctx = await unpacker.OpenAsync(item.FilePath, null, ct);
            long totalBytes = ctx.Contents.Sum(c => (long)c.ContentSize);
            await using var outputStream = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize, useAsync: true);
            byte[] buf = new byte[bufferSize];

            foreach (var content in ctx.Contents)
            {
                ct.ThrowIfCancellationRequested();

                var (contentStream, contentSize) = await ctx.OpenContent(content.ContentIndex, null);
                await using (contentStream)
                {
                    long remaining = contentSize;

                    while (remaining > 0)
                    {
                        ct.ThrowIfCancellationRequested();

                        int toRead = (int)Math.Min(buf.Length, remaining);
                        int bytesRead = await contentStream.ReadAsync(buf.AsMemory(0, toRead), ct);

                        if (bytesRead == 0)
                            break;

                        await outputStream.WriteAsync(buf.AsMemory(0, bytesRead), ct);

                        written += bytesRead;
                        remaining -= bytesRead;
                        item.Progress = totalBytes > 0 ? (int)(written * 100 / totalBytes) : 0;

                        MainViewModel.SetTaskbarProgress(item.Progress);
                    }
                }
            }
        }
    }
}