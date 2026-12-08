using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace LiteClean
{
    internal sealed class MemorySnapshot
    {
        public ulong TotalPhysBytes { get; set; }
        public ulong AvailPhysBytes { get; set; }
        public int PhysUsagePercent { get; set; }
        public ulong TotalVirtualBytes { get; set; }
        public ulong AvailVirtualBytes { get; set; }
        public int VirtualUsagePercent { get; set; }
    }

    internal sealed class MemoryOptimizeResult
    {
        public MemorySnapshot Before { get; set; }
        public MemorySnapshot After { get; set; }
        public long FreedPhysBytes { get; set; }
        public long FreedVirtualBytes { get; set; }
        public int TrimmedProcessCount { get; set; }
        public bool KernelStandbyPurged { get; set; }
        public bool UsedAdminMode { get; set; }
        public long ElapsedMs { get; set; }
    }

    internal static class MemoryOptimizer
    {
        public static MemorySnapshot GetMemorySnapshot()
        {
            MemorySnapshot snap = new MemorySnapshot();
            NativeMethods.MEMORYSTATUSEX mem = new NativeMethods.MEMORYSTATUSEX();
            mem.dwLength = (uint)Marshal.SizeOf(typeof(NativeMethods.MEMORYSTATUSEX));

            if (NativeMethods.GlobalMemoryStatusEx(ref mem))
            {
                snap.TotalPhysBytes = mem.ullTotalPhys;
                snap.AvailPhysBytes = mem.ullAvailPhys;
                if (mem.ullTotalPhys > 0)
                {
                    double used = (double)(mem.ullTotalPhys - mem.ullAvailPhys);
                    snap.PhysUsagePercent = (int)Math.Round(used * 100.0 / mem.ullTotalPhys);
                }
                else
                {
                    snap.PhysUsagePercent = (int)mem.dwMemoryLoad;
                }

                // Windows Task Manager / accelerators report Commit Limit (RAM + Pagefile) as virtual/commit memory
                snap.TotalVirtualBytes = mem.ullTotalPageFile;
                snap.AvailVirtualBytes = mem.ullAvailPageFile;
                if (mem.ullTotalPageFile > 0)
                {
                    double vUsed = (double)(mem.ullTotalPageFile - mem.ullAvailPageFile);
                    snap.VirtualUsagePercent = (int)Math.Round(vUsed * 100.0 / mem.ullTotalPageFile);
                }
            }
            return snap;
        }

        public static MemoryOptimizeResult OptimizeMemory()
        {
            long startTicks = Environment.TickCount;
            MemoryOptimizeResult result = new MemoryOptimizeResult();
            result.Before = GetMemorySnapshot();
            result.UsedAdminMode = ConfigStore.IsAdministrator();

            if (result.UsedAdminMode)
            {
                TryEnablePrivilege("SeProfileSingleProcessPrivilege");
                TryEnablePrivilege("SeIncreaseQuotaPrivilege");

                bool flushed = false;
                if (CallNtMemList(NativeMethods.MemoryEmptyWorkingSets))
                {
                    flushed = true;
                }
                if (CallNtMemList(NativeMethods.MemoryPurgeLowPriorityStandbyList))
                {
                    flushed = true;
                }
                if (CallNtMemList(NativeMethods.MemoryPurgeStandbyList))
                {
                    flushed = true;
                }
                try
                {
                    NativeMethods.SetSystemFileCacheSize(new IntPtr(-1), new IntPtr(-1), 0);
                }
                catch
                {
                    // Ignore if unsupported
                }
                result.KernelStandbyPurged = flushed;
            }

            result.TrimmedProcessCount = TrimAllAccessibleProcesses();

            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                NativeMethods.SetProcessWorkingSetSize(
                    NativeMethods.GetCurrentProcess(),
                    new IntPtr(-1),
                    new IntPtr(-1)
                );
            }
            catch
            {
                // Ignore
            }

            // Allow OS counters a brief moment to settle
            Thread.Sleep(150);

            result.After = GetMemorySnapshot();
            if (result.After.AvailPhysBytes > result.Before.AvailPhysBytes)
            {
                result.FreedPhysBytes = (long)(result.After.AvailPhysBytes - result.Before.AvailPhysBytes);
            }
            if (result.After.AvailVirtualBytes > result.Before.AvailVirtualBytes)
            {
                result.FreedVirtualBytes = (long)(result.After.AvailVirtualBytes - result.Before.AvailVirtualBytes);
            }

            result.ElapsedMs = Math.Max(0, Environment.TickCount - startTicks);
            return result;
        }

        public static string FormatMemoryGB(ulong bytes)
        {
            if (bytes == 0)
            {
                return "0.0 GB";
            }
            double gb = bytes / (1024.0 * 1024.0 * 1024.0);
            if (gb >= 100.0)
            {
                return string.Format("{0:0} GB", gb);
            }
            return string.Format("{0:0.0} GB", gb);
        }

        private static bool CallNtMemList(int command)
        {
            try
            {
                int cmd = command;
                int status = NativeMethods.NtSetSystemInformation(
                    NativeMethods.SystemMemoryListInformation,
                    ref cmd,
                    sizeof(int)
                );
                return status == 0;
            }
            catch
            {
                return false;
            }
        }

        private static void TryEnablePrivilege(string privilegeName)
        {
            IntPtr tokenHandle = IntPtr.Zero;
            try
            {
                if (!NativeMethods.OpenProcessToken(
                    NativeMethods.GetCurrentProcess(),
                    NativeMethods.TOKEN_ADJUST_PRIVILEGES | NativeMethods.TOKEN_QUERY,
                    out tokenHandle))
                {
                    return;
                }

                NativeMethods.LUID luid;
                if (!NativeMethods.LookupPrivilegeValueW(null, privilegeName, out luid))
                {
                    return;
                }

                NativeMethods.TOKEN_PRIVILEGES tp = new NativeMethods.TOKEN_PRIVILEGES();
                tp.PrivilegeCount = 1;
                tp.Luid = luid;
                tp.Attributes = NativeMethods.SE_PRIVILEGE_ENABLED;

                NativeMethods.AdjustTokenPrivileges(tokenHandle, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
            }
            catch
            {
                // Ignore privilege errors
            }
            finally
            {
                if (tokenHandle != IntPtr.Zero)
                {
                    NativeMethods.CloseHandle(tokenHandle);
                }
            }
        }

        private static int TrimAllAccessibleProcesses()
        {
            int trimmed = 0;
            uint selfPid = (uint)Process.GetCurrentProcess().Id;
            uint[] pids = new uint[2048];
            uint bytesReturned;

            if (!NativeMethods.EnumProcesses(pids, (uint)(pids.Length * sizeof(uint)), out bytesReturned))
            {
                return 0;
            }

            int count = (int)(bytesReturned / sizeof(uint));
            if (count > pids.Length)
            {
                pids = new uint[count + 256];
                if (!NativeMethods.EnumProcesses(pids, (uint)(pids.Length * sizeof(uint)), out bytesReturned))
                {
                    return 0;
                }
                count = (int)(bytesReturned / sizeof(uint));
            }

            for (int i = 0; i < count; i++)
            {
                uint pid = pids[i];
                if (pid <= 4 || pid == selfPid)
                {
                    continue;
                }

                IntPtr hProc = NativeMethods.OpenProcess(
                    NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION | NativeMethods.PROCESS_SET_QUOTA,
                    false,
                    pid
                );
                if (hProc == IntPtr.Zero)
                {
                    continue;
                }

                try
                {
                    if (NativeMethods.EmptyWorkingSet(hProc))
                    {
                        trimmed++;
                    }
                }
                catch
                {
                    // Skip protected processes
                }
                finally
                {
                    NativeMethods.CloseHandle(hProc);
                }
            }

            return trimmed;
        }
    }
}
