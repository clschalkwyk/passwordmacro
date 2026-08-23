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
        File.WriteAllText(_path, JsonSerializer.Serialize(settings, new JsonSerializerOptions
        {
            WriteIndented = true
        }));
        Current = settings;
    }

    private AppSettings Load()
    {
        try
        {
            if (!File.Exists(_path))
                return new AppSettings();
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path)) ?? new AppSettings();
            Validate(settings);
            return settings;
        }
        catch
        {
            return new AppSettings();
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
        settings.AllowedProcesses = settings.AllowedProcesses
            .Select(value => Path.GetFileNameWithoutExtension(value.Trim()))
            .Where(value => value.Length > 0 && value.All(character =>
                char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (settings.AllowedProcesses.Count == 0)
            throw new ArgumentException("At least one approved process is required.");
    }
}
