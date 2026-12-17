using System.Diagnostics;
using PasswordMacro.Models;

namespace PasswordMacro.Services;

public sealed class TargetGuard
{
    private readonly SettingsStore _settings;

    public TargetGuard(SettingsStore settings) => _settings = settings;

    private bool IsAllowed(string processName) =>
        _settings.Current.AllowedProcesses.Contains(processName, StringComparer.OrdinalIgnoreCase);

    public TargetWindow? CaptureForeground()
    {
        var handle = NativeMethods.GetForegroundWindow();
        if (handle == 0)
            return null;

        NativeMethods.GetWindowThreadProcessId(handle, out var processId);
        try
        {
            using var process = Process.GetProcessById(checked((int)processId));
            if (!IsAllowed(process.ProcessName))
                return null;

            var titleBuffer = new char[512];
            var length = NativeMethods.GetWindowText(handle, titleBuffer, titleBuffer.Length);
            var title = length > 0 ? new string(titleBuffer, 0, length) : process.ProcessName;
            return new TargetWindow(handle, checked((int)processId), process.ProcessName, title);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    public void VerifyForeground(TargetWindow target)
    {
        if (!_settings.Current.ShortcutEnabled || CaptureForeground() != target ||
            NativeMethods.GetForegroundWindow() != target.Handle)
            throw new InvalidOperationException("The active window or its title changed. Focus the intended destination and try again.");
    }
}
