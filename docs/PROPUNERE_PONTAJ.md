# Propunere: modul Pontaj (simplu, fara proiecte si tichete)

Data: 29.11.2026. Stare: DOAR PROPUNERE, nimic implementat. Branch: `pontaj` (din `main`). Fisier scris fara diacritice (regula .md).

## 1. Cerinta

Modul de pontaj simplu. Un utilizator desemnat (operator pontaj) completeaza pontajul dupa foile primite de la angajati. Angajatii nu au acces in modul si nu sunt utilizatori ai aplicatiei: se iau dintr-un nomenclator de angajati propriu modulului. Modulul gestioneaza zile de recuperat, zile lucrate in plus (overtime, fara plata), un sold global pe angajat si generarea foilor de pontaj cu imprimare si export PDF.

## 2. Roluri si acces

- O permisiune noua "Operator pontaj" (modul `Pontaj`, inregistrat in `ModuleRegistry`, cu versiune in `module-versions.json`).
- Doar utilizatorii cu aceasta permisiune vad modulul. Administratorul il vede implicit.
- Angajatii pontati nu au cont si nu se leaga de utilizatorii aplicatiei.

## 3. Nomenclator angajati

- Ecran propriu in modul: adaugare, editare, dezactivare, stergere (numai daca angajatul nu are nicio inregistrare de pontaj).
- Campuri: nume, prenume, functie, norma pe zi (implicit 8 ore), data angajarii, data incetarii (optionala), observatii, activ/inactiv.
- Un angajat dezactivat sau cu data incetarii depasita dispare din grila lunilor urmatoare; istoricul ramane.
- Lista paginata (`Paged`/`AuditPager`), cu ordonare din antet si cautare dupa nume.

## 4. Pontaj zilnic

- Grila lunara: angajati pe randuri, zile pe coloane. Se afiseaza doar angajatii activi in luna aleasa.
- Tipul unei zile se alege din nomenclatorul de tipuri de zile (sectiunea 4.1), nu dintr-o lista fixa. Nomenclatorul vine precompletat cu tipurile uzuale din legislatia muncii (lista din 4.1), iar utilizatorul poate adauga tipuri proprii, le poate edita si sterge.
- Sambetele, duminicile si sarbatorile legale se precompleteaza din calendar; operatorul le poate modifica.
- Calendar de zile nelucratoare: sarbatori legale si zile libere ale firmei, editabil de operator.
- Operatorul poate completa o zi, o perioada de zile sau o zi pentru mai multi angajati deodata.

### 4.1 Nomenclator tipuri de zile

- Ecran propriu in modul (tab "Tipuri de zile"): adaugare, editare, dezactivare, stergere, ordonare prin sageti sus/jos (ordinea din liste si din grila).
- Campuri: denumire (unica), cod scurt (2-3 caractere, afisat in celula grilei si in foaie, de exemplu L, CO, CM), culoare (din paleta fixa de tokenuri, vizibila in grila), comportament pentru ore, activ/inactiv.
- Comportament pentru ore (alegere unica): "Ore lucrate" (se cere numar de ore, implicit norma angajatului; se aduna la total ore lucrate), "Zi intreaga fara ore lucrate" (ore 0, de exemplu concediu, medical, liber, sarbatoare) sau "Absenta" (ore 0, nejustificata). Comportamentul decide totalurile din foaie si din rapoarte; nu se scriu conditii pe denumire.
- **Precompletare cu tipurile uzuale** (create la prima pornire a modulului; cod scurt, comportament pentru ore):
  - Zi lucrata (L, ore lucrate);
  - Concediu de odihna (CO, zi fara ore);
  - Concediu medical (CM, zi fara ore);
  - Concediu fara plata (CFP, zi fara ore);
  - Concediu pentru evenimente familiale (CE: casatorie, nastere, deces; zi fara ore);
  - Concediu de maternitate / risc maternal (CMT, zi fara ore);
  - Concediu pentru ingrijirea copilului (CIC, zi fara ore);
  - Concediu paternal (CP, zi fara ore);
  - Concediu de studii / examene (CS, zi fara ore);
  - Zi libera platita, de exemplu donare de sange (ZLP, zi fara ore);
  - Invoire (I, zi fara ore);
  - Delegatie (D, ore lucrate);
  - Somaj tehnic (ST, zi fara ore);
  - Sarbatoare legala (SL, zi fara ore);
  - Repaus saptamanal / zi libera (ZL, zi fara ore);
  - Absenta nemotivata (A, absenta).
  Lista este un punct de pornire, nu un aviz juridic: utilizatorul o verifica si o ajusteaza. Orelor lucrate in plus si recuperarilor le sunt dedicate soldurile (sectiunea 5), nu tipuri de zi.
