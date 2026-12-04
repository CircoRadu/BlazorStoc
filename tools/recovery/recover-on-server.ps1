<#
.SYNOPSIS
  Run on the BlazorStoc server, from the recovery medium (USB stick or the folder Recuperare of the NAS): checks the files against SHA256SUMS.txt, then starts the full installer.
.DESCRIPTION
  Third way of docs\RUNBOOK_RECUPERARE_BLAZORSTOC.md. Needs an administrator window. Does not use anything of the damaged installation. The installer keeps data\, the images, state\ and the
  database. Only BlazorStoc: it touches no other application.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File E:\recover-on-server.ps1
#>
[CmdletBinding()]
param([switch]$CheckOnly)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Run this in an administrator window.' }
$sums = Join-Path $here 'SHA256SUMS.txt'
if (-not (Test-Path $sums)) { throw 'SHA256SUMS.txt is missing: this medium is incomplete.' }
$bad = 0
foreach ($line in Get-Content $sums) {
    if ($line -notmatch '^([0-9a-f]{64})\s+(.+)$') { continue }
    $file = Join-Path $here $Matches[2]
    if (-not (Test-Path $file)) { Write-Warning "Missing: $($Matches[2])"; $bad++; continue }
    if ((Get-FileHash $file -Algorithm SHA256).Hash.ToLowerInvariant() -ne $Matches[1]) { Write-Warning "DIFFERENT: $($Matches[2]) (damaged or changed)"; $bad++ } else { Write-Output "OK  $($Matches[2])" }
}
if ($bad -gt 0) { throw "$bad file(s) do not match: do not install from this medium." }
Get-Content (Join-Path $here 'FINGERPRINT.txt') -ErrorAction SilentlyContinue | ForEach-Object { Write-Output $_ }
if ($CheckOnly) { Write-Output 'Check only: nothing installed.'; return }
$installer = Get-ChildItem $here -Filter 'BlazorStoc-Actualizare-*.exe' | Sort-Object Name | Select-Object -Last 1
if (-not $installer) { throw 'There is no installer on this medium (BlazorStoc-Actualizare-<version>.exe).' }
Write-Output "Starting $($installer.Name). Compare the signer fingerprint it shows with FINGERPRINT.txt."
Start-Process -FilePath $installer.FullName -Wait
