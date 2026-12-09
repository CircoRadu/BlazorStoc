<#
.SYNOPSIS
  Makes the local HTTPS material for nginx in front of BlazorStoc: a local certificate authority (made once), the server certificate for the chosen name,
  the nginx configuration, the page of port 80 (certificate check + download) and the one-file installer for client PCs.
.DESCRIPTION
  Runs on Windows PowerShell 5.1+ (.NET Framework 4.7.2+), no OpenSSL needed. Nothing is installed or changed on this machine: everything is written under -OutDir.
    <OutDir>\ca\          the authority: rootCA.pfx + ca-password.txt (KEEP PRIVATE: whoever has them can make certificates your PCs trust). Reused on the next run,
                          so a new server certificate never needs the root to be installed again on the PCs.
    <OutDir>\nginx\conf\gestiune\server.pem, server.key, nginx.conf (copy into the nginx folder, see README.md)
    <OutDir>\nginx\html\gestiune\index.html, rootCA.cer, install-<name>.cmd (page of port 80 and the installer for client PCs)
  The server certificate is valid 800 days and names the DNS name and the IP; run the script again (same -Name) to renew it.
.EXAMPLE
  .\make-local-cert.ps1 -Name gestiune.esp-solutions.ro -Ip 192.168.100.126
  .\make-local-cert.ps1 -Name gestiune.esp-solutions.ro -Ip 192.168.100.126 -OutDir D:\nginx-local -AppPort 5087
  # evaluation phase: nginx of the live server in front of a development copy on another PC (the live application is not touched)
  .\make-local-cert.ps1 -Name gestiune.esp-solutions.ro -Ip 192.168.100.126 -AppHost 192.168.100.20 -AppPort 5087
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Name,
    [Parameter(Mandatory)][string]$Ip,
    [string]$OutDir = (Join-Path $PSScriptRoot 'out'),
    [string]$AppHost = '127.0.0.1',   # where nginx finds the application: 127.0.0.1 = same machine (live), or the IP of another PC (evaluation of a development copy)
    [int]$AppPort = 5087,
    [int]$ServerDays = 800
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Security
$Name = $Name.Trim().ToLowerInvariant()
if ($Name -notmatch '^[a-z0-9]([a-z0-9.-]*[a-z0-9])?$') { throw "The name '$Name' is not a valid DNS name." }
$ipAddress = $null
if (-not [System.Net.IPAddress]::TryParse($Ip, [ref]$ipAddress)) { throw "'$Ip' is not a valid IP address." }

function New-Folder($path) { if (-not (Test-Path $path)) { New-Item -ItemType Directory -Force $path | Out-Null } }
function Write-Text($path, $text) { [IO.File]::WriteAllText($path, $text, (New-Object Text.UTF8Encoding($false))) }
function To-Pem($label, [byte[]]$bytes) { "-----BEGIN $label-----`n" + ([Convert]::ToBase64String($bytes, 'InsertLineBreaks') -replace "`r`n", "`n") + "`n-----END $label-----`n" }

# --- DER encoding of an RSA private key (PKCS#1), because .NET Framework cannot export it ------------------------------------------------------------------------
function Der-Tlv([int]$tag, [byte[]]$content) {
    $list = New-Object 'System.Collections.Generic.List[byte]'
    $list.Add([byte]$tag)
    $len = $content.Length
    if ($len -lt 128) { $list.Add([byte]$len) }
    elseif ($len -lt 256) { $list.Add([byte]0x81); $list.Add([byte]$len) }
    else { $list.Add([byte]0x82); $list.Add([byte](($len -shr 8) -band 255)); $list.Add([byte]($len -band 255)) }
    $list.AddRange($content)
    return , $list.ToArray()   # the comma keeps the byte[] from being unrolled into single bytes
}
function Der-Int([byte[]]$value) {
    $start = 0
    while ($start -lt $value.Length - 1 -and $value[$start] -eq 0) { $start++ }
    $body = New-Object 'System.Collections.Generic.List[byte]'
    if ($value[$start] -ge 0x80) { $body.Add([byte]0) }
    for ($i = $start; $i -lt $value.Length; $i++) { $body.Add($value[$i]) }
    return , (Der-Tlv 2 $body.ToArray())
}
function Rsa-PrivateKeyPem($rsa) {
    $p = $rsa.ExportParameters($true)
    $inner = New-Object 'System.Collections.Generic.List[byte]'
    $inner.AddRange([byte[]](Der-Int ([byte[]]@(0))))
    foreach ($part in @($p.Modulus, $p.Exponent, $p.D, $p.P, $p.Q, $p.DP, $p.DQ, $p.InverseQ)) { $inner.AddRange([byte[]](Der-Int $part)) }
    return To-Pem 'RSA PRIVATE KEY' ([byte[]](Der-Tlv 0x30 $inner.ToArray()))
}

