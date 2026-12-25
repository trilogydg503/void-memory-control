using System.Globalization;
using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Presentation;

namespace VoidMemoryControl.Tests;

[TestClass]
public sealed class MemorySummaryTests
{
    private const ulong GiB = 1UL << 30;
    private static readonly DateTimeOffset At = new(2026, 10, 16, 11, 22, 54, TimeSpan.FromHours(2));

    [TestMethod]
    public void Format_ReportsSnapshotValuesOriginalInstantAndDefinitions()
    {
        var text = MemorySummary.Format(new(At, new PhysicalMemory(32 * GiB, 20 * GiB, 37), new CommitCharge(14 * GiB, 40 * GiB), []));

        StringAssert.Contains(text, "2026-10-16T09:22:54.0000000+00:00");
        StringAssert.Contains(text, "Total physical: 32.0 GiB");
        StringAssert.Contains(text, "In use (total minus available): 12.0 GiB");
        StringAssert.Contains(text, "Available: 20.0 GiB");
        StringAssert.Contains(text, "Memory load (OS-reported): 37 %");
        StringAssert.Contains(text, "Commit used: 14.0 GiB");
        StringAssert.Contains(text, "Commit limit: 40.0 GiB");
        StringAssert.Contains(text, "GlobalMemoryStatusEx");
        StringAssert.Contains(text, "GetPerformanceInfo");
        StringAssert.Contains(text, "copying does not take a fresh reading");
        StringAssert.Contains(text, "High RAM usage alone");
        StringAssert.Contains(text, MemoryReadout.InUseDefinition);
        Assert.IsFalse(text.Contains("may differ from Task Manager", StringComparison.Ordinal));
    }

    [TestMethod]
    public void InUseDefinition_NamesFormulaSourceAndModifiedPageDifference()
    {
        StringAssert.Contains(MemoryReadout.InUseDefinition, "total minus available");
        StringAssert.Contains(MemoryReadout.InUseDefinition, "GlobalMemoryStatusEx");
        StringAssert.Contains(MemoryReadout.InUseDefinition, "modified pages");
        StringAssert.Contains(MemoryReadout.InUseDefinition, "Task Manager");
    }

    [TestMethod]
    public void Format_PartialSourcesRemainUnavailableButRealZeroRemainsZero()
    {
        var partial = MemorySummary.Format(new(At, new PhysicalMemory(GiB, GiB, 0), null, ["commit failed"]));
        var failed = MemorySummary.Format(new(At, null, null, ["sources failed"]));

        StringAssert.Contains(partial, "In use (total minus available): 0 B");
        StringAssert.Contains(partial, "Memory load (OS-reported): 0 %");
        StringAssert.Contains(partial, "Commit used: unavailable");
        StringAssert.Contains(partial, "physical available; commit unavailable");
        StringAssert.Contains(failed, "Total physical: unavailable");
        StringAssert.Contains(failed, "physical unavailable; commit unavailable");
    }

    [TestMethod]
    public void Format_ExcludesRawDiagnosticsAndKeepsOutputBounded()
    {
        var sensitive = @"C:\Private\sensitive-project.exe";
        var text = MemorySummary.Format(new(At, null, null, [sensitive, new string('x', 10_000)]));

        Assert.IsFalse(text.Contains(sensitive, StringComparison.Ordinal));
        // Bounded and far below the 10,000-character issue; page-list lines (patch 0041) need ~2040.
        Assert.IsLessThan(2600, text.Length);
    }

    [TestMethod]
    public void Format_UsesConsistentUnitsAndDecimalSeparatorAcrossCultures()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var text = MemorySummary.Format(new(At, new PhysicalMemory(3 * GiB, GiB + GiB / 2, 50), null, []));
            StringAssert.Contains(text, "Available: 1.5 GiB");
            StringAssert.Contains(text, "Units: IEC");
        }
        finally { CultureInfo.CurrentCulture = before; }
    }
}
