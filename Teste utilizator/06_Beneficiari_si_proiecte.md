# Beneficiari, proiecte si observatii (/beneficiari, /proiecte/{id})

Fluxul: Administrare -> Beneficiari (PF sau PJ cu preluare ANAF) -> pagina beneficiarului -> proiecte -> observatii, echipamente si fisiere. Iesirile din stoc spre beneficiar/proiect se aleg din combobox.

### 18.12.2026 - Fila Proiecte: doua tabele (PROP-0077)

**Ce s-a adaugat:** fila „Proiecte” a fisei beneficiarului are doua tabele numerotate: „Proiecte generice” (proiectele obligatorii din Nomenclator) si „Proiecte particulare” (definite manual, cu coloana „Obiectiv”, paginat).

**Ce face acum:**
1. „Proiecte generice” arata proiectele obligatorii (Reparatii sisteme existente, Service etc.), fara obiectiv, cu „Nr.”, „Data creare” si „Ultima modificare”.
2. „+ Adauga proiect” adauga proiectul in „Proiecte particulare”; numele apare „Proiect - Obiectiv” si exista si coloana „Obiectiv” (pentru un punct de lucru: „Punct de lucru: nume”).
3. Clic pe antetul „Data creare” sau „Ultima modificare”: ordonare crescatoare, descrescatoare, apoi ordinea initiala (fiecare tabel separat).
4. „Nr.” continua de la o pagina la alta (pagina 2 incepe la 11); cautarea cauta si dupa obiectiv.

### 18.12.2026 - Obiectivele beneficiarului (PROP-0074)

**Ce s-a adaugat:** fila „Obiective” pe fisa beneficiarului (lista cu adaugare/editare in popup si stergere) si campul „Obiectiv” (obligatoriu) in formularul de proiect, cu butonul „+ Obiectiv nou”. Un obiectiv are denumire obligatorie, adresa si coordonate GPS optionale; este separat de punctele de lucru. Migrarea 123.

**Ce face acum:**
1. Pe fisa unui beneficiar cu proiecte vechi, fila „Obiective” arata obiectivul „General” cu numarul proiectelor lui; proiectele vechi apar in fila „Proiecte” cu denumirea neschimbata (obiectivul „General” nu se afiseaza lipit de nume). Proiectele obligatorii (Nomenclator -> Proiecte obligatorii) nu primesc „General” si nu au obiectiv; se editeaza fara camp de obiectiv.
2. „+ Adauga obiectiv”: scrie o denumire (adresa si coordonatele, de ex. 46.804307, 23.6159, sunt optionale) si salveaza; acelasi nume la acelasi beneficiar este refuzat; coordonate gresite sunt refuzate.
3. „+ Adauga proiect”: butoanele „Obiectiv” / „Punct de lucru” aleg cu ce se leaga proiectul (exact una); pe „Punct de lucru” se alege dintre punctele existente ale beneficiarului (nu se pot crea de aici), numele apare „Proiect - Punct”, acelasi nume nu se repeta la acelasi punct, iar un punct cu proiecte nu se poate sterge. Fara obiectiv sau punct ales, salvarea este refuzata (fereastra de validare: „Selecteaza obiectivul proiectului”); lista de obiective NU contine „General”; „+ Obiectiv nou” deschide acelasi popup, iar obiectivul creat se selecteaza singur; proiectul apare in lista ca „Proiect - Obiectiv”, la fel in iesiri, rezervari, situatia proiectului, bon si export consum.
4. Pe pagina proiectului, „Editeaza” permite mutarea pe alt obiectiv sau pe un punct de lucru (jurnal: „Schimbare punct de lucru proiect”; rezumatul apare ca „Obiectiv: A -> B”; jurnalul inregistreaza „Schimbare obiectiv proiect”); un proiect nu poate fi mutat pe „General”, dar unul aflat deja pe „General” se poate edita acolo.
5. Un obiectiv cu proiecte nu se poate sterge (iconita dezactivata); unul fara proiecte se sterge si apare „Stergere obiectiv” in jurnal.
6. Daca redenumesti obiectivul „General”, el devine un obiectiv obisnuit si apare lipit de numele proiectelor lui.
7. Doua proiecte cu acelasi nume pot exista la obiective diferite ale aceluiasi beneficiar, dar nu la acelasi obiectiv.
8. La preluarea unei oferte intr-un proiect nou (Oferte -> Preluare, pasul 3) trebuie ales sau creat un obiectiv (fara „General”).

### 09.11.2026 - Registru beneficiari: Cautare simpla si Cautare extinsa

**Ce s-a adaugat:** sub campul de cautare din Beneficiari -> Registru beneficiari, un comutator intre „Căutare simplă” (implicit, oprit) si „Căutare extinsă”. Totul ramane in aceeasi pagina, fara file.

**Ce face acum:** Cautarea simpla gaseste dupa denumirea beneficiarului si dupa CUI. Cautarea extinsa face cautarea de pana acum: denumire, CUI, adresa si telefon. Placeholder-ul din camp se schimba dupa optiune; textul scris ramane la schimbarea optiunii.

Pasi:

1. Deschide Beneficiari: sub campul de cautare, comutatorul arata „Căutare simplă”; placeholder „Caută după denumire sau CUI…”.
2. Scrie o parte din denumire, apoi un CUI: ambele gasesc beneficiarul.
3. Scrie o strada sau un telefon al unui beneficiar: in cautarea simpla nu apare nimic.
4. Porneste comutatorul de sub camp („Căutare extinsă”): acelasi text gaseste acum beneficiarul dupa adresa/telefon.
5. Opreste din nou comutatorul („Căutare simplă”): revine la rezultatele dupa denumire/CUI. Nu se schimba pagina si nu exista file.

