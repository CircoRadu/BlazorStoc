# Pontaj (/pontaj)

Fluxul: operatorul de pontaj completeaza pontajul lunar dupa foile primite de la angajati, tine evidenta zilelor de recuperat si a celor lucrate in plus si scoate foile de pontaj (imprimare sau PDF). Meniul "Pontaj" are ca fisiere copii: Pontaj lunar, Solduri (De recuperat, Lucrat in plus, Sold pe angajat), Foi de pontaj, Nomenclator (Angajati, Tipuri de zile, Zile nelucratoare). Modulul este vizibil doar utilizatorilor cu permisiunea "Pontaj" (administratorul o are implicit).

## Modificari de testat

### 18.12.2026 - Pontaj lunar: tabelul anului, actiuni si exporturi

**Ce s-a adaugat:** coloana "Actiuni" cu iconite Export Excel / Export PDF, legenda iconitelor deasupra tabelului; vizualizarea unei luni arata tabelul de pontaj.

**Ce face acum:** vizualizarea lunii deschide tabelul de pontaj (doar citire); PDF-ul si Excel-ul arata orele zilei pe zilele lucrate (ca pe pagina), nu codul "L".
| Pas | Actiune | Rezultat asteptat |
|---|---|---|
| 1 | Pontaj lunar | Deasupra tabelului anului apare legenda iconitelor; coloana se numeste "Actiuni" |
| 2 | Iconita de vizualizare | Fereastra cu tabelul de pontaj al lunii, fara posibilitate de modificare; butoane Imprima / Descarca PDF |
| 3 | Iconita Export Excel / Export PDF | Se descarca fisierul lunii; zilele lucrate arata orele (8), nu "L"; zilele nepontate arata "·" |

### 18.12.2026 - Situatie bonuri de masa pe firma (PROP-0079)

**Ce s-a adaugat:** intrare noua in meniul Pontaj, "Situatie bonuri de masa".

**Ce face acum:** arata, pe luni, bonurile de masa ale tuturor angajatilor cu functii care genereaza bon de masa.
| Pas | Actiune | Rezultat asteptat |
|---|---|---|
| 1 | Pontaj -> Situatie bonuri de masa | Selector de an si tabel cu cele 12 luni (angajati cu bon, bonuri) |
| 2 | Iconita de vizualizare pe o luna | Fereastra cu cele trei cifre si tabelul angajatilor (zile lucrate, bonuri) cu total |
| 3 | Export Excel / Export PDF | Fisier cu numele Nume firma-Situatie bonuri de masa-LL-AAAA |
| 4 | Imprima | Se trimite la imprimanta; jurnalul are "Situatie bonuri de masa tiparita" |

### 18.12.2026 - Bonuri de masa din pontaj

**Ce s-a adaugat:** comutatorul "Genereaza bon de masa" pe functia angajatului; tab nou "Bonuri de masa" in Sold angajat.

**Ce face acum:** o zi pontata ca lucrata = un bon de masa; situatia lunii se vede, se exporta si se tipareste.
| Pas | Actiune | Rezultat asteptat |
|---|---|---|
| 1 | Nomenclatoare -> Angajati -> editezi functia, pui "Genereaza bon de masa" pe On, Salvezi | Functia arata "Bon de masa: Da"; jurnalul are "Modificare bon de masa functie pontaj" |
| 2 | Sold angajat -> angajatul -> tab "Bonuri de masa" | Selector de an si tabel cu cele 12 luni (zile lucratoare, lucrate, bonuri) |
| 3 | Iconita de vizualizare pe o luna | Fereastra cu cele patru cifre si, dedesubt, sectiuni inchise (cu numarul zilelor) pentru fiecare tip de zi altul decat lucrat; apesi o sectiune si vezi datele zilelor, cu explicatie |
| 4 | Export Excel / Export PDF | Fisier cu numele Nume-Functie-Situatie bonuri de masa-LL-AAAA |
| 5 | Imprima | Se trimite la imprimanta; jurnalul are "Situatie bonuri de masa tiparita" |
| 6 | Functie cu comutatorul Off | Tab-ul "Bonuri de masa" nu apare |
| 7 | Lista Pontaj -> Nomenclatoare -> Angajati | Coloana "Bon de masa" arata cipul DA (verde) sau NU (gri) pe fiecare functie |

