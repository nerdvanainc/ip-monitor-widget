using System.Runtime.Versioning;
using Microsoft.Win32;

namespace IpMonitor.Platform.AutoStart;

/// <summary>HKCU Run 키. 키 경로를 받는 것은 시험이 실제 자동 실행 목록을 건드리지 않게 하기 위해서다.</summary>
internal sealed class RegistryAutoStart : IAutoStart
{
    private const string ValueName = "IpMonitorWidget";
    private readonly string _runKey;
    private readonly Func<string?> _executable;

    [SupportedOSPlatform("windows")]
    public RegistryAutoStart(string runKey, Func<string?> executable)
    {
        _runKey = runKey;
        _executable = executable;
    }

    public bool IsEnabled()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(_runKey);
            return key?.GetValue(ValueName) is string;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    public bool Set(bool enabled)
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(_runKey);
            if (enabled)
            {
                var exe = _executable();
                if (!AutoStartContent.IsUsablePath(exe)) return false;
                key.SetValue(ValueName, "\"" + exe + "\"");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
            return true;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }
}
