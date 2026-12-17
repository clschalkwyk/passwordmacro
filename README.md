# Password Macro

A Windows tray application that opens a labelled password picker with `Ctrl+Alt+P` and types the selected secret directly into the exact Windows Terminal window that invoked it.

Passwords are stored as Generic Credentials in Windows Credential Manager. They are never written to application files or copied to the clipboard.

> [!WARNING]
> PasswordMacro is a convenience tool, not protection against malware or a
> keylogger already running as your Windows user. Keep its process allowlist
> narrow and do not run it as administrator unless you understand the added
> risk.

## Independent device sync · test build

Windows is the editor. Android and Mac are read-only companions. No account or cloud service is required. Use synthetic entries until you have verified the clients on your hardware.

1. Exit earlier tray copies. Start the new Windows build, open **Devices**, select your private LAN address and click **Start sync**. If Windows asks, limit access to private networks. TCP port 48731 must be reachable from your devices. Keep the PC awake and the tray app running. Restart sync after relaunching the app.
2. Enter a unique device name and choose **Pair device**. Windows Hello authorizes creation of a 32-byte random key. Type the displayed key directly into that device along with the selected IPv4 address. Anyone with a copy of this key can impersonate that device. The dialog expires in three minutes. If lost, revoke and pair again.
3. Select the paired device, check the entries it can read, and click **Save sharing**. New devices have no access until this step. Changes to shared entries in this Windows build update the device snapshot. Unlock the companion again to fetch it. The companion can show its last verified copy offline.
4. For native autofill, enter the exact Android package name or Mac bundle identifier per entry before saving. Empty means viewing only. Avoid browser packages because an app identifier cannot identify a website. Windows process rules apply on Windows. Sharing explicitly grants viewing on the selected device.
5. **Revoke** stops future downloads. **Forget this device** clears a companion's local key and cache. Rotate passwords after device loss, since disconnected copies can still be opened.

### Android 11 or newer

Install the test APK on a device with a secure screen lock. The companion prompts for strong biometrics or the device credential. To fill native password fields enable Password Macro as the Android autofill service, focus a password field, unlock, and select a matching label. The app locks when backgrounded or after one minute. For a reproducible build on macOS or Linux with JDK 17+, Android SDK platform 35 and build tools 35.0.0, set ANDROID_HOME and KEYSTORE to your SDK and signing keystore paths and run `sh android/build.sh`. The test APK uses a temporary signing identity. Reinstalling under another signing key requires pairing again.

### Mac

Transfer the mac folder, install Xcode Command Line Tools and run `sh build.sh` in that folder. Open **PM** in the menu bar. Unlock with Touch ID or macOS account authentication. For optional native fill, grant Accessibility permission, focus a secure field in the approved app and open PM. Some apps reject Accessibility writes. Close the popover to lock.

### Data and tests

The PC stores per-device snapshots and keys in a current-user DPAPI-protected file under LocalAppData/PasswordMacro. Each request carries a SHA-256 device identifier and a random challenge. AES-256-GCM authenticates that request as associated data and encrypts the response with a fresh nonce. Local network observers can see device identifiers, timing and sizes. Clients store authenticated ciphertext plus an Android Keystore-wrapped key or macOS Keychain item. No remote wipe or recovery service is provided.

Run `dotnet run --project tests/Smoke.csproj` on Windows for synthetic loopback and policy checks. For the Java interoperability check, compile `javac -d bin/java android/Transport.java tests/Interop.java` and run `java -cp bin/java local.passwordmacro.Interop VECTOR` using the printed synthetic vector.

## Build and run

1. On Windows 10 version 2004 or later, configure Windows Hello under Settings → Accounts → Sign-in options. Install the .NET 8 SDK or Visual Studio 2022 with **.NET desktop development**.
2. Open `PasswordMacro.sln` and run the `PasswordMacro` project, or run:

   ```powershell
   dotnet run --project .\PasswordMacro\PasswordMacro.csproj
   ```

3. Double-click the shield tray icon and add a labelled password.
4. Focus Windows Terminal and press `Ctrl+Alt+P`.
5. Select the label, press Enter and complete Windows Hello. The picker closes and waits for focus to return to the original window. If the window, process, or title changes, typing is cancelled. It never presses Enter for you.

You can map a mouse thumb button to `Ctrl+Alt+P` with your mouse configuration software.

## Tray control center

Right-click the shield icon to see whether the macro is active, pause or resume the global shortcut, open the control center, or exit. The Settings tab controls the shortcut, per-user Windows startup, and an explicit allowlist of executable names. Double-clicking the icon opens the control center.

Use **Ctrl+F** in the Passwords tab to find labels. Search in either window matches multiple words in any order. The picker closes after 30 seconds. Release modifier keys before confirming.

**Generate password** fills the masked field with 16, 24, 32 or 48 random characters (24 by default). Saving updates only the local credential. Changing a password at the service is a separate step.

## Windows Hello and app restrictions

Each typing request, credential save, deletion and Settings save requires fresh Windows verification. Cancellation, unavailable verification or a timed-out picker blocks the action. The picker timeout includes the prompt. Labels remain visible without verification.

In **Passwords**, select a label, check **Limit to specific approved apps**, enter comma-separated executable names and save. Leave the password blank to keep it. For example, if Settings approves both WindowsTerminal.exe and Code.exe, restricting a credential to Code.exe hides it from Windows Terminal. Unchecking the box restores inheritance of the global list. Existing entries inherit that list, including future additions, until restricted.

The rule is stored in the Windows credential comment. Unknown rule formats block typing. App checks use executable names, so they cannot distinguish paths or publishers. Hello gates operations inside this build. Other same-user software and older builds can still access the underlying Windows credentials. Exit older copies and re-save Settings from this build if you use Windows startup.

## Security boundaries

- The app checks the foreground window before reading the secret and again before sending one batch of input. Windows cannot bind that input to a particular field. Check your tab, pane and prompt before confirming. A window title change can cancel typing even if the window is still active.

- The default approved process is `WindowsTerminal.exe`. Settings accept executable names, with or without the .exe suffix.
- The exact window handle and process ID are checked again before typing.
- Tabs, line breaks and other control characters are blocked on save and before typing. Update older entries containing these characters.
- The app intentionally runs without administrator rights. It will not type into an elevated Terminal.
- Windows Credential Manager protects secrets at rest for the signed-in Windows user. Malware or a keylogger already running as that user remains outside this tool's protection boundary.
- Managed .NET strings cannot be reliably wiped. The implementation minimizes secret lifetime, but it cannot guarantee immediate removal from process memory.

## Publish a standalone executable

```powershell
dotnet publish .\PasswordMacro\PasswordMacro.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

The executable will be under `PasswordMacro\bin\Release\net8.0-windows10.0.19041.0\win-x64\publish`.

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
