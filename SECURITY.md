# Security Policy

## Supported Versions

Security fixes are applied to the latest release.

| Version | Supported |
|---|---|
| 0.2.x | Yes |
| < 0.2 | No |

## Reporting a Vulnerability

Please **do not** open a public issue for a security vulnerability. Use GitHub's private vulnerability reporting if enabled, or contact the maintainer through the repository profile.

Please include:

- affected version;
- Windows version;
- reproduction steps;
- impact and, if possible, a suggested fix.

## Security Model and Boundaries

GameTimeGuard is a household time-management tool, not an anti-cheat, endpoint security product, or tamper-proof parental-control system.

What it does:

- Runs the main application from a Windows service watchdog (`GameTimeGuardGuard`, LocalSystem);
- Prevents ordinary users from stopping the service through normal UI;
- Restarts the main application if it is terminated;
- Protects the service credential/state in `%ProgramData%\GameTimeGuard` with an ACL limited to SYSTEM and Administrators;
- Requires the settings password for settings, parental control, game-library changes, and exit.

What it does **not** do:

- It does not use a kernel driver;
- It cannot prevent an administrator from stopping or removing the service, killing processes, modifying startup entries, or editing user-writable JSON files;
- It cannot prevent booting from other media, Safe Mode, or offline modification;
- It cannot guarantee force-closing games that run elevated without elevation;
- It cannot protect a program directory that ordinary users can modify.

Recommendations:

- Use a **non-administrator Windows account** for the child;
- Install the program in an administrator-protected folder such as `C:\Program Files\GameTimeGuard`;
- Keep the service running;
- Change the default settings password (`1234`) immediately;
- Use Windows Family Safety, AppLocker, or WDAC for stronger OS-level controls when needed.

## Data Handling

- No telemetry or analytics are sent;
- Game lists, limits, and usage remain on the local PC;
- The only outbound requests are public holiday/workday lookups (`timor.tech`, `date.nager.at`);
- Release artifacts must not contain `GameTimeGuardData`, logs, or personal paths.
