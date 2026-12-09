# Runbook: BlazorStoc nu porneste sau nu se mai poate actualiza (o pagina)

Doar BlazorStoc (folderul `C:\BlazorStoc`, `C:\ProgramData\BlazorStoc`, serviciile si task-urile lui). Nu atinge ActivityApp, firewall, Defender sau alte conturi. Rulezi ca administrator. Detalii: `docs/OPERARE_ACTUALIZARE.md`, plan: `docs/PLAN_CONTINGENTA_VERIFICARE_INTEGRITATE.md`.

## Completari (04.12.2026, de la Radu)
- Copie pe NAS: in folderul `Recuperare` din directorul de backup NAS (aceeasi cale ca la Setari -> Backup -> Backup NAS, plus `\Recuperare`). Se pregateste cu `tools\prepare-recovery-media.ps1 -Target <calea NAS>`.
- Copie tiparita: la administratorul firmei si la dezvoltator.
- Mediu extern: si NAS (folderul `Recuperare`), si stick USB. Ambele se fac cu `tools\prepare-recovery-media.ps1` (instalator complet + pachet + runbook + SHA256SUMS + amprenta + `recover-on-server.ps1`). Se refac la fiecare versiune noua, ca pe mediu sa fie mereu cea mai noua.
- Versiunea instalatorului: cea mai noua publicata (instalatorul contine pachetul si updaterul acelei versiuni; unul vechi ar face downgrade). Instalatorul complet se face cu `toolselease.ps1` fara `-PackageOnly`. Pana la prima rulare: de facut (acum exista doar pachetul .bsu 0.6.44).
- SHA-256 al instalatorului: nu se scrie de mana; `SHA256SUMS.txt` de pe mediu il contine, iar `recover-on-server.ps1` il verifica singur.
- Amprenta cheii de semnare (publica, a masinii de build actuale): 5de2344e386e97fc6104cfaa62a79544fcd5a6344fdb99d20d75e12662e1e5b7
- Copii ale cheii: doua fisiere criptate cu parola, facute cu `dotnet ...BlazorStoc.Updater.dll key-export --out <fisier>` (parola se tasteaza in consola, nu se scrie nicaieri; fisierul si parola se pastreaza separat, offline, in locuri diferite). Restaurare pe alt calculator: `key-import --in <fisier>`. De facut de Radu: copia 1 si copia 2 (locurile se noteaza aici).
- Cine are cheia: Radu (administrator). Cine poate rula recuperarea: Radu (administrator + dezvoltator); rezerva: Alex (administrator).

Tinuta in 3 locuri: acest fisier in `docs/`, o copie pe NAS (`Recuperare`), o copie tiparita. Pe langa ea, cheia de semnare in cel putin 2 copii offline si instalatorul complet pe un mediu extern (NAS/USB).

## 0. Ce vezi si ce inseamna
- Pagina "BlazorStoc este in mod sigur" (503): fisierele versiunii nu corespund manifestului semnat si nici versiunea anterioara nu a putut porni. Detalii: `C:\BlazorStoc\logs\supervisor-<data>.log` ("integrity:") si jurnalul de audit ("Integritate aplicatie: ...").
- Pana la 21.12.2026 o nepotrivire este doar avertizare: aplicatia porneste.
- Starea: `powershell -File C:\BlazorStoc\scripts\supervisor.ps1 -Action status -Port 5087` (stari: running, safe-mode, integrity-waiting, gave-up).

## Calea 1 - automata (nu faci nimic)
Supervizorul verifica la fiecare pornire, apoi: repara din pachetul semnat, revine la versiunea anterioara, sau porneste modul sigur; reverifica la 5 minute si iese singur din modul sigur cand fisierele corespund.

## Calea 2 - administrator, local, din pachetul semnat de pe server
```
dotnet C:\BlazorStoc\updater\BlazorStoc.Updater.dll verify-install --install-root C:\BlazorStoc
dotnet C:\BlazorStoc\updater\BlazorStoc.Updater.dll repair --install-root C:\BlazorStoc
dotnet C:\BlazorStoc\updater\BlazorStoc.Updater.dll fallback --install-root C:\BlazorStoc
```
- `verify-install`: 0 conform, 10 nepotrivire in perioada de proba, 20 nepotrivire, 30 fisier ilizibil (nu e modificare).
- `repair`: pune fisierele la loc din `C:\BlazorStoc\updates\applied\*.bsu` (21 = nu exista pachet semnat al versiunii).
- `fallback`: trece pe versiunea anterioara daca trece aceeasi verificare si are aceeasi schema de baza de date (22 = nu exista).
- Revenire la versiunea anterioara cu baza adusa la un backup: `--rollback --restore-db <pachet>` al installerului (cere contul de restaurare; vezi OPERARE_ACTUALIZARE.md).
- Dupa orice schimbare: `powershell -File C:\BlazorStoc\scripts\supervisor.ps1 -Action stop -Port 5087`, apoi `-Action start`.

