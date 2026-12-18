<#
.SYNOPSIS
  Amprenteaza acest calculator de dezvoltare: face cheia de semnare (o singura data) si scrie cererea de incredere (.bsr).
.DESCRIPTION
  Pe un calculator nou de dezvoltare: fie din proiect (luat din GitHub), fie din kit-ul BlazorStoc-Amprentare-PC.zip (Updater-ul langa script, fara proiect; trebuie .NET 9 Runtime).
  Nu are nevoie de aplicatie pornita si nu cere drepturi de administrator.
  1. in proiect: construieste Updater-ul (Release); in kit: foloseste Updater-ul de langa script;
  2. daca acest calculator nu are cheie de semnare, o face (%LOCALAPPDATA%\BlazorStoc-release, protejata cu DPAPI pentru contul Windows curent); o cheie existenta nu se inlocuieste;
  3. afiseaza amprenta si scrie fisierul .bsr (cheia publica, semnata cu cheia acestui calculator).
  Apoi: du .bsr pe un calculator deja de incredere (Setari -> Dezvoltare -> Chei de amprentare -> Aprobare), iar declaratia .bst obtinuta se incarca pe server de pe 127.0.0.1.
  Daca nu ai niciun calculator de incredere: pe server, in consola de administrator, `BlazorStoc.Updater trust add <amprenta> --name <nume>`.
.EXAMPLE
  .\tools\amprentare-pc.ps1
  .\tools\amprentare-pc.ps1 -Name "Laptop Eva" -Out D:\transfer\laptop-eva.bsr
#>
[CmdletBinding()]
param(
    [string]$Name = $env:COMPUTERNAME,
    [string]$Out,
    [string]$KeyFolder
)
$ErrorActionPreference = 'Stop'
$local = Join-Path $PSScriptRoot 'BlazorStoc.Updater.dll'
if (Test-Path $local) {
    # varianta "kit": Updater-ul e langa script (zip-ul BlazorStoc-Amprentare-PC.zip), fara proiect si fara build; ai nevoie doar de .NET 9 Runtime
    $tool = $local
    $base = $PSScriptRoot
}
else {
    $repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
    $project = Join-Path $repo 'tools\BlazorStoc.Updater\BlazorStoc.Updater.csproj'
    $base = Join-Path $repo 'artifacts'
    Write-Host '== Updater (build)'
    dotnet build $project -c Release --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'Build-ul Updater-ului a esuat.' }
    $tool = Join-Path $repo 'tools\BlazorStoc.Updater\bin\Release\net10.0\BlazorStoc.Updater.dll'
}
if (-not $Out) { $Out = Join-Path $base ("{0}.bsr" -f (($Name -replace '[^\w\-]', '-').Trim('-'))) }
New-Item -ItemType Directory -Force (Split-Path -Parent $Out) | Out-Null
$keyArguments = @(); if ($KeyFolder) { $keyArguments = @('--key-dir', $KeyFolder) }

Write-Host '== Cheia de semnare a acestui calculator'
$existing = (& dotnet $tool fingerprint @keyArguments) 2>$null
if ($LASTEXITCODE -eq 0) { Write-Host "Exista deja. Amprenta: $existing" }
else {
    & dotnet $tool keygen @keyArguments
    if ($LASTEXITCODE -ne 0) { throw 'Cheia nu a putut fi facuta.' }
}

Write-Host '== Cererea de incredere (.bsr)'
& dotnet $tool request --out $Out --name $Name --overwrite @keyArguments
if ($LASTEXITCODE -ne 0) { throw 'Cererea nu a putut fi scrisa.' }
Write-Host ''
Write-Host "Fisierul: $Out"
Write-Host 'Pasul urmator: du fisierul pe un calculator deja de incredere si aproba-l acolo (Setari -> Dezvoltare -> Chei de amprentare -> Aprobare).'
