using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace VoidMemoryControl.Windows.Processes;

internal sealed class Win32ProcessQuery : IProcessQuery
{
    private const int MaximumProcessCount = 65_536;
    private const int MaximumPathCharacters = 32_768;
    private const int InsufficientBuffer = 122;

    public IReadOnlyList<uint> EnumerateIds(CancellationToken cancellationToken)
    {
        for (var capacity = 1024; capacity <= MaximumProcessCount; capacity *= 2)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var ids = new uint[capacity];
            var size = checked((uint)(ids.Length * sizeof(uint)));
            if (!ProcessNativeMethods.EnumProcesses(ids, size, out var returned))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            if (returned > size || returned % sizeof(uint) != 0)
            {
                throw new InvalidDataException("Invalid process enumeration size.");
            }

            // Equality may mean truncation, so never claim this is a complete list.
            if (returned < size)
            {
                Array.Resize(ref ids, checked((int)(returned / sizeof(uint))));
                return ids;
            }
        }

        throw new InvalidDataException("Process enumeration capacity exceeded.");
    }

    public IProcessQueryHandle Open(uint processId)
    {
        var handle = ProcessNativeMethods.OpenProcess(ProcessNativeMethods.QueryLimitedInformation, false, processId);
        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastPInvokeError();
            handle.Dispose();
            throw new Win32Exception(error);
        }

        return new QueryHandle(handle);
    }

    private sealed class QueryHandle(SafeProcessHandle handle) : IProcessQueryHandle
    {
        public DateTimeOffset ReadCreationTime()
        {
            if (!ProcessNativeMethods.GetProcessTimes(handle, out var creation, out _, out _, out _))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            return DateTimeOffset.FromFileTime(creation).ToUniversalTime();
        }

        public ProcessMemoryUsage ReadMemory()
        {
            var size = (uint)Marshal.SizeOf<ProcessNativeMethods.MemoryCounters>();
            var counters = new ProcessNativeMethods.MemoryCounters { Size = size };
            if (!ProcessNativeMethods.GetProcessMemoryInfo(handle, ref counters, size))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            return new ProcessMemoryUsage((ulong)counters.WorkingSetSize, (ulong)counters.PrivateUsage);
        }

        public string ReadExecutablePath()
        {
            for (var capacity = 512; capacity <= MaximumPathCharacters; capacity *= 2)
            {
                var path = new StringBuilder(capacity);
                var characters = (uint)capacity;
                if (ProcessNativeMethods.QueryFullProcessImageName(handle, 0, path, ref characters))
                {
                    if (characters == 0 || characters >= capacity)
                    {
                        throw new InvalidDataException("Invalid executable path length.");
                    }

                    return path.ToString();
                }

                var error = Marshal.GetLastPInvokeError();
                if (error != InsufficientBuffer)
                {
                    throw new Win32Exception(error);
                }
            }

            throw new Win32Exception(InsufficientBuffer);
        }

        public void Dispose() => handle.Dispose();
    }
}
