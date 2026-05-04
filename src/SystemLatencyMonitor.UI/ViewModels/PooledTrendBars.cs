using System.Buffers;
using System.Runtime.CompilerServices;

namespace SystemLatencyMonitor.UI.ViewModels;

internal sealed class PooledTrendBars : IReadOnlyList<TrendBarViewModel>, IDisposable
{
    private readonly ArrayPool<TrendBarViewModel> _pool;
    private readonly TrendBarViewModel[] _buffer;
    private bool _disposed;

    public PooledTrendBars(int count, ArrayPool<TrendBarViewModel>? pool = null)
    {
        _pool = pool ?? ArrayPool<TrendBarViewModel>.Shared;
        _buffer = count == 0 ? [] : _pool.Rent(count);
        Count = count;
    }

    public int Count { get; }

    public TrendBarViewModel this[int index]
    {
        get => _buffer[index];
        set => _buffer[index] = value;
    }

    public Enumerator GetEnumerator() => new(_buffer, Count);

    IEnumerator<TrendBarViewModel> IEnumerable<TrendBarViewModel>.GetEnumerator() => new Enumerator(_buffer, Count);

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => new Enumerator(_buffer, Count);

    public void Dispose()
    {
        if (_disposed || _buffer.Length == 0)
        {
            return;
        }

        _disposed = true;
        _pool.Return(_buffer, clearArray: RuntimeHelpers.IsReferenceOrContainsReferences<TrendBarViewModel>());
    }

    public struct Enumerator : IEnumerator<TrendBarViewModel>
    {
        private readonly TrendBarViewModel[] _buffer;
        private readonly int _count;
        private int _index;

        internal Enumerator(TrendBarViewModel[] buffer, int count)
        {
            _buffer = buffer;
            _count = count;
            _index = -1;
        }

        public bool MoveNext() => ++_index < _count;

        public readonly TrendBarViewModel Current => _buffer[_index];

        readonly object? System.Collections.IEnumerator.Current => Current;

        public void Reset() => _index = -1;

        public readonly void Dispose() { }
    }
}
