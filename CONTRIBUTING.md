# Contributing

Thanks for taking a look at GameTimeGuard.

## Development Setup

- Windows 10/11 x64
- .NET SDK 6.0
- Windows PowerShell 5.1 or PowerShell 7

Build:

```powershell
.\build.ps1 -SkipTests
```

Run tests:

```powershell
dotnet run --project tests/GameTimeGuard.Tests/GameTimeGuard.Tests.csproj -c Release
```

Create the portable build:

```powershell
.\build.ps1 -Portable
```

## Pull Requests

- Keep changes focused and explain the user-facing effect.
- Run the console tests before submitting.
- Do not commit `bin/`, `obj/`, `dist/`, personal `GameTimeGuardData`, logs, or local absolute paths.
- Do not add telemetry, remote executable catalogs, or network calls unrelated to the documented holiday lookup.
- For security-sensitive changes (watchdog, password handling, process termination), describe the threat model and test steps.

## Code Style

- C# `nullable` is enabled for the app/core; keep warnings to zero.
- UI text must be added to both Chinese and English localization data.
- Keep user-facing messages concise and do not expose local paths in logs committed to the repository.