### 27.10.2026 - Cautarea coordonatelor dupa adresa scoasa; ramane doar introducerea manuala
**Ce s-a scos:** butonul „Caută coordonate după adresă” (Geoapify) din editorul punctului de lucru si sectiunea „Cautare adrese (Geoapify)” din Setari -> Harta -> Motor harta. Coordonatele se introduc manual (sau se trage pinul pe harta). Ramane butonul „Caută în Google Maps” (simplu link, fara cheie).


**Ce s-a adaugat:** in editorul punctului de lucru, cu „Coordonate” activ, butonul „Caută în Google Maps” langa „Caută coordonate după adresă”.

**Ce face acum:** deschide Google Maps intr-o fereastra separata, gol, fara adresa precompletata (fara cheie si fara apel din server). Copiezi coordonatele din Google Maps si le lipesti in campul „Latitudine, longitudine”. Puncte cu coordonate 0,0 (din Activity) sunt tratate ca fara coordonate (coloana GPS din registru, harta de mentenanta).

**Pasi:** 1) deschide un punct de lucru, activeaza Coordonate; 2) apasa „Caută în Google Maps” - se deschide Google Maps gol, in fereastra separata; 3) copiaza coordonatele, lipeste-le in camp, salveaza;


### 26.10.2026 - Registru beneficiari: coloana „Coordonate GPS”

**Ce s-a adaugat:** in Beneficiari -> Registru beneficiari, intre „Adresa” si „Telefon”, coloana „COORDONATE GPS” cu o iconita: bifa verde (Da: toate punctele de lucru au coordonate), liniuta galbena (Partial: unele au, altele nu) sau X rosu (Nu: niciunul). Titlul iconitei spune cate puncte au coordonate.

**Ce face acum:** bifa apare cand TOATE punctele de lucru ale beneficiarului (inclusiv cel principal) au coordonate; altfel X. Cu mausul peste iconita (si pentru cititoare de ecran) se vede cate puncte au coordonate, de exemplu „Nu: 1 din 2 puncte de lucru au coordonate”. Valorile se iau dintr-o singura interogare pentru tot registrul si se actualizeaza la sincronizarea automata de 15 secunde.

Pasi:

1. Deschide Beneficiari: coloana apare in tabel; un beneficiar nou, fara coordonate, are X rosu.
2. Pe fisa lui, in editorul punctului de lucru principal, porneste „Coordonate”, pune coordonate (sau cauta dupa adresa) si salveaza; revino in registru: bifa verde (daca are un singur punct).
3. Adauga un al doilea punct de lucru fara coordonate: in registru revine X, iar titlul iconitei spune „1 din 2”.

### 19.10.2026 - Observatiile proiectului ca modul

**Verificat de agent 19.10.2026** (pe instanta de test, baza de test; vezi `docs/TESTE_RAMASE.md`, „Modulul Observatii proiect”).

**Ce s-a adaugat:** observatiile unui proiect (note cu fisiere atasate) sunt acum modulul „Observatii proiect” (Setari -> Module).

**Ce face acum:** functioneaza ca inainte; daca modulul iese din functiune (erori repetate sau oprit din configurare), pe pagina proiectului dispar butonul „Adauga observatie” si lista, apare nota „Observatiile proiectului sunt indisponibile momentan”, pagina unei observatii spune „Modul indisponibil”, iar descarcarea unui fisier atasat da eroare 503. Proiectul, componentele si stergerea proiectului (care arhiveaza observatiile si fisierele) merg in continuare.

1. Deschide un proiect, apasa „+ Adauga observatie”, completeaza denumirea si salveaza; pe pagina observatiei adauga un PDF si descarca-l.
2. Editeaza observatia (motivarea generata se confirma), apoi sterge-o; pe proiect lista nu o mai arata.
3. In Setari -> Module („Observatii proiect”) starea este „functioneaza”.

### 19.10.2026 - Situatia proiectului si export consum ca modul

**Verificat de agent 19.10.2026** (pe instanta de test, baza de test; vezi `docs/TESTE_RAMASE.md`, „Verificare completa a modulelor”).

**Ce s-a adaugat:** situatia proiectului, echipamentele proiectului si exportul de consum sunt acum modulul „Situatia proiectului si export consum” (Setari -> Module).

**Ce face acum:** functioneaza ca inainte; daca modulul iese din functiune (erori repetate sau oprit din configurare), dispar meniul „Export consum”, tile-ul de pe pagina principala si randurile „Situatia proiectului”/„Echipamente” de pe pagina proiectului, paginile lor spun „Modul indisponibil”, iar restul aplicatiei (produse, proiecte, componente) merge.

1. Deschide un proiect cu oferta: randurile „Situatia proiectului” si „Echipamente” sunt acolo, situatia se deschide, Export PDF/CSV functioneaza.
2. Din meniul Stoc deschide „Export consum”, alege o perioada si apasa „Arata consumul”; exporta CSV.
3. In Setari -> Module („Situatia proiectului si export consum”) starea este „functioneaza”.

### 08.10.2026 - Termen pe proiect

**Ce s-a adaugat:** pe pagina „Situatia proiectului" campul „Termen proiect" cu butonul „Setează termenul" (migrarea 29, tabelul `project_deadlines`).

**Ce face acum:** termenul nu poate fi in trecut; se inlocuieste daca il schimbi; cu × se elimina. Cu un sablon de notificare activ pentru „Deficit la un proiect cu termen apropiat" (vezi 09), un proiect cu termen si cu lista de achizitie nevida primeste notificare cand termenul se apropie.

1. Deschide situatia unui proiect cu oferta, alege o data din viitor si apasa „Setează termenul".
2. Incearca o data din trecut: mesajul „Termenul nu poate fi înainte de data de azi.".
3. Schimba data, apoi elimina termenul cu ×. In Jurnal: „Setare termen proiect" / „Eliminare termen proiect", cu valoarea veche si noua.

**Detalii:**

