using System;
using System.Runtime.InteropServices;

namespace GeminiCatPet.Services;

public sealed class SystemStatsSnapshot
{
    public int CpuPercent { get; init; }
    public int MemoryPercent { get; init; }
    public double UsedMemoryGb { get; init; }
    public double TotalMemoryGb { get; init; }
}

/// <summary>
/// Ultra-lightweight native Win32 CPU & RAM monitor (GetSystemTimes + GlobalMemoryStatusEx).
/// Zero startup delay, zero WMI/PerformanceCounter stalls, negligible overhead.
/// </summary>
public sealed class SystemMonitorService
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out ulong idleTime, out ulong kernelTime, out ulong userTime);

    private bool _hasPrevCpu = false;
    private ulong _prevIdle;
    private ulong _prevKernel;
    private ulong _prevUser;
    private int _lastCpuPct = 0;

    public SystemStatsSnapshot Sample()
    {
        int cpuPct = _lastCpuPct;
        if (GetSystemTimes(out ulong idle, out ulong kernel, out ulong user))
        {
            if (_hasPrevCpu)
            {
                ulong dIdle = idle - _prevIdle;
                ulong dKernel = kernel - _prevKernel;
                ulong dUser = user - _prevUser;
                ulong total = dKernel + dUser;
                if (total > 0)
                {
                    double busy = (double)(total - dIdle) / total * 100.0;
                    cpuPct = (int)Math.Round(Math.Clamp(busy, 0.0, 100.0));
                    _lastCpuPct = cpuPct;
                }
            }
            _prevIdle = idle;
            _prevKernel = kernel;
            _prevUser = user;
            _hasPrevCpu = true;
        }

        int memPct = 0;
        double usedGb = 0;
        double totalGb = 0;
        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (GlobalMemoryStatusEx(ref mem))
        {
            memPct = (int)Math.Clamp(mem.dwMemoryLoad, 0, 100);
            totalGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
            usedGb = (mem.ullTotalPhys - mem.ullAvailPhys) / (1024.0 * 1024.0 * 1024.0);
        }

        return new SystemStatsSnapshot
        {
            CpuPercent = cpuPct,
            MemoryPercent = memPct,
            UsedMemoryGb = usedGb,
            TotalMemoryGb = totalGb
        };
    }
}
