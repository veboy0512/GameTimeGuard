$ErrorActionPreference = 'Stop'
$serviceName = 'GameTimeGuardGuard'

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Removing the guard service requires administrator privileges.'
}

& sc.exe stop $serviceName *> $null
Start-Sleep -Seconds 2
& sc.exe delete $serviceName *> $null
Write-Host "Removed $serviceName. Parental data under ProgramData is kept."
