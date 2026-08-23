# Password Macro

A Windows tray application that opens a labelled password picker with `Ctrl+Alt+P` and types the selected secret directly into the exact Windows Terminal window that invoked it.

Passwords are stored as Generic Credentials in Windows Credential Manager. They are never written to application files or copied to the clipboard.

> [!WARNING]
> PasswordMacro is a convenience tool, not protection against malware or a
> keylogger already running as your Windows user. Keep its process allowlist
> narrow and do not run it as administrator unless you understand the added
> risk.

## Build and run

1. Install the .NET 8 SDK or Visual Studio 2022 with **.NET desktop development**.
2. Open `PasswordMacro.sln` and run the `PasswordMacro` project, or run:

   ```powershell
   dotnet run --project .\PasswordMacro\PasswordMacro.csproj
   ```

3. Double-click the shield tray icon and add a labelled password.
4. Focus Windows Terminal and press `Ctrl+Alt+P`.
5. Select the label and press Enter. The app restores and verifies the original Terminal window, then types the secret. It never presses Enter for you.

You can map a mouse thumb button to `Ctrl+Alt+P` with your mouse configuration software.

## Tray control center

Right-click the shield icon to see whether the macro is active, pause or resume the global shortcut, open the control center, or exit. The Settings tab controls the shortcut, per-user Windows startup, and an explicit allowlist of executable names. Double-clicking the icon opens the control center.

## Security boundaries

- Only `WindowsTerminal.exe` is allowlisted in the MVP.
- The exact window handle and process ID are checked again before typing.
- Password values containing carriage returns or line feeds are rejected, preserving the rule that the tool never submits input.
- The app intentionally runs without administrator rights. It will not type into an elevated Terminal.
- Windows Credential Manager protects secrets at rest for the signed-in Windows user. Malware or a keylogger already running as that user remains outside this tool's protection boundary.
- Managed .NET strings cannot be reliably wiped. The implementation minimizes secret lifetime, but it cannot guarantee immediate removal from process memory.

## Publish a standalone executable

```powershell
dotnet publish .\PasswordMacro\PasswordMacro.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

The executable will be under `PasswordMacro\bin\Release\net8.0-windows\win-x64\publish`.

## Release integrity and signing

Community builds may be unsigned, so Windows SmartScreen can display a warning.
Prefer building from reviewed source. Release maintainers should publish a
SHA-256 checksum for every executable:

```powershell
Get-FileHash .\PasswordMacro.exe -Algorithm SHA256
```

Verify a downloaded release before running it:

```powershell
(Get-FileHash .\PasswordMacro.exe -Algorithm SHA256).Hash
```

Compare the complete value with the checksum published alongside that release.
For stronger provenance, maintainers should Authenticode-sign production
releases with a protected code-signing certificate.

## Responsible disclosure

Please report security problems privately according to [SECURITY.md](SECURITY.md),
not through a public issue.

## License

PasswordMacro is available under the [MIT License](LICENSE).
