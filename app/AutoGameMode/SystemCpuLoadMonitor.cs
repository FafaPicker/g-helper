using System.Runtime.InteropServices;

namespace GHelper.AutoGameMode;

internal sealed class SystemCpuLoadMonitor
{
    private ulong? lastIdle;
    private ulong? lastKernel;
    private ulong? lastUser;

    public double? Sample()
    {
        if (!GetSystemTimes(out var idleTime, out var kernelTime, out var userTime)) return null;

        ulong idle = ToUInt64(idleTime);
        ulong kernel = ToUInt64(kernelTime);
        ulong user = ToUInt64(userTime);

        if (lastIdle == null || lastKernel == null || lastUser == null)
        {
            lastIdle = idle;
            lastKernel = kernel;
            lastUser = user;
            return null;
        }

        ulong idleDelta = idle - lastIdle.Value;
        ulong kernelDelta = kernel - lastKernel.Value;
        ulong userDelta = user - lastUser.Value;

        lastIdle = idle;
        lastKernel = kernel;
        lastUser = user;

        // Win32 GetSystemTimes kernel time already includes idle time.
        ulong totalDelta = kernelDelta + userDelta;
        if (totalDelta == 0) return 0;

        ulong busyDelta = totalDelta > idleDelta ? totalDelta - idleDelta : 0;
        return busyDelta * 100.0 / totalDelta;
    }

    public void Reset()
    {
        lastIdle = null;
        lastKernel = null;
        lastUser = null;
    }

    private static ulong ToUInt64(FileTime time) => ((ulong)time.High << 32) | time.Low;

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        public uint Low;
        public uint High;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FileTime idleTime, out FileTime kernelTime, out FileTime userTime);
}
