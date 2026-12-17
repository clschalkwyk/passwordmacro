using System.Windows;
using PasswordMacro.Models;
using PasswordMacro.Services;

namespace PasswordMacro.Windows;

public partial class ManagerWindow : Window
{
    private readonly CredentialStore _store;
    private readonly SettingsStore _settings;
    private PasswordEntry? _selected;
    private IReadOnlyList<PasswordEntry> _entries = [];
    private bool _filtering;
    public event EventHandler? SettingsChanged;

    public ManagerWindow(CredentialStore store, SettingsStore settings)
    {
        InitializeComponent();
        _store = store;
        _settings = settings;
        RefreshEntries();
        LoadSettings();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.F && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control && FilterBox.IsVisible)
            {
                FilterBox.Focus();
                FilterBox.SelectAll();
                e.Handled = true;
            }
        };
    }

    private void LoadSettings()
    {
        var value = _settings.Current;
        ControlCheck.IsChecked = value.RequireControl;
        AltCheck.IsChecked = value.RequireAlt;
        ShiftCheck.IsChecked = value.RequireShift;
        ShortcutKeyBox.Text = value.ShortcutKey;
        UpdateShortcutStatus();
        StartupCheck.IsChecked = value.StartWithWindows;
        AllowedProcessesBox.Text = string.Join(Environment.NewLine, value.AllowedProcesses);
    }

    private async void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var settings = new AppSettings
            {
                RequireControl = ControlCheck.IsChecked == true,
                RequireAlt = AltCheck.IsChecked == true,
                RequireShift = ShiftCheck.IsChecked == true,
                ShortcutKey = ShortcutKeyBox.Text,
                ShortcutEnabled = EnabledCheck.IsChecked == true,
                StartWithWindows = StartupCheck.IsChecked == true,
                AllowedProcesses = AllowedProcessesBox.Text
                    .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                    .ToList()
            };
            SettingsStore.Validate(settings);
            if (!await WindowsHello.VerifyAsync(this, "Change Password Macro settings"))
                return;
            StartupService.SetEnabled(settings.StartWithWindows);
            _settings.Save(settings);
            SettingsChanged?.Invoke(this, EventArgs.Empty);
            LoadSettings();
            SettingsStatus.Text = $"Saved · {ShortcutStatus.Text}";
        }
        catch (Exception exception)
        {
            System.Windows.MessageBox.Show(exception.Message, "Password Macro",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    public void UpdateShortcutStatus()
    {
        var settings = _settings.Current;
        EnabledCheck.IsChecked = settings.ShortcutEnabled;
        ShortcutStatus.Text = settings.ShortcutEnabled ? $"Active   ·   {settings.ShortcutDisplay}" : "Shortcut paused";
    }

    private void RefreshEntries()
    {
        try
        {
            _entries = _store.GetEntries();
            FilterBox.Clear();
            FilterEntries();
            Edit(null);
        }
        catch (Exception exception)
        {
            System.Windows.MessageBox.Show(exception.Message, "Password Macro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Filter_Changed(object sender, System.Windows.Controls.TextChangedEventArgs e) => FilterEntries();

    private void FilterEntries()
    {
        var matches = PasswordEntry.Filter(_entries, FilterBox.Text);
        _filtering = true;
        try
        {
            EntryList.ItemsSource = matches;
            EntryList.SelectedItem = matches.Contains(_selected) ? _selected : null;
        }
        finally
        {
            _filtering = false;
        }
        CountText.Text = $"Search labels   ·   {matches.Length} of {_entries.Count}";
        EmptyText.Text = matches.Length > 0 ? "" : _entries.Count == 0 ? "Add your first password" : "No matching labels";
    }

    private void EntryList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!_filtering)
            Edit(EntryList.SelectedItem as PasswordEntry);
    }

    private void Edit(PasswordEntry? entry)
    {
        _selected = entry;
        LabelBox.Text = entry?.Label ?? string.Empty;
        PasswordBox.Clear();
        RestrictApps.IsChecked = !string.IsNullOrEmpty(entry?.Policy);
        EntryApps.Text = entry?.RestrictedApps ?? "";
        Feedback.Text = RestrictApps.IsChecked == true && EntryApps.Text.Length == 0
            ? "Unrecognized restriction. Set approved apps before saving." : "";
        EditorTitle.Text = entry is null ? "New password" : "Edit password";
        DeleteButton.IsEnabled = entry is not null;
        Hint.Text = entry is null ? "Enter a password or generate one below." : "Leave blank to keep the saved password.";
    }

    private void New_Click(object sender, RoutedEventArgs e)
    {
        EntryList.SelectedItem = null;
        Edit(null);
        LabelBox.Focus();
    }

    private void Generate_Click(object sender, RoutedEventArgs e)
    {
        if (LengthBox.SelectedItem is not System.Windows.Controls.ComboBoxItem item)
            return;
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789!@#$%*-_+?";
        PasswordBox.Password = System.Security.Cryptography.RandomNumberGenerator.GetString(alphabet, int.Parse((string)item.Content));
        Feedback.Text = "Generated locally. Save to keep this password. This does not change your account password.";
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var policy = RestrictApps.IsChecked == true ? PasswordEntry.CreatePolicy(EntryApps.Text) : null;
            var entry = _selected;
            using var entered = PasswordBox.SecurePassword;
            if (entry is not null && entered.Length > 0 &&
                System.Windows.MessageBox.Show($"Replace the saved password for '{entry.Label}'?", "Password Macro",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            if (!await WindowsHello.VerifyAsync(this, "Save a password and its approved apps"))
                return;
            var password = entry is not null && entered.Length == 0
                ? _store.ReadSecret(entry) : PasswordBox.Password;
            _store.Save(LabelBox.Text, password, entry, policy);
            if (entry != null) RefreshDeviceCopies(entry.TargetName, LabelBox.Text.Trim(), password);
            PasswordBox.Clear();
            RefreshEntries();
            Feedback.Text = "Password saved.";
        }
        catch (Exception exception)
        {
            System.Windows.MessageBox.Show(exception.Message, "Password Macro",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RefreshDeviceCopies(string target, string? label, string? password)
    {
        var vault = ((App)System.Windows.Application.Current).Vault;
        try { vault.Refresh(target, label, password); }
        catch (Exception error)
        {
            vault.Dispose();
            System.Windows.MessageBox.Show($"Local change saved. Device sync stopped. Re-save sharing for each device before restarting sync. {error.Message}",
                "Password Macro", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null)
            return;
        if (System.Windows.MessageBox.Show($"Delete '{_selected.Label}'?", "Password Macro",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        try
        {
            if (!await WindowsHello.VerifyAsync(this, "Delete a saved password"))
                return;
            _store.Delete(_selected);
            RefreshDeviceCopies(_selected.TargetName, null, null);
            RefreshEntries();
            Feedback.Text = "Password deleted.";
        }
        catch (Exception exception)
        {
            System.Windows.MessageBox.Show(exception.Message, "Password Macro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
