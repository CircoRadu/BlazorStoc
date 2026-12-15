<#
.SYNOPSIS
  Moves the RO-eFactura files (invoices already downloaded from ANAF, the archive of listed messages, the last list and the download counters) from a development installation
  to the live one, in two steps: Export on the development PC, Import on the server. The ANAF sign-in (anaf-auth.json) is NEVER part of it: it is entered on the server.
.DESCRIPTION
  What travels (all under <DataRoot>\data\):
    efactura-zips\*.zip       the invoices downloaded (one ZIP per message id)
    efactura-archive.json     every message listed so far, the days covered, the time of the last listing
    efactura-last.json        the last list shown on the page and when it was read
    efactura-state.json       the download counters per message and day (the limit ANAF puts on the same message is kept)
  Import never overwrites: a ZIP that exists on the server is kept (reported when its content differs), and a JSON file that exists on the server is kept unless -ReplaceState is
  given; whatever the server had is first copied to <DataRoot>\data\efactura-backup-<time>\. After the sign-in on the server the next pickup checks the archive by the normal logic of
  the application (the CUI and the filter must be the same, otherwise the archive is simply started again; the ZIPs stay and are reused).
  Run Import while no pickup is running on the server. -WhatIf shows what would be done and changes nothing.
.EXAMPLE
  .\migrate-efactura-data.ps1 -Export -DataRoot C:\...\artifacts\dev-nginx-data -Package D:\efactura-migrare.zip
  .\migrate-efactura-data.ps1 -Import -DataRoot D:\BlazorStocData -Package D:\efactura-migrare.zip -WhatIf
  .\migrate-efactura-data.ps1 -Import -DataRoot D:\BlazorStocData -Package D:\efactura-migrare.zip
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [switch]$Export,
    [switch]$Import,
    [Parameter(Mandatory)][string]$DataRoot,   # the data root of the installation (the folder that contains data\)
    [Parameter(Mandatory)][string]$Package,    # the ZIP made by -Export / read by -Import
    [switch]$ReplaceState                      # Import: also replace efactura-archive/last/state that already exist on the server (the old ones are backed up)
)
$ErrorActionPreference = 'Stop'
if ($Export -eq $Import) { throw 'Give exactly one of -Export or -Import.' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$data = Join-Path $DataRoot 'data'
$jsonFiles = 'efactura-archive.json', 'efactura-last.json', 'efactura-state.json'
function Hash($path) { $stream = [IO.File]::OpenRead($path); try { ([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($stream)) -replace '-', '') } finally { $stream.Dispose() } }   # .NET, so -WhatIf does not reach it

if ($Export) {
    if (-not (Test-Path $data)) { throw "No data folder at $data." }
    $zipDir = Join-Path $data 'efactura-zips'
    $zips = @(if (Test-Path $zipDir) { Get-ChildItem $zipDir -Filter '*.zip' -File })
    $present = @($jsonFiles | Where-Object { Test-Path (Join-Path $data $_) })
    if ($zips.Count -eq 0 -and $present.Count -eq 0) { throw 'Nothing to export: no downloaded invoices and no archive files.' }
    if (Test-Path $Package) { throw "$Package exists: remove it or choose another name." }
    $work = Join-Path ([IO.Path]::GetTempPath()) ('efactura-export-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force (Join-Path $work 'efactura-zips') | Out-Null
    foreach ($z in $zips) { Copy-Item $z.FullName (Join-Path $work 'efactura-zips') }
    foreach ($f in $present) { Copy-Item (Join-Path $data $f) $work }
    $manifest = [ordered]@{ Made = (Get-Date).ToString('o'); Machine = $env:COMPUTERNAME; Zips = @($zips | ForEach-Object { [ordered]@{ Name = $_.Name; Sha256 = (Hash $_.FullName) } }); Files = @($present) }
    [IO.File]::WriteAllText((Join-Path $work 'manifest.json'), ($manifest | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding($false)))
    [IO.Compression.ZipFile]::CreateFromDirectory($work, $Package)
    Remove-Item $work -Recurse -Force
    Write-Host ("Export ready: $Package  (" + $zips.Count + ' invoices, files: ' + ($present -join ', ') + '). anaf-auth.json was not exported.')
    return
}

# ---- Import -------------------------------------------------------------------------------------------------------------------------------------------------------
if (-not (Test-Path $Package)) { throw "Package not found: $Package" }
$work = Join-Path ([IO.Path]::GetTempPath()) ('efactura-import-' + [guid]::NewGuid().ToString('N'))
[IO.Compression.ZipFile]::ExtractToDirectory($Package, $work)
try {
    $manifestPath = Join-Path $work 'manifest.json'
    if (-not (Test-Path $manifestPath)) { throw 'The package has no manifest.json: it was not made by -Export.' }
    $manifest = Get-Content $manifestPath -Raw | ConvertFrom-Json
    # The package is checked against its own manifest first: a damaged copy must not reach the server.
    foreach ($entry in @($manifest.Zips)) {
        $path = Join-Path $work (Join-Path 'efactura-zips' $entry.Name)
        if ($entry.Name -notmatch '^[0-9A-Za-z_-]+\.zip$') { throw "Unexpected file name in the package: $($entry.Name)" }
        if (-not (Test-Path $path)) { throw "Missing in the package: $($entry.Name)" }
        if ((Hash $path) -ne $entry.Sha256) { throw "Damaged in the package (hash differs): $($entry.Name)" }
    }
    if (-not (Test-Path $data)) { Write-Warning "No data folder at $data yet: it will be created."; }
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $backup = Join-Path $data "efactura-backup-$stamp"
    $zipTarget = Join-Path $data 'efactura-zips'
    $copied = 0; $same = 0; $different = @()
    foreach ($entry in @($manifest.Zips)) {
        $source = Join-Path $work (Join-Path 'efactura-zips' $entry.Name)
        $target = Join-Path $zipTarget $entry.Name
        if (Test-Path $target) { if ((Hash $target) -eq $entry.Sha256) { $same++ } else { $different += $entry.Name }; continue }
        if ($PSCmdlet.ShouldProcess($target, 'Copy invoice ZIP')) { New-Item -ItemType Directory -Force $zipTarget | Out-Null; Copy-Item $source $target }
        $copied++
    }
    $kept = @(); $written = @()
    foreach ($name in @($manifest.Files)) {
        $source = Join-Path $work $name
        $target = Join-Path $data $name
        if (Test-Path $target) {
            if (-not $ReplaceState) { $kept += $name; continue }
            if ($PSCmdlet.ShouldProcess($target, 'Back up and replace')) { New-Item -ItemType Directory -Force $backup | Out-Null; Copy-Item $target $backup }
        }
        if ($PSCmdlet.ShouldProcess($target, 'Write')) { New-Item -ItemType Directory -Force $data | Out-Null; Copy-Item $source $target -Force }
        $written += $name
    }
    Write-Host ("Invoices: $copied copied, $same already there and identical, " + $different.Count + ' kept on the server because their content differs.')
    if ($different.Count -gt 0) { Write-Warning ('Different content, server copy kept: ' + ($different -join ', ')) }
    Write-Host ('Files written: ' + $(if ($written.Count) { $written -join ', ' } else { 'none' }) + '; kept as on the server: ' + $(if ($kept.Count) { ($kept -join ', ') + ' (use -ReplaceState to replace)' } else { 'none' }))
    if ($WhatIfPreference) { Write-Host 'WhatIf: nothing was changed.' }
    else { Write-Host 'Done. Sign in to ANAF on the server (Setari -> ANAF); the next pickup checks the archive by the normal logic of the application.' }
}
finally { Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue -WhatIf:$false }
