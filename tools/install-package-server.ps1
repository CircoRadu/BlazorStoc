<#
.SYNOPSIS
  Installs the package server (tools\BlazorStoc.PackageServer) as a task that starts with the computer, or removes it (docs\PROPUNERE_SERVER_PACHETE.md, stage 1). Run as administrator.
.DESCRIPTION
  1. publishes the server into <Base>\bin (Base = C:\ProgramData\BlazorStocPackages);
  2. makes <Base>\server.json with three random tokens (Read: the applications list and download; Write: they send the packages of proposals and bug reports; Admin: everything, also the update
     packages) unless it exists, and limits the file to SYSTEM and the Administrators; the tokens are printed ONCE, to be written in Setari -> Dezvoltare -> Server de pachete;
  3. makes the folders <Base>\BlazorStoc\update, proposals and bugs and moves the newest .bsu of -MigrateFrom (the folder of the old python server) into update;
  4. -ReplaceOld: removes the old task "BlazorStocUpdateServer-8099" and stops the python server that holds the port;
  5. registers the task "BlazorStocPackageServer": at the start of the computer, as SYSTEM, started again every minute if it stops; opens the firewall (tools\firewall.ps1) for the local network
     (-RemoteAddress adds a VPN subnet, e.g. 10.8.0.0/24); starts it and waits for /health.
  -Uninstall removes the task and the firewall rule (the packages and server.json stay).
.EXAMPLE
  .\tools\install-package-server.ps1 -ReplaceOld -MigrateFrom C:\Users\Alex\Documents\ChatGPT\BlazorESP\BlazorStoc\artifacts\download -RemoteAddress LocalSubnet,10.8.0.0/24
  .\tools\install-package-server.ps1 -Uninstall
#>
[CmdletBinding()]
param(
    [string]$Base = 'C:\ProgramData\BlazorStocPackages',
    [int]$Port = 8099,
    [string[]]$RemoteAddress = @('LocalSubnet'),
    [string]$MigrateFrom,
    [switch]$ReplaceOld,
    [switch]$Uninstall
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$taskName = 'BlazorStocPackageServer'
$bin = Join-Path $Base 'bin'
$config = Join-Path $Base 'server.json'
$root = Join-Path $Base 'BlazorStoc'

$identity = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $identity.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Run this script as administrator (it registers a task that runs as SYSTEM and opens a firewall port).' }

if ($Uninstall) {
    Stop-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
    Unregister-ScheduledTask -TaskName $taskName -Confirm:$false -ErrorAction SilentlyContinue
    & (Join-Path $PSScriptRoot 'firewall.ps1') -Action remove -Port $Port
    Write-Output "The task $taskName is removed. The packages and $config stay in $Base."
    return
}

function New-Token { $bytes = New-Object byte[] 32; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes); [Convert]::ToBase64String($bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_') }

Write-Output '== Publish'
New-Item -ItemType Directory -Force $Base, $bin | Out-Null
Stop-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
& dotnet publish (Join-Path $repo 'tools\BlazorStoc.PackageServer\BlazorStoc.PackageServer.csproj') -c Release -o $bin --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed (exit code $LASTEXITCODE)." }

Write-Output '== Configuration'
$newTokens = $null
if (-not (Test-Path $config)) {
    $newTokens = [ordered]@{ Read = New-Token; Write = New-Token; Admin = New-Token }
    $settings = [ordered]@{ Root = $root; Port = $Port; ReadToken = $newTokens.Read; WriteToken = $newTokens.Write; AdminToken = $newTokens.Admin }
    [IO.File]::WriteAllText($config, ($settings | ConvertTo-Json), (New-Object Text.UTF8Encoding($false)))
    # Only SYSTEM and the Administrators may read the tokens.
    & icacls $config /inheritance:r /grant:r 'SYSTEM:(F)' 'BUILTIN\Administrators:(F)' | Out-Null
    Write-Output "Written $config (tokens below, shown once)."
}
else { Write-Output "Kept $config." }
foreach ($folder in 'update', 'proposals', 'bugs') { New-Item -ItemType Directory -Force (Join-Path $root $folder) | Out-Null }

if ($MigrateFrom -and (Test-Path $MigrateFrom)) {
    $latest = Get-ChildItem $MigrateFrom -Filter 'BlazorStoc-*.bsu' -File | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if ($latest) { Copy-Item $latest.FullName (Join-Path $root "update\$($latest.Name)") -Force; Write-Output "Copied $($latest.Name) into update." }
}

if ($ReplaceOld) {
    Write-Output '== Old server'
    Stop-ScheduledTask -TaskName 'BlazorStocUpdateServer-8099' -ErrorAction SilentlyContinue
    Unregister-ScheduledTask -TaskName 'BlazorStocUpdateServer-8099' -Confirm:$false -ErrorAction SilentlyContinue
    foreach ($connection in (Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue)) {
        $process = Get-CimInstance Win32_Process -Filter "ProcessId=$($connection.OwningProcess)"
        if ($process -and $process.CommandLine -like "*http.server*") { Stop-Process -Id $process.ProcessId -Force; Write-Output "Stopped the python server (process $($process.ProcessId))." }
        elseif ($process) { throw "Port $Port is held by another program (process $($process.ProcessId), $($process.Name)); nothing was changed." }
    }
}

Write-Output '== Task and firewall'
$action = New-ScheduledTaskAction -Execute (Join-Path $bin 'BlazorStoc.PackageServer.exe') -Argument "--config `"$config`"" -WorkingDirectory $bin
$trigger = New-ScheduledTaskTrigger -AtStartup
$principal = New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
$settingsTask = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable -ExecutionTimeLimit ([TimeSpan]::Zero) `
    -RestartCount 999 -RestartInterval (New-TimeSpan -Minutes 1) -MultipleInstances IgnoreNew
Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Principal $principal -Settings $settingsTask -Force `
    -Description 'BlazorStoc: server of the update packages and of the packages of proposals and bug reports (tools\install-package-server.ps1).' | Out-Null
$RemoteAddress = @($RemoteAddress | ForEach-Object { $_ -split "," } | Where-Object { $_ })
& (Join-Path $PSScriptRoot 'firewall.ps1') -Action add -Port $Port -RemoteAddress $RemoteAddress
Start-ScheduledTask -TaskName $taskName

$ok = $false
foreach ($attempt in 1..20) {
    Start-Sleep -Seconds 1
    try { if ((Invoke-WebRequest "http://127.0.0.1:$Port/health" -UseBasicParsing -TimeoutSec 3).StatusCode -eq 200) { $ok = $true; break } } catch { }
}
if (-not $ok) { throw "The server did not answer on port $Port (see $Base\server.log and the task $taskName)." }
Write-Output "The package server answers on port $Port and starts with the computer (task $taskName)."
if ($newTokens) {
    Write-Output ''
    Write-Output 'Tokens (shown once; also in server.json, readable by the Administrators only):'
    Write-Output "  Read  (applications: list and download):          $($newTokens.Read)"
    Write-Output "  Write (applications: proposals and bug reports):  $($newTokens.Write)"
    Write-Output "  Admin (development machine: also the updates):    $($newTokens.Admin)"
}
