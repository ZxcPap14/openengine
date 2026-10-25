using OpenEngine.Core.Events;
using Xunit;

namespace OpenEngine.Core.Tests;

public class EventChannelTests
{
    private readonly record struct Ping(int Value);

    [Fact]
    public void Events_come_back_in_publication_order()
    {
        var queue = new EventChannel<Ping>(8);
        queue.Publish(new Ping(1));
        queue.Publish(new Ping(2));
        queue.Publish(new Ping(3));

        Assert.True(queue.TryRead(out var first));
        Assert.True(queue.TryRead(out var second));
        Assert.True(queue.TryRead(out var third));
        Assert.Equal(1, first.Value);
        Assert.Equal(2, second.Value);
        Assert.Equal(3, third.Value);
        Assert.False(queue.TryRead(out _));
    }

    [Fact]
    public void Overflow_drops_the_new_event_and_counts_it()
    {
        var queue = new EventChannel<Ping>(2);
        queue.Publish(new Ping(1));
        queue.Publish(new Ping(2));
        queue.Publish(new Ping(3));

        Assert.Equal(2, queue.Count);
        Assert.Equal(1, queue.Dropped);
        Assert.True(queue.TryRead(out var first));
        Assert.True(queue.TryRead(out var second));
        Assert.Equal(1, first.Value);
        Assert.Equal(2, second.Value);
    }

    [Fact]
    public void Reading_wraps_around_the_ring()
    {
        var queue = new EventChannel<Ping>(2);
        for (var i = 0; i < 5; i++)
        {
            queue.Publish(new Ping(i));
            Assert.True(queue.TryRead(out var read));
            Assert.Equal(i, read.Value);
        }

        Assert.False(queue.TryRead(out _));
    }

    [Fact]
    public void Reset_discards_unread_events_and_the_drop_counter()
    {
        var queue = new EventChannel<Ping>(1);
        queue.Publish(new Ping(1));
        queue.Publish(new Ping(2));
        queue.Reset();

        Assert.Equal(0, queue.Count);
        Assert.Equal(0, queue.Dropped);
        Assert.False(queue.TryRead(out _));
    }

    [Fact]
    public void A_publish_and_drain_cycle_allocates_nothing()
    {
        var queue = new EventChannel<Ping>(256);
        var received = 0;

        // Warm-up, including the first enumeration of the delegate's closure.
        Cycle(queue, ref received);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var start = received;
        for (var i = 0; i < 10; i++)
        {
            Cycle(queue, ref received);
        }

        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
        Assert.Equal(start + 2560, received);
    }

    private static void Cycle(EventChannel<Ping> queue, ref int received)
    {
        for (var i = 0; i < 256; i++)
        {
            queue.Publish(new Ping(i));
        }

        while (queue.TryRead(out var ping))
        {
            received++;
        }
    }
}