## Calea 3 - administrator, extern: instalatorul complet
Cand si Calea 2 esueaza (pachete lipsa, updater stricat, lista de chei pierduta): copiezi de pe mediul extern `BlazorStoc-Actualizare-<versiune>.exe`, verifici `Get-FileHash -Algorithm SHA256` cu valoarea notata, il rulezi peste instalarea existenta. Nu foloseste nimic din instalarea defecta; pastreaza `data\`, imaginile, `state\` si baza de date. Cheia de incredere noua: `... BlazorStoc.Updater.dll trust add <amprenta> --note "motiv" --install-root C:\BlazorStoc` (amprenta o compari cu cea tiparita pe masina de build de `release.ps1`).

## Baza de date
Backup-ul bazei se restaureaza cu contul root al instantei MariaDB, independent de aplicatie (instanta `127.0.0.1:3307`, serviciul MariaDB al BlazorStoc). Jurnalul de audit este doar pentru adaugare (triggere `trg_audit_no_update` / `trg_audit_no_delete`, migrarea 112): o stergere voita se face doar cu contul de migrari, scotand triggerul si punandu-l la loc din `Assets\Migrations\112.sql`; nu pe productie fara decizie.

## Nu are nevoie de ceas si nu expira
Verificarea fisierelor instalate nu depinde de data sistemului si nu are expirare. Un ceas gresit afecteaza doar pachetele noi.

## Daca calculatorul de dezvoltare nu mai exista (reluare din git pe alt PC)
- Recuperarea serverelor deja instalate NU depinde de acel calculator: caile 1 si 2 folosesc pachetele si lista de incredere de pe server, calea 3 foloseste mediul extern.
- In git nu este cheia de semnare (e protejata DPAPI pe un singur utilizator Windows si sta in `%LOCALAPPDATA%\BlazorStoc-release`, in afara repository-ului, intentionat). Fara ea nu se pot publica pachete noi pe care serverele sa le accepte.
- Cu copia criptata a cheii: `key-import --in <fisier>` pe noul PC (aceeasi amprenta, serverele continua sa o accepte).
- Fara copie: `keygen` face o cheie noua si pe fiecare server un administrator o accepta o data cu `trust add <amprenta noua>` (comparata cu cea afisata de release.ps1) sau la prima instalare; cheia veche ramane in lista. Pachetele deja instalate raman valide.
- Instalatorul complet nu e in git (e in `artifacts\`); se reface cu `release.ps1` doar daca exista o cheie acceptata, de aceea cheia si mediul extern sunt cele doua lucruri de pastrat in afara calculatorului.
- Mediul de dezvoltare se reface dupa `docs/SETUP_DEZVOLTARE.md` (SDK .NET, MariaDB local); secretele de dezvoltare vin din git (`local-secrets/`), conform regulii proiectului.

## Neexersat inca (ramane de facut inainte de a bloca pornirea dupa 21.12.2026)
Cele 3 cai pe o copie pentru scenariile B1-B6 din plan; restaurarea unui backup real cu triggerele de audit; rotatia cheii in doi pasi; key-import pe alt calculator (cheia e legata de utilizatorul Windows: se exerseaza pe alt cont/PC); amprenta schemei si jurnalul binar (neimplementate).

## Tinerea la zi a mediului de recuperare
- Se refoloseste la un release care adauga o migrare sau schimba updaterul/verificatorul/supervizorul; instalatorul de pe mediu trebuie sa fie cel putin la schema bazei live. Un release doar de interfata nu cere refacerea.
- NAS: `tools\release.ps1 -RecoveryTarget <calea NAS>` (fara `-PackageOnly`) pune singur instalatorul si fisierele in folderul `Recuperare` dupa ce il face; un NAS inaccesibil da doar avertisment. Manual: `tools\prepare-recovery-media.ps1 -Target <calea NAS>`.
- Stick USB: manual, `tools\prepare-recovery-media.ps1 -Target E:\`, la schimbare de schema.
