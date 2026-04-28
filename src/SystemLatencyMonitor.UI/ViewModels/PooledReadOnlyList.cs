using System.Buffers;
using System.Runtime.CompilerServices;

namespace SystemLatencyMonitor.UI.ViewModels;

internal sealed class PooledReadOnlyList<T> : IReadOnlyList<T>, IDisposable
{
    private readonly T[] _buffer;
    private bool _disposed;

    public PooledReadOnlyList(int count)
    {
        _buffer = count == 0 ? Array.Empty<T>() : ArrayPool<T>.Shared.Rent(count);
        Count = count;
    }

    public int Count { get; }

    public T this[int index]
    {
        get => _buffer[index];
        set => _buffer[index] = value;
    }

    public Enumerator GetEnumerator() => new(_buffer, Count);

    IEnumerator<T> IEnumerable<T>.GetEnumerator() => new Enumerator(_buffer, Count);

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => new Enumerator(_buffer, Count);

    public void Dispose()
    {
        if (_disposed || _buffer.Length == 0)
        {
            return;
        }

        _disposed = true;
        ArrayPool<T>.Shared.Return(_buffer, clearArray: RuntimeHelpers.IsReferenceOrContainsReferences<T>());
    }

    public struct Enumerator : IEnumerator<T>
    {
        private readonly T[] _buffer;
        private readonly int _count;
        private int _index;

        internal Enumerator(T[] buffer, int count)
        {
            _buffer = buffer;
            _count = count;
            _index = -1;
        }

        public bool MoveNext() => ++_index < _count;

        public readonly T Current => _buffer[_index];

        readonly object? System.Collections.IEnumerator.Current => Current;

        public void Reset() => _index = -1;

        public readonly void Dispose() { }
    }
}
