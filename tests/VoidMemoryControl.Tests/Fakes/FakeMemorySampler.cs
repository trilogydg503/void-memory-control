using VoidMemoryControl.Core.Memory;

namespace VoidMemoryControl.Tests.Fakes;

/// <summary>Returns queued snapshots in order, then repeats the last one.</summary>
public sealed class FakeMemorySampler(params MemorySnapshot[] snapshots) : IMemorySampler
{
    private readonly Queue<MemorySnapshot> _queue = new(snapshots);
    private MemorySnapshot? _last;

    public int SampleCount { get; private set; }

    public MemorySnapshot Sample()
    {
        SampleCount++;
        if (_queue.TryDequeue(out var next))
        {
            _last = next;
        }

        return _last ?? throw new InvalidOperationException("FakeMemorySampler has no snapshots.");
    }
}
