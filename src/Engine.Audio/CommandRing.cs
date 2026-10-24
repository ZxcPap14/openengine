using System.Numerics;

namespace OpenEngine.Audio;

/// <summary>One queued operation from the main thread to the mixing thread.</summary>
internal enum CommandKind : byte
{
    Play,
    Stop,
    Paused,
    VoiceVolume,
    BusVolume,
    Listener,
}

/// <summary>
/// A queued operation. One flat struct for every kind: the ring stores plain values and must
/// never box, so unrelated fields ride along unused.
/// </summary>
internal struct Command
{
    public CommandKind Kind;
    public Contracts.Audio.VoiceHandle Voice;
    public Contracts.Audio.AudioBus Bus;
    public Vector2 Position;
    public float Amount;
    public bool Flag;
}

/// <summary>
/// Bounded single-producer single-consumer ring: the main thread queues commands, the mixing
/// thread drains them. Overflow drops the command and counts it instead of blocking; a lost
/// one-shot sound is better than a stalled game loop.
/// </summary>
/// <remarks>
/// Ordering follows the SPSC protocol: the producer writes the slot first and publishes it with
/// a volatile head write, the consumer reads the head with a volatile read and clears the slot
/// by advancing the tail. Each side touches only its own cursor with plain writes otherwise.
/// </remarks>
internal sealed class CommandRing
{
    private readonly Command[] _slots;
    private int _head;
    private int _tail;

    /// <summary>Creates a ring holding <paramref name="capacity"/> commands.</summary>
    /// <param name="capacity">Slot count; a power of two keeps the wrap cheap. The default
    /// covers two full voice pools, so plays can never be the ones to hit the ceiling.</param>
    public CommandRing(int capacity = 1024) => _slots = new Command[capacity];

    /// <summary>Commands queued by the producer but not yet drained by the consumer.</summary>
    public int Count
    {
        get
        {
            var diff = Volatile.Read(ref _head) - Volatile.Read(ref _tail);
            if (diff < 0)
            {
                diff += _slots.Length;
            }

            return diff;
        }
    }

    /// <summary>How many commands were dropped because the ring was full.</summary>
    public long Dropped { get; private set; }

    /// <summary>True when the consumer has taken every queued command.</summary>
    public bool IsDrained => Volatile.Read(ref _head) == Volatile.Read(ref _tail);

    /// <summary>Queues a command; returns false and counts a drop when the ring is full.</summary>
    /// <param name="command">The command.</param>
    /// <returns>Whether it fit.</returns>
    public bool TryEnqueue(in Command command)
    {
        var head = _head;
        var next = head + 1;
        if (next >= _slots.Length)
        {
            next = 0;
        }

        if (next == Volatile.Read(ref _tail))
        {
            Dropped++;
            return false;
        }

        _slots[head] = command;
        Volatile.Write(ref _head, next);
        return true;
    }

    /// <summary>
    /// Drains every queued command. The ring must be drained from one thread only; in the device
    /// that is the mixing thread, in tests the caller's thread.
    /// </summary>
    /// <param name="apply">Receives each command in queue order.</param>
    /// <param name="context">Passed through to <paramref name="apply"/>.</param>
    public void Drain(ActionRef apply, Mixer context)
    {
        var tail = _tail;
        while (tail != Volatile.Read(ref _head))
        {
            apply(context, ref _slots[tail]);
            tail++;
            if (tail >= _slots.Length)
            {
                tail = 0;
            }

            Volatile.Write(ref _tail, tail);
        }
    }

    /// <summary>Callback that applies one drained command.</summary>
    /// <param name="mixer">The mixer the drain feeds.</param>
    /// <param name="command">The command; the slot is cleared by the tail advance afterwards.</param>
    internal delegate void ActionRef(Mixer mixer, ref Command command);
}
