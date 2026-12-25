using System.Diagnostics;
using System.Runtime.InteropServices;
using VoidMemoryControl.Core.Time;
using VoidMemoryControl.Windows.Processes;

namespace VoidMemoryControl.Tests;

/// <summary>Read-only real-host checks. No child processes, actions or process inventories in logs.</summary>
[TestClass]
[TestCategory("RealHost")]
public sealed class Win32ProcessInventoryTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Capture_RealHostContainsCurrentProcessWithConsistentIdentity()
    {
        using var current = Process.GetCurrentProcess();
        var inventory = new WindowsProcessInventory(SystemClock.Instance);
        var timer = Stopwatch.StartNew();

        var result = inventory.Capture();

        timer.Stop();
        Assert.IsEmpty(result.Issues, string.Join("; ", result.Issues));
        var own = result.Processes.Single(p => p.ProcessId == (uint)Environment.ProcessId);
        Assert.IsEmpty(own.Issues, string.Join("; ", own.Issues));
        Assert.AreEqual(Path.GetFileName(Environment.ProcessPath), own.ExecutableName);
        Assert.AreEqual(Environment.ProcessPath, own.ExecutablePath);
        Assert.AreEqual(new DateTimeOffset(current.StartTime.ToUniversalTime()), own.CreationTime);
        Assert.IsNotNull(own.Identity);
        Assert.IsGreaterThan(0UL, own.WorkingSetBytes.GetValueOrDefault());
        Assert.IsGreaterThan(0UL, own.PrivateBytes.GetValueOrDefault());
        TestContext.WriteLine($"Read-only inventory: {result.Processes.Count} rows, {timer.Elapsed.TotalMilliseconds:0.0} ms. No names or paths logged.");
    }

    [TestMethod]
    public void NativeQuery_IdlePidFailsWithoutElevationOrFallback()
    {
        var query = new Win32ProcessQuery();

        var error = Assert.ThrowsExactly<System.ComponentModel.Win32Exception>(() => query.Open(0));

        Assert.AreEqual(87, error.NativeErrorCode);
    }

    [TestMethod]
    public void NativeMemoryCounters_UseCorrectX64Layout()
    {
        Assert.AreEqual(8, IntPtr.Size);
        Assert.AreEqual(80, Marshal.SizeOf<ProcessNativeMethods.MemoryCounters>());
        Assert.AreEqual(new IntPtr(16), Marshal.OffsetOf<ProcessNativeMethods.MemoryCounters>("WorkingSetSize"));
        Assert.AreEqual(new IntPtr(72), Marshal.OffsetOf<ProcessNativeMethods.MemoryCounters>(
            nameof(ProcessNativeMethods.MemoryCounters.PrivateUsage)));
    }
}
