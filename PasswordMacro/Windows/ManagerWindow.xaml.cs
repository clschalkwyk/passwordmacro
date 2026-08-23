using System.Windows;
using PasswordMacro.Models;
using PasswordMacro.Services;

namespace PasswordMacro.Windows;

public partial class ManagerWindow : Window
{
    private readonly CredentialStore _store;
    private readonly SettingsStore _settings;
    private PasswordEntry? _selected;
    public event EventHandler? SettingsChanged;

    public ManagerWindow(CredentialStore store, SettingsStore settings)
    {
        InitializeComponent();
        _store = store;
        _settings = settings;
        RefreshEntries();
        LoadSettings();
    }

    private void LoadSettings()
    {
        var value = _settings.Current;
        ControlCheck.IsChecked = value.RequireControl;
        AltCheck.IsChecked = value.RequireAlt;
        ShiftCheck.IsChecked = value.RequireShift;
        ShortcutKeyBox.Text = value.ShortcutKey;
        EnabledCheck.IsChecked = value.ShortcutEnabled;
        StartupCheck.IsChecked = value.StartWithWindows;
        AllowedProcessesBox.Text = string.Join(Environment.NewLine, value.AllowedProcesses);
    }

    private void SaveSettings_Click(object sender, RoutedEventArgs e)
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
            StartupService.SetEnabled(settings.StartWithWindows);
            _settings.Save(settings);
            SettingsStatus.Text = $"Saved · {settings.ShortcutDisplay}";
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception exception)
        {
            System.Windows.MessageBox.Show(exception.Message, "Password Macro",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RefreshEntries()
    {
        EntryList.ItemsSource = _store.GetEntries();
        _selected = null;
        LabelBox.Clear();
        PasswordBox.Clear();
    }

    private void EntryList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        _selected = EntryList.SelectedItem as PasswordEntry;
        LabelBox.Text = _selected?.Label ?? string.Empty;
        PasswordBox.Clear();
    }

    private void New_Click(object sender, RoutedEventArgs e)
    {
        EntryList.SelectedItem = null;
        _selected = null;
        LabelBox.Clear();
        PasswordBox.Clear();
        LabelBox.Focus();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_selected is not null && PasswordBox.Password.Length == 0)
            {
                var existingSecret = _store.ReadSecret(_selected);
                try { _store.Save(LabelBox.Text, existingSecret, _selected); }
                finally { existingSecret = string.Empty; }
            }
            else
            {
                _store.Save(LabelBox.Text, PasswordBox.Password, _selected);
            }
            RefreshEntries();
        }
        catch (Exception exception)
        {
            System.Windows.MessageBox.Show(exception.Message, "Password Macro",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null)
            return;
        if (System.Windows.MessageBox.Show($"Delete '{_selected.Label}'?", "Password Macro",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        _store.Delete(_selected);
        RefreshEntries();
    }
}