- Termen: se seteaza pe pagina „Situatia proiectului", nu poate fi in trecut; fara el nu exista notificarea de deficit.
- Jurnal: „Setare termen proiect" si „Eliminare termen proiect"; tabela `project_deadlines` este inclusa in arhivare.
- Deficitul este lista de achizitie a situatiei proiectului (ce nu este acoperit de stoc).
- Cod: `Components/Shared/ProjectDeadlineField.razor`, `Services/MariaStockAlerts.cs`.

### 07.10.2026 - Rezervari pe proiect

**Ce s-a adaugat:** (1) **Rezervari**: pagina Situatia proiectului are coloana "Din care rezervat", butoanele "Rezerva cat se poate" (pe linie si pe componenta), formularul de rezervare manuala (produs, componenta, cantitate) si lista "Rezervarile proiectului" cu "Scade / elibereaza" (cantitate + motiv scurt). Rezervarea **nu schimba stocul**; scade **stocul liber** (stoc - rezervari, niciodata sub zero; la stoc negativ nu e nimic liber). (2) **La iesire nu se blocheaza nimic**: iesirea pentru proiect consuma intai rezervarea proiectului; restul se compara cu stocul liber, iar daca ar lua bucati rezervate de alte proiecte apare un avertisment cu proiectele care tin rezervari si alegerea: continua fara sa ating rezervarile, sau scade rezervarea unui proiect (cantitate + motiv), sau renunti; la Iesire multipla, avertismentele apar in rezumatul de dinainte de salvare, pe fiecare linie. (3) Pe pagina produsului apare "Rezervat: X buc. (proiecte) · stoc liber". (4) Dupa o **intrare** pe produs apar propunerile "Rezerva N buc. pentru proiectul X" (proiecte al caror necesar e acoperit de stocul liber, dar nerezervat), iar intrarea poate fi legata de o oferta (selectorul "Pentru oferta", cu propunere automata cand produsul e intr-o singura componenta); in Situatie apare coloana "Intrat pt. oferta". (5) La scoaterea unei componente, rezervarile ei se elibereaza automat.

**Ce face acum:** Poti rezerva bucati pentru un proiect fara sa schimbi stocul: scade stocul liber, iesirea proiectului o consuma prima, iesirea altui proiect care ar lua din ea avertizeaza (fara blocare) si lasa sa continui sau sa scazi o rezervare cu motiv.

1. Pe un produs cu stoc (de ex. 10 buc.) deschide Situatia unui proiect cu oferta si apasa "Rezerva cat se poate" pe linia produsului: "Din care rezervat" creste, stocul produsului ramane neschimbat, iar pe pagina produsului apare "Rezervat ... stoc liber".
2. Incearca o rezervare manuala mai mare decat stocul liber: e refuzata cu mesajul de maximum. "Scade / elibereaza" cere motiv.
3. Fa o iesire pentru proiectul care a rezervat: nu apare niciun avertisment, rezervarea scade cu cantitatea iesita.
4. Fa o iesire (alt beneficiar sau vanzare) care ia din bucatile rezervate de alt proiect: apare avertismentul cu proiectele; alege "Continua" (rezervarile raman) sau "Scade rezervarea" (alegi proiectul, cantitatea si motivul). Repeta cu Iesire multipla.
5. Scoate o componenta care are rezervari: rezervarile ei dispar. In Jurnal apar actiunile exacte (Rezervare stoc, Scadere rezervare, Eliberare rezervare, Rezervare consumata prin iesire, Scadere rezervare la iesire, Rezervare eliberata la scoaterea componentei).
6. La o intrare pe produs, daca un proiect are nevoie de produs si stocul liber il acopera, apare propunerea de rezervare; nimic nu se rezerva fara clic.
7. Nu sunt inca legate de rezervari: intrarile din preluarea facturii (task separat in TODO).

### 07.10.2026 - Iesiri legate de componente si regula de scoatere a componentei

**Ce s-a adaugat:** (1) o **iesire spre un beneficiar, cu proiect**, se leaga de o **componenta** a proiectului: automat daca produsul apare in oferta unei singure componente, "in afara ofertei" daca proiectul are oferte dar produsul nu apare in niciuna, iar daca apare in mai multe componente trebuie aleasa (selectorul "Componenta" din formularul de iesire si din Iesire multipla; se poate alege oricand alta componenta sau "In afara ofertei", de exemplu pentru un produs echivalent). (2) **Scoaterea unei componente** cu iesiri nelamurite este blocata: apare un dialog cu fiecare produs ramas la beneficiar si o actiune: **Retur in depozit** (se creeaza returul legat de iesire), **Ramas la beneficiar** (predat definitiv), **Mutat pe alta componenta** sau **Consumat**; fiecare actiune are propriul eveniment in Jurnal. (3) Situatia proiectului foloseste acum legatura cu componenta pentru "predat" si "in afara ofertei" pe componenta.

**Ce face acum:** Iesirile se leaga de componente, iar o componenta cu iesiri nelamurite nu se scoate pana nu alegi pe fiecare produs: retur in depozit, ramas la beneficiar, mutat pe alta componenta sau consumat.

1. Preia o oferta cu doua componente care au un produs comun (sau foloseste un proiect existent). Fa o iesire spre beneficiar + proiect pentru un produs aflat doar intr-o componenta: nu apare nicio intrebare, iar in Situatia proiectului "predat" creste pe acea componenta.
2. Fa o iesire pentru un produs care nu e in nicio oferta a proiectului: selectorul arata "Automat: in afara ofertei"; dupa salvare produsul apare la "In afara ofertei".
3. Fa o iesire pentru un produs aflat in mai multe componente fara sa alegi: salvarea e refuzata cu mesajul de alegere; alege componenta si salveaza.
4. Incearca sa scoti o componenta cu iesiri legate: apare tabelul cu produsele; scoaterea nu se face pana nu alegi o actiune pentru fiecare (la "Mutat" alegi si componenta tinta).
5. Alege "Retur in depozit": stocul produsului creste, apare intrarea de retur legata de iesire; "Ramas la beneficiar"/"Consumat" nu schimba stocul. In Jurnal (proiectul) apare cate un eveniment cu actiunea exacta.
6. O componenta fara iesiri se scoate ca pana acum (doar cu motiv).

