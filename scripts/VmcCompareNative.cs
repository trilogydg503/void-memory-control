// Loaded by scripts/Compare-VmcMemory.ps1 via Add-Type. Read-only: the same two documented
// queries VMC uses (GlobalMemoryStatusEx, GetPerformanceInfo). Not part of the app build.
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace VmcCompare
{
    public static class NativeMemory
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatusEx
        {
            public uint Length, MemoryLoad;
            public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PerformanceInformation
        {
            public uint Size;
            public UIntPtr CommitTotal, CommitLimit, CommitPeak, PhysicalTotal, PhysicalAvailable,
                SystemCache, KernelTotal, KernelPaged, KernelNonpaged, PageSize;
            public uint HandleCount, ProcessCount, ThreadCount;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

        [DllImport("psapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetPerformanceInfo(ref PerformanceInformation info, uint size);

        /// <summary>Total, available, load (percent), commit used, commit limit. Bytes unless noted.</summary>
        public static ulong[] Read()
        {
            var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf(typeof(MemoryStatusEx)) };
            if (!GlobalMemoryStatusEx(ref status)) throw new Win32Exception(Marshal.GetLastWin32Error());
            var size = (uint)Marshal.SizeOf(typeof(PerformanceInformation));
            var info = new PerformanceInformation { Size = size };
            if (!GetPerformanceInfo(ref info, size)) throw new Win32Exception(Marshal.GetLastWin32Error());
            var page = info.PageSize.ToUInt64();
            return new[]
            {
                status.TotalPhys, status.AvailPhys, status.MemoryLoad,
                checked(info.CommitTotal.ToUInt64() * page), checked(info.CommitLimit.ToUInt64() * page),
            };
        }
    }
}
