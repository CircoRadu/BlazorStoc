<#
.SYNOPSIS
  Checks on THIS machine (run it on the server) whether a port is free or already used, who uses it, and whether the firewall allows it in.
.DESCRIPTION
  For every port: who listens on it (process, address), the HTTP.SYS URL reservations on it (informational), the inbound firewall rules that name it, and whether a connection to it works from this machine.
  Nothing is changed. Default ports: 443 (HTTPS), 80 (HTTP), 5087 (BlazorStoc).
.EXAMPLE
  .\tools\check-port.ps1                   # 443, 80, 5087
  .\tools\check-port.ps1 -Port 443         # one port
  .\tools\check-port.ps1 -Port 8443,8080
#>
[CmdletBinding()]
param([string[]]$Port = @('443', '80', '5087'))   # a string list: 'powershell -File' passes 443,80 as one text
$ErrorActionPreference = 'Continue'
$Port = @($Port | ForEach-Object { $_ -split '[,; ]+' } | Where-Object { $_ } | ForEach-Object { [int]$_ })

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
Write-Host ("Machine: {0}   Administrator: {1}" -f $env:COMPUTERNAME, $(if ($isAdmin) { 'yes' } else { 'no (process names of other users may be hidden)' }))
$addresses = @(Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' } | ForEach-Object { $_.IPAddress })
Write-Host ("Addresses: {0}" -f ($addresses -join ', '))

# URL reservations of HTTP.SYS (IIS, Windows components): shown for information.
$reservations = @()
try { $reservations = @(netsh http show urlacl 2>$null | Select-String -Pattern 'Reserved URL' | ForEach-Object { $_.Line.Trim() }) } catch { }

$summary = @()
foreach ($p in $Port) {
    Write-Host ""
    Write-Host ("=== Port {0} ===" -f $p)

    $listeners = @(Get-NetTCPConnection -LocalPort $p -State Listen -ErrorAction SilentlyContinue)
    $state = 'FREE'
    if ($listeners.Count -gt 0) {
        $state = 'IN USE'
        foreach ($l in $listeners) {
            $name = (Get-Process -Id $l.OwningProcess -ErrorAction SilentlyContinue).ProcessName
            if (-not $name) { $name = '(hidden or system)' }
            Write-Host ("  Listening: {0}:{1}  process {2} (PID {3})" -f $l.LocalAddress, $l.LocalPort, $name, $l.OwningProcess)
        }
    } else { Write-Host "  Nothing listens on this port." }

    $reserved = @($reservations | Where-Object { $_ -match (':{0}/' -f $p) })
    if ($reserved.Count -gt 0) {
        # Informational: nginx binds a raw socket, so URL reservations of Windows components (e.g. https://+:443/<guid>/) do not stop it; only a program that listens does.
        foreach ($r in $reserved) { Write-Host ("  HTTP.SYS URL reservation (informational, does not block nginx): {0}" -f $r) }
    }

    $rules = @()
    try {
        $rules = @(Get-NetFirewallPortFilter -Protocol TCP -ErrorAction Stop | Where-Object { $_.LocalPort -eq "$p" } |
            ForEach-Object { Get-NetFirewallRule -AssociatedNetFirewallPortFilter $_ -ErrorAction SilentlyContinue } |
            Where-Object { $_.Direction -eq 'Inbound' -and $_.Enabled -eq 'True' })
    } catch { }
    if ($rules.Count -gt 0) { foreach ($r in $rules) { Write-Host ("  Firewall (inbound, enabled): {0} -> {1}" -f $r.DisplayName, $r.Action) } }
    else { Write-Host "  Firewall: no inbound rule names this port (a program rule may still allow it)." }

    $reach = @()
    foreach ($target in @('127.0.0.1') + $addresses) {
        $ok = $false
        try { $ok = (Test-NetConnection -ComputerName $target -Port $p -WarningAction SilentlyContinue -InformationLevel Quiet) } catch { }
        $reach += ("{0}={1}" -f $target, $(if ($ok) { 'open' } else { 'closed' }))
    }
    Write-Host ("  Connection from this machine: {0}" -f ($reach -join '  '))
    $summary += [pscustomobject]@{ Port = $p; State = $state }
}

Write-Host ""
Write-Host "=== Summary ==="
foreach ($s in $summary) {
    $hint = switch ($s.State) {
        'FREE'     { 'free: nginx can listen here' }
        'IN USE'   { 'used by another program: see above (stop it or choose another port, e.g. 8443 / 8080)' }
    }
    Write-Host ("  {0,5}  {1,-9} {2}" -f $s.Port, $s.State, $hint)
}