### 07.10.2026 - Situatia proiectului pe componente

**Ce s-a adaugat:** pagina **Situatia proiectului** (`/proiecte/{id}/situatie`): pe fiecare componenta si linie din ultima revizie a ofertei, necesar / predat (iesiri minus retururi) / din stoc / deficit si stare (Acoperit, Partial, Lipsa, In afara stocului), produsele predate care nu sunt in oferta, **lista de achizitie** grupata pe ultimul furnizor al produsului, export PDF si CSV; in sectiunea Componente a proiectului, coloana "Predat X din Y". Preturile nu se iau in calcul.

**Ce face acum:** Vezi pe fiecare componenta ce necesita oferta, ce s-a predat (net de retururi), ce da stocul si ce lipseste, plus lista de achizitie pe furnizor si exporturile PDF/CSV, fara preturi.

Pagina `/proiecte/{id}/situatie` (link in pagina proiectului: "Situatia proiectului", si butonul din sectiunea Componente).

1. Alege un proiect cu o oferta preluata (`/oferte/preluare`) care are produse legate de catalog. Deschide "Situatia proiectului": apare un tabel pe componenta cu necesar, predat, din stoc, deficit si stare (Acoperit / Partial / Lipsa / In afara stocului pentru metri si ore).
2. Fa o iesire pentru acel proiect (un produs din oferta), apoi un retur partial: la Actualizeaza, "Predat" creste cu iesirea minus returul, iar antetul componentei arata "predat X din Y" (doar bucati).
3. Un produs cu stoc negativ se socoteste cu stoc zero. Un produs predat proiectului dar care nu e in oferta apare in "In afara ofertei" (la nivel de proiect, pana cand iesirile se leaga de componente).
4. "Lista de achizitie" grupeaza deficitul pe ultimul furnizor din care s-a facut intrarea produsului; fara intrare cunoscuta, la "Furnizor necunoscut".
5. Butoanele "Export PDF" si "Export CSV" dau aceleasi date (CSV se deschide in Excel cu separator ;). In sectiunea Componente a proiectului, coloana "Predat" arata "X din Y" sau "fara oferta".
6. Rezervarile nu exista inca (taskul urmator); preturile nu apar nicaieri.

### 07.10.2026 - Componente pe proiect

**Ce s-a adaugat:** un proiect are **componente** = tipuri de sisteme din Nomenclator (vezi 12_Nomenclator.md). Se aleg la crearea proiectului (comutatoare in formular) si se gestioneaza pe pagina proiectului, sectiunea **Componente** (`ProjectComponentsSection`): adaugare dintr-o lista cu tipurile active inca nefolosite, stare simpla (Ofertata / In executie / Predata / Inchisa), scoatere = arhivare cu motiv (nu stergere), reactivare, comutator „Arata si arhivate”. Tabel nou `project_components` (migrarea 23). Jurnal exact: „Adăugare componentă proiect”, „Modificare stare componentă proiect”, „Arhivare componentă proiect”, „Reactivare componentă proiect” (inregistrate la proiect). Oferta, necesarul, predatul si deficitul se completeaza in taskurile urmatoare (oferte).

**Ce face acum:** Un proiect are componente (tipuri de sisteme) cu stare Ofertata/In executie/Predata/Inchisa; scoaterea unei componente o arhiveaza cu motiv si se poate reactiva.

**Flux:** creezi proiectul si bifezi sistemele -> pe pagina proiectului adaugi/scoti sisteme pe parcurs -> schimbi starea pe masura ce avanseaza -> un sistem renuntat se scoate cu motiv (poate fi reactivat).

| Pas | Ce faci | Ce trebuie sa vezi | Rezultat |
|---|---|---|---|
| 1 | Pregatire: in Nomenclator exista cateva tipuri active (si unul inactiv) | - | |
| 2 | Beneficiar -> „Adaugă proiect” | In formular apare „Componente (sisteme)” cu cate un comutator pe tip activ (tipul inactiv lipseste) | |
| 3 | Bifeaza 2 sisteme si salveaza proiectul | Pe pagina proiectului sectiunea „Componente 2”, ambele „Ofertată” | |
| 4 | Creeaza un alt proiect fara nicio componenta | Sectiunea arata „Proiectul nu are componente” si lista de adaugare | |
| 5 | Adauga un sistem din lista „Adaugă un sistem” | Apare in tabel „Ofertată”, dispare din lista de adaugare; mesaj „Componenta a fost adăugată.” | |
| 6 | Schimba starea unei componente (Ofertată -> În executie -> Predată -> Închisă) | Mesaj „Starea a fost modificată.”; la reincarcarea paginii starea ramane | |
| 7 | „Scoate” o componenta: fara motiv, apoi cu motiv | Fara motiv: eroare in dialog; cu motiv: dispare din lista activa, mesaj „…scoasă (arhivată)” | |
| 8 | Comutatorul „Arată și arhivate” | Componenta apare estompata cu „arhivată: <motiv>”, fara selector de stare, cu buton „Reactivează” | |
| 9 | „Reactivează” | Revine in lista activa cu starea pe care o avea | |
| 10 | Tipul scos reapare in lista de adaugare? | Nu (e deja in proiect, arhivat); adaugarea lui direct este refuzata cu „reactivează-o” | |
| 11 | Dezactiveaza un tip in Nomenclator care e folosit de un proiect | Ramane pe proiect; nu mai apare la alegeri noi | |
| 12 | Doua taburi pe acelasi proiect: schimba starea in primul, apoi in al doilea pe aceeasi componenta | Al doilea primeste „Componenta a fost modificată între timp…” si se reincarca | |
| 13 | /jurnal | Cele 4 actiuni exacte apar cu proiectul, componenta, schimbarea (stare veche -> noua) si motivul la arhivare | |
| 14 | Stergerea unui proiect fara miscari | Se sterge cu tot cu componente (nu raman randuri orfane) | |
| 15 | Ecran ingust | Tabelul si dialogul de scoatere nu ies din pagina | |

