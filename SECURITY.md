# Security policy

## Reporting a vulnerability

Please do not disclose suspected vulnerabilities in a public issue.

Use the repository's **Security** tab and select **Report a vulnerability** to
send a private report through GitHub Private Vulnerability Reporting. Include:

- the affected version or commit;
- a clear description of the behavior and its security impact;
- minimal reproduction steps or a proof of concept;
- any suggested mitigation, if known.

If private vulnerability reporting is not available, ask the maintainer to
enable it without including exploit details in the public request.

Reports will be acknowledged when practical. Please allow a reasonable period
for investigation and remediation before public disclosure.

## Security boundary

PasswordMacro is a convenience tool, not a hardened security boundary. It
stores secrets through Windows Credential Manager and types a selected secret
into a verified, allowlisted window. It does not protect secrets against:

- malware, debuggers, or keyloggers running as the same Windows user;
- a compromised operating system or Windows user account;
- screen capture or observation while labels and target windows are visible;
- malicious replacement of an unsigned executable;
- disclosure caused by typing into an incorrectly allowlisted application.

The application intentionally avoids the clipboard and does not submit input
with Enter. Keep the approved-process list narrow and run the application
without administrator rights.

## Supported versions

Security fixes are provided only for the latest source revision and latest
published release.
