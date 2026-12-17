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
                result.Add(new PasswordEntry(credential.UserName, credential.TargetName, credential.Comment));
            }
            return result.OrderBy(entry => entry.Label, StringComparer.CurrentCultureIgnoreCase).ToArray();
        }
        finally
        {
            NativeMethods.CredFree(pointer);
        }
    }

    internal static void ValidatePassword(string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        if (password.Any(character => char.IsControl(character) || character is '\u2028' or '\u2029'))
            throw new ArgumentException("Passwords cannot contain tabs, line breaks or control characters.");
        if (password.Length > 1280)
            throw new ArgumentException("The password exceeds Windows Credential Manager's 2560-byte limit.");
    }

    public void Save(string label, string password, PasswordEntry? existing, string? policy)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ValidatePassword(password);
        label = label.Trim();
        if (label.Any(char.IsControl))
            throw new ArgumentException("Use a single line for the label.");
        var entries = GetEntries();
        if (existing is not null && !entries.Contains(existing))
            throw new InvalidOperationException("This entry changed. Reopen the control center before editing it.");
        if (entries.Any(entry => entry.TargetName != existing?.TargetName &&
            string.Equals(entry.Label, label, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("That label is already in use. Choose a distinct label.");

        var target = existing?.TargetName ?? Prefix + Guid.NewGuid().ToString("N");
        var bytes = Encoding.Unicode.GetBytes(password);
        var blob = Marshal.AllocCoTaskMem(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, blob, bytes.Length);
            var credential = new NativeMethods.Credential
            {
                Type = NativeMethods.CredTypeGeneric,
                TargetName = target,
                UserName = label,
                Comment = policy,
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
            var stored = new PasswordEntry(credential.UserName, credential.TargetName, credential.Comment);
            if (stored != entry ||
                credential.CredentialBlobSize % sizeof(char) != 0)
                throw new InvalidOperationException("The stored entry changed or is invalid. Reopen the picker.");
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
