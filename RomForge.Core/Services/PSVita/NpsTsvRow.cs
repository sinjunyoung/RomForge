namespace RomForge.Core.Services.PSVita;

public sealed class NpsTsvRow(Dictionary<string, int> index, string[] parts)
{
    public string this[string column] => index.TryGetValue(column, out int i) && i < parts.Length ? parts[i].Trim() : string.Empty;
}