- **Adaugare, editare, stergere:** orice tip, si precompletat, si adaugat de utilizator, se poate edita (denumire, cod, culoare, comportament) si sterge. Un tip cu zile pontate nu se sterge, ci se dezactiveaza (dispare din alegere, istoricul ramane); schimbarea comportamentului pentru ore la un tip folosit cere confirmare, pentru ca modifica totalurile lunilor deja pontate.
- **Restabilire:** butonul "Adauga tipurile uzuale lipsa" readuce tipurile precompletate sterse, fara sa modifice sau sa dubleze pe cele existente (potrivire dupa cod).
- Un tip dezactivat nu se mai poate alege la pontare, dar zilele deja pontate cu el se afiseaza normal in grila si in foi.
- Sarbatorile si zilele libere din calendar (sectiunea 4) se leaga fiecare de un tip de zi (implicit "Sarbatoare legala" si "Liber"), folosit la precompletare.
- Foaia de pontaj are in totaluri o linie pe fiecare tip de zi folosit in luna.
- Zilele de recuperat si zilele lucrate in plus (sectiunea 5) raman in tabelul de solduri si nu sunt tipuri de zi; ele pot fi legate de o zi pontata, dar nu se pontează ca tip.
- Lista este paginata si ordonabila (cu exceptia ordonarii manuale prin sageti, care are prioritate), cu antet unitar.

## 5. Sold global: zile de recuperat si zile lucrate in plus

Un singur tabel de solduri, cu doua tipuri de inregistrari, ambele in zile si ore:

- **De recuperat:** zi sau perioada in care angajatul nu a lucrat si care se recupereaza. Fiecare zi este o inregistrare separata.
- **Lucrat in plus (overtime):** zi sau perioada in care angajatul a lucrat peste norma (sambata, duminica, sarbatoare sau peste program). Se compenseaza numai prin zile libere, fara plata.

Operatii ale operatorului, pe orice inregistrare:
- adaugare (zi sau perioada, cu ore si descriere optionala), editare, stergere;
- marcare ca "Recuperat" (pentru De recuperat) sau "Compensat" (pentru Lucrat in plus), cu una sau mai multe date, ore pe fiecare data si descriere optionala;
- redeschidere (revenire la starea initiala);
- legarea unei zile lucrate in plus de o zi de recuperat, care se inchid impreuna.

Unitatea este zi si ore: o zi intreaga inseamna norma angajatului (8 ore implicit), iar orice fractiune se noteaza in ore.

**Soldul este global, pe angajat, fara limita de timp:** se reporteaza de la o luna la alta si de la un an la altul. Sold net = ore lucrate in plus necompensate minus ore de recuperat nerecuperate. Plus = firma datoreaza timp liber; minus = angajatul are de recuperat. Soldul se afiseaza in lista de solduri si in foaia angajatului (zile si ore).

Lista de solduri: filtre dupa angajat, tip, stare si perioada; tabel paginat si ordonabil.

## 6. Foi de pontaj: generare, imprimare, export PDF

- Foaie de pontaj lunara pentru un angajat sau pentru toti angajatii deodata (selectie: unul, mai multi sau toti activi in luna).
- Continut: antet (firma, luna, angajat, functie, norma), tabelul zilelor (data, stare, ore), totaluri (ore lucrate, concediu, medical, liber, absent, recuperari, ore in plus), soldul global la sfarsitul lunii, loc pentru semnaturi.
- Pentru toti: o foaie pe angajat (pagina noua), in aceeasi imprimare sau in acelasi PDF.
- Actiuni: imprimare (dialog de imprimare al browserului, stil `@media print`) si export PDF descarcabil.
- Datele se afiseaza `dd.mm.yyyy`.

## 7. Model de date (migrari noi, numerotate de la urmatorul numar liber)

- `pontaj_angajati`: id, nume, prenume, functie, norma_ore (implicit 8), data_angajare, data_incetare, observatii, activ.
- `pontaj_tipuri_zi`: id, denumire (unica), cod, culoare, comportament_ore (ore_lucrate / zi_fara_ore / absenta), ordine, uzual (marcheaza tipurile din precompletare, doar informativ), activ.
- `pontaj_zile`: id, angajat_id, data, tip_zi_id, ore, observatii. Unic pe (angajat, data).
- `pontaj_solduri`: id, angajat_id, tip (de_recuperat / lucrat_in_plus), data_de, data_pana, ore, stare (deschis / inchis), descriere, legatura_id (optional, spre inregistrarea pereche).
- `pontaj_solduri_date`: id, sold_id, data, ore (datele recuperarii sau compensarii), descriere optionala.
- `pontaj_calendar`: id, data, denumire, tip_zi_id (tipul de zi aplicat la precompletare).

## 8. Audit (actiuni numite exact, in `AuditActions`, filtrul paginii Audit si `IsCreateOrEdit`)

Angajat adaugat / modificat / dezactivat / sters; Zi pontata; Perioada pontata; Zi de recuperat adaugata / modificata / stearsa; Zile lucrate in plus adaugate / modificate / sterse; Recuperare marcata; Compensare marcata; Recuperare redeschisa; Compensare redeschisa; Tip de zi adaugat / modificat / dezactivat / sters / reordonat / uzuale restabilite; Zi libera adaugata in calendar; Foaie de pontaj generata / exportata PDF. Detaliile contin valoarea veche si noua.

