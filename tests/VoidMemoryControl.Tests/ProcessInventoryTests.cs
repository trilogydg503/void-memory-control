using System.ComponentModel;
using VoidMemoryControl.Core.Processes;
using VoidMemoryControl.Tests.Fakes;
using VoidMemoryControl.Windows.Processes;

namespace VoidMemoryControl.Tests;

[TestClass]
public sealed class ProcessInventoryTests
{
    private static readonly DateTimeOffset At = DateTimeOffset.UnixEpoch.AddYears(50);
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(2);

    [TestMethod]
    public void Capture_CompleteReadingPreservesLargeValuesAndIdentity()
    {
        var handle = new FakeHandle { Memory = new(ulong.MaxValue, 0) };
        var query = new FakeQuery([42], _ => handle);
        var result = Inventory(query).Capture();

        Assert.AreEqual(At, result.Timestamp);
        Assert.IsEmpty(result.Issues);
        Assert.HasCount(1, result.Processes);
        var row = result.Processes[0];
        Assert.AreEqual(42u, row.ProcessId);
        Assert.AreEqual("音声.exe", row.ExecutableName);
        Assert.AreEqual((ulong?)ulong.MaxValue, row.WorkingSetBytes);
        Assert.AreEqual((ulong?)0, row.PrivateBytes);
        Assert.AreEqual(new ProcessIdentity(42, At), row.Identity);
        Assert.AreEqual(handle.Path, row.ExecutablePath);
        Assert.IsEmpty(row.Issues);
        Assert.AreEqual(1, query.OpenCount);
        Assert.AreEqual(3, handle.ReadCount);
        Assert.IsTrue(handle.Disposed);
    }

    [TestMethod]
    public void Capture_EmptyEnumerationDiffersFromEnumerationFailure()
    {
        var empty = Inventory(new FakeQuery([], _ => new FakeHandle())).Capture();
        var failed = Inventory(new FakeQuery([], _ => new FakeHandle())
        {
            OnEnumerate = () => throw new Win32Exception(5),
        }).Capture();

        Assert.IsEmpty(empty.Processes);
        Assert.IsEmpty(empty.Issues);
        Assert.IsEmpty(failed.Processes);
        Assert.HasCount(1, failed.Issues);
        StringAssert.Contains(failed.Issues[0], "Win32 error 5");
    }

    [TestMethod]
    public void Capture_AccessDeniedOrExitedProcessDoesNotHideHealthyNeighbors()
    {
        var healthy = new FakeHandle();
        var query = new FakeQuery([0, 4, 41, 42], pid => pid switch
        {
            0 or 41 => throw new Win32Exception(87),
            4 => throw new Win32Exception(5),
            _ => healthy,
        });

        var result = Inventory(query).Capture();

        Assert.IsEmpty(result.Issues);
        Assert.HasCount(4, result.Processes);
        foreach (var row in result.Processes.Take(3))
        {
            Assert.IsNull(row.ExecutableName);
            Assert.IsNull(row.WorkingSetBytes);
            Assert.IsNull(row.PrivateBytes);
            Assert.IsNull(row.CreationTime);
            Assert.IsNull(row.Identity);
            Assert.IsNull(row.ExecutablePath);
            Assert.HasCount(1, row.Issues);
        }

        Assert.IsNotNull(result.Processes[3].WorkingSetBytes);
        Assert.IsTrue(healthy.Disposed);
    }

    [TestMethod]
    public void Capture_EachFieldFailsIndependently()
    {
        var handles = new[]
        {
            new FakeHandle { CreationError = new Win32Exception(5) },
            new FakeHandle { MemoryError = new Win32Exception(299) },
            new FakeHandle { PathError = new Win32Exception(5) },
        };
        var result = Inventory(new FakeQuery([1, 2, 3], pid => handles[pid - 1])).Capture();

        Assert.IsNull(result.Processes[0].CreationTime);
        Assert.IsNull(result.Processes[0].Identity);
        Assert.IsNotNull(result.Processes[0].WorkingSetBytes);
        Assert.IsNotNull(result.Processes[0].ExecutablePath);
        Assert.IsNull(result.Processes[1].WorkingSetBytes);
        Assert.IsNull(result.Processes[1].PrivateBytes);
        Assert.IsNotNull(result.Processes[1].Identity);
        Assert.IsNotNull(result.Processes[1].ExecutablePath);
        Assert.IsNull(result.Processes[2].ExecutableName);
        Assert.IsNull(result.Processes[2].ExecutablePath);
        Assert.IsNotNull(result.Processes[2].WorkingSetBytes);
        Assert.IsNotNull(result.Processes[2].Identity);
        Assert.IsTrue(handles.All(h => h.Disposed));
        Assert.IsTrue(result.Processes.All(p => p.Issues.Count == 1));
    }

