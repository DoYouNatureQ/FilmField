using System.Runtime.InteropServices;
using Microsoft.Win32;
using Windows.ApplicationModel;

namespace FilmField.Services;

public static class BackgroundPowerService
{
    private const string KeyRoot = @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications";
    private const int ProcessPowerThrottling = 4;
    private const uint PowerThrottlingCurrentVersion = 1;
    private const uint ExecutionSpeed = 0x1;

    public static void Apply()
    {
        DisableProcessThrottling();
        try
        {
            var familyName = Package.Current.Id.FamilyName;
            if (string.IsNullOrWhiteSpace(familyName))
            {
                return;
            }
            var path = $@"{KeyRoot}\{familyName}";
            using var key = Registry.CurrentUser.OpenSubKey(path, true)
                ?? Registry.CurrentUser.CreateSubKey(path, true);
            key.SetValue("DisabledByUser", 1, RegistryValueKind.DWord);
            key.SetValue("Disabled", 1, RegistryValueKind.DWord);
            key.SetValue("IgnoreBatterySaver", 0, RegistryValueKind.DWord);
        }
        catch
        {
        }
    }

    private static void DisableProcessThrottling()
    {
        try
        {
            var state = new ProcessPowerThrottlingState
            {
                Version = PowerThrottlingCurrentVersion,
                ControlMask = ExecutionSpeed,
                StateMask = 0
            };
            SetProcessInformation(
                GetCurrentProcess(),
                ProcessPowerThrottling,
                ref state,
                (uint)Marshal.SizeOf<ProcessPowerThrottlingState>());
        }
        catch
        {
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessPowerThrottlingState
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessInformation(
        IntPtr processHandle,
        int processInformationClass,
        ref ProcessPowerThrottlingState processInformation,
        uint processInformationSize);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();
}