## 9. Interfata si reguli de proiect

- Intrare de meniu "Pontaj" (modul cu `NavItems()`), taburi: Pontaj lunar, Solduri, Angajati, Tipuri de zile, Calendar, Foi de pontaj.
- Operatii pe randurile tabelelor: numai iconite `row-icon` (edit, delete, check, undo etc.), fara butoane cu text pe aceleasi randuri.
- Fara casete de bifat: `ToggleSwitch` pentru activ/inactiv si selectii.
- Butoane `primary`/`refresh act-<tip>`; campuri alaturate aliniate; continut in card cu `catalog-body`.
- Tabele cu paginare si ordonare (`Paged`, `SortTh`).
- Topic `.help` minim pentru ferestrele noi (cerut de testul `-Group help`); descrierea completa si capturile se noteaza in `docs/HELP_DE_REGENERAT.md`.
- Teste tintite pe modul (3-5 cai critice): sold net, redeschidere, calcul foaie, filtrare angajati activi pe luna, audit. Pasi pentru utilizator in `Teste utilizator/`.

## 10. Etape propuse

1. Modul gol, permisiune, nomenclator angajati, nomenclator tipuri de zile (cu cele predefinite), calendar, migrari.
2. Grila lunara de pontaj.
3. Solduri: de recuperat, lucrat in plus, marcare, redeschidere, legare, sold global.
4. Foi de pontaj: generare, imprimare, export PDF (unul sau toti).
5. Audit complet, help minim, teste, pasi de testare utilizator.

## 11. Decizii luate (utilizator, 29.11.2026)

- Fara proiecte si tichete; pontaj simplu, completat de un operator desemnat dupa foile angajatilor.
- Angajatii sunt separati de utilizatorii aplicatiei, dintr-un nomenclator de angajati.
- Overtime in zile si ore, fara plata (doar compensare prin zile libere).
- Recuperarea si compensarea se masoara in zile si ore.
- Soldul (overtime si recuperari) este global, reportat fara limita.
- Nomenclatorul are functie si norma de 8 ore pe zi.
- Foi de pontaj cu imprimare si export PDF, pentru un angajat sau pentru toti.
- Tipurile de zile din pontaj sunt un nomenclator editabil (denumire, cod, culoare, comportament pentru ore), precompletat cu tipurile uzuale din legislatia muncii, cu adaugare de tipuri proprii, editare si stergere.

## 12. Implementare (29.11.2026, branch pontaj)

Implementat in `Modules/Pontaj` (modul `pontaj`, versiunea 1.0.0). Abateri fata de propunere, cu motivele:

- **Migrarea are numarul 102 (urmatoarea dupa 101, linia `claude/proiecte-obligatorii` 0.6.26). Verificata pe baza de test cu numarul 95 (continut identic).
- **Tipurile uzuale de zile se creeaza din aplicatie**, la prima citire a unei liste goale (si cu butonul "Adauga tipurile uzuale lipsa"), nu din migrare: contul migrator nu are drept de INSERT.
- **Sarbatorile legale se calculeaza in cod** (`PontajRules.LegalHolidays`: datele fixe plus Pastele ortodox si Rusaliile), nu dintr-un tabel de reguli. Doua sarbatori in aceeasi zi (in 2026, a doua zi de Rusalii cade pe 1 iunie) devin o singura zi cu ambele denumiri. Lista se verifica in fiecare an si nu este aviz juridic.
- **Zilele de recuperat si cele lucrate in plus** sunt in tabelul `pontaj_solduri` cu o inregistrare pe zi (perioada se desface in zile); datele recuperarii/compensarii sunt in `pontaj_solduri_date`. Legarea unei zile lucrate in plus de o zi de recuperat le inchide pe amandoua; redeschiderea uneia le redeschide pe amandoua.
- **Meniu:** sectiune "Pontaj" in `MainLayout` cu 8 copii (solduri si nomenclatoare sunt prefixate in eticheta, fara submeniuri imbricate). Rute: `/pontaj`, `/pontaj/solduri/de-recuperat`, `/pontaj/solduri/lucrat-in-plus`, `/pontaj/solduri/sold`, `/pontaj/foi`, `/pontaj/angajati`, `/pontaj/tipuri-zile`, `/pontaj/zile-nelucratoare`.
- **Foi de pontaj:** pagina cu imprimare (CSS `@media print`) si PDF prin `GET /api/pontaj/foi.pdf?an=&luna=&angajati=` (permisiunea `pontaj.export`, o pagina A4 pe angajat).
- **Permisiune:** `pontaj` cu view/add/edit/delete/export, fara valori implicite pentru tipul "Utilizator".

Verificat: teste tintite (grupurile `help`, `modules`, `moduleversions`: 336 verificari), migrarea 95 pe baza de test, fluxul complet in browser (angajati, tipuri, calendar, pontaj, solduri cu legare si redeschidere, foi si PDF), cu datele de test sterse dupa.
