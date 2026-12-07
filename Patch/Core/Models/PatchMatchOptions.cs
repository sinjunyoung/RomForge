using System.Text.RegularExpressions;

namespace Patch.Core.Models;

public sealed class PatchMatchOptions(IReadOnlyList<PatchTargetRule> targetRules, IReadOnlyList<string> nameStrips)
{
    public static readonly PatchMatchOptions Empty = new([], []);

    private readonly Regex[] _nameStrips = [.. nameStrips.Select(TryCreate).OfType<Regex>()];

    public IReadOnlyList<PatchTargetRule> TargetRules { get; } = targetRules;

    public PatchMatchOptions WithNameStrips(IReadOnlyList<string> nameStrips) => new(TargetRules, nameStrips);

    public string StripName(string baseName)
    {
        foreach (var strip in _nameStrips)
        {
            string stripped = strip.Replace(baseName, string.Empty);

            if (stripped.Length > 0 && stripped != baseName)
                return stripped;
        }

        return baseName;
    }

    private static Regex? TryCreate(string pattern)
    {
        try
        {
            return new Regex($"(?:{pattern})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
