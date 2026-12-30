using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace StellarMetadataShim;

// Reads the game's own memory. ReadProcessMemory returns false on a bad page instead of crashing.
public sealed class ProcessMemory : IMemory
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryInfo
    {
        public IntPtr BaseAddress, AllocationBase;
        public uint AllocationProtect;
        public ushort PartitionId;
        public IntPtr RegionSize;
        public uint State, Protect, Type;
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr VirtualQuery(IntPtr address, out MemoryInfo info, IntPtr length);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll")]
    private static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] buffer, IntPtr size, out IntPtr read);

    public IEnumerable<(long Address, long Size)> Regions()
    {
        const uint Commit = 0x1000, NoAccess = 0x01, Guard = 0x100;
        long address = 0;
        var length = (IntPtr)Marshal.SizeOf<MemoryInfo>();
        while (VirtualQuery((IntPtr)address, out var info, length) != IntPtr.Zero)
        {
            long start = (long)info.BaseAddress, size = (long)info.RegionSize;
            if (info.State == Commit && (info.Protect & (NoAccess | Guard)) == 0)
                yield return (start, size);
            if (start + size <= address) yield break;
            address = start + size;
        }
    }

    public bool Read(long address, byte[] buffer, int count) =>
        ReadProcessMemory(GetCurrentProcess(), (IntPtr)address, buffer, (IntPtr)count, out var read) && (long)read == count;
}