    [TestMethod]
    public void Capture_AllFieldsFailAfterOpenStillDisposesHandle()
    {
        var handle = new FakeHandle
        {
            CreationError = new Win32Exception(6),
            MemoryError = new Win32Exception(6),
            PathError = new Win32Exception(6),
        };

        var row = Inventory(new FakeQuery([10], _ => handle)).Capture().Processes[0];

        Assert.IsNull(row.Identity);
        Assert.IsNull(row.WorkingSetBytes);
        Assert.IsNull(row.ExecutablePath);
        Assert.HasCount(3, row.Issues);
        Assert.IsTrue(handle.Disposed);
    }

    [TestMethod]
    public void Capture_PidReuseBetweenCapturesDoesNotReuseFieldsOrIdentity()
    {
        var generation = 0;
        var handles = new[]
        {
            new FakeHandle { Creation = At, Path = @"C:\Local\first.exe", Memory = new(1024, 2048) },
            new FakeHandle { Creation = At.AddSeconds(1), Path = @"C:\Local\second.exe", Memory = new(4096, 8192) },
        };
        var query = new FakeQuery([100], _ => handles[generation++]);
        var inventory = Inventory(query);

        var first = inventory.Capture().Processes[0];
        var second = inventory.Capture().Processes[0];

        Assert.AreNotEqual(first.Identity, second.Identity);
        Assert.AreEqual("first.exe", first.ExecutableName);
        Assert.AreEqual("second.exe", second.ExecutableName);
        Assert.AreEqual((ulong?)4096, second.WorkingSetBytes);
        Assert.AreEqual(2, query.OpenCount);
        Assert.IsTrue(handles.All(h => h.Disposed));
    }

    [TestMethod]
    public void Capture_CancelledBeforeStartDoesNotEnumerate()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var query = new FakeQuery([1], _ => new FakeHandle());

