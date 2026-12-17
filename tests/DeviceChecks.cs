using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PasswordMacro.Services;

static class DeviceChecks
{
    static byte[] Download(byte[] request)
    {
        using var socket = new TcpClient { ReceiveTimeout = 5000 };
        socket.Connect(IPAddress.Loopback, DeviceVault.Port);
        using var stream = socket.GetStream();
        stream.Write(request);
        using var output = new MemoryStream();
        stream.CopyTo(output);
        return output.ToArray();
    }

    static SharedLogin[] Open(byte[] response, byte[] request, byte[] key)
    {
        using var aes = new AesGcm(key, 16);
        var plain = new byte[response.Length - 28];
        aes.Decrypt(response.AsSpan(0, 12), response.AsSpan(12, plain.Length),
            response.AsSpan(response.Length - 16), plain, request);
        return JsonSerializer.Deserialize<SharedLogin[]>(plain)!;
    }

    static void Reject(byte[] response, byte[] request, byte[] key)
    {
        try { Open(response, request, key); }
        catch (AuthenticationTagMismatchException) { return; }
        throw new Exception("Accepted invalid response");
    }

    public static void Run()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "devices.dat");
            using var vault = new DeviceVault(path);
            var key = Convert.FromBase64String(vault.Pair("Phone"));
            var other = Convert.FromBase64String(vault.Pair("Laptop"));
            var id = Convert.ToHexString(SHA256.HashData(key));
            var request = SHA256.HashData(key).Concat(RandomNumberGenerator.GetBytes(32)).ToArray();
            var login = new SharedLogin("test", "Example", "synthetic-Δ-123", "local.example");
            vault.Publish(id, [login]);
            if (Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains("synthetic")) throw new Exception("Plaintext persisted");
            vault.Start(IPAddress.Loopback);
            var response = Download(request);
            if (Open(response, request, key).Single() != login) throw new Exception("Wrong snapshot");
            var otherRequest = SHA256.HashData(other).Concat(request.Skip(32)).ToArray();
            if (Open(Download(otherRequest), otherRequest, other).Length != 0) throw new Exception("Device leak");
            Reject(response, request, other);
            Reject(response, RandomNumberGenerator.GetBytes(64), key);
            response[12] ^= 1;
            Reject(response, request, key);
            vault.Refresh("test", "Renamed", "updated");
            if (Open(Download(request), request, key).Single().Password != "updated") throw new Exception("Stale");
            vault.Refresh("test", null, null);
            if (Open(Download(request), request, key).Length != 0) throw new Exception("Deleted item retained");
            vault.Revoke(id);
            if (Download(request).Length != 0) throw new Exception("Revoked device received data");
            var vector = DeviceVault.Seal(new PairedDevice("test", new byte[32], [login]), new byte[64]);
            Console.WriteLine("Synthetic Android test vector: " + Convert.ToBase64String(vector));
            Console.WriteLine("Device isolation, encryption, replay, updates, deletion and revocation passed");
        }
        finally { folder.Delete(true); }
    }
}
