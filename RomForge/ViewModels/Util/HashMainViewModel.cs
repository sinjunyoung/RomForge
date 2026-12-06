using Common.Models;
using Common.Localization;
using RomForge.Core.UI.Guide;
using Common.Services;
using RomForge.Core.Models;
using RomForge.Core.Models.Util;
using RomForge.Core.Services;
using RomForge.Core.UI.Command;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace RomForge.ViewModels.Util;

public class HashMainViewModel : BatchToolTabViewModel
{
    public static string GetFileDialogFilter() => $"{Loc.S.FilterAllFiles}|*.*";

    private CancellationTokenSource _cts = new();
    private HashFileItem? _pendingScrollItem;
    private readonly ConcurrentQueue<Action> _uiQueue = new();
    private int _flushScheduled;

    public bool UseUpperCase
    {
        get;
        set
        {
            if (field == value)
                return;

            SetProperty(ref field, value);
            ApplyHashCase();
        }
    } = false;

    public ObservableCollection<HashFileItem> FileItems { get; } = [];

    public bool IsConverting { get; set { SetProperty(ref field, value); OnPropertyChanged(nameof(IsLocked)); CommandManager.InvalidateRequerySuggested(); } }

    public HashAlgorithmType SelectedAlgorithm { get; set { SetProperty(ref field, value); } } = HashAlgorithmType.MD5;

    public Visibility HintVisibility => FileItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    public ICommand RunCommand { get; }

    public event Action<HashFileItem>? ScrollToItemRequested;

