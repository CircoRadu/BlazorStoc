# Plan de contingenta - verificarea de integritate (etapa 2/3) refuza sa porneasca aplicatia

Data: 2026-12-04. Stare: PROPUNERE, nimic implementat. Se aplica DOAR BlazorStoc
(C:\BlazorStoc, C:\ProgramData\BlazorStoc). ActivityApp si celelalte servicii nu sunt atinse.

## 1. Principii

1. Verificarea acopera doar codul instalat: C:\BlazorStoc\releases\<versiune>\app. Tot ce scrie
   aplicatia in rulare (data, assets, logs, state, baza MariaDB) este in afara manifestului.
2. O nepotrivire NU duce direct la "nu porneste". Raspunsul e in trepte (sectiunea 2).
3. Nu exista comutator "dezactiveaza verificarea" intr-un fisier modificabil: ar anula scopul.
   Iesirea de urgenta este reinstalarea unui pachet semnat (sectiunea 4).
4. Fiecare treapta scrie in jurnalul de audit o operatie cu nume exact si un mesaj clar:
   fisierul, hash-ul asteptat/gasit, actiunea luata.
5. Un update nu este niciodata aplicat in-place: extragere in folder temporar, verificare, apoi mutare.
6. Pastrati pe server cel putin: versiunea curenta, versiunea anterioara si pachetul semnat (.bsu)
   al ambelor.

## 2. Treptele de raspuns (automat)

| Treapta | Conditie | Actiune |
|---|---|---|
| 0 | Citire esuata temporar (fisier blocat de AV/backup) | reincearca de 3 ori cu pauza 2s/5s/10s; abia apoi trece la treapta 1 |
| 1 | Nepotrivire pe un set mic de fisiere | reparare din pachetul semnat local; reverificare |
| 2 | Repararea esueaza sau pachetul lipseste | trecere pe versiunea anterioara (releases\<n-1>), verificata la fel |
| 3 | Nicio versiune valida | MOD SIGUR: porneste doar o pagina de stare (citire), fara module, fara import, fara scrieri; alerta in jurnal |
| 4 | Nici pagina de stare nu poate porni | iese cu cod dedicat (nu 75); supervizorul asteapta cu backoff, nu reporneste in bucla |

Cod de iesire distinct pentru "integritate": supervizorul nu trebuie sa reporneasca in bucla rapida
(exit 75 = restart ramane doar pentru repornire ceruta).

## 3. Scenarii legitime si plan pentru fiecare

