# Propunere: Setari -> Dezvoltare -> "Chei de amprentare" (calculatoare de dezvoltare de incredere)

Data: 8 decembrie 2026. Stare: propunere, neimplementata.

## 1. Ce exista acum

- Fiecare calculator de build are o cheie de semnare (DPAPI, `%LOCALAPPDATA%\BlazorStoc-release`); `release.ps1` tipareste **amprenta** (SHA-256 al cheii publice, 64 hex).
- Serverul accepta un `.bsu` doar daca amprenta semnatarului este in `updater\trusted-keys.json` (fisier `TrustedKeys` din `tools/BlazorStoc.Updater`: amprenta, data, cine a adaugat, nota).
- Lista se modifica DOAR din consola de administrator (`BlazorStoc.Updater trust add|list|remove`) sau la installer (`--trust`, confirmare la prima instalare). **Decizie de proiect: din aplicatie nu se poate adauga o cheie** (`docs/PROPUNERE_ACTUALIZARE.md` sectiunea 7; `docs/OPERARE_ACTUALIZARE.md` sectiunea 7).
- Aplicatia poate CITI o copie a amprentelor (`trust\` = "anchor", scrisa de Updater la fiecare schimbare) ca sa-si verifice propria versiune (`AppIntegrity`) si arata in Setari -> Actualizare daca semnatarul unui pachet e cunoscut (`Signer`, `Trusted`).
- Setari -> Dezvoltare are acum sub-taburile Erori, Propuneri, Server de pachete (`Settings.razor`, `DevSubtabs`); vizibil doar pentru conturile Dezvoltator.

## 2. De ce nu se poate "pur si simplu" edita din aplicatie

Lista de chei este singura bariera intre "cineva care controleaza aplicatia web" si "cod rulat ca administrator/SYSTEM pe server" (Updater-ul instaleaza ce e semnat). Daca un cont Dezvoltator (sau o sesiune furata, sau o vulnerabilitate in aplicatie) poate adauga o amprenta, atacatorul isi adauga cheia, incarca un pachet semnat cu ea si preia serverul. Exact acest lant a fost inchis deliberat. Orice varianta trebuie sa pastreze ca **aplicatia singura nu poate acorda incredere**.

## 3. Variante

**A. Tab doar de citire + gestionare nume (fara risc).** Tabul arata lista din anchor (amprenta, nume calculator, data, nota, "semneaza versiunea curenta", "semneaza ultimul pachet incarcat"). Numele si notele calculatoarelor se tin in baza aplicatiei (cheie = amprenta). Adaugarea/scoaterea ramane in consola. Nu rezolva "introduc si modific cheile de aici" decat pentru nume.

**B. Cerere din aplicatie, confirmare pe server (recomandat, partea 1).** Din tab: "Adauga cheie" (amprenta + nume + nota) si "Scoate cheie" creeaza o **cerere in asteptare** (`updates\staged`, ca cererile de actualizare). Cererea nu produce niciun efect pana cand un administrator o confirma pe server: `BlazorStoc.Updater trust pending|approve <id>|reject <id>` (afiseaza amprenta completa si cine a cerut; se compara cu cea tiparita de `release.ps1`). Tabul arata starea (In asteptare / Aprobata / Respinsa / Expirata dupa 2 zile). Siguranta ramane la administratorul serverului; din aplicatie se pregateste totul.

**C. Adaugare fara consola, cu declaratie semnata de o cheie deja de incredere (recomandat, partea 2).** `tools\trust-key.ps1` pe un calculator de incredere produce un fisier `.bst` (amprenta noua + nume + data, semnat cu cheia lui). Din tab se incarca `.bst`; Updater-ul verifica semnatura cu o cheie deja din lista si adauga amprenta. Aplicatia nu poate falsifica semnatura, deci nu poate acorda incredere de una singura. Se potriveste cu rotatia cheii din plan (scenariul 6: cheia noua intra printr-un pas semnat cu cea veche). Prima cheie (lista goala) ramane la installer.

**D. Editare directa din aplicatie (nerecomandat).** Doar cu cont dezvoltator + reautentificare. Rupe regula de mai sus; daca totusi se doreste, minim: comutator `AllowTrustEditFromApp` setat doar din consola (implicit oprit), amanare 24 h inainte de activare, jurnal, imposibil de scos ultima cheie sau cea a versiunii in rulare.

## 4. Recomandarea

B + C, cu A ca baza:
1. **Lista** (citire din anchor) cu nume si note proprii ale calculatoarelor, plus indicatori: "semneaza versiunea in rulare", "folosita la ultimul pachet".
2. **Adauga cheie**: fie `.bst` semnat (C, efect imediat) fie cerere in asteptare (B, necesita aprobare pe server).
3. **Scoate cheie**: cerere (B); refuzata automat daca e ultima cheie sau cheia versiunii in rulare.
4. **Modifica**: doar numele/nota (metadate in baza, fara efect asupra increderii). Amprenta nu se modifica; se scoate si se adauga alta.
5. Fisierul nu iese din control: scrierea in `trusted-keys.json` o face tot Updater-ul (proces separat, drepturi de administrator), nu aplicatia.

## 5. Ce implica implementarea

- **Updater** (`tools/BlazorStoc.Updater`): cereri `trust-add` / `trust-remove` in `UpdateRequests`, comenzi `trust pending|approve|reject`, verificare `.bst` (semnatura, data, amprenta valida, nu e deja in lista), teste in `UpdateEngineChecks`.
- **Aplicatie**: modul propriu sau extensie `PackageServer`/`Update` (de ales); permisiune noua `setari-chei-dezvoltare.view/edit` (doar dezvoltatori), sub-tab nou "Chei de amprentare" in `DevSubtabs`; tabel paginat cu ordonare (`Paged`, `SortTh`), iconite pe rand, comutatoare, `AppDialog` pentru adaugare.
- **Date**: tabel `signing_key_labels` (amprenta, nume calculator, nota, creat/modificat) - migrare noua + `MigratedTables` (backup).
- **Jurnal** (actiuni distincte): "Cerere adaugare cheie de incredere", "Cerere scoatere cheie de incredere", "Incarcare declaratie de incredere", "Modificare nume cheie".
- **Unelte**: `tools\trust-key.ps1` (genereaza `.bst`), mentiune in `release.ps1`, `docs/OPERARE_ACTUALIZARE.md` sectiunea 7 actualizata (acum spune ca din aplicatie nu se poate).
- Versiune modul, help (`.help` + lista `HELP_DE_REGENERAT.md`), `Teste utilizator/`, test MariaDB + componente + Updater, verificare in browser.
- Efort estimat: 2-3 etape (Updater + date; tab-ul; documentatie si teste).

## 6. De hotarat

1. Varianta: B+C (recomandat), doar A, sau D?
2. Cine aproba o cerere B: doar administratorul serverului la consola (recomandat) sau si un administrator din aplicatie (mai slab)?
3. Se permite scoaterea unei chei din aplicatie (cerere) sau numai adaugarea?
4. Numele calculatoarelor: in baza aplicatiei (recomandat) sau in `trusted-keys.json` (Nota exista deja acolo)?

## 7. Amprentarea calculatoarelor direct din aplicatie (cerinta 08.12.2026: fara ps1 separat)

Scop: tot ce fac azi `release.ps1` (cheia calculatorului, amprenta) si `trust-key.ps1` (propus in sectiunea 5) se face din tabul "Chei de amprentare"; `trust-key.ps1` nu se mai creeaza. `release.ps1` ramane doar pentru construirea pachetului si foloseste aceeasi cheie.

**Baza tehnica.** `tools/BlazorStoc.Updater/SigningKeyStore.cs` (generare ECDsa, DPAPI pe utilizatorul curent, `%LOCALAPPDATA%\BlazorStoc-release`, amprenta SHA-256) se include si in aplicatie (`<Compile Include=... Link=...>`, fara a muta fisierul, cum fac deja proiectele Updater/Installer). Aplicatia si `release.ps1` folosesc astfel exact aceeasi cheie si acelasi folder.

**Fluxuri in tab (doar pe un calculator de dezvoltare):**
1. **Amprenteaza acest calculator.** Buton: daca nu exista cheie o genereaza (o singura data; inlocuirea cere cuvantul de confirmare, ca la `-NewKey`), apoi arata amprenta si numele calculatorului (nume masina, editabil). Cheia privata nu iese din DPAPI.
2. **Cerere de incredere.** Buton "Descarca cererea": fisier `.bsr` cu cheia publica, amprenta, nume si data, semnat cu cheia proprie (dovada ca detii cheia).
3. **Aproba un calculator.** Pe un calculator deja de incredere se incarca `.bsr`; aplicatia verifica semnatura, arata amprenta completa si numele pentru comparare, iar la confirmare semneaza declaratia `.bst` cu cheia locala (descarcata).
4. **Adauga pe server.** Pe serverul de productie se incarca `.bst` in acelasi tab; Updater-ul il verifica cu o cheie din lista (varianta C) si adauga amprenta. Fara `.bst` valid, doar cerere cu aprobare la consola (varianta B).
5. Export/import criptat al cheii (parola minim 12 caractere) pentru copie de siguranta, cu functiile existente `ExportEncrypted`/`ImportEncrypted`.

**Limite si masuri de siguranta:**
- Pasii 1-3 apar numai cand aplicatia ruleaza cu un cont Windows care detine cheia (instanta de dezvoltare); pe un server gestionat (instalare cu updater) sunt ascunse, ca serverul de productie sa nu poata semna nimic. Un test impune ascunderea.
- Aplicatia ruleaza uneori sub alt utilizator Windows sau cu `%LOCALAPPDATA%` virtualizat (MSIX): atunci nu vede cheia lui `release.ps1`. Tabul afiseaza calea folosita si avertizeaza daca difera de cea a lui `release.ps1`; `release.ps1` primeste optiunea de a citi aceeasi cale.
- Semnarea unei declaratii cere cont Dezvoltator + reintroducerea parolei contului, si se jurnalizeaza ("Amprentare calculator", "Generare cerere de incredere", "Aprobare calculator", "Incarcare declaratie de incredere").
- Generarea cheii nu acorda incredere nicaieri: increderea se da numai pe serverele care primesc `.bst` semnat sau aproba la consola.

**Etape:** (1) SigningKeyStore in aplicatie + pasii 1-2 + teste; (2) formatele `.bsr`/`.bst` si verificarea in Updater; (3) pasii 3-4, jurnal, documentatie (`OPERARE_ACTUALIZARE.md` sectiunea 7), help, teste utilizator.

## 8. Varianta: `.bst` generat pentru calculatorul tinta, preluat pe server doar de pe 127.0.0.1 (08.12.2026)

Acceptabila, cu conditiile de mai jos; loopback este un strat in plus, nu inlocuieste semnatura.

- **Generare:** pe un calculator deja de incredere (A) se introduce amprenta calculatorului tinta (B) (lipita sau din `.bsr`; Updater-ul stocheaza doar amprenta, cheia publica nu e necesara) si numele lui; aplicatia produce `.bst` semnat cu cheia lui A, cu: amprenta B, nume, data, **expirare scurta (ex. 48 h)**, **identificatorul instalarii serverului tinta** (legat de un singur server) si un **numar unic** (folosibil o data). Fara legare la server si expirare, un `.bst` interceptat ar putea fi reutilizat.
- **Preluare:** la server, `.bst` se accepta numai daca conexiunea TCP vine de pe loopback (`RemoteIpAddress` 127.0.0.1/::1), adica din browserul de pe serverul insusi (RDP/consola). Verificarea se face pe adresa conexiunii, NU pe antete: cu proxy invers local (Setari -> Proxy invers) toate cererile par 127.0.0.1, deci cererea este refuzata cand exista `X-Forwarded-For`/`Forwarded` sau cand aplicatia ruleaza in spatele proxy-ului configurat; pasul se face pe portul direct al aplicatiei.
- **Semnatura ramane obligatorie:** Updater-ul verifica `.bst` cu o cheie deja din lista, il leaga de instalare, il marcheaza folosit si jurnalizeaza. Loopback fara semnatura nu ar fi suficient: un cont Dezvoltator din aplicatie nu este administrator Windows, iar orice program local (sau o vulnerabilitate SSRF) poate contacta 127.0.0.1.
- **Efect:** nu mai sunt necesare consola de administrator si `.bsr`; rezolva scenariul "calculator nou de dezvoltare" fara nicio comanda. Prima cheie pe un server (lista goala) ramane la installer.
- **Cost:** verificarea loopback + respingerea antetelor de proxy, numar unic si identificator de instalare in format si in Updater, teste (cerere de pe alt IP, cu proxy, expirat, refolosit, alt server).

## 9. Mutarea aplicatiei pe alt server (08.12.2026)

- Lista de incredere (`updater\trusted-keys.json`) si identificatorul instalarii sunt ale **serverului** (folderul updater-ului), nu ale datelor: backup/restore-ul aplicatiei (baza + fisiere) NU le muta. Serverul nou porneste cu lista goala, ca la prima instalare (pasul 0: prima cheie la installer).
- Numele si notele calculatoarelor (tabelul din baza) se restaureaza odata cu baza, dar increderea nu. Tabul arata de aceea, pentru fiecare cheie, starea reala citita din anchor-ul serverului ("de incredere pe acest server": da/nu); dupa mutare toate apar "fara incredere" pana la reaprobare. Starea nu se deduce din baza.
- `.bst`-urile emise pentru serverul vechi nu functioneaza pe cel nou (legate de identificatorul instalarii, expirate); se emit altele. Identificatorul se genereaza de Updater la instalare si se tine in folderul updater-ului, niciodata in baza, ca restaurarea sa nu-l transfere.
- Ajutor la mutare: `BlazorStoc.Updater trust export <fisier>` pe serverul vechi (lista de amprente + nume + date, in clar, fara secrete) si `trust import <fisier>` / `--trust-list <fisier>` la installerul serverului nou; ambele la consola de administrator, deci nu slabesc regula "aplicatia nu acorda incredere". Alternativa: reaprobare cheie cu cheie prin `.bst`.
- Cheile de semnare nu depind de server: raman pe calculatoarele de dezvoltare (DPAPI, un utilizator, o masina). Daca se muta calculatorul de dezvoltare, cheia nu se muta singura: export/import criptat (pasul 5) sau cheie noua, cu amprenta noua de aprobat pe servere.