Cunoscut: daca adaugarea componentelor alese la creare esueaza (de ex. tipul a fost dezactivat intre timp), proiectul se salveaza oricum si componentele se adauga ulterior din pagina proiectului.

### 06.10.2026 - Cheia CUI

**Ce s-a adaugat:** Cheia de unicitate a CUI-ului ignora prefixul RO si spatiile.

**Ce face acum:** Un CUI scris cu sau fara „RO" sau cu spatii este recunoscut ca duplicat.


| Pas | Ce faci | Ce trebuie sa vezi | Rezultat |
|---|---|---|---|
| 1 | Beneficiar nou cu CUI RO12345678; apoi 12345678 si "ro 12345678" | Mesaj de CUI duplicat | |
| 2 | Persoana fizica cu acelasi nume | Cheia "PF: nume" (doar persoana fizica) | |

### 07.10.2026 - Iesiri spre beneficiar

**Ce s-a adaugat:** Alegerea beneficiarului si a proiectului din combobox la iesire, cu referinta afisata in tabelul de miscari.

**Ce face acum:** La iesirea spre beneficiar alegi beneficiarul si proiectul din combobox, iar referinta (avizul) se vede in tabelul de miscari.


| Pas | Ce faci | Ce trebuie sa vezi | Rezultat |
|---|---|---|---|
| 1 | La iesire spre beneficiar alege beneficiarul si proiectul din combobox | Merge; referinta (aviz) se vede in tabelul de miscari | |
| 2 | Pagina proiectului / echipamente | Iesirile apar la proiect | |

### 09.10.2026 - Beneficiar: telefon scurt din ANAF

**Ce s-a adaugat:** Un telefon complet care se termina cu partea locala returnata de ANAF nu mai face datele „manuale"; insigna din formular spune ce difera de ANAF.

**Ce face acum:** La „Preia date din ANAF", numarul tau (+40254260681) fata de cel din ANAF (260681) nu mai e o diferenta; la salvare datele raman „Date preluate din ANAF".

| Pas | Ce faci | Ce trebuie sa vezi | Rezultat |
|---|---|---|---|
| 1 | Editeaza beneficiarul „SPITALUL GENERAL CAI FERATE SIMERIA", „Preia date din ANAF", salveaza | Fara intrebare pentru telefon; insigna „Date preluate din ANAF" | |
| 2 | Schimba o adresa si observa insigna | „Date introduse manual: difera de ANAF adresa" | |

## Fluxul de baza

1. Beneficiar PJ cu preluare ANAF -> salvare.
2. Proiect -> observatie -> fisier.
3. Stergere beneficiar/proiect cu motiv; cu miscari legate se refuza sau se arhiveaza.
4. Doua sesiuni pe aceeasi observatie: blocarea editarii.

### 08.10.2026 - Preluare din ANAF: CUI inexistent

**Ce s-a schimbat:** ANAF raspunde cu HTTP 404 (si corpul obisnuit `notFound`) cand CUI-ul nu exista; aplicatia citea asta ca „adresa serviciului este gresita”. Acum se afiseaza „CUI-ul nu este inregistrat in ANAF. Datele se pot introduce manual.”; un 404 fara corpul ANAF ramane eroare de adresa.

| Nr | Pas | Rezultat asteptat | Confirmat |
|---|---|---|---|
| 1 | Beneficiar nou/editare, persoana juridica, CUI inexistent (ex. RO10000002), „Preia date din ANAF” | Mesajul „CUI-ul nu este inregistrat in ANAF...”, fara mentiune despre adresa serviciului | |
| 2 | Acelasi lucru cu un CUI real | Datele firmei se completeaza | |

### 08.10.2026 - Preluare din ANAF: reguli pe camp si versiunile configuratiei

**Ce s-a schimbat:** (1) Setari -> Preluare date ANAF: coloana „Folosit in” arata ce face fiecare camp (Formular / Avertisment / Doar informativ); „Cand ANAF nu trimite campul” are doua variante (Pastreaza valoarea din formular / Opreste preluarea), „Cand ANAF da alta valoare” are trei (Cere confirmare / Pastreaza valoarea mea / Ia valoarea din ANAF). (2) La „Preia date din ANAF”: campul gol se completeaza, valoarea egala nu schimba nimic, restul dupa regula; „Cere confirmare” deschide dialogul „Date diferite in ANAF” cu alegere pe fiecare camp. Implicit: denumire, adresa, cod postal = confirmare; telefon = pastrez valoarea mea; nr. registrului si CAEN = valoarea din ANAF. La furnizor nou (din factura sau la prima salvare) denumirea din ANAF o inlocuieste pe cea citita/tastata. (3) Versiunile configuratiei: coloana „Creata prin”, slider „Activa” (activeaza o versiune veche) si iconita de stergere (nu pentru versiunea activa; cere motiv; jurnal „Stergere versiune configuratie ANAF” / „Activare versiune configuratie ANAF”).