| # | Scenariu | Cum se manifesta | Raspuns automat | Prevenire | Recuperare manuala |
|---|---|---|---|---|---|
| 1 | Update intrerupt (cadere curent, proces oprit, disc plin) | folder release partial | extragere in temp, mutare atomica: releases\<n> nu exista partial; ramane versiunea veche activa | extragere atomica, verificare spatiu inainte | reia update-ul din aplicatie; sterge folderul temp ramas |
| 2 | Fisier trunchiat / 0 octeti dupa oprire brusca | un dll sau fisier din wwwroot nu se potriveste | treapta 1 (reparare din .bsu), apoi 2 | UPS/oprire normala; CHKDSK la nevoie | comanda de reparare (sectiunea 4, pct. A) |
| 3 | Disc cu sectoare defecte | nepotriviri repetate, aleatoare | trepte 1-2; alerta "repetat" daca se intampla de 3 ori in 24h | monitorizare SMART, backup offsite | muta pe alt disc, restaureaza |
| 4 | Antivirus (Defender) pune in carantina / sterge un dll | fisier lipsa sau modificat | treapta 0 (blocat) apoi 1 | adauga excludere Defender DOAR pentru folderul releases\ BlazorStoc (decizie a utilizatorului, fara a atinge alte setari) | restaureaza din carantina sau comanda de reparare; revizuieste detectia |
| 5 | Fisier scris legitim de aplicatie in folderul app (bug de design, ex. fisiere generate in wwwroot) | nepotrivire dupa fiecare pornire | inregistrat ca "fisier neacoperit"; nu blocheaza daca e pe lista de excluderi semnata in manifest | test in CI: ruleaza aplicatia pe un release proaspat si compara arborele inainte/dupa; lista de excluderi face parte din manifestul semnat | corecteaza release-ul, publica pachet nou semnat |
| 6 | Cheie de semnare rotita / expirata / necunoscuta pe server | pachet sau manifest cu cheie care nu e in lista de incredere | pastreaza versiunea curenta, refuza doar pachetul nou, mesaj clar "cheie necunoscuta" | rotatie in doua pasi: intai se adauga cheia noua in lista de incredere (printr-un pachet semnat cu cea veche), apoi se semneaza cu cea noua | adauga cheia prin instalatorul semnat; docs/OPERARE_ACTUALIZARE.md |
| 7 | Manifestul lipseste sau e corupt | verificare imposibila | treapta 2 (versiunea anterioara) | manifest scris ultimul, la final de extragere; copie in pachetul .bsu | comanda de reparare |
| 8 | Verificatorul nou are un bug (fals pozitiv general) | toate fisierele "nepotrivite" dupa un update | treapta 2: versiunea anterioara e verificata de verificatorul ei, nu de cel nou | publica doar dupa test pe copie a serverului; verificatorul nou trebuie sa treaca pe versiunea anterioara si pe cea curenta | reinstalare pachet anterior semnat |
| 9 | Hotfix copiat manual (un dll inlocuit direct pe server) | nepotrivire la dll-ul respectiv | repara la versiunea oficiala (pierde hotfix-ul) | procedura: orice schimbare se face printr-un pachet semnat nou, nu manual | creeaza pachet cu hotfix-ul |
| 10 | Release copiat/restaurat din backup sau de pe alt calculator cu conversie de sfarsit de linie (CRLF) sau fisiere modificate de git | hash-uri diferite pe fisiere text | repara din .bsu | hash pe octeti (nu pe text); fisierele din release nu trec prin git | restaureaza din .bsu, nu din copie |
| 11 | ACL schimbat (ex. rollback/aplicare harden-acl.ps1) | contul aplicatiei nu poate citi fisierele | eroarea de citire e raportata ca "acces refuzat" (diferit de "modificat"), fara reparare automata | harden-acl.ps1 nu atinge releases\; verificare post-aplicare | icacls /restore din backup ACL (C:\BlazorStoc\state\acl-backup\...) |
| 12 | Ceas de sistem gresit (daca semnatura sau pachetul au data de valabilitate) | semnatura "expirata" sau "din viitor" | verificarea integritatii nu depinde de timp; doar verificarea pachetelor noi | nu folosi expirari stricte pentru manifestul instalat | corecteaza ceasul |
| 13 | Actualizare .NET runtime (C:\Program Files\dotnet) | aplicatia nu porneste din alt motiv | nu intra in manifest (nu e in folderul app); eroarea de lansare e raportata separat | manifestul acopera doar folderul app | reinstaleaza runtime-ul cerut |
| 14 | Verificarea periodica din fundal vede ceva schimbat in timpul rularii | fisier modificat pe disc dupa pornire | NU opreste procesul in viata; alerta in jurnal + treapta 1 programata la urmatoarea repornire; daca modificarea e de la o sursa neautorizata, notificare administrator | ACL din etapa 1 deja interzic scrierea contului aplicatiei | investigheaza cine a scris (SACL, daca e activat) |
| 15 | Supervizorul reporneste in bucla dupa un refuz | multe porniri/minut | cod de iesire dedicat + backoff exponential (1m, 5m, 15m) | vezi sectiunea 2, treapta 4 | opreste taskul BlazorStocSupervisor-5087, repara, porneste |

## 4. Proceduri de urgenta (de implementat in updater, fara a atinge alte aplicatii)

A. Reparare: `dotnet C:\BlazorStoc\updater\BlazorStoc.Updater.dll repair --install-root C:\BlazorStoc`
   (comanda de implementat). Reextrage din pachetul semnat local doar fisierele nepotrivite,
   in temp, verifica, muta.
B. Revenire la versiunea anterioara: `... rollback --install-root C:\BlazorStoc` (de implementat),
   doar la o versiune care are manifest valid.
C. Reinstalare completa: instalatorul semnat (stadiul existent al proiectului) peste instalarea
   curenta; pastreaza data\, assets\, state\ si baza de date.
D. Datele nu se pierd in niciuna din proceduri (baza MariaDB, ProgramData\BlazorStoc).
E. ACL: `icacls C:\ProgramData /restore ...` doar din backup-ul salvat de harden-acl.ps1
   (comanda exacta e afisata de script la final).

## 5. Ce trebuie sa existe inainte de a activa blocarea

- [ ] Pagina de stare (modul sigur) functionala fara module si fara scrieri.
- [ ] Pastrare pe server a ultimelor doua versiuni si a pachetelor lor .bsu (altfel nu exista reparare).
- [ ] Comenzile `repair` si `rollback` in updater, testate.
- [ ] Extragere atomica in updater.
- [ ] Cod de iesire dedicat + backoff in supervizor.
- [ ] Interval de "doar avertizare" (verificare activa, fara blocare) de cel putin 2 saptamani, ca sa
      prinda scenariile 4, 5, 10, 14 inainte de a bloca.
- [ ] Alerta vizibila: eveniment in jurnalul de audit cu nume exact + banner pentru administrator.

## 6. Plan de testare (pe copie / instanta de test, niciodata pe productie)

Pentru fiecare scenariu din tabel: simuleaza (trunchiaza un dll, sterge manifestul, opreste
updaterul in timpul extragerii, schimba un octet, blocheaza un fisier cu alt proces, foloseste o
cheie necunoscuta, produce un fals pozitiv fortat) si verifica treapta asteptata, mesajul din
jurnal si ca datele raman intacte. Teste tintite per scenariu, nu toata suita.
