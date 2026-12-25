using VoidMemoryControl.Core.Threading;

namespace VoidMemoryControl.Tests;

[TestClass]
public sealed class LatestValueDispatcherTests
{
    [TestMethod]
    public void Publish_OneHundredThousandUpdatesScheduleOnlyOneLatestValue()
    {
        var queued = new Queue<Action>();
        var received = new List<int>();
        using var delivery = new LatestValueDispatcher<int>(queued.Enqueue, received.Add);
        for (var value = 0; value < 100_000; value++) delivery.Publish(value);

        Assert.HasCount(1, queued);
        queued.Dequeue()();
        CollectionAssert.AreEqual(new[] { 99_999 }, received);
        Assert.IsEmpty(queued);
    }

    [TestMethod]
    public void Publish_DuringDeliverySchedulesOnlyOneSuccessor()
    {
        var queued = new Queue<Action>();
        var received = new List<int>();
        LatestValueDispatcher<int>? delivery = null;
        delivery = new(queued.Enqueue, value =>
        {
            received.Add(value);
            if (value == 1) { delivery!.Publish(2); delivery.Publish(3); }
        });
        using (delivery)
        {
            delivery.Publish(1);
            queued.Dequeue()();
            Assert.HasCount(1, queued);
            queued.Dequeue()();
            CollectionAssert.AreEqual(new[] { 1, 3 }, received);
        }
    }

    [TestMethod]
    public void Dispose_DropsPendingAndFutureValues()
    {
        var queued = new Queue<Action>();
        var received = new List<int>();
        var delivery = new LatestValueDispatcher<int>(queued.Enqueue, received.Add);
        delivery.Publish(1);
        delivery.Dispose();
        delivery.Publish(2);
        queued.Dequeue()();

        Assert.IsEmpty(received);
        Assert.IsEmpty(queued);
    }

    [TestMethod]
    public void Publish_SchedulerFailureDoesNotPermanentlyBlockLaterDelivery()
    {
        var fail = true;
        var queued = new Queue<Action>();
        var received = new List<int>();
        using var delivery = new LatestValueDispatcher<int>(action =>
        {
            if (fail) throw new InvalidOperationException("test scheduler failure");
            queued.Enqueue(action);
        }, received.Add);

        Assert.ThrowsExactly<InvalidOperationException>(() => delivery.Publish(1));
        fail = false;
        delivery.Publish(2);
        queued.Dequeue()();
        CollectionAssert.AreEqual(new[] { 2 }, received);
    }
}