### 18.12.2026 - Norma pe zi sau pe luna si pontajul lunii precompletat (PROP-0076, PROP-0075)

**Ce s-a adaugat:** la functia unui angajat alegerea "Normare" (pe zi / pe luna); pagina Pontaj lunar este acum tabelul anului, cu vizualizare PDF, imprimare si editare in ferestre.

**Ce face acum:** o luna (curenta sau viitoare) se precompleteaza cu norma zilnica, o singura data, la prima deschidere pentru editare.
| Pas | Actiune | Rezultat asteptat |
|---|---|---|
| 1 | Nomenclatoare -> Angajati -> editezi o functie, Normare = pe luna, 80 ore | Lista arata "80 h/luna"; jurnalul are "Modificare normare functie pontaj" |
| 2 | Pontaj lunar, iconita de editare pe luna curenta | Fereastra se deschide cu zilele lucratoare completate cu norma zilnica, mesaj de precompletare; functia pe luna ramane goala |
| 3 | Stergi o zi, inchizi si redeschizi luna | Ziua stearsa nu se mai completeaza |
| 4 | Iconita de vizualizare pe o luna | PDF cu tabelul lunii; butoanele Imprima si Descarca PDF |
| 5 | Pe o functie normata pe luna pui 12 ore intr-o zi | Nu apare sold zilnic |


### 04.12.2026 - Fereastra angajatului: functii restranse, salvare globala, date de contact

**Ce s-a adaugat:** la modificarea unui angajat functiile sunt restranse; informatiile se vad la deschidere, iar editarea porneste doar din iconita de editare; fereastra are telefon, e-mail, data nasterii, butonul "Salveaza" global si zilele de concediu fara zecimale inutile; subsolul are "+ Adauga alta functie" pe primul rand.

**Ce face acum:** Pontaj -> Nomenclatoare -> Angajati.
| Pas | Actiune | Rezultat asteptat |
|---|---|---|
| 1 | Iconita de modificare pe un angajat | Toate functiile sunt inchise, fara campuri editabile |
| 2 | Apesi pe o functie | Se vad doar informatiile (functie, norma, date, zile de concediu, observatii) si iconita de editare |
| 3 | Apesi iconita de editare | Apar campurile, "Salveaza" si "Renunta"; iconita dispare |
| 4 | Modifici telefonul si apesi "Salveaza" global din subsol | Se salveaza si fara sa deschizi o functie |
| 5 | Zilele de concediu | Apar ca 21, nu 21,00 |


### 29.11.2026 - Modul nou Pontaj

**Ce s-a adaugat:** intrare noua in meniul principal, cu opt ferestre; permisiunea "Pontaj (operator pontaj)" in Tipuri de utilizatori; angajatii pontati sunt separati de utilizatorii aplicatiei.

**Ce face acum:** pontaj pe perioade si pe mai multi angajati, tipuri de zile editabile (16 tipuri uzuale precompletate), solduri de recuperat si lucrat in plus cu soldul net global, calendar cu sarbatorile legale generate pe an, foi de pontaj pentru un angajat sau pentru toti.

