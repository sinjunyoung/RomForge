using Common.Models;
using Common.Localization;
using Common.Services;
using RomForge.Core.Models.Patch;
using RomForge.Core.Services;
using RomForge.Core.Services.Patch;
using RomForge.Core.UI.Guide;
using System.Collections.ObjectModel;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Input;

namespace RomForge.ViewModels.Patch;

public class ArcadePatchMainViewModel : BatchToolTabViewModel, IPatchViewModel
{
    private CancellationTokenSource? _analyzeCts;
    private CancellationTokenSource? _matchCts;

    public ObservableCollection<ArcadeMatchItem> MatchItems { get; } = [];

    public ObservableCollection<Entry> AllPatchEntries { get; } = [];

    public ObservableCollection<Entry> UnmatchedPatches { get; } = [];

    public ObservableCollection<Package> AvailablePatchPackages { get; } = [];

    public bool HasPatchPackages => AvailablePatchPackages.Count > 0;

    public Package? SelectedPatchPackage { get; set { SetProperty(ref field, value); _ = MatchItemsRebuildAsync(); } }

    public string? SourcePath
    {
        get;
        set
        {
            SetProperty(ref field, value);
            OnPropertyChanged(nameof(SourceLabel));
            CommandManager.InvalidateRequerySuggested();

            if (value is not null)
                _ = AnalyzeAsync();
        }
    }

    public string? PatchPath
    {
        get;
        set
        {
            SetProperty(ref field, value);
            OnPropertyChanged(nameof(PatchLabel));
            CommandManager.InvalidateRequerySuggested();

            if (value is not null)
                _ = AnalyzeAsync();
        }
    }

    public int TotalProgress { get; set { SetProperty(ref field, value); OnPropertyChanged(nameof(TotalProgressText)); } }

    public string TotalProgressText => $"{TotalProgress}%";

    private bool _isCleared;

    public string ProgressSummary
    {
        get
        {
            if (_isCleared)
                return string.Empty;

            var matchedItems = MatchItems.Where(x => x.IsMatched).ToList();

            if (matchedItems.Count == 0 && SourcePath is null && PatchPath is null)
                return Loc.S.StatusWaiting;

            int completedCount = matchedItems.Count(x => x.Progress >= 100);

            return Loc.S.ProgressCompletedCount(completedCount, matchedItems.Count);
        }
    }

    public string? MismatchReason { get; set { SetProperty(ref field, value); OnPropertyChanged(nameof(MismatchVisibility)); } }

    public string SourceLabel => Path.GetFileName(SourcePath) ?? Loc.S.HintDragOrClickSourceZip;

    public string PatchLabel => Path.GetFileName(PatchPath) ?? Loc.S.HintDragOrClickPatchFolderIpsZip;

    public bool IsGuideDemoVisible
    {
        get;
        private set
        {
            SetProperty(ref field, value);
            OnPropertyChanged(nameof(HintVisibility));
        }
    }

    public Visibility HintVisibility => MatchItems.Count == 0 && !IsGuideDemoVisible ? Visibility.Visible : Visibility.Collapsed;

    public Visibility MismatchVisibility => MismatchReason is not null ? Visibility.Visible : Visibility.Collapsed;

