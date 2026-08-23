namespace PasswordMacro.Models;

public sealed class AppSettings
{
    public bool ShortcutEnabled { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public bool RequireControl { get; set; } = true;
    public bool RequireAlt { get; set; } = true;
    public bool RequireShift { get; set; }
    public string ShortcutKey { get; set; } = "P";
    public List<string> AllowedProcesses { get; set; } = ["WindowsTerminal"];

    public string ShortcutDisplay
    {
        get
        {
            var parts = new List<string>();
            if (RequireControl) parts.Add("Ctrl");
            if (RequireAlt) parts.Add("Alt");
            if (RequireShift) parts.Add("Shift");
            parts.Add(ShortcutKey.ToUpperInvariant());
            return string.Join("+", parts);
        }
    }
}