| Nr | Pas | Rezultat asteptat | Confirmat |
|---|---|---|---|
| 3 | Setari -> Preluare date ANAF: priveste tabelul de mapari | Coloana „Folosit in”; denumirea campurilor folosite nu se poate schimba; la campurile „Doar informativ” politica de actualizare e inactiva | |
| 4 | Beneficiar existent cu adresa modificata manual: „Preia date din ANAF” | Dialogul „Date diferite in ANAF”: valoarea ta, cea din ANAF, slider pe fiecare camp; fara slider pornit, „Aplica alegerea” nu schimba nimic | |
| 5 | Acelasi lucru cu telefonul scris de mana | Telefonul ramane al tau; mesajul spune „S-au pastrat valorile tale pentru: Telefon” | |
| 6 | Setari -> ANAF -> Versiuni: porneste sliderul „Activa” la o versiune veche | Versiunea devine activa (apare o versiune noua cu „Revenire la versiunea #N”), editorul se incarca cu ea | |
| 7 | Sterge o versiune inactiva (iconita cos, motiv) | Dispare din lista; versiunea activa nu are iconita activa; jurnalul o consemneaza | |

## Modificari de testat - telefon optional (23.10.2026)

### 17.11.2026 - Tabul "Balanta Elcomtur" colorat dupa balanta, cu valoarea in insigna (BUG-0045)
**Ce s-a adaugat:** pe fisa beneficiarului, tabul "Balanta Elcomtur" arata balanta direct in insigna si este colorat dupa ea, si cand nu este tabul deschis.
**Ce face acum:** balanta pozitiva (plati restante) face tabul rosu, cu valoarea (de exemplu "1.234,50 RON") in insigna rosie; balanta zero sau negativa il face verde, cu valoarea in insigna verde. Daca modulul Elcomtur e oprit, nu ai dreptul la balante sau importul nu a avut client pentru beneficiar, tabul ramane simplu, fara culoare si fara insigna.
Pasi: Beneficiari -> un beneficiar cu balanta pozitiva (din Preluare date Elcomtur) -> tabul "Balanta Elcomtur" este rosu si arata suma, desi alt tab este deschis; un beneficiar cu balanta 0 -> tabul este verde cu "0,00 RON".

**Ce s-a adaugat:** campul „Numar de telefon” al beneficiarului nu mai este obligatoriu (ANAF nu il are intotdeauna; preluarea din ActivityApp creeaza beneficiari si fara telefon).
**Ce face acum:** formularul se salveaza cu telefonul gol; daca este completat, trebuie sa aiba 7-15 cifre (optional cu +).

| Nr | Pas | Rezultat asteptat | Rezultat |
|----|-----|-------------------|----------|
| 1 | Beneficiari -> Adauga, completeaza denumire, CUI, adresa, lasa telefonul gol, Salveaza | Se salveaza; in lista telefonul apare gol | |
| 2 | Pe un beneficiar scrie telefon „12” | Mesajul cere 7-15 cifre | |

## Modificari de testat - Beneficiari -> De verificat (23.10.2026, versiunea 0.5.11)

**Ce s-a adaugat:** deasupra registrului de beneficiari apare cardul „De verificat” (numai cat timp exista parteneri de verificat) cu beneficiarii preluati din ActivityApp care cer o verificare.
**Ce face acum:** pe fiecare rand: reincearca ANAF (iconita reinnoire), accepta beneficiarul (bifa), discard (cos, cu confirmare). Un beneficiar fara adresa in ActivityApp nu are inca fisa (numele nu este link) si nu poate fi acceptat. Necesita dreptul „beneficiari.edit”.

| Nr | Pas | Rezultat asteptat | Rezultat |
|----|-----|-------------------|----------|
| 1 | Deschide Beneficiari cand exista parteneri de verificat | Deasupra registrului apare „De verificat” cu motivul si numarul de tichete care asteapta | |
| 2 | Reincearca ANAF pe unul | Mesaj cu raspunsul ANAF; daca ANAF confirma, iese din lista si devine „Date ANAF: Da” | |
| 3 | Accepta si Discard pe alti doi | Ies din lista (discard cere confirmare) | |
| 4 | Foloseste un utilizator fara dreptul de editare beneficiari | Lista se vede, operatiile nu | |

## Modificari de testat - pagina beneficiarului, sectiuni colapsabile (24.10.2026)

**Ce s-a adaugat:** fiecare sectiune a paginii beneficiarului (Puncte de lucru, Consum net, Contracte de mentenanta, Interventii, Analize de risc, Proiecte) se poate plia/desfasura din antet; butonul „+ Adauga proiect” a trecut din antetul paginii in sectiunea Proiecte.
**Ce face acum:** clic pe antetul sectiunii (sageata din stanga) o pliaza sau o desfasoara; toate sunt desfasurate la intrare; butoanele din antet (adauga punct de lucru, contract, interventie, analiza, proiect) si filtrele raman functionale si nu pliaza sectiunea.

| Nr | Pas | Rezultat asteptat | Rezultat |
|----|-----|-------------------|----------|
| 1 | Deschide un beneficiar cu puncte de lucru, contracte, interventii, analize si proiecte | Toate sectiunile desfasurate, cu sageata in antet | OK - 5 sectiuni desfasurate cu sageata (Consum net apare doar cu date); testat pe beneficiarul Servicii Industriale SA, instanta locala 5090 (24.10.2026) |
| 2 | Plieaza si desfa fiecare sectiune | Continutul dispare/apare; numarul din antet ramane vizibil | OK - Puncte de lucru pliat/desfacut, celelalte neatinse (24.10.2026) |
| 3 | In antetul paginii: lipseste „+ Adauga proiect”; in sectiunea Proiecte apare in antet | Butonul deschide formularul de proiect | OK - Adauga proiect doar in antetul sectiunii Proiecte; deschide formularul Adauga proiect (24.10.2026) |
| 4 | Apasa „+ Adauga punct de lucru”, „+ Adauga contract” si altele din antete | Formularul se deschide fara sa plieze sectiunea | OK - Adauga proiect si Adauga contract deschid formularul, sectiunea ramane deschisa, butonul se dezactiveaza cat timp formularul e deschis (24.10.2026) |

## Modificari de testat - sectiuni pornite inchise (25.10.2026, versiunea 0.5.19)

**Ce s-a adaugat:** sectiunile pliabile ale paginii beneficiarului pornesc inchise.
**Ce face acum:** la intrarea pe pagina beneficiarului toate sectiunile (Puncte de lucru, Consum net, Contracte, Interventii, Analize de risc, Proiecte) sunt pliate; clic pe antet le desface. Consum net de pe pagina echipamentelor proiectului si lista Analize de risc raman desfasurate.

| Nr | Pas | Rezultat asteptat | Rezultat |
|----|-----|-------------------|----------|
| 1 | Deschide un beneficiar | Toate sectiunile pliate, cu numarul in antet | |
| 2 | Desfa o sectiune, apoi navigheaza in alta pagina si revino | Sectiunile sunt din nou pliate | |
| 3 | Deschide Analize de risc si echipamentele unui proiect | Sectiunile Analize de risc / Consum net sunt desfasurate | |

## Modificari de testat - interventiile din fisa beneficiarului (30.10.2026, versiunea 0.5.36)

**Ce s-a adaugat:** iconita de vizualizare pe fiecare interventie si alegerea felului (Mentenanta / La cerere) la editare. Fisierele atasate la puncte de lucru, contracte, interventii si analize de risc se pot previzualiza, redenumi si sterge cu confirmare simpla.
**Ce face acum:** ochiul deschide un popup cu datele interventiei si, daca provine din ActivityApp, cu tichetul; la editare, o interventie care nu a mutat scadenta isi poate schimba felul (jurnal: "Schimbare fel interventie").

| Nr | Pas | Rezultat asteptat | Rezultat |
|----|-----|-------------------|----------|
| 1 | Fisa beneficiar -> Interventii -> ochi pe un rand | Popup cu datele interventiei (si tichetul, daca exista) | |
| 2 | Creion pe o interventie la cerere, alege "Mentenanta", salveaza | Devine mentenanta fara contract; scadenta punctului neschimbata | |
| 3 | Creion pe o mentenanta care a mutat scadenta | Felul nu se poate schimba (mesaj in editor) | |
| 4 | Jurnal activitate | Apare "Schimbare fel interventie" cu valoarea veche si noua | |

## Modificari de testat - adaugarea in popup (04.11.2026)

**Ce s-a adaugat:** adaugarea unui beneficiar se face intr-un popup peste pagina; editarea ramane in pagina.
**Ce face acum:** butonul de adaugare deschide popup-ul; salvarea si inchiderea functioneaza ca inainte.

| Nr | Pas | Rezultat asteptat | Rezultat |
|----|-----|-------------------|----------|
| 1 | Apasa "Adauga beneficiar" | Se deschide popup-ul cu formularul | |
| 2 | Scrie ceva si apasa "Inchide" | Intrebarea "Parasesti editarea?" | |
| 3 | Salveaza | beneficiar apare in lista | |
| 4 | Creion pe un rand existent | Editarea se deschide in pagina (nu in popup) | |

## Modificari de testat - puncte de lucru arondate (11.11.2026)

**Ce s-a adaugat:** un punct de lucru poate avea puncte de lucru arondate (de exemplu o scoala cu cladirea de invatamant primar si gradinita), fiecare cu nume si cel putin adresa sau coordonate GPS; telefon si persoana de contact sunt optionale. Cautarea extinsa a beneficiarilor le cauta. Beneficiarii preluati din ActivityApp au nota "Preluat din ActivityApp".
**Ce face acum:** in tabelul punctelor de lucru, coloana "Arondate" deschide fereastra listei; adaugarea si editarea se fac in popup, cu iconite + pentru Coordonate GPS, Adresa, Telefon, Persoana de contact.

| Nr | Pas | Rezultat asteptat | Rezultat |
|----|-----|-------------------|----------|
| 1 | Fisa beneficiar -> Puncte de lucru -> "+ Arondate" pe un punct -> "+ Adauga punct arondat" | Popup cu nume si 4 iconite + (GPS, Adresa, Telefon, Persoana de contact) | |
| 2 | Scrie doar numele si salveaza | Refuz: "Completeaza cel putin adresa sau coordonatele GPS" | |
| 3 | Adauga Adresa, apasa Aplica | Adresa apare cu iconite de editare si stergere; stergerea ei e dezactivata (e singura locatie) | |
| 4 | Adauga si Coordonate GPS (de ex. 45.7489, 21.2087), Aplica | Pin pe harta din popup; acum adresa se poate sterge, apoi GPS-ul ramane blocat | |
| 5 | Adauga Telefon "abc" | Mesaj: numarul trebuie sa aiba 7-15 cifre; cu 0744123456 se accepta | |
| 6 | Salveaza; adauga alt punct cu acelasi nume | Refuz: exista deja un punct arondat cu acest nume | |
| 7 | Editeaza un punct arondat din lista, modifica o informatie, salveaza | Lista se actualizeaza; Jurnal: "Modificare punct arondat" | |
| 8 | Sterge un punct arondat din lista | Dispare dintr-un pas; Jurnal: Stergere (Puncte arondate) | |
| 9 | Beneficiari -> Cautare extinsa -> scrie numele unui punct arondat | Beneficiarul apare cu nota "punct arondat: X (la Y)"; in cautarea simpla nu apare | |
| 10 | Stergerea unui punct de lucru sau a unui beneficiar care are puncte arondate | Se sterg (arhivate) odata cu el | |
| 11 | Beneficiar preluat din ActivityApp (lista si fisa) | Nota "Preluat din ActivityApp"; cele doar legate: "Legat cu ActivityApp" | |

## Modificari de testat - antete unitare si ordonare (11.11.2026, BUG-0018)



**Ce s-a adaugat:** acelasi font la antetul tuturor tabelelor; clic pe antetul unei coloane ordoneaza lista (crescator, descrescator, ordinea initiala).

**Ce face acum:** ordonarea si numarul de randuri pe pagina se pastreaza cat ramane deschis tabul browserului.



| Pas | Ce faci | Ce trebuie sa vezi | OK |

|---|---|---|---|

| 1 | Beneficiari -> clic pe BENEFICIAR de doua ori | Lista in ordine descrescatoare, sageata in jos | |

| 2 | Treci in alta pagina si revino la Beneficiari | Aceeasi ordonare si acelasi numar de randuri pe pagina | |

| 3 | Inchide tabul si redeschide aplicatia | Ordonarea nu s-a pastrat (valorile initiale) | |

| 4 | Notificari (active), Utilizatori, Balante restante: compara antetele | Acelasi font si aceeasi culoare peste tot | |

## Modificari de testat - punctele arondate in descrierea punctului de lucru (12.11.2026, PROP-0022)

**Ce s-a adaugat:** in fisa beneficiarului, coloana Descriere a unui punct de lucru arata si punctele arondate lui.

**Ce face acum:** sub descriere apare cate o linie "Arondat: nume" pentru fiecare punct arondat (si in tooltip).

| Pas | Ce faci | Ce trebuie sa vezi | OK |
|---|---|---|---|
| 1 | Deschide un beneficiar cu un punct de lucru care are puncte arondate | In coloana Descriere, cate o linie "Arondat: nume" pentru fiecare | |
| 2 | Adauga sau sterge un punct arondat | Liniile se actualizeaza | |

## Modificari de testat - bonuri de consum (18.11.2026, versiunea 0.6.1)

**Ce s-a adaugat:** iconita "Genereaza bon de consum" pe fiecare proiect al unui beneficiar; sectiunea pliabila "Bonuri de consum" in beneficiar; pagina Administrare -> Bonuri de consum. Bonul nu se mai genereaza automat la iesiri.
**Ce face acum:** bonul se genereaza doar la apasare, cu echipamentele predate proiectului pana atunci (data fiecarei miscari in tabel), legat de beneficiar si de proiect. Bonurile nu se editeaza: se vad, se descarca, se tiparesc, se sterg.
1. Beneficiar -> Proiecte: apasa iconita de bon a unui proiect cu echipamente predate; "Genereaza bonul": apare in sectiunea "Bonuri de consum" a beneficiarului.
2. Genereaza al doilea bon pentru acelasi proiect: alege "Pastreaza-le ca inactive", apoi inca unul cu "Sterge-le": raman doar bonul nou.
3. Pe un bon: vezi (PDF), descarca, tipareste, sterge (cu confirmare).
4. Administrare -> Bonuri de consum: cautare dupa text, alegere beneficiar/proiect; Jurnal: actiunile "Generare/Dezactivare/Stergere bon de consum".
5. Dupa actualizare: numarul primului bon este 1.
6. Iconita de bon apare doar pe proiectele cu echipamente predate; un proiect cu o iesire de 10 bucati si un retur de 2 da un bon cu 8 (net), iar un proiect fara echipamente nu are iconita.
7. Bonul de consum are un rand pe produs, cu cantitatea neta (iesiri minus retururi) si data ultimei iesiri; un retur de 2 dintr-o iesire de 10 da 8 pe bon.

## Modificari de testat - Generare bon de consum, wizard (20.11.2026, PROP-0045)

**Ce s-a adaugat:** Produse -> "Genereaza bon de consum" (pagina /consum/bon): wizard cu pasii Beneficiar, Proiecte, Tipul bonurilor (doar la mai multe proiecte). Fisierele PDF ale bonurilor se numesc peste tot "nr beneficiar proiect generat data ora".
**Ce face acum:** pentru un proiect se genereaza bonul si se arata intr-o fereastra cu Descarca, Tipareste, Inchide. Pentru mai multe proiecte: bonuri separate (taburi pe proiect, Descarca toate in folder sau ZIP, Tipareste toate) sau un bon total cu sectiune pe proiect si total pe produs. Fiecare proiect primeste bon numerotat in Administrare -> Bonuri de consum; proiectele returnate integral apar dezactivate.
1. Alege un beneficiar cu un singur proiect cu echipamente -> Inainte -> bifeaza proiectul -> Genereaza bon de consum: apare PDF-ul; Descarca bonul salveaza un fisier cu numele "nr beneficiar proiect generat data ora.pdf".
2. Beneficiar cu doua proiecte: bifeaza ambele -> Inainte -> Bon separat -> Genereaza bonuri: doua taburi; Descarca toate bonurile (Chrome/Edge: alegi un folder; alt browser sau http in retea: se descarca un ZIP); Tipareste toate bonurile deschide o singura tiparire.
3. Acelasi beneficiar, Un singur bon total: un singur PDF cu ambele proiecte si totalul pe produs; numele fisierului incepe cu primul si ultimul numar de bon.
4. Un proiect ale carui echipamente au fost toate returnate apare dezactivat si nu poate fi ales.
5. Breadcrumb-ul paginii arata Produse > Genereaza bon de consum; Administrare -> Bonuri de consum contine bonurile noi, iar iconita de descarcare de pe rand da fisierul cu acelasi nume.

## Modificari de testat - editarea proiectelor particulare in popup (18.12.2026, PROP-0078)

**Ce s-a adaugat:** iconita de editare pe randurile proiectelor particulare din fisa beneficiarului.

**Ce face acum:** editarea unui proiect particular se face intr-o fereastra, nu doar de pe pagina proiectului.
| Pas | Actiune | Rezultat asteptat |
|---|---|---|
| 1 | Beneficiari -> un beneficiar -> tab Proiecte, tabelul "Proiecte particulare" | Fiecare rand are iconita de editare |
| 2 | Apesi iconita de editare | Se deschide fereastra "Editeaza proiectul ..." cu denumirea, obiectivul / punctul de lucru |
| 3 | Modifici denumirea si salvezi | Fereastra se inchide, tabelul arata noua denumire si apare mesajul "Proiectul a fost modificat." |
| 4 | Tabelul "Proiecte generice" | Nu are iconita de editare |
