using System.ComponentModel;
using System.Runtime.InteropServices;

namespace SensorWidget;

/// <summary>Sizes in bytes. In use, cached and free add up to the total, as in Task Manager.</summary>
public sealed record MemoryReading(double Total, double InUse, double Cached, double Free, double Committed, double CommitLimit)
{
    public double Percent => Total > 0 ? InUse / Total * 100 : 0;
}

/// <summary>Reads and clears the memory of the PC. Needs administrator rights for the split between cached and free, and for clearing.</summary>
public static class MemoryService
{
    /// <summary>Null if Windows gives no answer.</summary>
    public static MemoryReading? Read()
    {
        var info = new PerformanceInformation { Size = (uint)Marshal.SizeOf<PerformanceInformation>() };
        if (!GetPerformanceInfo(ref info, info.Size)) return null;
        double page = info.PageSize, total = info.PhysicalTotal * page, available = info.PhysicalAvailable * page;

        // Changed pages that still have to be written to disk count as cached, not as in use.
        double free = available, modified = 0;
        EnablePrivileges();
        var lists = new nuint[ListFields];
        if (NtQuerySystemInformation(MemoryListInformation, lists, ListFields * nuint.Size, out _) == 0)
        {
            free = Math.Min(available, ((double)lists[0] + lists[1]) * page);
            modified = ((double)lists[2] + lists[3]) * page;
        }
        double inUse = Math.Max(0, total - available - modified);
        return new MemoryReading(total, inUse, total - inUse - free, free, info.CommitTotal * page, info.CommitLimit * page);
    }

    /// <summary>
    /// Empties the file cache, then asks every program to hand back memory it is not using right now. No program is closed.
    /// The order matters: memory handed back stays cached, so a program that needs it again gets it without reading the disk.
    /// </summary>
    public static void Clear()
    {
        EnablePrivileges();
        Send(PurgeStandbyList);
        Send(EmptyWorkingSets);

        static void Send(int command)
        {
            int status = NtSetSystemInformation(MemoryListInformation, ref command, sizeof(int));
            if (status != 0) throw new Win32Exception(RtlNtStatusToDosError(status));
        }
    }

    private static bool _privileged;

    private static void EnablePrivileges()
    {
        if (_privileged) return;
        _privileged = true;
        if (!OpenProcessToken(GetCurrentProcess(), TokenAdjustPrivileges | TokenQuery, out IntPtr token)) return;
        try
        {
            foreach (string name in new[] { "SeProfileSingleProcessPrivilege", "SeIncreaseQuotaPrivilege" })
            {
                var change = new TokenPrivilege { Count = 1, Attributes = PrivilegeEnabled };
                if (LookupPrivilegeValue(null, name, out change.Luid))
                    AdjustTokenPrivileges(token, false, ref change, 0, IntPtr.Zero, IntPtr.Zero);
            }
        }
        finally
        {
            CloseHandle(token);
        }
    }

    // SYSTEM_MEMORY_LIST_INFORMATION: zeroed, free, modified, modified-no-write and bad pages, then 8 + 8 + 1 more counts.
    private const int MemoryListInformation = 80, ListFields = 22, EmptyWorkingSets = 2, PurgeStandbyList = 4;
    private const uint TokenAdjustPrivileges = 0x20, TokenQuery = 0x8, PrivilegeEnabled = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct PerformanceInformation
    {
        public uint Size;
        public nuint CommitTotal, CommitLimit, CommitPeak, PhysicalTotal, PhysicalAvailable, SystemCache,
            KernelTotal, KernelPaged, KernelNonpaged, PageSize;
        public uint HandleCount, ProcessCount, ThreadCount;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TokenPrivilege
    {
        public uint Count;
        public long Luid;
        public uint Attributes;
    }

    [DllImport("psapi.dll", SetLastError = true)] private static extern bool GetPerformanceInfo(ref PerformanceInformation info, uint size);
    [DllImport("ntdll.dll")] private static extern int NtQuerySystemInformation(int kind, [Out] nuint[] data, int size, out int needed);
    [DllImport("ntdll.dll")] private static extern int NtSetSystemInformation(int kind, ref int data, int size);
    [DllImport("ntdll.dll")] private static extern int RtlNtStatusToDosError(int status);
    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool LookupPrivilegeValue(string? system, string name, out long luid);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TokenPrivilege change, int size, IntPtr previous, IntPtr needed);
}
