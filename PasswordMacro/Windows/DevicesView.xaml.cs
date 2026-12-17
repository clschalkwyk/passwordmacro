using System.Net;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using PasswordMacro.Models;
using PasswordMacro.Services;

namespace PasswordMacro.Windows;

public partial class DevicesView : System.Windows.Controls.UserControl
{
    private sealed class Row(PasswordEntry entry, bool shared, string app)
    {
        public PasswordEntry Entry { get; } = entry;
        public bool Shared { get; set; } = shared;
        public string App { get; set; } = app;
    }

    private readonly DeviceVault _vault = ((App)System.Windows.Application.Current).Vault;
    private readonly CredentialStore _store = new();
    private Window Owner => Window.GetWindow(this);
    public DevicesView() => InitializeComponent();

    private void LoadView(object sender, RoutedEventArgs e)
    {
        try
        {
            Addresses.ItemsSource = Dns.GetHostAddresses(Dns.GetHostName())
                .Where(address => address.AddressFamily == AddressFamily.InterNetwork && IsPrivate(address)).ToArray();
            Addresses.SelectedItem = _vault.Address;
            if (Addresses.SelectedIndex < 0) Addresses.SelectedIndex = 0;
            UpdateStatus();
            Reload();
        }
        catch (Exception error) { Status.Text = error.Message; }
    }

    private static bool IsPrivate(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return bytes[0] == 10 || (bytes[0] == 192 && bytes[1] == 168) ||
            (bytes[0] == 172 && bytes[1] is >= 16 and <= 31);
    }

    private void UpdateStatus()
    {
        Addresses.IsEnabled = !_vault.Running;
        Start.Content = _vault.Running ? "Stop sync" : "Start sync";
        Status.Text = _vault.Running ? $"Listening on {_vault.Address}:{DeviceVault.Port}" : "Sync is off.";
    }

    private void Reload(string? name = null)
    {
        var devices = _vault.Devices();
        Devices.ItemsSource = devices;
        Devices.SelectedValue = devices.FirstOrDefault(pair => pair.Value == name).Key;
        if (Devices.SelectedIndex < 0) Devices.SelectedIndex = 0;
    }

    private void SelectDevice(object sender, SelectionChangedEventArgs e)
    {
        Rows.ItemsSource = null;
        if (Devices.SelectedValue is not string id) return;
        try
        {
            var grants = _vault.Grants(id);
            Rows.ItemsSource = _store.GetEntries().Select(entry =>
                new Row(entry, grants.ContainsKey(entry.TargetName), grants.GetValueOrDefault(entry.TargetName, ""))).ToList();
        }
        catch (Exception error) { Status.Text = error.Message; }
    }

    private async void Toggle(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_vault.Running) _vault.Dispose();
            else if (Addresses.SelectedItem is not IPAddress address)
                throw new InvalidOperationException("Connect to a private Wi-Fi or Ethernet network first.");
            else if (await WindowsHello.VerifyAsync(Owner, "Start local device sync"))
                _vault.Start(address);
            UpdateStatus();
        }
        catch (Exception error) { Status.Text = error.Message; }
    }

    private async void Pair(object sender, RoutedEventArgs e)
    {
        try
        {
            var name = DeviceName.Text.Trim();
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            if (!await WindowsHello.VerifyAsync(Owner, $"Pair {name}")) return;
            var key = _vault.Pair(name);
            DeviceName.Clear();
            Reload(name);
            var dialog = new Window
            {
                Owner = Owner, Title = $"Pair {name}", WindowStartupLocation = WindowStartupLocation.CenterOwner,
                SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize,
                Content = new TextBlock { Margin = new Thickness(24), FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                    FontSize = 16, Text = $"Enter this private key on {name} once.\n\n{key}\n\nKeep it secret. Close when paired." }
            };
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(3) };
            timer.Tick += (_, _) => dialog.Close();
            dialog.Closed += (_, _) => timer.Stop();
            timer.Start();
            dialog.ShowDialog();
        }
        catch (Exception error) { Status.Text = error.Message; }
    }

    private async void Publish(object sender, RoutedEventArgs e)
    {
        if (Devices.SelectedValue is not string id || Rows.ItemsSource is not List<Row> rows) return;
        try
        {
            var selected = rows.Where(row => row.Shared).ToArray();
            if (!await WindowsHello.VerifyAsync(Owner, $"Share {selected.Length} passwords with {_vault.Devices()[id]}")) return;
            var logins = selected.Select(row => new SharedLogin(row.Entry.TargetName, row.Entry.Label,
                _store.ReadSecret(row.Entry), row.App.Trim())).ToList();
            _vault.Publish(id, logins);
            Status.Text = $"Saved {logins.Count} passwords. Unlock the device on this network to refresh.";
        }
        catch (Exception error) { Status.Text = error.Message; }
    }

    private async void Revoke(object sender, RoutedEventArgs e)
    {
        if (Devices.SelectedValue is not string id) return;
        try
        {
            if (!await WindowsHello.VerifyAsync(Owner, $"Revoke future sync for {_vault.Devices()[id]}")) return;
            _vault.Revoke(id);
            Reload();
            Status.Text = "Sync revoked. Offline copies remain accessible. Rotate exposed passwords.";
        }
        catch (Exception error) { Status.Text = error.Message; }
    }
}
