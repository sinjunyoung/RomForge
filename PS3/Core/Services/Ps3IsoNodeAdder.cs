using PS3.Core.Models;

namespace PS3.Core.Services;

public static class Ps3IsoNodeAdder
{
    public static Ps3IsoNode Add(Ps3IsoNode root, string path)
    {
        var parts = path.Split('/');
        var parent = root;
        var now = DateTime.UtcNow;

        for (int i = 0; i < parts.Length - 1; i++)
        {
            string name = parts[i];

            parent = parent.Children.FirstOrDefault(c => c.IsDirectory && c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? Ps3IsoTreeScanner.AddChild(parent, name, true, string.Empty, 0, now);
        }

        string fileName = parts[^1];

        return parent.Children.FirstOrDefault(c => !c.IsDirectory && c.Name.Equals(fileName, StringComparison.OrdinalIgnoreCase)) ?? Ps3IsoTreeScanner.AddChild(parent, fileName, false, path, 0, now);
    }
}