namespace PasswordMacro.Models;

public sealed record TargetWindow(nint Handle, int ProcessId, string ProcessName, string Title);
