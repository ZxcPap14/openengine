namespace OpenEngine.Core.Events;

/// <summary>
/// A typed event channel: gameplay rules publish fixed-size events during the logic phase, and a
/// subscriber reads them back after, in publication order. Overflow drops the new event and
/// counts it — the queue never blocks and never allocates after construction.
/// </summary>
/// <remarks>
/// Plain data by the precedent of the input actions; the audio command ring is the precedent for
/// drop-with-counter instead of blocking. There is deliberately no global event registry: each
/// event type is one channel the owner passes to publishers and subscribers explicitly.
/// </remarks>
public sealed class EventChannel<T>
    where T : unmanaged
{
    private readonly T[] _items;
    private int _head;
    private int _count;

    /// <summary>Creates a queue holding up to <paramref name="capacity"/> unread events.</summary>
    public EventChannel(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _items = new T[capacity];
    }

    /// <summary>Number of unread events.</summary>
    public int Count => _count;

    /// <summary>Number of events dropped by overflow since construction or the last reset.</summary>
    public int Dropped { get; private set; }

    /// <summary>Appends an event; when the queue is full the event is dropped and counted.</summary>
    public void Publish(in T item)
    {
        if (_count == _items.Length)
        {
            Dropped++;
            return;
        }

        _items[(_head + _count) % _items.Length] = item;
        _count++;
    }

    /// <summary>Reads the oldest unread event.</summary>
    public bool TryRead(out T item)
    {
        if (_count == 0)
        {
            item = default;
            return false;
        }

        item = _items[_head];
        _head = (_head + 1) % _items.Length;
        _count--;
        return true;
    }

    /// <summary>Discards unread events and the overflow counter; the buffer is reused.</summary>
    public void Reset()
    {
        _head = 0;
        _count = 0;
        Dropped = 0;
    }
}
