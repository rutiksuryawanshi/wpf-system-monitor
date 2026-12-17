namespace Monitoring.Core;

/// <summary>Bounded ring buffer. Enumeration and mutation are confined to one owner thread.</summary>
public sealed class RollingHistory<T>
{
    private readonly T[] _entries;
    private int _start;

    public RollingHistory(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _entries = new T[capacity];
    }

    public int Count { get; private set; }
    public int Capacity => _entries.Length;

    public void Add(T value)
    {
        _entries[(_start + Count) % Capacity] = value;
        if (Count == Capacity)
            _start = (_start + 1) % Capacity;
        else
            Count++;
    }

    public IEnumerable<T> InOrder()
    {
        for (var index = 0; index < Count; index++)
            yield return _entries[(_start + index) % Capacity];
    }
}