**Pasi:**
1. Nomenclator · Angajati: adauga doi angajati (nume, functie, data angajarii). Dezactiveaza unul cu comutatorul "Activ": dispare din grila lunilor urmatoare. Incearca sa stergi un angajat care are pontaj: trebuie sa fie refuzat.
2. Nomenclator · Tipuri de zile: lista are 16 tipuri uzuale. Adauga un tip propriu, schimba-i culoarea, muta-l cu sagetile, sterge-l. Sterge "Concediu paternal" si apasa "Adauga tipurile uzuale lipsa": revine.
3. Nomenclator · Zile nelucratoare: alege anul si apasa "Generează sărbătorile". Verifica lista (in 2026, 1 iunie apare ca "Ziua Copilului / A doua zi de Rusalii"). Adauga o zi libera a firmei.
4. Pontaj lunar: selecteaza angajatii, alege o saptamana, tipul "Zi lucrata" si apasa "Pontează" (cu "Sare zilele nelucratoare" pornit, sambata si duminica nu se pontează). Pontează apoi un concediu de odihna pe 2 zile. Un clic pe o zi din grila o pregateste pentru pontare.
5. Solduri · De recuperat: adauga 2 zile pentru un angajat. Marcheaza una ca recuperata, cu data recuperarii si o descriere; apoi redeschide-o.
6. Solduri · Lucrat in plus: adauga 2 zile (de exemplu un weekend). Compenseaza una cu doua date (cu ore pe fiecare). Leaga cealalta de o zi de recuperat deschisa a aceluiasi angajat: ambele se inchid. Redeschide una: se redeschid amandoua.
7. Solduri · Sold pe angajat: soldul net = lucrat in plus - de recuperat, in zile si ore (plus inseamna timp liber datorat angajatului).
8. Foi de pontaj: alege luna, genereaza pentru un angajat, apoi pentru toti (fara selectie). "Imprimă" tipareste doar foile; "Export PDF" descarca un PDF cu o pagina pe angajat.
9. Jurnal activitate: fiecare operatie are actiunea ei (de exemplu "Zile pontate", "Recuperare marcată", "Compensare marcată", "Foaie de pontaj exportată PDF").
10. Cu un utilizator simplu (fara permisiunea Pontaj): meniul Pontaj nu apare, iar adresele /pontaj... sunt refuzate.

**Ce trebuie sa vezi:** fiecare operatie confirma cu un mesaj; tabelele au paginare; datele sunt in forma zz.ll.aaaa. Rezultat: ...

### 02.12.2026 - Pontaj lunar cu cursorul, Excel, legenda, foi generate (0.6.34-0.6.36)

**Ce s-a adaugat:** formularul "Pontează zile" a fost scos (pasul 4 de mai sus nu mai exista); pontajul se face cu pensula si radiera din legenda; buton "Export Excel"; buton "Vezi descriere iconite"; foi generate in tabel pe luni; culori libere la tipurile de zile; fereastra de imprimare cu doar culoarea zilelor libere.
**Ce face acum:**
1. Pontaj lunar: alege un tip de zi din legenda (cursorul devine tipul, mai mic decat o celula), da clic sau trage peste zilele unui angajat; sambata, duminica si zilele nelucratoare nu se modifica. Esc sau clic dreapta lasa pensula jos.
2. Prima iconita din legenda (✕, radiera): clic sau tragere sterge pontajul zilelor (cu dreptul de stergere). Pe o sarbatoare legala tooltip-ul zilei arata numele sarbatorii.
3. "Vezi descriere iconite": fereastra cu tabelul simbolurilor (iconita, denumire, cum se numara).
4. "Export Excel": se descarca un .xlsx cu tabelul lunii (zilele colorate dupa tip, ore lucrate) si, in dreapta, dupa doua coloane libere, tipurile de zile cu simbol, culoare si explicatie; in Jurnal apare "Pontaj lunar exportat Excel".
5. Foi de pontaj: genereaza foi, vezi tabelul pe luni (vizualizeaza, imprima, descarca PDF, sterge foaia sau luna); in fereastra de imprimare ramane doar culoarea zilelor libere.
6. Nomenclator · Tipuri de zile: adaugarea/modificarea se face intr-o fereastra, cu culoare din paleta sau cu selectorul de culori.
**Rezultat:** ...

## Modificari de testat (03.12.2026): concediu, solduri pe angajat, invoire

