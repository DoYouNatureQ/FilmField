using System.Diagnostics;
using System.Runtime.InteropServices;

namespace FilmField.Services;

public static class PerformanceGuard
{
    private static int _locked;

    public static void LockHotModules()
    {
        if (Interlocked.Exchange(ref _locked, 1) == 1 || !IsOffSystemDriveInstall())
        {
            return;
        }
        Task.Run(() =>
        {
            try
            {
                var cur = Process.GetCurrentProcess();
                SetProcessWorkingSetSize(cur.Handle, (UIntPtr)(320 * 1024 * 1024), (UIntPtr)unchecked((ulong)-1));
                string[] keys = ["libvlc", "plugin", "ui.xaml", "windowsappruntime", "canvas", "coreclr", "clrjit"];
                foreach (ProcessModule module in cur.Modules)
                {
                    var name = Path.GetFileNameWithoutExtension(module.FileName);
                    if (!keys.Any(k => name.Contains(k, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }
                    VirtualLock(module.BaseAddress, unchecked((UIntPtr)(long)module.ModuleMemorySize));
                }
            }
            catch
            {
            }
        });
    }

    private static bool IsOffSystemDriveInstall()
    {
        try
        {
            var dir = AppContext.BaseDirectory;
            if (!dir.Contains("windowsapps", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            var sysRoot = Path.GetPathRoot(Environment.SystemDirectory);
            var appRoot = Path.GetPathRoot(dir);
            return sysRoot is not null && appRoot is not null &&
                !string.Equals(sysRoot, appRoot, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualLock(IntPtr lpAddress, UIntPtr dwSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessWorkingSetSize(IntPtr hProcess, UIntPtr dwMinimumWorkingSetSize, UIntPtr dwMaximumWorkingSetSize);
}
