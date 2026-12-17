using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using PasswordMacro.Models;

namespace PasswordMacro.Services;

public sealed record SharedLogin(string Id, string Label, string Password, string App);
public sealed record PairedDevice(string Name, byte[] Key, List<SharedLogin> Logins)
{
    public string Id => Convert.ToHexString(SHA256.HashData(Key));
    public override string ToString() => Name;
}

public sealed class DeviceVault : IDisposable
{
    public const int Port = 48731;
    private readonly string _path;
    private readonly object _gate = new();
    private TcpListener? _listener;
    private readonly SemaphoreSlim _slots = new(8);
    public IPAddress? Address => (_listener?.LocalEndpoint as IPEndPoint)?.Address;
    public bool Running => _listener != null;

    public DeviceVault(string? path = null)
    {
        _path = path ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PasswordMacro", "devices.dat");
    }

    private List<PairedDevice> Load()
    {
        byte[] encrypted;
        try { encrypted = File.ReadAllBytes(_path); }
        catch (FileNotFoundException) { return []; }
        catch (DirectoryNotFoundException) { return []; }
        var data = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
        try { return JsonSerializer.Deserialize<List<PairedDevice>>(data) ?? throw new InvalidDataException(); }
        finally { CryptographicOperations.ZeroMemory(data); }
    }

    private void Update(Action<List<PairedDevice>> change)
    {
        lock (_gate)
        {
            var devices = Load();
            change(devices);
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var data = JsonSerializer.SerializeToUtf8Bytes(devices);
            var temp = _path + "." + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllBytes(temp, ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser));
                File.Move(temp, _path, true);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(data);
                File.Delete(temp);
            }
        }
    }

    public Dictionary<string, string> Devices()
    {
        lock (_gate) return Load().ToDictionary(device => device.Id, device => device.Name);
    }

    public string Pair(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var device = new PairedDevice(name.Trim(), RandomNumberGenerator.GetBytes(32), []);
        Update(devices =>
        {
            if (devices.Any(other => other.Name.Equals(device.Name, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("Choose a unique device name.");
            devices.Add(device);
        });
        return Convert.ToBase64String(device.Key);
    }

    public void Revoke(string id) => Update(devices => devices.RemoveAll(device => device.Id == id));

    public Dictionary<string, string> Grants(string id)
    {
        lock (_gate) return Load().Single(device => device.Id == id).Logins
            .ToDictionary(login => login.Id, login => login.App);
    }

    public void Publish(string id, List<SharedLogin> logins)
    {
        if (JsonSerializer.SerializeToUtf8Bytes(logins).Length > 1_000_000)
            throw new ArgumentException("Select fewer entries for this device.");
        Update(devices =>
        {
            var device = devices.Single(item => item.Id == id);
            device.Logins.Clear();
            device.Logins.AddRange(logins);
        });
    }

    public void Refresh(string target, string? label, string? password)
    {
        if (!File.Exists(_path)) return;
        Update(devices =>
        {
            foreach (var device in devices)
            {
                var index = device.Logins.FindIndex(login => login.Id == target);
                if (index < 0) continue;
                if (label == null || password == null)
                    device.Logins.RemoveAt(index);
                else
                    device.Logins[index] = device.Logins[index] with { Label = label, Password = password };
            }
        });
    }

    public void Start(IPAddress address)
    {
        if (Running) return;
        var listener = new TcpListener(address, Port);
        listener.Start(8);
        _listener = listener;
        _ = AcceptAsync(listener);
    }

    private async Task AcceptAsync(TcpListener listener)
    {
        while (_listener == listener)
        {
            try
            {
                var client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                if (_slots.Wait(0)) _ = ServeAsync(client, listener);
                else client.Dispose();
            }
            catch (Exception error) when (error is SocketException or ObjectDisposedException)
            {
                if (_listener == listener) await Task.Delay(500).ConfigureAwait(false);
            }
        }
    }

    private async Task ServeAsync(TcpClient client, TcpListener listener)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        using (client)
        try
        {
            var stream = client.GetStream();
            var request = new byte[64];
            await stream.ReadExactlyAsync(request, timeout.Token).ConfigureAwait(false);
            var id = Convert.ToHexString(request, 0, 32);
            byte[] response;
            lock (_gate)
            {
                if (_listener != listener) return;
                var device = Load().SingleOrDefault(item => item.Id == id);
                if (device == null) return;
                response = Seal(device, request);
            }
            await stream.WriteAsync(response, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or SocketException or OperationCanceledException
            or CryptographicException or JsonException or UnauthorizedAccessException) { /* Fail closed. */ }
        finally { _slots.Release(); }
    }

    public static byte[] Seal(PairedDevice device, byte[] request)
    {
        var data = JsonSerializer.SerializeToUtf8Bytes(device.Logins);
        try
        {
            var result = new byte[12 + data.Length + 16];
            RandomNumberGenerator.Fill(result.AsSpan(0, 12));
            using var aes = new AesGcm(device.Key, 16);
            aes.Encrypt(result.AsSpan(0, 12), data, result.AsSpan(12, data.Length),
                result.AsSpan(12 + data.Length), request);
            return result;
        }
        finally { CryptographicOperations.ZeroMemory(data); }
    }

    public void Dispose()
    {
        var listener = _listener;
        _listener = null;
        listener?.Stop();
    }
}
