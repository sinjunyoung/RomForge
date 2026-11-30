namespace RomForge.Core.Services.Browser;

public sealed class BrowserHistory
{
    private readonly Stack<string> _back = new();
    private readonly Stack<string> _forward = new();

    public bool CanGoBack => _back.Count > 0;

    public bool CanGoForward => _forward.Count > 0;

    public void Visit(string current)
    {
        _back.Push(current);
        _forward.Clear();
    }

    public string GoBack(string current)
    {
        _forward.Push(current);

        return _back.Pop();
    }

    public string GoForward(string current)
    {
        _back.Push(current);

        return _forward.Pop();
    }

    public void Clear()
    {
        _back.Clear();
        _forward.Clear();
    }
}
