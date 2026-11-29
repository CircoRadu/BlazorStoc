# Propunere: server de pachete (update, proposals, bugs) si preluarea lor din aplicatie

Data: 29.11.2026. Stare: DOAR PROPUNERE, nimic implementat. Branch: `server-pachete` (din `main`, 0.6.26). Fisier scris fara diacritice (regula .md).

## 1. Cerinta

Un server permanent (pornit la boot) care serveste pachetele `.bsu` si primeste pachetele de propuneri si de bug-uri create in aplicatii. Structura de pe server: director `BlazorStoc` cu subdirectoarele `update`, `proposals`, `bugs`.

- Fisierele `.bsu` noi se urca in `update`.
- Propunerile si bug-urile create in aplicatie ajung in `proposals` si `bugs`; la fiecare modificare salvata pachetul se innoieste pe server.
- Cand o propunere sau un bug este marcat implementat/rezolvat sau este sters manual din aplicatie, pachetul se sterge de pe server.
- Setari -> Dezvoltare: adresa si portul serverului; in Bugs si Propuneri tabele cu pachetele de pe server, cu posibilitate de preluare in baza de date.
- Setari -> Actualizare: verificare MANUALA a versiunilor noi de pe server; daca se alege o versiune, pachetul trece prin procedura existenta (actualizare cu anuntare sau imediata).

## 2. Ce exista deja (analiza)

- Serverul 8099 este un task programat `BlazorStocUpdateServer-8099` care porneste `python http.server` pe `artifacts\download`. Ruleaza sub contul utilizatorului, la logon (nu la boot) si este doar pentru citire: nu poate primi fisiere si nu poate sterge.
- Exportul ZIP exista pentru propuneri (`MariaProposalService`) si pentru bug-uri (`BugReports`): `propunere.json` / `raport.json`, `.txt` si imaginile.
- Panoul Actualizare (`UpdatePanel`) are fluxul: alegere `.bsu` -> `ApplicationUpdateService.UploadAndCheckAsync` (stocheaza in `updates\staged`, updater-ul verifica) -> raport -> `ConfirmAsync(immediate)`. Semnatura si lista de chei de incredere raman garantia ca un fisier modificat pe drum este respins.
- Starile inchise: propuneri `Implementata`/`Amanata`/`Respinsa`; bug-uri `Rezolvat`/`Respins`.

## 3. Serverul de pachete

Serviciu .NET mic (`tools/BlazorStoc.PackageServer`), un singur executabil, in locul lui python.

- Pornire la boot: task programat cu trigger la startup, rulat ca SYSTEM, repornire la eroare; regula de firewall prin `tools/firewall.ps1`. Inlocuieste task-ul `BlazorStocUpdateServer-8099` (acelasi port 8099).
- Radacina: `BlazorStoc\update`, `BlazorStoc\proposals`, `BlazorStoc\bugs`.
- API: `GET /<dir>/` (lista JSON: nume, marime, data, SHA-256, pentru `update` si campurile din fisierul `.json` de langa pachet), `GET /<dir>/<nume>`, `PUT /<dir>/<nume>`, `DELETE /<dir>/<nume>`.
- Acces: token partajat in antet. Tokenul de citire (aplicatiile descarca), tokenul de scriere pentru `proposals` si `bugs` (aplicatiile urca), tokenul de dezvoltator pentru `update` (urcare si stergere). HTTP in LAN/VPN; integritatea `.bsu` o da semnatura, iar ZIP-urile (pot contine capturi) sunt protejate doar de token si retea (HTTPS ramane o extindere ulterioara).
- Fara linkuri la radacina: linkul de descarcare este `http://<server>:8099/update/BlazorStoc-x.y.z.bsu`. `release.ps1` copiaza pachetul si fisierul `BlazorStoc-x.y.z.json` (versiune, SHA-256, marime, schema, note) in `update` si sterge versiunile mai vechi.

## 4. Setari -> Dezvoltare: conexiunea si pachetele bug / propunere

- Fila "Server de pachete": adresa, portul, tokenul, numele instalarii, "Testeaza conexiunea". Tokenul se pastreaza protejat ca ceilalti secreti ai aplicatiei.
- Numerotarea se ciocneste intre instalari (fiecare baza are `PROP-0001`), deci fisierele se numesc `<nume-instalare>_PROP-0001.zip` / `<nume-instalare>_BUG-0001.zip`.
- Trimitere: la creare si la fiecare salvare a unei propuneri sau a unui bug (stare, nota, imagini) pachetul ZIP se regenereaza cu exportul existent si inlocuieste pe cel de pe server. La stare `Implementata` / `Rezolvat` si la stergere manuala pachetul se sterge de pe server. `Respinsa` si `Amanata` raman pe server.
- Coada de trimitere in baza de date (`server_pachete_coada`: entitate, id, actiune trimite/sterge, incercari, ultima eroare): serverul poate fi oprit sau VPN-ul cazut, deci trimiterea nu se face in apelul de salvare; un serviciu de fundal reincearca cu pauze crescatoare. Butonul "Sincronizeaza acum" compara lista de pe server cu baza si corecteaza diferentele.
- Tabelele "Pachete pe server" din Bugs si Propuneri: nume, instalare, numar, marime, data, descarcare si **Preia in baza mea** (importa pachetul de la un client ca bug / propunere locala, cu numar nou, imaginile si notele; refuzat daca exista deja o inregistrare importata din acelasi pachet).

## 5. Setari -> Actualizare: verificare manuala si procedura existenta

