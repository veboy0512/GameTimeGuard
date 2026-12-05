param(
    [switch]$Portable,
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$env:DOTNET_CLI_HOME = Join-Path $root '.dotnet-home'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_NOLOGO = '1'
New-Item -ItemType Directory -Force -Path $env:DOTNET_CLI_HOME | Out-Null

function Invoke-DotNet {
    param([string[]]$Arguments)
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($Arguments -join ' ') failed with exit code $LASTEXITCODE"
    }
}

$smallDir = Join-Path $root 'dist\GameTimeGuard'
if (Test-Path $smallDir) { Remove-Item $smallDir -Recurse -Force }

Write-Host '==> Restore and build (Release)' -ForegroundColor Cyan
Invoke-DotNet -Arguments @('build', (Join-Path $root 'src\GameTimeGuard.App\GameTimeGuard.App.csproj'), '-c', 'Release', '--nologo')

Write-Host '==> Build guard service (.NET Framework 4.8)' -ForegroundColor Cyan
Invoke-DotNet -Arguments @('build', (Join-Path $root 'src\GameTimeGuard.Service\GameTimeGuard.Service.csproj'), '-c', 'Release', '--nologo')

if (-not $SkipTests) {
    Write-Host '==> Run tests' -ForegroundColor Cyan
    Invoke-DotNet -Arguments @('run', '--project', (Join-Path $root 'tests\GameTimeGuard.Tests\GameTimeGuard.Tests.csproj'), '-c', 'Release', '--nologo')
}

Write-Host '==> Publish framework-dependent app' -ForegroundColor Cyan
Invoke-DotNet -Arguments @(
    'publish', (Join-Path $root 'src\GameTimeGuard.App\GameTimeGuard.App.csproj'),
    '-c', 'Release', '-r', 'win-x64', '--self-contained', 'false',
    '-p:DebugType=None', '-p:DebugSymbols=false',
    '-o', $smallDir, '--nologo'
)

$serviceExe = Join-Path $root 'src\GameTimeGuard.Service\bin\Release\net48\GameTimeGuard.Service.exe'
if (-not (Test-Path $serviceExe)) { throw "Guard service was not built: $serviceExe" }
Copy-Item $serviceExe (Join-Path $smallDir 'GameTimeGuard.Service.exe') -Force
Copy-Item (Join-Path $root 'install-guard-service.ps1') $smallDir -Force
Copy-Item (Join-Path $root 'uninstall-guard-service.ps1') $smallDir -Force
if (Test-Path (Join-Path $root 'README.md')) {
    Copy-Item (Join-Path $root 'README.md') $smallDir -Force
}
if (Test-Path (Join-Path $root 'docs')) {
    Copy-Item (Join-Path $root 'docs') $smallDir -Recurse -Force
}

if (-not $Portable) {
    Write-Host "Done: $smallDir" -ForegroundColor Green
    return
}
Write-Host '==> Assemble portable runtime' -ForegroundColor Cyan
$portableDir = Join-Path $root 'dist\GameTimeGuard-portable'
if (Test-Path $portableDir) { Remove-Item $portableDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $portableDir | Out-Null
Copy-Item (Join-Path $smallDir '*') $portableDir -Recurse -Force
New-Item -ItemType File -Force -Path (Join-Path $portableDir 'portable.mode') | Out-Null

$dotnetRoot = 'C:\Program Files\dotnet'
$coreRoot = Join-Path $dotnetRoot 'shared\Microsoft.NETCore.App'
$desktopRoot = Join-Path $dotnetRoot 'shared\Microsoft.WindowsDesktop.App'
if (-not (Test-Path $coreRoot) -or -not (Test-Path $desktopRoot)) {
    throw 'No local .NET 6 runtime found; cannot assemble portable build.'
}

$version = Get-ChildItem $coreRoot -Directory |
    Where-Object { $_.Name -match '^6\.' } |
    Sort-Object { [version]$_.Name } -Descending |
    Select-Object -First 1
if (-not $version) { throw 'No .NET 6 Core runtime found.' }

$desktopVersion = Get-ChildItem $desktopRoot -Directory |
    Where-Object { $_.Name -eq $version.Name } |
    Select-Object -First 1
if (-not $desktopVersion) {
    throw "No matching WindowsDesktop runtime found for $($version.Name)."
}

$core = Join-Path $coreRoot $version.Name
$desktop = Join-Path $desktopRoot $desktopVersion.Name
$fxrRoot = Join-Path $dotnetRoot 'host\fxr'
$fxrVersion = Get-ChildItem $fxrRoot -Directory |
    Where-Object { $_.Name -eq $version.Name } |
    Select-Object -First 1
if (-not $fxrVersion) {
    $fxrVersion = Get-ChildItem $fxrRoot -Directory |
        Where-Object { $_.Name -match '^6\.' } |
        Sort-Object { [version]$_.Name } -Descending |
        Select-Object -First 1
}
if (-not $fxrVersion) { throw 'No hostfxr found.' }

Copy-Item (Join-Path $core '*') $portableDir -Recurse -Force
Copy-Item (Join-Path $desktop '*') $portableDir -Recurse -Force
Copy-Item (Join-Path $fxrVersion.FullName 'hostfxr.dll') $portableDir -Force

$runtimeConfig = @"
{
  "runtimeOptions": {
    "tfm": "net6.0",
    "includedFrameworks": [
      {
        "name": "Microsoft.NETCore.App",
        "version": "$($version.Name)"
      },
      {
        "name": "Microsoft.WindowsDesktop.App",
        "version": "$($desktopVersion.Name)"
      }
    ],
    "configProperties": {
      "System.Reflection.Metadata.MetadataUpdater.IsSupported": false
    }
  }
}
"@
Set-Content -LiteralPath (Join-Path $portableDir 'GameTimeGuard.runtimeconfig.json') -Value $runtimeConfig -Encoding UTF8

$python = (Get-Command python -ErrorAction SilentlyContinue).Source
if (-not $python) { $python = (Get-Command py -ErrorAction SilentlyContinue).Source }
if (-not $python) { throw 'Python 3 is required only when assembling the portable build.' }
& $python (Join-Path $root 'tools\make_portable_deps.py') $portableDir $core $desktop
if ($LASTEXITCODE -ne 0) { throw 'Failed to generate the portable deps.json.' }

Write-Host "Done: $portableDir" -ForegroundColor Green
Write-Host 'Copy the whole portable folder; run GameTimeGuard.exe inside it.' -ForegroundColor DarkGray