    public override bool HasHelpKey => true;

    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("Util.Hash.Options", () => Loc.S.GuideUtilHashOptions),
        new GuideStep("Util.Hash.List", () => Loc.S.GuideUtilHashList),
        new GuideStep("Util.Hash.Buttons", () => Loc.S.GuideUtilButtons),
        new GuideStep("Util.Hash.Start", () => Loc.S.GuideUtilHashStart)
    ];

    public HashMainViewModel()
    {
        RunCommand = new RelayCommand(async _ => await RunAsync(), _ => !IsConverting && FileItems.Count > 0);
        CancelCommand = new RelayCommand(_ => _cts.Cancel(), _ => IsConverting);
    }

    public async Task AddPaths(IEnumerable<string> paths)
    {
        var existing = FileItems.Select(f => f.FilePath).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var path in Utils.ExpandPaths(paths))
        {
            if (!existing.Add(path))
                continue;

            try
            {
                var vm = new HashFileItem(path);

                FileItems.Add(vm);

                for (int i = 0; i < FileItems.Count; i++)
                    FileItems[i].No = i + 1;
            }
            catch (Exception ex)
            {
                AppendLog(Loc.S.LogAddFailed(path, ex.Message), LogLevel.Error);
                await SoundPlayer.PlayErrorAsync();
            }
        }

        OnPropertyChanged(nameof(HintVisibility));
        CommandManager.InvalidateRequerySuggested();
    }

    public void RemoveItems(IEnumerable<HashFileItem> items)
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
        IsConverting = true;

        _cts.Dispose();

        _cts = new CancellationTokenSource();

        ClearLog();

        var algoType = SelectedAlgorithm;

        AppendLog(Loc.S.LogHashStart(FileItems.Count, algoType), LogLevel.Highlight);

        bool canceled = false;
        bool failed = false;

        using (BeginWork())
        {
            try
            {
                int successCount = 0;
                var token = _cts.Token;

                BeginBatch(FileItems.Count);

                await Parallel.ForEachAsync(FileItems, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = token }, async (item, ct) =>
                {
                    item.RawHash = string.Empty;

                    PostUi(() =>
                    {
                        item.State = ItemStatus.Converting;
                        item.Progress = 0;
                        item.HashResult = string.Empty;
                    });

                    BatchItemStarted(item);

                    RequestScroll(item);

                    ct.ThrowIfCancellationRequested();

                    string result = await Task.Run(() => ComputeHash(item, algoType, ct), ct);

                    ct.ThrowIfCancellationRequested();

                    if (!string.IsNullOrEmpty(result))
                    {
                        item.RawHash = result;

                        string formatted = FormatHex(result);

                        PostUi(() =>
                        {
                            item.HashResult = formatted;
                            item.Progress = 100;
                            item.State = ItemStatus.Done;
                        });

                        Interlocked.Increment(ref successCount);
                        BatchItemCompleted(item);
                        AppendLog(Loc.S.LogHashItemDone(item.FileName, result));
                    }
                    else
                    {
                        PostUi(() => item.State = ItemStatus.Failed);

                        AppendLog(Loc.S.LogHashItemFailed(item.FileName), LogLevel.Error);
                        await SoundPlayer.PlayErrorAsync();
                        BatchItemCompleted(item, false);
                    }
                });

                FlushUiQueue();

                AppendLog(Loc.S.LogJobSummary(successCount, FileItems.Count), LogLevel.Highlight);
                await SoundPlayer.PlayCompleteAsync();
            }
            catch (OperationCanceledException)
            {
                FlushUiQueue();
                canceled = true;

                AppendLog(Loc.S.LogJobCancelled, LogLevel.Error);
                await SoundPlayer.PlayCancelAsync();

                foreach (var item in FileItems.Where(i => i.State is ItemStatus.Converting or ItemStatus.Waiting))
                {
                    item.State = ItemStatus.Cancelled;
                    item.Progress = 0;
                }
            }
            catch (Exception ex)
            {
                FlushUiQueue();
                AppendLog(Loc.S.LogError(ex.Message), LogLevel.Error);
                await SoundPlayer.PlayErrorAsync();
                failed = true;
            }
            finally
            {
                IsConverting = false;

                EndBatch(canceled, failed);
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    private string ComputeHash(HashFileItem item, HashAlgorithmType algoType, CancellationToken ct = default)
    {
        try
        {
            if (!File.Exists(item.FilePath))
                return string.Empty;

            using var fs = new FileStream(item.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            long totalBytes = fs.Length;

            if (algoType == HashAlgorithmType.CRC32)
            {
                var crc = new System.IO.Hashing.Crc32();

                return ProcessNonCryptoStream(fs, totalBytes, item, (buf, len) => crc.Append(new ReadOnlySpan<byte>(buf, 0, len)), () =>
                {
                    byte[] hashBytes = crc.GetHashAndReset();
                    uint crcValue = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(hashBytes);

                    return crcValue.ToString("x8");
                }, ct);
            }

            if (algoType == HashAlgorithmType.BLAKE3)
            {
                using var hasher = Blake3.Hasher.New();

                return ProcessNonCryptoStream(fs, totalBytes, item, (buf, len) => hasher.Update(new ReadOnlySpan<byte>(buf, 0, len)), () =>
                {
                    return FormatHex(hasher.Finalize().ToString());
                }, ct);
            }

            using var algorithm = CreateHashAlgorithm(algoType);

            if (algorithm == null)
                return string.Empty;

            byte[] buffer = new byte[1024 * 64];
            long totalRead = 0;
            int lastPercent = -1;
            int read;

            while ((read = fs.Read(buffer, 0, buffer.Length)) > 0)
            {
                ct.ThrowIfCancellationRequested();

                totalRead += read;

                if (totalRead == totalBytes)
                    algorithm.TransformFinalBlock(buffer, 0, read);
                else
                    algorithm.TransformBlock(buffer, 0, read, buffer, 0);

                if (totalBytes >= ProgressMinBytes)
                {
                    int newProgress = (int)((totalRead * 100) / totalBytes);

                    if (newProgress != lastPercent)
                    {
                        lastPercent = newProgress;

                        ReportProgress(item, newProgress);
                    }
                }
            }

            byte[]? cryptoBytes = algorithm.Hash;

            if (cryptoBytes == null)
                return string.Empty;

            return FormatHex(ConvertToHexString(cryptoBytes));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return string.Empty;
        }
    }

    private string ProcessNonCryptoStream(FileStream fs, long totalBytes, HashFileItem item, Action<byte[], int> appendAction, Func<string> finalizeAction, CancellationToken ct = default)
    {
        byte[] buffer = new byte[1024 * 64];
        long totalRead = 0;
        int lastPercent = -1;
        int read;

        while ((read = fs.Read(buffer, 0, buffer.Length)) > 0)
        {
            ct.ThrowIfCancellationRequested();

            totalRead += read;

            appendAction(buffer, read);

            if (totalBytes >= ProgressMinBytes)
            {
                int newProgress = (int)((totalRead * 100) / totalBytes);

                if (newProgress != lastPercent)
                {
                    lastPercent = newProgress;

                    ReportProgress(item, newProgress);
                }
            }
        }

        return finalizeAction();
    }

    private static HashAlgorithm? CreateHashAlgorithm(HashAlgorithmType type)
    {
        return type switch
        {
            HashAlgorithmType.MD5 => MD5.Create(),
            HashAlgorithmType.SHA1 => SHA1.Create(),
            HashAlgorithmType.SHA256 => SHA256.Create(),
            _ => null
        };
    }

    private static string ConvertToHexString(byte[] bytes)
    {
        var sb = new StringBuilder(bytes.Length * 2);

        foreach (byte b in bytes)
            sb.Append(b.ToString("x2"));

        return sb.ToString();
    }

    private const long ProgressMinBytes = 1024 * 1024;

    private void ReportProgress(HashFileItem item, int percent)
    {
        PostUi(() => item.Progress = percent);
        BatchItemProgress(item, percent);
    }

    private void PostUi(Action action)
    {
        _uiQueue.Enqueue(action);
        ScheduleFlush();
    }

    private void ScheduleFlush()
    {
        if (Interlocked.Exchange(ref _flushScheduled, 1) == 1)
            return;

        var dispatcher = Application.Current?.Dispatcher;

        if (dispatcher == null)
        {
            Interlocked.Exchange(ref _flushScheduled, 0);
            return;
        }

        dispatcher.BeginInvoke(DispatcherPriority.Background, FlushSlice);
    }

    private void FlushSlice()
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        while (stopwatch.ElapsedMilliseconds < 15 && _uiQueue.TryDequeue(out var action))
            action();

        Interlocked.Exchange(ref _flushScheduled, 0);

        if (!_uiQueue.IsEmpty)
            ScheduleFlush();
    }

    private void FlushUiQueue()
    {
        while (_uiQueue.TryDequeue(out var action))
            action();
    }

    private void RequestScroll(HashFileItem item)
    {
        var dispatcher = Application.Current?.Dispatcher;

        if (dispatcher == null)
            return;

        if (Interlocked.Exchange(ref _pendingScrollItem, item) != null)
            return;

        dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            var target = Interlocked.Exchange(ref _pendingScrollItem, null);

            if (target != null)
                ScrollToItemRequested?.Invoke(target);
        });
    }

    private string FormatHex(string hex) => UseUpperCase ? hex.ToUpperInvariant() : hex.ToLowerInvariant();

    private void ApplyHashCase()
    {
        foreach (var item in FileItems)
        {
            if (string.IsNullOrEmpty(item.RawHash))
                continue;

            item.HashResult = FormatHex(item.RawHash);
        }
    }
}