- Sectiune noua "Pachete de pe server" cu butonul "Verifica pe server" (nimic automat, nici la deschiderea paginii).
- Tabel cu pachetele din `update`: versiune, marime, data, note si starea "mai noua" / "instalata" / "mai veche".
- "Descarca si verifica": fisierul se descarca pe disc cu progres, SHA-256 se compara cu cel din lista, apoi intra in `UploadAndCheckAsync` si in fluxul existent: raport, apoi "Actualizeaza cu notificare utilizatori" sau "Actualizeaza imediat". Nicio schimbare in updater, semnatura sau refuzul versiunii mai vechi.
- Daca serverul nu este configurat, sectiunea trimite la Setari -> Dezvoltare. Erori spuse explicit: server inaccesibil, token gresit, SHA diferit.
- Jurnal: "Pachet de actualizare descarcat de pe server" (nume, marime, SHA, adresa), apoi actiunile existente ale actualizarii.

## 6. Modul, permisiuni, jurnal

- Modul nou `server-pachete`, introdus in test view (vizibil doar dezvoltatorilor) pana la verificare.
- Permisiuni: conexiunea si pachetele bug/propunere doar dezvoltatori (ca tile-ul Dezvoltare); sectiunea din Actualizare foloseste `setari-actualizare.apply`.
- Actiuni de jurnal exacte: setari server modificate, pachet propunere / bug trimis, innoit, sters de pe server, preluat in baza, pachet de actualizare descarcat; erori de trimitere (dupa N incercari esuate) ca notificare.
- Migrarea 102 (setari + coada) pe aceasta linie. Pe linia `pontaj` numerele 102 si 103 sunt ocupate de Pontaj; la unirea liniilor migrarile Pontaj se renumeroteaza (103, 104) si se corecteaza ledger-ul bazei de dezvoltare. Pachetele din aceasta linie nu se instaleaza pe instante care au rulat versiunile 0.6.27-0.6.29 (cu Pontaj) pana la unirea liniilor.

## 7. Etape

1. Serverul de pachete (`tools/BlazorStoc.PackageServer`), instalare ca task la boot, `release.ps1` care copiaza in `update`, scoaterea task-ului python.
2. Setari server + testarea conexiunii + sectiunea din Actualizare (verificare manuala, descarcare, procedura existenta).
3. Trimiterea propunerilor si bug-urilor cu coada, ștergerea la implementat/rezolvat/sters, "Sincronizeaza acum".
4. Tabelele din Bugs si Propuneri cu descarcare si preluare in baza.
5. Teste (server, coada, sincronizare, descarcare cu SHA gresit), help minim, pasi pentru utilizator.

## 8. Decizii luate (utilizator, 29.11.2026)

- Numele fisierelor cu numele instalarii.
- Propunerile `Respinsa`/`Amanata` raman pe server.
- Pachetele de pe server se pot si prelua in baza de date (nu doar vizualiza).
- Fara linkuri la radacina; doar linkul din `update`.
- Verificarea de versiune noua este doar manuala, din Actualizare; la alegere pachetul intra in procedura existenta (cu anuntare sau imediata).
- Lucrul se face pe branch-ul `server-pachete` din `main`; Pontaj ramane pe branch-ul lui.

## 9. Decizie (utilizator, 29.11.2026)

- Setarile conexiunii (adresa, port, token, numele instalarii) stau in Setari -> Dezvoltare (fila "Server de pachete"). Sectiunea din Actualizare le citeste si trimite acolo cand serverul nu este configurat; pentru o instalare de client, contul de administrator se marcheaza ca dezvoltator ca sa le poata seta.

## 10. Implementare (29.11.2026, branch server-pachete)

Etapele 1-4 implementate in `Modules/PackageServer` (modul `server-pachete`, v1.0.0), `tools/BlazorStoc.PackageServer` si `tools/install-package-server.ps1`:

- **Server:** program separat (`/health`, lista, descarcare, `PUT`, `DELETE`, trei tokenuri Read / Write / Admin); `release.ps1` copiaza `.bsu` + `.json` in `<root>\update` cand folderul serverului exista.
- **Setari (Dezvoltare -> Server de pachete):** adresa, port, token (protejat), numele instalarii, trimitere automata, test conexiune, coada, "Sincronizeaza acum", "Urca toate propunerile / bug-urile". Permisiune noua `setari-server-pachete` (view / edit / run), doar pentru dezvoltatori.
- **Trimitere:** hook `IPackageSyncHook` in serviciile de propuneri si bug-uri (cautat la apel, nu la creare, ca sa nu apara dependenta circulara); pachetul se construieste in contextul utilizatorului si se pune in coada (`package_server_queue`, un singur rand per element, migrarea 102); worker cu pauza 30 s dublata pana la 1 h; reconciliere care scoate pachetele elementelor sterse sau implementate / rezolvate.
- **Iconita de urcare** pe fiecare propunere si bug; **tabelele "Pachete pe server"** cu descarcare (`/api/server-pachete/...`) si preluare (`Preia`).
- **Actualizare:** sectiune "Pachete de pe server" cu verificare manuala; pachetul se descarca, se verifica SHA-256 fata de lista serverului si intra in `UploadAndCheckAsync`.
- Verificat: 30 de verificari (`-Group packagesync`) cu serverul real in proces, plus rulare completa in browser (salvare setari, test conexiune, trimitere la creare, stergere la Implementata, urcare manuala, preluare cu refuzul duplicatului, descarcare) cu datele de test sterse dupa.
- Neverificat in browser: sectiunea din Actualizare (apare doar pe o instalare gestionata; verificata prin test cu un verificator simulat) si pornirea la boot a serverului (scriptul cere administrator si nu a fost rulat).
