namespace PasswordMacro.Models;

public sealed record PasswordEntry(string Label, string TargetName, string? Policy = null)
{
    private const string Prefix = "PasswordMacro/apps/v1:";

    public static string CreatePolicy(string names)
    {
        var processes = Services.SettingsStore.NormalizeProcesses(names.Split(','));
        var policy = Prefix + string.Join(",", processes);
        if (policy.Length > 256)
            throw new ArgumentException("The app list is too long for Windows Credential Manager. Use fewer names.");
        return policy;
    }

    public string? RestrictedApps => Policy?.StartsWith(Prefix, StringComparison.Ordinal) == true
        ? Policy[Prefix.Length..] : null;

    public bool Allows(string processName)
    {
        if (string.IsNullOrEmpty(Policy))
            return true;
        if (RestrictedApps is not string names)
            return false;
        try
        {
            return CreatePolicy(names) == Policy &&
                names.Split(',').Contains(processName, StringComparer.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public static PasswordEntry[] Filter(IEnumerable<PasswordEntry> entries, string query)
    {
        var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return entries.Where(entry => terms.All(term =>
                entry.Label.Contains(term, StringComparison.CurrentCultureIgnoreCase)))
            .OrderByDescending(entry => entry.Label.StartsWith(query.Trim(), StringComparison.CurrentCultureIgnoreCase))
            .ToArray();
    }
}