        Assert.ThrowsExactly<OperationCanceledException>(() => Inventory(query).Capture(cancellation.Token));
        Assert.AreEqual(0, query.EnumerationCount);
        Assert.AreEqual(0, query.OpenCount);
    }

    [TestMethod]
    public void Capture_CancellationDuringReadDisposesAndDoesNotReadNextField()
    {
        using var cancellation = new CancellationTokenSource();
        var handle = new FakeHandle { OnRead = cancellation.Cancel };
        var query = new FakeQuery([1, 2], _ => handle);
        var inventory = Inventory(query);

        Assert.ThrowsExactly<OperationCanceledException>(() => inventory.Capture(cancellation.Token));
        Assert.IsTrue(handle.Disposed);
        Assert.AreEqual(1, handle.ReadCount);
        Assert.AreEqual(1, query.OpenCount);
    }

    [TestMethod]
    public void Capture_BudgetExpiryReturnsPartialListAndDisposesInFlightHandle()
    {
        var time = new ManualTimeProvider();
        var handles = new[] { new FakeHandle(), new FakeHandle { OnRead = () => time.Advance(Budget) } };
        var query = new FakeQuery([1, 2, 3], pid => handles[pid - 1]);

        var result = Inventory(query, time).Capture();

        Assert.HasCount(1, result.Processes);
        Assert.HasCount(1, result.Issues);
        StringAssert.Contains(result.Issues[0], "partial");
        Assert.AreEqual(2, query.OpenCount);
        Assert.IsTrue(handles.All(h => h.Disposed));
    }

    [TestMethod]
    public void Capture_BudgetExpiryDuringEnumerationReturnsIssueNotEmptySuccess()
    {
        var time = new ManualTimeProvider();
        var query = new FakeQuery([1], _ => new FakeHandle()) { OnEnumerate = () => time.Advance(Budget) };

        var result = Inventory(query, time).Capture();

        Assert.IsEmpty(result.Processes);
        Assert.HasCount(1, result.Issues);
        Assert.AreEqual(0, query.OpenCount);
    }

    [TestMethod]
    public void Capture_OverlappingRequestIsRejectedAndGateRecovers()
    {
        WindowsProcessInventory? inventory = null;
        var query = new FakeQuery([], _ => new FakeHandle())
        {
            OnEnumerate = () => Assert.ThrowsExactly<InvalidOperationException>(() => inventory!.Capture()),
        };
        inventory = Inventory(query);

        Assert.IsEmpty(inventory.Capture().Issues);
        Assert.IsEmpty(inventory.Capture().Issues);
        Assert.AreEqual(2, query.EnumerationCount);
    }

    [TestMethod]
    public void Capture_UnexpectedBugPropagatesButDisposesAndReleasesGate()
    {
        var handle = new FakeHandle { MemoryError = new InvalidOperationException("synthetic bug") };
        var query = new FakeQuery([1], _ => handle);
        var inventory = Inventory(query);

        Assert.ThrowsExactly<InvalidOperationException>(() => inventory.Capture());
        Assert.IsTrue(handle.Disposed);
        handle.MemoryError = null;
        Assert.HasCount(1, inventory.Capture().Processes);
    }

    [TestMethod]
    public void Capture_IssuesDoNotContainSensitivePathsFromExceptions()
    {
        const string sensitivePath = @"C:\Private\Secret\project.exe";
        var handle = new FakeHandle { PathError = new Win32Exception(5, sensitivePath) };

        var result = Inventory(new FakeQuery([1], _ => handle)).Capture();

        Assert.IsFalse(result.Processes[0].Issues.Any(i => i.Contains(sensitivePath, StringComparison.Ordinal)));
        StringAssert.Contains(result.Processes[0].Issues[0], "Win32 error 5");
    }

    [TestMethod]
    public void Constructor_RejectsInvalidBudget()
    {
        foreach (var budget in new[] { TimeSpan.Zero, TimeSpan.FromSeconds(-1), TimeSpan.FromSeconds(31) })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WindowsProcessInventory(
                new FakeClock(At), new FakeQuery([], _ => new FakeHandle()), TimeProvider.System, budget));
        }
    }

    private static WindowsProcessInventory Inventory(IProcessQuery query, TimeProvider? timeProvider = null) =>
        new(new FakeClock(At), query, timeProvider ?? TimeProvider.System, Budget);

    private sealed class ManualTimeProvider : TimeProvider
    {
        private long _ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _ticks;
        public void Advance(TimeSpan elapsed) => _ticks += elapsed.Ticks;
    }

    private sealed class FakeQuery(IReadOnlyList<uint> ids, Func<uint, IProcessQueryHandle> open) : IProcessQuery
    {
        public Action? OnEnumerate { get; init; }
        public int EnumerationCount { get; private set; }
        public int OpenCount { get; private set; }

        public IReadOnlyList<uint> EnumerateIds(CancellationToken cancellationToken)
        {
            EnumerationCount++;
            OnEnumerate?.Invoke();
            cancellationToken.ThrowIfCancellationRequested();
            return ids;
        }

        public IProcessQueryHandle Open(uint processId)
        {
            OpenCount++;
            return open(processId);
        }
    }

    private sealed class FakeHandle : IProcessQueryHandle
    {
        public DateTimeOffset Creation { get; init; } = At;
        public ProcessMemoryUsage Memory { get; init; } = new(1024, 2048);
        public string Path { get; init; } = @"C:\Local\音声.exe";
        public Exception? CreationError { get; init; }
        public Exception? MemoryError { get; set; }
        public Exception? PathError { get; init; }
        public Action? OnRead { get; init; }
        public bool Disposed { get; private set; }
        public int ReadCount { get; private set; }

        public DateTimeOffset ReadCreationTime() => Read(Creation, CreationError);
        public ProcessMemoryUsage ReadMemory() => Read(Memory, MemoryError);
        public string ReadExecutablePath() => Read(Path, PathError);
        public void Dispose() => Disposed = true;

        private T Read<T>(T value, Exception? error)
        {
            ReadCount++;
            OnRead?.Invoke();
            if (error is not null)
            {
                throw error;
            }

            return value;
        }
    }
}
