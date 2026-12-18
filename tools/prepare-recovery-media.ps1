<#
.SYNOPSIS
  Prepares a recovery medium for BlazorStoc: a USB stick or the folder "Recuperare" in the backup folder of the NAS.
.DESCRIPTION
  Copies to <Target>: the newest full installer (BlazorStoc-Actualizare-<version>.exe, made by tools\release.ps1 WITHOUT -PackageOnly), the newest signed package (.bsu), the runbook
  (docs\RUNBOOK_RECUPERARE_BLAZORSTOC.md), SHA256SUMS.txt (the hashes of what was copied), FINGERPRINT.txt (the PUBLIC fingerprint of the signing key of this machine) and recover-on-server.ps1
  (checks the hashes, then runs the installer on the server). It never copies a private key or a password.
  The medium holds only the newest version: older installers and packages in <Target> are removed (a recovery that installs an old version is a downgrade).
  Run it after a release that adds a migration or changes the updater (or pass -RecoveryTarget to release.ps1 to do it there); the NAS folder is not touched by the backup retention (it only deletes backup packages).
  -Target  a drive letter (E:), a folder, or the NAS path of the backup folder (the script adds \Recuperare when the path does not already end with it)
  -ReleaseFolder  where the installer and the package are (default artifacts\release of this checkout, then of the main checkout)
.EXAMPLE
  .\tools\prepare-recovery-media.ps1 -Target E:\
  .\tools\prepare-recovery-media.ps1 -Target \\192.168.100.50\BackupStocDepozit
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Target,
    [string[]]$ReleaseFolder
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not $ReleaseFolder) { $ReleaseFolder = @((Join-Path $repo 'artifacts\release'), (Join-Path (Split-Path $repo -Parent) 'BlazorStoc\artifacts\release')) }

function Find-Newest([string]$Filter) {
    $found = foreach ($folder in $ReleaseFolder) {
        if (Test-Path $folder) { Get-ChildItem $folder -Filter $Filter -File -Recurse -ErrorAction SilentlyContinue }
    }
    $found | Sort-Object { try { [version](($_.BaseName -replace '^.*?(\d+\.\d+\.\d+).*$', '$1')) } catch { [version]'0.0.0' } }, LastWriteTime -Descending | Select-Object -First 1
}

$installer = Find-Newest 'BlazorStoc-Actualizare-*.exe'
$package = Find-Newest 'BlazorStoc-*.bsu'
if (-not $installer) {
    Write-Warning 'There is no full installer (BlazorStoc-Actualizare-<version>.exe) in the release folders. Make one with: .\tools\release.ps1 (without -PackageOnly), then run this again. Without it the medium holds only the package and cannot do the third way of the runbook.'
}
if (-not $package -and -not $installer) { throw 'Nothing to copy: no installer and no package found.' }

$destination = $Target.TrimEnd('\')
if ($destination -match '^[A-Za-z]:$') { $destination += '\' }
elseif ((Split-Path $destination -Leaf) -ne 'Recuperare' -and $destination -notmatch '^[A-Za-z]:\\?$') { $destination = Join-Path $destination 'Recuperare' }
New-Item -ItemType Directory -Force $destination | Out-Null

# only the newest version stays on the medium
Get-ChildItem $destination -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -like 'BlazorStoc-*.exe' -or $_.Name -like 'BlazorStoc-*.bsu' } | Remove-Item -Force

$copied = @()
foreach ($file in @($installer, $package)) { if ($file) { Copy-Item $file.FullName $destination -Force; $copied += (Join-Path $destination $file.Name) } }
$runbook = Join-Path $repo 'docs\RUNBOOK_RECUPERARE_BLAZORSTOC.md'
if (Test-Path $runbook) { Copy-Item $runbook $destination -Force; $copied += (Join-Path $destination (Split-Path $runbook -Leaf)) }
Copy-Item (Join-Path $PSScriptRoot 'recovery\recover-on-server.ps1') $destination -Force

# the public fingerprint of the signing key of this machine (never the key)
$tool = Join-Path $repo 'tools\BlazorStoc.Updater\bin\Release\net10.0\BlazorStoc.Updater.dll'
$fingerprint = if (Test-Path $tool) { ((& dotnet $tool fingerprint) -join ' ') } else { '(build the updater first: dotnet build tools\BlazorStoc.Updater -c Release)' }
Set-Content (Join-Path $destination 'FINGERPRINT.txt') -Value @("Amprenta cheii de semnare (publica), la $(Get-Date -Format 'dd.MM.yyyy HH:mm'):", $fingerprint, '', 'Se compara cu cea afisata de release.ps1 si cu cea din runbook inainte de "trust add".') -Encoding ASCII

# the hashes of what is on the medium (the script on the server checks them)
$lines = foreach ($name in (Get-ChildItem $destination -File | Where-Object { $_.Name -in @('recover-on-server.ps1', 'RUNBOOK_RECUPERARE_BLAZORSTOC.md', 'FINGERPRINT.txt') -or $_.Extension -in '.exe', '.bsu' } | Sort-Object Name)) {
    '{0}  {1}' -f (Get-FileHash $name.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $name.Name
}
Set-Content (Join-Path $destination 'SHA256SUMS.txt') -Value $lines -Encoding ASCII

Write-Output "Medium prepared in $destination"
Get-Content (Join-Path $destination 'SHA256SUMS.txt') | ForEach-Object { Write-Output "  $_" }
if ($installer) { Write-Output "SHA-256 of the installer (write it in the runbook): $((Get-FileHash $installer.FullName -Algorithm SHA256).Hash.ToLowerInvariant())" }
