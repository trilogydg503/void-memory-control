using System.ComponentModel;
using VoidMemoryControl.Core.Processes;
using VoidMemoryControl.Core.Time;

namespace VoidMemoryControl.Windows.Processes;

/// <summary>
/// Query-only process inventory with per-field failure isolation, single-handle identity,
/// cancellation checkpoints and a cooperative two-second capture budget. No polling or logging.
/// </summary>
public sealed class WindowsProcessInventory : IProcessInventory
{
    private static readonly TimeSpan DefaultBudget = TimeSpan.FromSeconds(2);
    private readonly IClock _clock;
    private readonly IProcessQuery _query;
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _budget;
    private int _capturing;

    public WindowsProcessInventory(IClock clock)
        : this(clock, new Win32ProcessQuery(), TimeProvider.System, DefaultBudget) { }

    internal WindowsProcessInventory(IClock clock, IProcessQuery query, TimeProvider timeProvider, TimeSpan budget)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(timeProvider);
        if (budget <= TimeSpan.Zero || budget > TimeSpan.FromSeconds(30))
        {
            throw new ArgumentOutOfRangeException(nameof(budget));
        }

        _clock = clock;
        _query = query;
        _timeProvider = timeProvider;
        _budget = budget;
    }

    public ProcessInventorySnapshot Capture(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Interlocked.CompareExchange(ref _capturing, 1, 0) != 0)
        {
            throw new InvalidOperationException("A process inventory capture is already running.");
        }

        try
        {
            return CaptureCore(cancellationToken);
        }
        finally
        {
            Volatile.Write(ref _capturing, 0);
        }
    }

    private ProcessInventorySnapshot CaptureCore(CancellationToken cancellationToken)
    {
        var started = _timeProvider.GetTimestamp();
        var timestamp = _clock.UtcNow;
        var processes = new List<ProcessReading>();
        var issues = new List<string>();

        void Checkpoint()
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_timeProvider.GetElapsedTime(started) >= _budget)
            {
                throw new CaptureBudgetExceededException();
            }
        }

        try
        {
            Checkpoint();
            var ids = _query.EnumerateIds(cancellationToken);
            Checkpoint();
            foreach (var processId in ids)
            {
                Checkpoint();
                processes.Add(ReadProcess(processId, Checkpoint));
            }
        }
        catch (CaptureBudgetExceededException)
        {
            issues.Add("Process capture time budget reached; the list is partial. Refresh to try again.");
        }
        catch (Exception ex) when (IsSourceFailure(ex))
        {
            issues.Add(Failure("Process list", ex));
        }

        return new ProcessInventorySnapshot(timestamp, processes.AsReadOnly(), issues.AsReadOnly());
    }

    private ProcessReading ReadProcess(uint processId, Action checkpoint)
    {
        var issues = new List<string>();
        try
        {
            using var handle = _query.Open(processId);
            checkpoint();
            DateTimeOffset? creation = TryRead(handle.ReadCreationTime, "Creation time", out var created) ? created : null;
            ProcessMemoryUsage? memory = TryRead(handle.ReadMemory, "Memory", out var usage) ? usage : null;
            var path = TryRead(handle.ReadExecutablePath, "Executable path", out var executable) ? executable : null;
            var name = path is null ? null : Path.GetFileName(path);
            return new ProcessReading(processId, name, memory?.WorkingSetBytes, memory?.PrivateBytes,
                creation, path, issues.AsReadOnly());

            bool TryRead<T>(Func<T> query, string label, out T value)
            {
                checkpoint();
                try
                {
                    value = query();
                    checkpoint();
                    return true;
                }
                catch (Exception ex) when (IsSourceFailure(ex))
                {
                    checkpoint();
                    issues.Add(Failure(label, ex));
                    value = default!;
                    return false;
                }
            }
        }
        catch (Exception ex) when (IsSourceFailure(ex))
        {
            checkpoint();
            issues.Add(Failure("Process", ex));
            return new ProcessReading(processId, null, null, null, null, null, issues.AsReadOnly());
        }
    }

    // Numeric error codes explain access/exit failures without leaking executable paths in diagnostics.
    private static string Failure(string label, Exception error) => error switch
    {
        Win32Exception native => $"{label} unavailable (Win32 error {native.NativeErrorCode}). The process may be inaccessible or have exited.",
        InvalidDataException => $"{label} unavailable (invalid native data or capacity exceeded).",
        _ => $"{label} unavailable ({error.GetType().Name}).",
    };

    private static bool IsSourceFailure(Exception error) => error is Win32Exception or InvalidDataException
        or ArgumentOutOfRangeException or OverflowException or DllNotFoundException or EntryPointNotFoundException;

    private sealed class CaptureBudgetExceededException : Exception { }
}
