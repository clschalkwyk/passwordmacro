using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using PasswordMacro.Models;

namespace PasswordMacro.Services;

public sealed class CredentialStore
{
    private const string Prefix = "PasswordMacro/";

    public IReadOnlyList<PasswordEntry> GetEntries()
    {
        if (!NativeMethods.CredEnumerate(Prefix + "*", 0, out var count, out var pointer))
        {
            const int ErrorNotFound = 1168;
            if (Marshal.GetLastWin32Error() == ErrorNotFound)
                return Array.Empty<PasswordEntry>();
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        try
        {
            var result = new List<PasswordEntry>((int)count);
            for (var index = 0; index < count; index++)
            {
                var credentialPointer = Marshal.ReadIntPtr(pointer, index * nint.Size);
                var credential = Marshal.PtrToStructure<NativeMethods.Credential>(credentialPointer);
                result.Add(new PasswordEntry(credential.UserName, credential.TargetName));
            }
            return result.OrderBy(entry => entry.Label, StringComparer.CurrentCultureIgnoreCase).ToArray();
        }
        finally
        {
            NativeMethods.CredFree(pointer);
        }
    }

    public void Save(string label, string password, PasswordEntry? existing = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentException.ThrowIfNullOrEmpty(password);
        if (password.IndexOfAny(['\r', '\n']) >= 0)
            throw new ArgumentException("Passwords containing line breaks are blocked because the macro never submits input.", nameof(password));

        var target = existing?.TargetName ?? Prefix + Guid.NewGuid().ToString("N");
        var bytes = Encoding.Unicode.GetBytes(password);
        if (bytes.Length > 2560)
            throw new ArgumentException("The password exceeds Windows Credential Manager's 2560-byte limit.", nameof(password));
        var blob = Marshal.AllocCoTaskMem(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, blob, bytes.Length);
            var credential = new NativeMethods.Credential
            {
                Type = NativeMethods.CredTypeGeneric,
                TargetName = target,
                UserName = label.Trim(),
                CredentialBlob = blob,
                CredentialBlobSize = (uint)bytes.Length,
                Persist = NativeMethods.CredPersistLocalMachine
            };
            if (!NativeMethods.CredWrite(ref credential, 0))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
            Marshal.Copy(bytes, 0, blob, bytes.Length);
            Marshal.FreeCoTaskMem(blob);
        }
    }

    public string ReadSecret(PasswordEntry entry)
    {
        if (!NativeMethods.CredRead(entry.TargetName, NativeMethods.CredTypeGeneric, 0, out var pointer))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            var credential = Marshal.PtrToStructure<NativeMethods.Credential>(pointer);
            return Marshal.PtrToStringUni(credential.CredentialBlob,
                checked((int)credential.CredentialBlobSize / sizeof(char))) ?? string.Empty;
        }
        finally
        {
            NativeMethods.CredFree(pointer);
        }
    }

    public void Delete(PasswordEntry entry)
    {
        if (!NativeMethods.CredDelete(entry.TargetName, NativeMethods.CredTypeGeneric, 0))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }
}
