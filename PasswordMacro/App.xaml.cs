using System.Drawing;
using System.Windows;
using System.Windows.Forms;
using PasswordMacro.Services;
using PasswordMacro.Windows;

namespace PasswordMacro;

public partial class App : System.Windows.Application
{
    internal DeviceVault Vault { get; } = new();
    private readonly CredentialStore _store = new();
    private readonly SettingsStore _settings = new();
    private TargetGuard? _targetGuard;
    private HotkeyService? _hotkey;
    private NotifyIcon? _tray;
    private ToolStripMenuItem? _statusItem;
    private ToolStripMenuItem? _enabledItem;
    private ManagerWindow? _manager;
    private PopupWindow? _popup;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _targetGuard = new TargetGuard(_settings);

        _tray = new NotifyIcon
        {
            Icon = SystemIcons.Shield,
            Text = "Password Macro",
            Visible = true,
            ContextMenuStrip = BuildTrayMenu()
        };
        _tray.DoubleClick += (_, _) => ShowManager();

        _hotkey = new HotkeyService();
        _hotkey.Pressed += OnHotkeyPressed;
        ApplyHotkey(showError: true);
        UpdateTrayState();
    }

    private ContextMenuStrip BuildTrayMenu()
    {
        var menu = new ContextMenuStrip();
        _statusItem = new ToolStripMenuItem { Enabled = false };
        menu.Items.Add(_statusItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Open control center", null, (_, _) => ShowManager());
        _enabledItem = new ToolStripMenuItem("Shortcut enabled") { CheckOnClick = true };
        _enabledItem.Click += (_, _) =>
        {
            _settings.Current.ShortcutEnabled = _enabledItem.Checked;
            _settings.Save(_settings.Current);
            ApplyHotkey(showError: true);
            UpdateTrayState();
        };
        menu.Items.Add(_enabledItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => Shutdown());
        return menu;
    }

    private void OnHotkeyPressed(object? sender, EventArgs e) => OpenPopupForCurrentTarget();

    private void OpenPopupForCurrentTarget()
    {
        if (!_settings.Current.ShortcutEnabled || _targetGuard is null)
            return;
        var target = _targetGuard.CaptureForeground();
        if (target is null)
        {
            _tray?.ShowBalloonTip(2500, "Password Macro",
                "The active application is not an approved target.", ToolTipIcon.Warning);
            return;
        }

        try
        {
            var entries = _store.GetEntries();
            if (entries.Count == 0)
            {
                ShowManager();
                return;
            }
            _popup?.Close();
            _popup = new PopupWindow(entries, target, _store, _targetGuard);
            _popup.Closed += (_, _) => _popup = null;
            _popup.Show();
            _popup.Activate();
        }
        catch (Exception exception)
        {
            System.Windows.MessageBox.Show(exception.Message, "Password Macro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ShowManager()
    {
        if (_manager is null)
        {
            _manager = new ManagerWindow(_store, _settings);
            _manager.SettingsChanged += (_, _) =>
            {
                ApplyHotkey(showError: true);
                UpdateTrayState();
            };
            _manager.Closed += (_, _) => _manager = null;
        }

        if (_manager.WindowState == WindowState.Minimized)
            _manager.WindowState = WindowState.Normal;
        _manager.Show();
        _manager.Activate();
    }

    private void ApplyHotkey(bool showError)
    {
        _popup?.Close();
        if (_hotkey is null)
            return;
        if (!_hotkey.Register(_settings.Current) && showError)
        {
            _settings.Current.ShortcutEnabled = false;
            _settings.Save(_settings.Current);
            System.Windows.MessageBox.Show(
                $"{_settings.Current.ShortcutDisplay} is already registered by another application.",
                "Password Macro", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void UpdateTrayState()
    {
        _manager?.UpdateShortcutStatus();
        var enabled = _settings.Current.ShortcutEnabled;
        if (_enabledItem is not null)
            _enabledItem.Checked = enabled;
        if (_statusItem is not null)
            _statusItem.Text = enabled
                ? $"Active · {_settings.Current.ShortcutDisplay}"
                : "Paused";
        if (_tray is not null)
            _tray.Text = enabled ? $"Password Macro ({_settings.Current.ShortcutDisplay})" : "Password Macro (paused)";
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Vault.Dispose();
        _hotkey?.Dispose();
        if (_tray is not null)
        {
            _tray.Visible = false;
            _tray.Dispose();
        }
        base.OnExit(e);
    }
}
