using Common.Localization;
using Common.Models;
using RomForge.Core.Models.PS3;
using System.Collections.ObjectModel;

namespace RomForge.Core.Services.PS3;

public static class Ps3EntryListOrganizer
{
    public static bool Add(ObservableCollection<Ps3RepackEntry> entries, Ps3RepackEntry row, Action<string, LogLevel> log)
    {
        if (row.Role is Ps3TitleRole.Base or Ps3TitleRole.Update)
        {
            var existing = entries.FirstOrDefault(e => e.Role == row.Role);

            if (existing is not null)
            {
                entries.Remove(existing);
                log(Loc.S.LogReplacingExistingKind(row.Kind), LogLevel.Info);
            }
        }
        else if (row.ContentId.Length > 0 && entries.Any(e => e.Role == Ps3TitleRole.Dlc && string.Equals(e.ContentId, row.ContentId, StringComparison.OrdinalIgnoreCase)))
            return false;

        entries.Add(row);
        Reorganize(entries);

        return true;
    }

    public static void RefreshKeyEditability(IReadOnlyList<Ps3RepackEntry> entries)
    {
        bool isoBase = entries.Any(e => e.Role == Ps3TitleRole.Base && e.IsIso);

        foreach (var entry in entries)
        {
            entry.IsKeyEditable = !entry.IsIso && !(isoBase && entry.Role == Ps3TitleRole.Update);

            if (!entry.IsKeyEditable)
                entry.Key = null;
        }
    }

    private static void Reorganize(ObservableCollection<Ps3RepackEntry> entries)
    {
        var ordered = entries
            .OrderBy(e => e.Role)
            .ThenBy(e => e.Role == Ps3TitleRole.Dlc ? e.ContentId : string.Empty, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (ordered.SequenceEqual(entries))
            return;

        entries.Clear();

        foreach (var entry in ordered)
            entries.Add(entry);
    }
}