$caDir = Join-Path $OutDir 'ca'
$confDir = Join-Path $OutDir 'nginx\conf\gestiune'
$htmlDir = Join-Path $OutDir 'nginx\html\gestiune'
New-Folder $caDir; New-Folder $confDir; New-Folder $htmlDir

# --- The authority (made once) ---------------------------------------------------------------------------------------------------------------------------------
$caPfx = Join-Path $caDir 'rootCA.pfx'
$caPasswordFile = Join-Path $caDir 'ca-password.txt'
$flags = [Security.Cryptography.X509Certificates.X509KeyStorageFlags]::Exportable
if ((Test-Path $caPfx) -and (Test-Path $caPasswordFile)) {
    $caPassword = (Get-Content $caPasswordFile -Raw).Trim()
    $ca = New-Object Security.Cryptography.X509Certificates.X509Certificate2($caPfx, $caPassword, $flags)
    Write-Host "Authority reused: $($ca.Subject), valid until $($ca.NotAfter.ToString('dd.MM.yyyy'))"
} else {
    $caKey = [Security.Cryptography.RSA]::Create(3072)
    $caReq = New-Object Security.Cryptography.X509Certificates.CertificateRequest('CN=BlazorStoc local CA, O=ESP', $caKey, [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $caReq.CertificateExtensions.Add((New-Object Security.Cryptography.X509Certificates.X509BasicConstraintsExtension($true, $true, 0, $true)))
    $caReq.CertificateExtensions.Add((New-Object Security.Cryptography.X509Certificates.X509KeyUsageExtension(([Security.Cryptography.X509Certificates.X509KeyUsageFlags]::KeyCertSign -bor [Security.Cryptography.X509Certificates.X509KeyUsageFlags]::CrlSign), $true)))
    $caReq.CertificateExtensions.Add((New-Object Security.Cryptography.X509Certificates.X509SubjectKeyIdentifierExtension($caReq.PublicKey, $false)))
    $caCert = $caReq.CreateSelfSigned([DateTimeOffset]::UtcNow.AddDays(-1), [DateTimeOffset]::UtcNow.AddYears(15))
    $caPassword = [Convert]::ToBase64String((1..24 | ForEach-Object { Get-Random -Maximum 256 } | ForEach-Object { [byte]$_ }))
    [IO.File]::WriteAllBytes($caPfx, $caCert.Export([Security.Cryptography.X509Certificates.X509ContentType]::Pfx, $caPassword))
    Write-Text $caPasswordFile $caPassword
    $ca = New-Object Security.Cryptography.X509Certificates.X509Certificate2($caPfx, $caPassword, $flags)
    Write-Host "Authority made: $($ca.Subject), valid until $($ca.NotAfter.ToString('dd.MM.yyyy')). Install rootCA.cer on the PCs (the install-*.cmd made below does it)."
}
$caPem = To-Pem 'CERTIFICATE' $ca.RawData
Write-Text (Join-Path $htmlDir 'rootCA.cer') $caPem
Write-Text (Join-Path $caDir 'rootCA.pem') $caPem

# --- The server certificate --------------------------------------------------------------------------------------------------------------------------------------
$key = [Security.Cryptography.RSA]::Create(2048)
$req = New-Object Security.Cryptography.X509Certificates.CertificateRequest("CN=$Name", $key, [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1)
$req.CertificateExtensions.Add((New-Object Security.Cryptography.X509Certificates.X509BasicConstraintsExtension($false, $false, 0, $true)))
$req.CertificateExtensions.Add((New-Object Security.Cryptography.X509Certificates.X509KeyUsageExtension(([Security.Cryptography.X509Certificates.X509KeyUsageFlags]::DigitalSignature -bor [Security.Cryptography.X509Certificates.X509KeyUsageFlags]::KeyEncipherment), $true)))
$usages = New-Object Security.Cryptography.OidCollection
[void]$usages.Add((New-Object Security.Cryptography.Oid('1.3.6.1.5.5.7.3.1', 'Server Authentication')))
$req.CertificateExtensions.Add((New-Object Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension($usages, $false)))
$san = New-Object Security.Cryptography.X509Certificates.SubjectAlternativeNameBuilder
$san.AddDnsName($Name); $san.AddIpAddress($ipAddress)
$req.CertificateExtensions.Add($san.Build($false))
$req.CertificateExtensions.Add((New-Object Security.Cryptography.X509Certificates.X509SubjectKeyIdentifierExtension($req.PublicKey, $false)))
$serial = New-Object byte[] 16; (New-Object Security.Cryptography.RNGCryptoServiceProvider).GetBytes($serial); $serial[0] = $serial[0] -band 0x7F
$notBefore = [DateTimeOffset]::UtcNow.AddDays(-1)
$notAfter = [DateTimeOffset]::UtcNow.AddDays($ServerDays)
if ($notAfter -gt $ca.NotAfter) { $notAfter = $ca.NotAfter }
$leaf = $req.Create($ca, $notBefore, $notAfter, $serial)
Write-Text (Join-Path $confDir 'server.pem') (To-Pem 'CERTIFICATE' $leaf.RawData)
Write-Text (Join-Path $confDir 'server.key') (Rsa-PrivateKeyPem $key)
Write-Host "Server certificate for $Name / $Ip, valid until $($notAfter.ToString('dd.MM.yyyy')): $($leaf.Thumbprint)"

# --- nginx configuration ----------------------------------------------------------------------------------------------------------------------------------------
$conf = @"
# BlazorStoc behind nginx (generated by tools/nginx-local/make-local-cert.ps1). Paths are relative to the nginx folder.
worker_processes  1;
events { worker_connections  1024; }

http {
    include       mime.types;
    default_type  application/octet-stream;
    sendfile      on;
    server_tokens off;

    map `$http_upgrade `$connection_upgrade { default upgrade; '' close; }

    # Port 80: only the page that checks the certificate and gives the installer (nothing of the application is served here).
    server {
        listen 80;
        server_name $Name $Ip;
        root html/gestiune;
        location / { index index.html; try_files `$uri `$uri/ =404; }
    }

    # Port 443: the application.
    server {
        listen 443 ssl;
        server_name $Name;

        ssl_certificate      gestiune/server.pem;
        ssl_certificate_key  gestiune/server.key;
        ssl_protocols        TLSv1.2 TLSv1.3;
        ssl_session_cache    shared:SSL:5m;
        ssl_session_timeout  10m;

        client_max_body_size 1g;     # update packages (.bsu), backups and invoices are uploaded through the application

        # Answers the certificate check of the page of port 80 (the browser asks for it only to see whether it trusts this certificate).
        location = /__ping {
            add_header Access-Control-Allow-Origin * always;
            return 204;
        }

        location / {
            proxy_pass         http://${AppHost}:$AppPort;
            proxy_http_version 1.1;
            proxy_set_header   Host              `$host;
            proxy_set_header   X-Real-IP         `$remote_addr;
            proxy_set_header   X-Forwarded-For   `$remote_addr;
            proxy_set_header   X-Forwarded-Proto https;
            proxy_set_header   Upgrade           `$http_upgrade;     # WebSocket of Blazor Server
            proxy_set_header   Connection        `$connection_upgrade;
            proxy_read_timeout 3600s;
            proxy_send_timeout 3600s;
            proxy_buffering    off;
            proxy_request_buffering off;
        }
    }
}
"@
Write-Text (Join-Path $OutDir 'nginx\conf\nginx.conf') ($conf -replace "`r`n", "`n")

# --- page of port 80 ---------------------------------------------------------------------------------------------------------------------------------------------
$installName = "install-$($Name -replace '[^a-z0-9]+', '-').cmd"
$page = @"
<!DOCTYPE html>
<html lang="ro">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>BlazorStoc - acces securizat</title>
<style>
 body{font-family:Segoe UI,Arial,sans-serif;background:#eef3f1;color:#192d31;margin:0;padding:40px 16px}
 main{max-width:640px;margin:0 auto;background:#fff;border:1px solid #d7e0dd;border-radius:12px;padding:28px 32px}
 h1{font-size:22px;margin:0 0 12px} p,li{line-height:1.55} a.button{display:inline-block;background:#13796a;color:#fff;padding:10px 18px;border-radius:8px;text-decoration:none;margin:6px 8px 6px 0}
 .ok{color:#13796a;font-weight:600} .bad{color:#a33} code{background:#eef3f1;padding:1px 5px;border-radius:4px} [hidden]{display:none}
</style>
</head>
<body>
<main>
 <h1>BlazorStoc - acces securizat</h1>
 <p id="checking">Se verifica daca acest calculator are incredere in certificatul aplicatiei...</p>
 <div id="ok" hidden><p class="ok">Certificatul este instalat. Te redirectionam la aplicatie...</p><p><a class="button" href="https://$Name/">Deschide aplicatia</a></p></div>
 <div id="missing" hidden>
  <p class="bad">Acest calculator nu are inca incredere in certificatul aplicatiei sau nu cunoaste numele <code>$Name</code>.</p>
  <ol>
   <li>Descarca <a href="$installName">$installName</a> si ruleaza-l (dublu-clic; Windows cere confirmarea de administrator). Instaleaza certificatul si adauga numele serverului.</li>
   <li>Inchide si redeschide browserul, apoi intra din nou pe aceasta pagina.</li>
  </ol>
  <p><a class="button" href="$installName">Descarca scriptul de instalare</a><a class="button" href="rootCA.cer">Descarca doar certificatul</a></p>
  <p>Firefox isi are propriul magazin de certificate: Setari - Confidentialitate si securitate - Certificate - Vizualizare certificate - Autoritati - Import (alege <code>rootCA.cer</code>) si bifeaza increderea pentru site-uri.</p>
 </div>
</main>
<script>
 var url = 'https://$Name/__ping';
 function show(id){ document.getElementById('checking').hidden = true; document.getElementById(id).hidden = false; }
 fetch(url, { mode: 'no-cors', cache: 'no-store' }).then(function(){ show('ok'); setTimeout(function(){ location.href = 'https://$Name/'; }, 1500); }, function(){ show('missing'); });
</script>
</body>
</html>
"@
Write-Text (Join-Path $htmlDir 'index.html') $page

# --- one-file installer for client PCs (certificate + hosts line) ------------------------------------------------------------------------------------------------------
$base64Lines = ([Convert]::ToBase64String($ca.RawData, 'InsertLineBreaks') -split "`r?`n") | Where-Object { $_ }
$cmd = New-Object Text.StringBuilder
[void]$cmd.AppendLine('@echo off')
[void]$cmd.AppendLine('rem Installs the BlazorStoc local certificate authority and the name of the server on this PC (generated by make-local-cert.ps1).')
[void]$cmd.AppendLine('>nul 2>&1 net session || (powershell -NoProfile -Command "Start-Process -FilePath ''%~f0'' -Verb RunAs" & exit /b)')
[void]$cmd.AppendLine('set "CER=%TEMP%\blazorstoc-ca.cer"')
[void]$cmd.AppendLine('(')
[void]$cmd.AppendLine('echo -----BEGIN CERTIFICATE-----')
foreach ($line in $base64Lines) { [void]$cmd.AppendLine("echo $line") }
[void]$cmd.AppendLine('echo -----END CERTIFICATE-----')
[void]$cmd.AppendLine(') > "%CER%"')
[void]$cmd.AppendLine('certutil -addstore -f Root "%CER%" >nul && (echo Certificatul a fost instalat.) || (echo Instalarea certificatului a esuat. & pause & exit /b 1)')
[void]$cmd.AppendLine('del "%CER%" >nul 2>&1')
[void]$cmd.AppendLine("findstr /i /c:`"$Name`" `"%SystemRoot%\System32\drivers\etc\hosts`" >nul || (echo.>>`"%SystemRoot%\System32\drivers\etc\hosts`" & echo $Ip $Name>>`"%SystemRoot%\System32\drivers\etc\hosts`" & echo Numele $Name a fost adaugat in hosts.)")
[void]$cmd.AppendLine('echo.')
[void]$cmd.AppendLine("echo Gata. Inchide si redeschide browserul, apoi deschide https://$Name/")
[void]$cmd.AppendLine('pause')
[IO.File]::WriteAllText((Join-Path $htmlDir $installName), ($cmd.ToString() -replace "`r?`n", "`r`n"), [Text.Encoding]::ASCII)

Write-Host ""
Write-Host "Done. Output: $OutDir"
Write-Host "  nginx\conf\nginx.conf, nginx\conf\gestiune\server.pem + server.key   -> into the nginx folder (conf\)"
Write-Host "  nginx\html\gestiune\ (index.html, rootCA.cer, $installName)          -> into the nginx folder (html\)"
Write-Host "  ca\ (rootCA.pfx, ca-password.txt)                                      -> keep private, not on the web server"
