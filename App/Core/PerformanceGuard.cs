using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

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
                SetProcessWorkingSetSize(cur.Handle, (UIntPtr)(320 * 1024 * 1024), unchecked((UIntPtr)ulong.MaxValue));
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
            var realDir = ResolveRealPath(dir);
            var sysRoot = Path.GetPathRoot(Environment.SystemDirectory);
            var appRoot = Path.GetPathRoot(realDir);
            return sysRoot is not null && appRoot is not null &&
                !string.Equals(sysRoot, appRoot, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static string ResolveRealPath(string path)
    {
        try
        {
            var handle = CreateFile(
                path.TrimEnd(Path.DirectorySeparatorChar),
                0,
                FileShare.ReadWrite | FileShare.Delete,
                IntPtr.Zero,
                3,
                0x02000000,
                IntPtr.Zero);
            if (handle == IntPtr.Zero || handle == new IntPtr(-1))
            {
                return path;
            }
            try
            {
                var sb = new StringBuilder(1024);
                var length = GetFinalPathNameByHandle(handle, sb, sb.Capacity, 0);
                return length > 0 ? sb.ToString().Replace("\\\\?\\", "") : path;
            }
            finally
            {
                CloseHandle(handle);
            }
        }
        catch
        {
            return path;
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFile(
        string lpFileName,
        uint dwDesiredAccess,
        FileShare dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetFinalPathNameByHandle(IntPtr hFile, StringBuilder lpszFilePath, int cchFilePath, int dwFlags);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualLock(IntPtr lpAddress, UIntPtr dwSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessWorkingSetSize(IntPtr hProcess, UIntPtr dwMinimumWorkingSetSize, UIntPtr dwMaximumWorkingSetSize);
}