    public override string? HelpPageKey => "patch-arcade";

    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("Arcade.Source", () => Loc.S.GuideArcadeSource, this, () => !string.IsNullOrEmpty(SourcePath)),
        new GuideStep("Arcade.Patch", () => Loc.S.GuideArcadePatch, this, () => !string.IsNullOrEmpty(PatchPath)),
        new GuideStep("Arcade.Package", () => Loc.S.GuideArcadePackage),
        new GuideStep("Arcade.MatchList", () => Loc.S.GuideArcadeMatchList, onEnter: () => IsGuideDemoVisible = MatchItems.Count == 0, onExit: () => IsGuideDemoVisible = false),
        new GuideStep("Patch.Start", () => Loc.S.GuidePatchStart)
    ];

    public ArcadePatchMainViewModel()
    {
        Loc.Instance.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Loc.Current))
            {
                OnPropertyChanged(nameof(SourceLabel));
                OnPropertyChanged(nameof(PatchLabel));
                OnPropertyChanged(nameof(ProgressSummary));
            }
        };
    }

    public async Task RunAsync()
    {
        var matched = MatchItems.Where(x => x.IsMatched).ToList();

        if (matched.Count == 0 || SourcePath is null)
            return;

        if (MatchItems.Any(x => x.MatchKind == ArcadeMatchKind.CrcMismatch))
        {
            AppendLog(Loc.S.LogArcadeCrcMismatchBlocked, LogLevel.Error);
            await SoundPlayer.PlayErrorAsync();
            return;
        }

        CancellationTokenSource = new CancellationTokenSource();

        var ct = CancellationTokenSource.Token;
        string outputDir = Path.Combine(Path.GetDirectoryName(SourcePath)!, "output");
        string outputZipPath = Path.Combine(outputDir, Path.GetFileName(SourcePath));

        AppendLog(Loc.S.LogPatchStartName(Path.GetFileName(SourcePath)), LogLevel.Highlight);

        var itemsByEntryName = new Dictionary<string, ArcadeMatchItem>();
        var patchesByEntryName = new Dictionary<string, Entry>();

        foreach (var item in matched)
        {
            var entryName = item.SourcePath.Split('|', 2)[1];

            itemsByEntryName[entryName] = item;
            patchesByEntryName[entryName] = item.PatchEntry!;
            item.Progress = 0;
        }

        var started = new HashSet<ArcadeMatchItem>();
        var completed = new HashSet<ArcadeMatchItem>();
        var progressReporter = new Progress<ProgressInfo>(p =>
        {
            if (!itemsByEntryName.TryGetValue(p.Label, out var item))
                return;

            if (started.Add(item))
                StartBatchItem();

            ReportBatchItem(item, p.Percent);

            if (p.Percent >= 100 && completed.Add(item))
                CompleteBatchItem();

            UpdateSummary();
        });
        bool canceled = false;
        bool failed = false;

        BeginBatch(matched.Count);

        try
        {
            await Service.ApplyPatchedZipAsync(SourcePath, outputZipPath, patchesByEntryName, progressReporter, ct);
            outputDir.OpenFolder();
            AppendLog(Loc.S.LogPatchDoneName(SourcePath), LogLevel.Ok);
            await SoundPlayer.PlayCompleteAsync();
        }
        catch (OperationCanceledException)
        {
            TryDeleteIncompleteOutput(outputZipPath);
            canceled = true;
            AppendLog(Loc.S.LogPatchCancelledName(Path.GetFileName(SourcePath)), LogLevel.Error);
            await SoundPlayer.PlayCancelAsync();
        }
        catch (Exception ex)
        {
            TryDeleteIncompleteOutput(outputZipPath);
            failed = true;
            AppendLog(Loc.S.LogPatchFailedMsg(ex.Message), LogLevel.Error);
            await SoundPlayer.PlayErrorAsync();
        }
        finally
        {
            EndBatch(canceled, failed);
        }
    }

    public bool CanRun() => !string.IsNullOrEmpty(SourcePath) && !string.IsNullOrEmpty(PatchPath);    

    public void ManualMatch(ArcadeMatchItem item, Entry? patch)
    {
        if (patch is not null)
        {
            var previousOwner = MatchItems.FirstOrDefault(x => x != item && ReferenceEquals(x.PatchEntry, patch));

            if (previousOwner is not null)
            {
                previousOwner.PatchEntry = null;
                previousOwner.PatchFileName = null;
            }

            if (!AllPatchEntries.Any(p => ReferenceEquals(p, patch)))
                AllPatchEntries.Add(patch);

            item.MatchKind = ArcadeMatchKind.None;
        }

        item.PatchEntry = patch;
        item.PatchFileName = patch?.DisplayName;

        RefreshUnmatchedPatches();
        UpdateSummary();
    }

    public void UpdateSummary()
    {
        _isCleared = false;
        OnPropertyChanged(nameof(ProgressSummary));
    }

    public void Clear()
    {
        _analyzeCts?.Cancel();
        _matchCts?.Cancel();
        CancellationTokenSource?.Cancel();

        SourcePath = null;
        PatchPath = null;

        MatchItems.Clear();
        AllPatchEntries.Clear();
        UnmatchedPatches.Clear();
        AvailablePatchPackages.Clear();
        LogEntries.Clear();

        SelectedPatchPackage = null;
        TotalProgress = 0;

        OnPropertyChanged(nameof(ProgressSummary));
        OnPropertyChanged(nameof(HintVisibility));
        OnPropertyChanged(nameof(HasPatchPackages));
    }

    protected override void OnOverallChanged(int percent) => TotalProgress = percent;

    private void TryDeleteIncompleteOutput(string outputZipPath)
    {
        try
        {
            if (File.Exists(outputZipPath))
                File.Delete(outputZipPath);
        }
        catch (Exception ex)
        {
            AppendLog(Loc.S.LogStaleResultDeleteFailed(ex.Message, outputZipPath), LogLevel.Error);
        }
    }

    private async Task AnalyzeAsync()
    {
        if (SourcePath is null || PatchPath is null)
            return;

        var cts = new CancellationTokenSource();
        var previous = Interlocked.Exchange(ref _analyzeCts, cts);

        previous?.Cancel();
        previous?.Dispose();

        var token = cts.Token;
        var patchPath = PatchPath;

        try
        {
            List<Package> packages;

            try
            {
                packages = await Task.Run(() => BuildPatchPackages(patchPath, token), token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            token.ThrowIfCancellationRequested();
            AvailablePatchPackages.Clear();

            foreach (var package in packages)
                AvailablePatchPackages.Add(package);

            OnPropertyChanged(nameof(HasPatchPackages));

            SelectedPatchPackage = AvailablePatchPackages.FirstOrDefault();
        }
        finally
        {
            if (ReferenceEquals(_analyzeCts, cts))
            {
                _analyzeCts = null;

                cts.Dispose();
            }
        }
    }

    private async Task MatchItemsRebuildAsync()
    {
        if (SourcePath is null || PatchPath is null)
            return;

        var cts = new CancellationTokenSource();
        var previous = Interlocked.Exchange(ref _matchCts, cts);

        previous?.Cancel();
        previous?.Dispose();

        var token = cts.Token;
        var sourcePath = SourcePath;
        var patchPath = PatchPath;
        var package = SelectedPatchPackage;

        try
        {
            MatchPlan plan;

            try
            {
                plan = await Task.Run(() => BuildMatchPlan(sourcePath, patchPath, package, token), token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            token.ThrowIfCancellationRequested();
            AllPatchEntries.Clear();

            foreach (var p in plan.PatchEntries)
                AllPatchEntries.Add(p);

            MatchItems.Clear();

            foreach (var r in plan.Results)
            {
                MatchItems.Add(new ArcadeMatchItem
                {
                    SourceFileName = r.SourceFileName,
                    SourcePath = r.FullPath,
                    PatchEntry = r.PatchEntry,
                    PatchFileName = r.PatchFileName,
                    MatchKind = r.MatchKind,
                    MatchDetail = r.MatchDetail
                });
            }

            RefreshUnmatchedPatches();
            UpdateSummary();
            OnPropertyChanged(nameof(HintVisibility));
        }
        finally
        {
            if (ReferenceEquals(_matchCts, cts))
            {
                _matchCts = null;

                cts.Dispose();
            }
        }
    }

    private void RefreshUnmatchedPatches()
    {
        UnmatchedPatches.Clear();

        var used = MatchItems
            .Select(m => m.PatchEntry)
            .Where(p => p is not null)
            .Select(p => p!)
            .ToHashSet();

        foreach (var p in AllPatchEntries.Where(p => !used.Contains(p)))
            UnmatchedPatches.Add(p);
    }

    private sealed record PatchMatchResult(string SourceFileName, string FullPath, Entry? PatchEntry, string? PatchFileName, ArcadeMatchKind MatchKind, string? MatchDetail);

    private sealed record MatchPlan(List<Entry> PatchEntries, List<PatchMatchResult> Results);

    private static List<Package> BuildPatchPackages(string patchPath, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        return [.. GetDatFiles(patchPath)
            .OrderBy(d => d.FileName)
            .Select(d =>
            {
                ct.ThrowIfCancellationRequested();
                return PackageService.ParseDatFile(d.FileName, d.Content);
            })];
    }

    private static MatchPlan BuildMatchPlan(string sourcePath, string patchPath, Package? package, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var sourceEntries = GetSourceEntries(sourcePath);
        var patchEntries = GetPatchEntries(patchPath);
        var results = new List<PatchMatchResult>(sourceEntries.Count);
        var allowedPatchNames = package?.Entries.Select(e => e.PatchBaseName).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
        var sortedPatches = patchEntries.OrderBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
        var usedPatches = new HashSet<Entry>();
        var extensionBuckets = new Dictionary<string, Queue<Entry>>(StringComparer.OrdinalIgnoreCase);

        foreach (var p in sortedPatches)
        {
            bool eligibleForExtensionMatch = package == null || !allowedPatchNames.Contains(p.FileNameWithoutExtension, StringComparer.OrdinalIgnoreCase);

            if (!eligibleForExtensionMatch)
                continue;

            if (!extensionBuckets.TryGetValue(p.FileNameWithoutExtension, out var queue))
            {
                queue = new Queue<Entry>();
                extensionBuckets[p.FileNameWithoutExtension] = queue;
            }

            queue.Enqueue(p);
        }

        var datCandidates = new LinkedList<Entry>(sortedPatches);

        foreach (var (fileName, fullPath, crc) in sourceEntries)
        {
            ct.ThrowIfCancellationRequested();

            Entry? matched = null;
            var matchKind = ArcadeMatchKind.None;
            string? matchDetail = null;
            var datEntry = package?.Entries.FirstOrDefault(e => string.Equals(e.SourceFileName, fileName, StringComparison.OrdinalIgnoreCase));

            if (datEntry is not null)
            {
                if (string.Equals(crc, datEntry.Crc, StringComparison.OrdinalIgnoreCase))
                {
                    matched = FindAndRemoveDatMatch(datCandidates, usedPatches, datEntry.PatchBaseName);
                    if (matched is null)
                    {
                        matchKind = ArcadeMatchKind.PatchNotRegistered;
                        matchDetail = datEntry.PatchBaseName + ".ips";
                    }
                    else
                        matchKind = ArcadeMatchKind.CrcMatched;
                }
                else
                    matchKind = ArcadeMatchKind.CrcMismatch;
            }
            else
            {
                var ext = Path.GetExtension(fileName).TrimStart('.').ToLower();

                matched = DequeueUnused(extensionBuckets, ext, usedPatches);
            }

            if (matched is not null)
                usedPatches.Add(matched);

            results.Add(new PatchMatchResult(fileName, fullPath, matched, matched?.DisplayName, matchKind, matchDetail));
        }

        return new MatchPlan(patchEntries, results);
    }

    private static Entry? FindAndRemoveDatMatch(LinkedList<Entry> candidates, HashSet<Entry> usedPatches, string patchBaseName)
    {
        var node = candidates.First;

        while (node is not null)
        {
            var next = node.Next;

            if (usedPatches.Contains(node.Value))
                candidates.Remove(node);
            else if (node.Value.FileNameWithoutExtension.Contains(patchBaseName, StringComparison.OrdinalIgnoreCase))
            {
                candidates.Remove(node);
                return node.Value;
            }

            node = next;
        }

        return null;
    }

    private static Entry? DequeueUnused(Dictionary<string, Queue<Entry>> buckets, string extension, HashSet<Entry> usedPatches)
    {
        var key = buckets.Keys.FirstOrDefault(k => k.Contains(extension, StringComparison.OrdinalIgnoreCase));

        if (key is null || !buckets.TryGetValue(key, out var queue))
            return null;

        while (queue.Count > 0)
        {
            var candidate = queue.Dequeue();

            if (!usedPatches.Contains(candidate))
                return candidate;
        }

        return null;
    }

    private static List<(string FileName, string FullPath, string Crc)> GetSourceEntries(string zipPath)
    {
        using var zip = ZipFile.OpenRead(zipPath);

        return [.. zip.Entries
            .Where(e => !string.IsNullOrEmpty(e.Name))
            .Select(e => (e.Name, $"{zipPath}|{e.FullName}", e.Crc32.ToString("x8")))];
    }

    private static List<Entry> GetPatchEntries(string path)
    {
        if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && File.Exists(path))
        {
            using var zip = ZipFile.OpenRead(path);

            return [.. zip.Entries
                .Where(e => !string.IsNullOrEmpty(e.Name) && e.Name.EndsWith(".ips", StringComparison.OrdinalIgnoreCase))
                .Select(e => new Entry
                {
                    DisplayName = e.Name,
                    ZipPath = path,
                    EntryPath = e.FullName
                })];
        }

        if (File.Exists(path))
            return path.EndsWith(".ips", StringComparison.OrdinalIgnoreCase) ? [new Entry { DisplayName = Path.GetFileName(path), EntryPath = path }] : [];

        if (Directory.Exists(path))
            return [.. Directory.GetFiles(path, "*.ips", SearchOption.AllDirectories)
                .Select(f => new Entry { DisplayName = Path.GetFileName(f), EntryPath = f })];

        return [];
    }

    private static List<(string FileName, string Content)> GetDatFiles(string patchPath)
    {
        if (patchPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && File.Exists(patchPath))
        {
            using var zip = ZipFile.OpenRead(patchPath);

            return [.. zip.Entries
                .Where(e => e.Name.EndsWith(".dat", StringComparison.OrdinalIgnoreCase))
                .Select(e =>
                {
                    using var stream = e.Open();
                    using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                    return (e.Name, reader.ReadToEnd());
                })];
        }

        if (Directory.Exists(patchPath))
            return [.. Directory.GetFiles(patchPath, "*.dat", SearchOption.AllDirectories)
                .Select(f => (Path.GetFileName(f), File.ReadAllText(f, Encoding.UTF8)))];

        return [];
    }
}