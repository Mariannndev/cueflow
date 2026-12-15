namespace Cueflow.Core;

/// <summary>Byte and item bounded LRU. The caller owns the lock.</summary>
internal sealed class CoverCache(long limit, StringComparer comparer)
{
    private readonly LinkedList<(string Key, byte[]? Bytes)> _lru = new();
    private readonly Dictionary<string, LinkedListNode<(string Key, byte[]? Bytes)>> _nodes = new(comparer);
    public long Bytes { get; private set; }

    public bool TryGetValue(string key, out byte[]? data)
    {
        if (!_nodes.TryGetValue(key, out var node)) { data = null; return false; }
        _lru.Remove(node);
        _lru.AddFirst(node);
        data = node.Value.Bytes;
        return true;
    }

    public void Put(string key, byte[]? data)
    {
        if (_nodes.Remove(key, out var old)) { Bytes -= old.Value.Bytes?.Length ?? 0; _lru.Remove(old); }
        if (data?.Length > limit) return;
        _nodes[key] = _lru.AddFirst((key, data));
        Bytes += data?.Length ?? 0;
        while ((Bytes > limit || _nodes.Count > 256) && _lru.Last is { } tail)
        {
            _nodes.Remove(tail.Value.Key);
            Bytes -= tail.Value.Bytes?.Length ?? 0;
            _lru.RemoveLast();
        }
    }

    public void Clear() { _lru.Clear(); _nodes.Clear(); Bytes = 0; }
}
