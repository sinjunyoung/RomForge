using System.IO;

namespace NSW.Core.Services;

public static class BrowserTrace
{
    private static readonly Lock _lock = new();

    private static readonly string _path = Path.Combine(AppContext.BaseDirectory, "browser-trace.log");

    public static void Write(string message)
    {
        try
        {
            lock (_lock)
                File.AppendAllText(_path, $"{DateTime.Now:HH:mm:ss.fff} [{Environment.CurrentManagedThreadId}] {message}{Environment.NewLine}");
        }
        catch
        {
        }
    }
}
