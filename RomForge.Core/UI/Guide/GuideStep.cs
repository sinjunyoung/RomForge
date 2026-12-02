using System.ComponentModel;

namespace RomForge.Core.UI.Guide;

public sealed class GuideStep(string targetKey, Func<string> text, INotifyPropertyChanged? source = null, Func<bool>? isCompleted = null)
{
    public string TargetKey { get; } = targetKey;

    public Func<string> Text { get; } = text;

    public INotifyPropertyChanged? Source { get; } = source;

    public Func<bool>? IsCompleted { get; } = isCompleted;
}
