using System.IO;
using System.Text.Json;
using PasswordMacro.Models;

namespace PasswordMacro.Services;

public sealed class SettingsStore
{
    private readonly string _path;

    public AppSettings Current { get; private set; }

    public SettingsStore()
    {
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PasswordMacro");
        _path = Path.Combine(directory, "settings.json");
        Current = Load();
    }

    public void Save(AppSettings settings)
    {
        Validate(settings);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(settings));
            File.Move(temporary, _path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
        Current = settings;
    }

    private AppSettings Load()
    {
        try
        {
            if (!File.Exists(_path))
                return new AppSettings();
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path)) ?? throw new JsonException();
            Validate(settings);
            return settings;
        }
        catch
        {
            return new AppSettings { ShortcutEnabled = false };
        }
    }

    public static void Validate(AppSettings settings)
    {
        var key = settings.ShortcutKey.Trim().ToUpperInvariant();
        if (key.Length != 1 || !char.IsAsciiLetterOrDigit(key[0]))
            throw new ArgumentException("The shortcut key must be one letter or number.");
        if (!settings.RequireControl && !settings.RequireAlt && !settings.RequireShift)
            throw new ArgumentException("The shortcut must include Ctrl, Alt, or Shift.");

        settings.ShortcutKey = key;
        settings.AllowedProcesses = NormalizeProcesses(settings.AllowedProcesses);
    }

    public static List<string> NormalizeProcesses(IEnumerable<string> values)
    {
        var processes = values
            .Select(value => value.Trim())
            .Where(value => value.Length > 0)
            .Select(value => value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? value[..^4] : value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (var name in processes)
        {
            if (name.Length == 0 || name.StartsWith('.') || name.EndsWith('.') ||
                name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                name.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('-' or '_' or '.')))
                throw new ArgumentException("Enter executable names only, without paths or wildcards.");
        }
        if (processes.Count == 0)
            throw new ArgumentException("At least one approved process is required.");
        return processes;
    }
}
