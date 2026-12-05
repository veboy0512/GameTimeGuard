$ErrorActionPreference = 'Stop'
$serviceName = 'GameTimeGuardGuard'
$serviceExe = Join-Path $PSScriptRoot 'GameTimeGuard.Service.exe'

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Installing the guard service requires administrator privileges.'
}

if (-not (Test-Path -LiteralPath $serviceExe)) {
    throw "GameTimeGuard.Service.exe not found next to the installer: $serviceExe"
}

Write-Host "Installing $serviceName ..."
$existing = Get-Service -Name $serviceName -ErrorAction SilentlyContinue
if ($existing) {
    Stop-Service -Name $serviceName -Force -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 2
    & sc.exe delete $serviceName *> $null
    Start-Sleep -Seconds 1
}

$binPath = '"' + $serviceExe + '"'
New-Service -Name $serviceName -BinaryPathName $binPath -DisplayName 'GameTimeGuard Guard' -StartupType Automatic -ErrorAction Stop | Out-Null
& sc.exe config $serviceName 'obj=' 'LocalSystem' *> $null

& sc.exe description $serviceName 'GameTimeGuard parental control watchdog. Restarts the game time agent if it is closed.' *> $null
& sc.exe failure $serviceName 'reset=' 86400 'actions=' 'restart/5000/restart/5000/restart/5000' *> $null

$data = Join-Path $env:ProgramData 'GameTimeGuard'
New-Item -ItemType Directory -Force -Path $data | Out-Null
& icacls.exe $data /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' | Out-Null

Start-Service -Name $serviceName -ErrorAction Stop
Write-Host "Installed $serviceName."
