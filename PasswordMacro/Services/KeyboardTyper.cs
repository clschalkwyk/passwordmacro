using System.ComponentModel;
using System.Runtime.InteropServices;

namespace PasswordMacro.Services;

public static class KeyboardTyper
{
    public static void TypeUnicode(string secret)
    {
        foreach (var character in secret)
        {
            var inputs = new[]
            {
                Create(character, NativeMethods.KeyeventfUnicode),
                Create(character, NativeMethods.KeyeventfUnicode | NativeMethods.KeyeventfKeyup)
            };
            if (NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.Input>()) != (uint)inputs.Length)
                throw new Win32Exception(Marshal.GetLastWin32Error());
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
