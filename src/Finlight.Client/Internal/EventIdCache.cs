namespace Finlight.Internal;

/// <summary>
/// The eventIds one stream has delivered (contract 3.3). Bounded and first in, first out: when full, the id added
/// first is forgotten; a hit does not refresh its place. A capacity of 0 or less remembers nothing. Safe to call
/// from several threads.
/// </summary>
internal sealed class EventIdCache
{
    private readonly object _lock = new();
    private readonly HashSet<string> _ids = [];
    private readonly Queue<string> _order = new();
    private readonly int _capacity;

    public EventIdCache(int capacity) => _capacity = Math.Min(capacity, FinlightConfig.MaxDedupeCacheSize);

    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _ids.Count;
            }
        }
    }

    /// <summary>Remembers the id.</summary>
    /// <param name="eventId">The frame's eventId.</param>
    /// <returns>False when it was already remembered (a duplicate to drop); true when it is new.</returns>
    public bool Add(string eventId)
    {
        if (_capacity <= 0)
        {
            return true;
        }

        lock (_lock)
        {
            if (!_ids.Add(eventId))
            {
                return false;
            }

            _order.Enqueue(eventId);
            while (_order.Count > _capacity)
            {
                _ids.Remove(_order.Dequeue());
            }

            return true;
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _ids.Clear();
            _order.Clear();
        }
    }
}
