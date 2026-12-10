using Common.Localization;

namespace WiiU.Core.Wup;

internal static class WupContentAssigner
{
    private const long MaxContentLength = (long)(0xBFFFFFFFL * 0.975);

    public static List<WupPackContent> Assign(WupFstNode root, IReadOnlyList<WupContentRule> rules)
    {
        var contents = new List<WupPackContent> { WupPackContent.CreateFst() };

        root.Content = contents[0];

        foreach (var rule in rules)
        {
            if (rule.OnePerFile)
                AssignPerFile(root, rule, contents);
            else
                new GroupedAssignment(rule, contents).Visit(root);
        }

        EnsureAssigned(root);

        return contents;
    }

    private static WupPackContent? AssignPerFile(WupFstNode directory, WupContentRule rule, List<WupPackContent> contents)
    {
        WupPackContent? last = null;

        foreach (var child in directory.Children)
        {
            if (child.IsDirectory)
            {
                WupPackContent? childLast = AssignPerFile(child, rule, contents);

                if (childLast is not null)
                    last = childLast;
            }
            else if (rule.IsMatch(child.RulePath))
            {
                WupPackContent content = rule.CreateContent((ushort)contents.Count);

                contents.Add(content);
                child.Content = content;
                last = content;
            }
        }

        if (last is not null)
            directory.Content = last;

        return last;
    }

    private static void EnsureAssigned(WupFstNode directory)
    {
        foreach (var child in directory.Children)
        {
            if (child.IsDirectory)
                EnsureAssigned(child);
            else if (child.Content is null)
                throw new InvalidDataException(Loc.S.ErrWupFileNotAssigned(child.RulePath.TrimStart('/')));
        }
    }

    private sealed class GroupedAssignment(WupContentRule rule, List<WupPackContent> contents)
    {
        private WupPackContent? _first;
        private WupPackContent? _current;
        private long _currentSize;

        public bool Visit(WupFstNode directory)
        {
            bool matched = false;

            foreach (var child in directory.Children)
            {
                if (child.IsDirectory)
                {
                    if (Visit(child))
                        matched = true;
                }
                else if (rule.IsMatch(child.RulePath))
                {
                    child.Content = Take(child.Length);
                    matched = true;
                }
            }

            if (matched)
                directory.Content = _first;

            return matched;
        }

        private WupPackContent Take(long length)
        {
            if (_current is null || (_currentSize > 0 && _currentSize + length > MaxContentLength))
            {
                _current = rule.CreateContent((ushort)contents.Count);
                _first ??= _current;
                _currentSize = 0;

                contents.Add(_current);
            }

            _currentSize += length;

            return _current;
        }
    }
}