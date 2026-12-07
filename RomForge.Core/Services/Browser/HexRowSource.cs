using System.Collections;
using System.IO;

namespace RomForge.Core.Services.Browser;

public sealed class HexRowSource(Stream stream) : IList, IDisposable
{
    public int Count { get; } = (int)Math.Min(int.MaxValue, (stream.Length + HexRow.BytesPerRow - 1) / HexRow.BytesPerRow);

    public bool IsReadOnly => true;

    public bool IsFixedSize => true;

    public bool IsSynchronized => false;

    public object SyncRoot => this;

    public object? this[int index]
    {
        get => Read(index);
        set => throw new NotSupportedException();
    }

    public int IndexOf(object? value) => value is HexRow row ? (int)(row.Offset / HexRow.BytesPerRow) : -1;

    public bool Contains(object? value) => IndexOf(value) >= 0;

    public void CopyTo(Array array, int index)
    {
        foreach (var row in this)
            array.SetValue(row, index++);
    }

    public IEnumerator GetEnumerator()
    {
        for (int i = 0; i < Count; i++)
            yield return Read(i);
    }

    public int Add(object? value) => throw new NotSupportedException();

    public void Insert(int index, object? value) => throw new NotSupportedException();

    public void Remove(object? value) => throw new NotSupportedException();

    public void RemoveAt(int index) => throw new NotSupportedException();

    public void Clear() => throw new NotSupportedException();

    public void Dispose() => stream.Dispose();

    private HexRow Read(int index)
    {
        if ((uint)index >= (uint)Count)
            throw new ArgumentOutOfRangeException(nameof(index));

        long offset = (long)index * HexRow.BytesPerRow;
        byte[] bytes = new byte[(int)Math.Min(HexRow.BytesPerRow, stream.Length - offset)];

        stream.Position = offset;
        stream.ReadExactly(bytes);

        return new HexRow(offset, bytes);
    }
}
