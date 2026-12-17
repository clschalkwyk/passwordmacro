using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace PasswordMacro.Services;

public static class KeyboardTyper
{
    public static void TypeUnicode(string secret, TargetGuard guard, Models.TargetWindow target)
    {
        CredentialStore.ValidatePassword(secret);
        var inputs = new NativeMethods.Input[secret.Length * 2];
        try
        {
            for (var index = 0; index < secret.Length; index++)
            {
                inputs[index * 2] = Create(secret[index], NativeMethods.KeyeventfUnicode);
                inputs[index * 2 + 1] = Create(secret[index], NativeMethods.KeyeventfUnicode | NativeMethods.KeyeventfKeyup);
            }

            foreach (var key in new[] { Keys.ControlKey, Keys.Menu, Keys.ShiftKey, Keys.LWin, Keys.RWin })
                if (NativeMethods.GetAsyncKeyState((int)key) < 0)
                    throw new InvalidOperationException("Release the modifier keys and try again.");

            guard.VerifyForeground(target);
            var sent = NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.Input>());
            if (sent != inputs.Length)
                throw new InvalidOperationException("Windows blocked some or all input. Clear the destination before retrying.");
        }
        finally
        {
            Array.Clear(inputs);
        }
    }

    private static NativeMethods.Input Create(char character, uint flags) => new()
    {
        Type = NativeMethods.InputKeyboard,
        Union = new NativeMethods.InputUnion
        {
            Keyboard = new NativeMethods.KeyboardInput
            {
                ScanCode = character,
                Flags = flags
            }
        }
    };
}