**Ce s-a adaugat:** concediul de odihna pe an, soldurile pe angajat cu taburi, zilele de recuperat create din invoire, meniul Pontaj reorganizat.
**Ce face acum:**
1. Nomenclatoare -> Angajati: campul "Zile de concediu pe an" este obligatoriu la adaugare si modificare (fara el se afiseaza "Completeaza zilele de concediu pe an.").
2. Nomenclatoare -> Tipuri de zile: fiecare tip are comutatoarele "Se scade din concediul de odihna" (implicit Concediu de odihna) si "Creeaza zi de recuperat" (implicit Invoire).
3. Pontaj lunar: pontaza o zi cu "Invoire": in Sold angajat -> angajatul -> De recuperat apare o zi de recuperat de o norma, cu mentiunea "din pontaj". Schimba sau radiaza ziua: ziua de recuperat dispare. Daca a fost marcata recuperata, schimbarea ziei este refuzata cu un mesaj.
4. Pontaj lunar: un clic pe o zi de sambata, duminica sau sarbatoare cu "Zi lucrata" o pontaza; tragerea peste astfel de zile nu le modifica.
5. Sold angajat: tile-uri pentru angajatii activi (sold net si concediu ramas), tabel pentru fosti angajati (dezactivati sau cu data incetarii trecuta); cautarea filtreaza ambele; clic pe tile deschide pagina angajatului cu taburile Rezumat, De recuperat, Lucrat in plus, Concediu.
6. Tab Concediu: dreptul pe an (proportional in anul angajarii), reportate din anul trecut, castigate din weekend/sarbatori, efectuate (pontaj si manual), ramase; tabelele cu perioadele de concediu si cu zilele lucrate in weekend/sarbatori (comutatorul "Compensata cu zi de concediu" o opreste pentru o zi platita); campurile manuale doar pentru anul in curs.
7. Sold angajat -> "Export Excel concedii": se descarca tabelul concediilor pe angajati pentru anul curent.
8. Adresele vechi Solduri (de-recuperat, lucrat-in-plus, sold) duc la lista de angajati; Nomenclatoare din meniu deschide pagina cu 3 tile-uri.
**Rezultat:** ...

## Modificari de testat (08.12.2026): vechime, Rezumat in doua sectiuni (PROP-0060, 0061, 0062; modulul Pontaj 1.16.0)

**Ce s-a adaugat:** in tabelul lunar o zi lucrata arata numarul de ore (nu pictograma); in fereastra angajatului „Vechime in functie" calculata; „Salveaza" general inchide fereastra; Solduri -> Rezumat are cardurile „Informatii personale" (data nasterii, telefon, e-mail, vechime pe fiecare functie, creion de editare) si „Informatii sold".
**Ce face acum:** vechimea se calculeaza din data angajarii pe fiecare functie, pana azi sau pana la incetarea contractului (nu se introduce); creionul din „Informatii personale" deschide fereastra de modificare a angajatului, iar la inchidere revii in Rezumat.
**Pasi:**
1. Pontaj lunar: o zi pontata ca lucrata arata orele (norma sau orele salvate), nu codul; concediul si zilele libere pastreaza codul.
2. Nomenclatoare -> Angajati -> vizualizeaza / modifica: fiecare functie arata „Vechime in functie" (in modificare este doar citire). „Salveaza" general inchide fereastra, si cand nu ai schimbat nimic.
3. Sold angajat -> un angajat -> Rezumat: doua carduri; vechimea pe fiecare functie, cu perioada sub nume; creionul de la „Informatii personale" deschide fereastra, iar „Inchide" te intoarce in Rezumat.
Rezultat: ...

## Modificari de testat (08.12.2026): zi uzuala, creion si cos pe zi, sold angajat tiparit/PDF/Excel (PROP-0067, 0068, 0069, BUG-0058; modulul Pontaj 1.20.1)
**Ce s-a adaugat:** tipurile de zile au proprietatea „Uzual” (comutator in lista si in fereastra de editare); in Pontaj lunar, comutatorul „Toate tipurile de zile” (oprit implicit) arata si tipurile neuzuale; creionul (ore 1-16) si cosul de gunoi pe ziua lucrata sunt descrise in pagina si in legenda; in Sold angajat apar butoanele Tipareste, Export PDF si Export Excel.
**Ce face acum:** schimbarea „Uzual”/„Activ” se vede pe loc, fara reincarcarea listei, cu mesaj plutitor in colt; „Cum se socotesc orele zilei” are explicatie sub camp; soldul angajatului (de recuperat, lucrat in plus, concediu) se tipareste sau se exporta pe anul curent sau pe anul ales in tabul Concediu; fiecare tiparire/export apare in jurnal.
**Pasi:**
1. Nomenclatoare -> Tipuri de zile: schimba „Uzual” pe un tip, apoi pe altul, rapid; lista nu sare si doar tipul ales se schimba.
2. Pontaj lunar: legenda arata doar tipurile uzuale; porneste „Toate tipurile de zile” si apar si celelalte; trece cu mouse-ul pe o zi lucrata: creion si cos.
3. Sold angajat -> un angajat: Tipareste, Export PDF si Export Excel; fisierele contin soldurile si concediul; jurnalul are „Sold angajat pontaj exportat/tiparit”.
Rezultat: ...
