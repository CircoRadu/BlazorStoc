# Preluare factura si sabloane de facturi (/produse/preluare-factura, /setari -> Facturi)

Fluxul: Stoc -> Preluare factura -> incarci PDF/scanare -> pas 1 (tabelul si coloanele) -> pas 2 (verifici numar, CUI, data, produsele) -> pas 3 (rezumat si intrarea in stoc). Sabloanele se creeaza per furnizor din Setari sau direct din avertizarea fara sablon.

## Modificari de testat

## Modificari de testat - avertizare la parasirea preluarii (16.12.2026, Invoices 1.12.0)

**Ce s-a adaugat:** o fereastra de avertizare cand parasesti fluxul de preluare a unei facturi (PDF/OCR sau RO-eFactura XML) dupa ce a inceput.

**Ce face acum:**
1. Deschide o factura la pasul 1 (alege un PDF sau preia una din lista RO-eFactura). Din acest moment, orice parasire a fluxului (un link sau o intrare din meniu, butonul Inapoi al browserului) deschide fereastra "Parasesti preluarea facturii?".
2. Fereastra spune factura (numar, furnizor, sursa), pasul ("Pasul 2 din 4 - Potrivirea produselor"), cu bara de progres, si ce se pierde la acel pas (corectii, produse alese sau pregatite, tip preluare).
3. "Raman in preluare" (verde, primul, cu focus; Escape = raman) te lasa unde erai. "Parasesc preluarea fara salvare" renunta la factura citita si continua spre destinatia aleasa; nimic nu se salveaza in stoc.
4. "Pasul precedent", "Pasul urmator" si "Finalizeaza" NU sunt parasire si nu deschid fereastra. Dupa finalizare, nu se mai cere acord.
5. La inchiderea sau reincarcarea tabului, browserul arata doar fereastra lui proprie ("Parasesti site-ul?").
6. Cu produse noi pregatite ("+ Pregateste un produs nou"), fereastra le listeaza si apare un al treilea buton, "Parasesc fluxul, dar creez produsele pregatite": le creeaza in catalog fara cantitate (nicio intrare in stoc) si apoi parasesti fluxul. Daca o creare esueaza (de ex. cod existent), fereastra ramane deschisa si arata motivul; produsele deja create raman in catalog. Fara produse pregatite, butonul nu apare (raman doar "Raman in preluare" si "Parasesc fluxul cu pierderea modificarilor").

## Modificari de testat - cod produs inexistent la pasul 2 (16.12.2026, Invoices 1.11.0)

**Ce s-a adaugat:** coloana "Cod" mai lata, mesaj rosu sub campurile unui rand al carui cod nu exista in gestiune, glifa de bifare si numarul randului aliniate pe campul vecin.

**Ce face acum:**
1. Preia o factura (PDF sau XML) cu cel putin un cod care nu este in catalog. La pasul 2, campul "Cod" afiseaza intregul cod (pana la ~28 de caractere; codul complet apare si la trecerea mouse-ului).
2. Sub campurile randului apare, in rosu, "Produsul cu codul ... nu exista in gestiune. Alege un produs apropiat sau pregateste unul nou."; campul de cod are contur rosu. Mesajul incepe de sub campul de cod si se intinde spre dreapta.
3. Apasa "+ Pregateste un produs nou" si salveaza: mesajul dispare de pe rand. Daca alegi un produs apropiat, mesajul ramane si spune "produs ales: ...".
4. Un rand fara cod in factura arata nota gri "Randul nu are cod; produsul se alege dupa denumire." Un rand debifat nu are mesaj.
5. Glifa de bifare si numarul randului stau pe mijlocul campului de editare, nu pe mijlocul randului inalt.

### 15.12.2026 - Sabloane XML editabile, taburi OCR/XML, cautare dupa furnizor

**Ce s-a adaugat:** editarea sabloanelor XML existente (popup), textul precompletat "preluata din RO-eFactura", lista de sabloane salvate in doua taburi cu cautare dupa furnizor, tabul "Generare sablon factura OCR - PDF".

**Ce face acum:**
1. Setari -> Facturi -> Sabloane salvate: sus este campul "Cauta dupa furnizor", sub el taburile "OCR - PDF" si "RO-eFactura - XML" (fiecare cu numarul de sabloane); cautarea (nume sau CUI, fara diferenta de majuscule/diacritice) se aplica in tabul deschis, numerele din taburi arata potrivirile.
2. Un sablon XML are iconita de editare: se deschide fereastra "Editare sablon XML" (popup); dupa salvare lista se reincarca si apare mesajul ca modificarile se aplica doar preluarilor viitoare. Sabloane XML noi se fac doar din Preluare RO-eFactura.
3. Descrierea precompletata a intrarii in stoc incepe cu "preluata din RO-eFactura" (nu "din XML").
4. Primul tab din Setari -> Facturi se numeste "Generare sablon factura OCR - PDF".

### 16.10.2026 - Preluarea facturilor ca modul (oprire fara efect asupra restului aplicatiei)

**Verificat de agent 19.10.2026** (pe instanta de test, baza de test; vezi `docs/TESTE_RAMASE.md`, „Verificare completa a modulelor”).

**Ce s-a adaugat:** Preluarea facturilor (pagina Preluare factura, analiza PDF/XML, sabloanele de facturi si fila Setari -> Facturi) este un modul al aplicatiei. Daca se opreste (din configurare sau dupa erori repetate), restul aplicatiei merge: stocul, furnizorii, registrul de facturi (/facturi) si intrarile se folosesc ca pana acum.

**Ce face acum:** cu modulul oprit, /produse/preluare-factura arata "Modul indisponibil"; linkul din meniul Produse, cardul de pe pagina principala si butonul "Preia din PDF" din formularul de intrare dispar; Setari -> Facturi arata nota de modul oprit; redenumirea unui furnizor merge (sabloanele lui nu se mai actualizeaza cat modulul e oprit, dar se potrivesc dupa CUI). Un fisier care nu e factura, un sablon respins sau lipsa dreptului dau mesajul obisnuit si nu opresc modulul; o cadere a recunoasterii OCR opreste doar modulul OCR, nu si pe cel de facturi. Bannerul de module oprite se actualizeaza singur si dispare imediat dupa "Reincearca".

Pasi:

1. Cu modulul pornit (normal): Preluare factura (PDF si XML), Setari -> Facturi (generare si sabloane salvate) se deschid si lucreaza ca pana acum.
2. Porneste aplicatia cu `Modules__preluare-factura__Enabled=false`: Preluare factura arata "Modul indisponibil", meniul si cardul nu mai au linkul, formularul de intrare nu are "Preia din PDF", Setari -> Facturi arata nota, Setari -> Module arata Preluare factura "Oprit (oprit din configurare)".
3. Tot cu modulul oprit: Furnizori, Facturi (registrul) si Intrari/iesiri produs se deschid; redenumeste un furnizor (merge).
4. Banner: oprit un modul (de exemplu din configurare), apasa "Detalii" - se deschide Setari -> Module; dupa o oprire prin erori repetate, "Reincearca" scoate bannerul in mai putin de o secunda.
5. La un PDF al carui sablon nu are descriere pentru intrare, pasul 3 propune singur "Factura <numar> · <furnizor> (preluata din PDF)" in campul "Descrierea intrarii in stoc" (poti sa o schimbi); "Finalizeaza preluarea" nu mai este refuzata pentru descriere goala. Cu un sablon care are descriere, ramane descrierea sablonului.

### 15.10.2026 - Citirea facturilor PDF ruleaza intr-un proces separat

**Verificat de agent 19.10.2026** (pe instanta de test, baza de test; vezi `docs/TESTE_RAMASE.md`, „Verificare completa a modulelor”).

**Ce s-a adaugat:** citirea facturilor PDF (text sau scanate, cu recitirea numerelor din tabel) ruleaza acum intr-un proces worker separat; aceeasi functie in modulul `ocr` este folosita si de Setari -> Facturi (analiza unui fisier model).

**Ce face acum:** o factura PDF se citeste si se analizeaza ca inainte. Daca procesul de recunoastere cade, pagina arata mesajul "Citirea fisierului a esuat: procesul de recunoastere s-a oprit..." si poti reincerca; dupa 3 esecuri la rand, "Recunoasterea documentelor este indisponibila momentan" 30 de secunde. Facturile XML/ZIP nu folosesc OCR si nu sunt afectate.

Pasi:

1. Preluare factura: incarca o factura PDF cu text si una scanata: furnizorul si randurile se propun ca inainte.
2. Setari -> Facturi: incarca un fisier model PDF: se deschide pe model ca inainte.
3. Incarca un fisier care nu e PDF sau un PDF gol: apare mesajul obisnuit al paginii.


### 10.10.2026 - Preluare factura si fereastra de sabloane, reorganizate in cod

**Ce s-a schimbat:** nimic vizibil; codul paginii `/produse/preluare-factura` si al ferestrei de sabloane (Setari -> Facturi) a fost impartit pe fisiere, iar citirea randurilor din PDF a fost desfacuta in pasi. Verificarea este ca nimic nu s-a schimbat.

**Ce faci:**
1. Continua preluarea de la pasul 3 (confirma numarul, data si CUI-ul) si fa intrarea in stoc pe un produs TEST.
2. Pe o factura fara sablon, marcheaza regiunile in fereastra de sabloane, salveaza sablonul si redeschide-l din Setari -> Facturi -> Sabloane salvate.

**Ce trebuie sa vezi:** aceleasi randuri citite ca inainte pe aceleasi facturi (numar, CUI, data, produse), aceleasi avertizari; nicio eroare. Rezultat: ...

### 10.10.2026 - Preluare factura: produse deja preluate si selectorul de randuri la pasul 2

**Ce s-a adaugat:** la pasul 1, avertizarea „deja preluat" (aceeasi ca la pasii 2 si 3) pe randurile ale caror produse au mai fost preluate de pe aceeasi factura; la pasul 2, selectorul rotund de preluare a randurilor (cu „Preia" pentru toate), aceeasi alegere ca la pasul 1.

**Ce face acum:** dupa citirea facturii se afla furnizorul si numarul ei; daca factura a mai fost preluata, apare avertizarea deasupra tabelului, iar randurile cu produse deja preluate au insigna „Deja preluat: produs, N buc.", o bara galbena pe margine si pornesc cu selectorul oprit. La pasul 2 se vad toate randurile; cele oprite sunt estompate si nu intra in pasul 3. Un rand pornit manual ramane pornit.

1. Preia o factura (de exemplu din 09.10.2026) si finalizeaza intrarea in stoc. Preia aceeasi factura a doua oara: la pasul 1 apare „Factura ... a mai fost preluata", iar randurile deja preluate au insigna si selectorul oprit.
2. Porneste manual selectorul unui rand cu insigna; muta o linie de demarcare: randul ramane pornit. „Selecteaza tot" le porneste pe toate.
3. Trece la pasul 2: vezi toate randurile cu selector in stanga; opreste un rand: devine estompat. „Pasul urmator" ramane blocat daca niciun rand preluat nu are produs ales (mesajul trimite la selectorul din stanga).
4. Revino la pasul 1: alegerea de la pasul 2 se vede si aici. La pasul 3 intra doar randurile preluate.
5. La o factura noua (necunoscuta) nu apare nicio avertizare si toate randurile pornesc selectate.

### 09.10.2026 - Preluare factura: alegerea variantei (parametri obligatori, etapa 2)

**Ce s-a adaugat:** in pasul 2 al preluarii (PDF, OCR, XML), un rand al carui cod este modelul unor produse cu parametri obligatori (de exemplu „DS-2CD1043" pentru „DS-2CD1043 - 2.8 mm" si „DS-2CD1043 - 4 mm") arata variantele ca optiuni.

**Ce face acum:** varianta se alege din lista; se propune (si apare deja bifata) cea scrisa in denumirea randului (de exemplu „4mm"), altfel cea legata de factura anterioara a furnizorului; daca nu se poate deduce nimic, nu e bifata nicio varianta. Se poate alege „Niciuna dintre variante" (randul nu se preia) sau „+ Varianta noua a modelului": se deschide formularul de produs cu modelul si subcategoria completate, unde alegi valorile; produsul se adauga in catalog la finalizare. Un produs ales sau gasit dupa cod care are parametri necompletati arata avertismentul „Parametri obligatorii necompletati" cu legatura „Editeaza produsul" (fereastra noua); intrarea pe el este refuzata la finalizare, iar celelalte randuri se salveaza.

1. Ai in catalog produsele „<model> - 2.8 mm" si „<model> - 4 mm" (vezi 01). Preia o factura cu un rand cu codul <model> si „4 mm" in denumire: la rand apar cele doua variante, cea de 4 mm bifata.
2. Schimba varianta; treci la pasul 3 si finalizeaza: intrarea se face pe varianta aleasa. A doua factura a aceluiasi furnizor cu acelasi cod propune varianta legata, dar o denumire care spune alta varianta o inlocuieste in propunere.
3. Pe un rand fara varianta in denumire nu e bifata nicio varianta: alege una sau „Niciuna".
4. Apasa „+ Varianta noua": formularul are modelul si subcategoria; fara valoarea fiecarui parametru nu se poate pregati. Dupa „Pregateste produsul", randul arata „Produs nou pregatit" cu codul compus; la finalizare produsul apare in catalog cu valorile si intrarea se inregistreaza.
5. Alege un produs vechi (fara valori) al subcategoriei: apare avertismentul si, la finalizare, mesajul de refuz sub rand.

### 09.10.2026 - Facturi XML (e-Factura UBL)

**Ce s-a adaugat:** Preluarea unei facturi din fisier XML (de exemplu e-Factura UBL), fara OCR, pe baza unui sablon XML (cai de elemente) definit in Setari -> Facturi -> Sabloane salvate.

**Ce face acum:** In Preluare factura poti alege un fisier .xml; se citesc numarul, data, furnizorul (CUI), liniile (cod, denumire, cantitate, UM, pret). Sablonul furnizorului se alege singur dupa CUI-ul din fisier; fara sablon se folosesc caile UBL standard, cu un avertisment. Restul asistentului (potrivire produse, confirmari, intrari legate de factura, jurnal, duplicat) este ca la PDF.

| Pas | Ce faci | Ce trebuie sa vezi | Rezultat |
|---|---|---|---|
| 1 | Setari -> Facturi -> Sabloane salvate -> „Sablon XML nou"; alege furnizorul, „Completeaza cu caile UBL standard", incarca un XML de proba | Se vad numarul, data, furnizorul si primele 10 linii citite; denumirea si furnizorul sunt obligatorii | |
| 2 | Salveaza; sablonul apare in lista cu sursa „Fisier XML"; deschide detaliile | Caile salvate; creionul deschide aceeasi fereastra (nu editorul PDF) | |
| 4 | Aceeasi factura XML fara sablon al furnizorului | Mesaj ca s-au folosit caile UBL standard; liniile se citesc | |
| 5 | Un fisier XML invalid sau fara linii | Mesaj clar in romana; nimic preluat | |
| 6 | Continua pana la pasul 3 si salveaza; apoi repeta cu aceeasi factura | Intrarile apar legate de factura; a doua oara avertisment de duplicat | |

### 06.10.2026 - Verificarea in pasul 2, furnizor, sabloane

**Ce s-a adaugat:** Verificarea furnizorului si a sablonului in pasul 2 al preluarii facturii (avertizare cu furnizorul citit).

**Ce face acum:** La preluarea unei facturi vezi furnizorul citit si sablonul propus; fara sablon citirea automata ramane si esti avertizat.


| Pas | Ce faci | Ce trebuie sa vezi | Rezultat |
|---|---|---|---|
| 1 | Incarca o factura (de ex. 905550.pdf) fara sablon pentru furnizor | Avertizare cu furnizorul citit; citirea automata ramane | |
| 2 | "Creeaza sablon pentru acest furnizor" | Se deschide fereastra mare pe aceeasi factura (nu se reincarca); la salvare se inchide, sablonul se alege si factura se reciteste | |
| 3 | Pasul 2: numar, CUI si data sunt campuri editabile "neverificat"; fiecare se confirma cu comutator | Fara cele 3 confirmari nu se trece la pasul 3; editarea unui camp il readuce la "neverificat" | |
| 4 | Furnizor negasit in registru | Se poate adauga din fereastra (formular precompletat, ANAF interogat) | |
| 5 | Camp cu valoare necitita ca numar (cantitate, pret) | Fundal rosu + mesajul cu "!" sub denumire; nu se pot tasta litere; punctul devine virgula | |
| 6 | Randuri cu valori necitite | Se vede imaginea randului cu celulele incadrate; numarul si data au imaginea regiunii din PDF | |
| 7 | Intoarcere pas 3 -> 2 -> 1 | Corectiile, produsele pregatite si descrierile raman | |
| 8 | "Afiseaza factura intr-o fereastra noua" | Fereastra detasabila cu paginile | |
| 9 | Aceeasi factura a doua oara | Preluare partiala: se listeaza ce s-a preluat, produsele existente sunt marcate si se sar, daca nu alegi "se preia din nou" | |
| 10 | Numar asemanator (O/0, I/1) la acelasi furnizor si data | Se ofera factura existenta ("Da, este factura ...") | |
| 11 | Stoc negativ la un produs preluat | Panoul de stoc negativ propune regularizarea | |

### 06.10.2026 - Sabloane pentru utilizatori obisnuiti

**Ce s-a adaugat:** Utilizatorii obisnuiti au acces la tabul Facturi din Setari (generare si sabloane salvate).

**Ce face acum:** Un cont „Utilizator" vede in Setari doar tabul Facturi, poate genera sabloane, dar nu le poate sterge si nu deschide alte taburi.


| Pas | Ce faci | Ce trebuie sa vezi | Rezultat |
|---|---|---|---|
| 1 | Cont "Utilizator": meniul Setari | Apare numai tabul Facturi; adresele ?tab=anaf etc. nu deschid alte taburi | |
| 2 | Creeaza, modifica, redenumeste, activeaza/dezactiveaza un sablon | Merge; nu exista iconita de stergere | |
| 3 | Jurnal | Numeste utilizatorul | |

### 05-06.10.2026 - Editare sablon

**Ce s-a adaugat:** Editarea unui sablon cu etichete in camp, cursor si culori, fara re-analiza automata.

**Ce face acum:** Sablonul se afiseaza exact cum a fost salvat; etichetele se insereaza la cursor (necunoscutele in rosu), iar analiza porneste numai la cerere.


| Pas | Ce faci | Ce trebuie sa vezi | Rezultat |
|---|---|---|---|
| 1 | Editare sablon: etichete in camp (cursor, culori, simbol pentru spatiu) | Eticheta se insereaza la cursor; necunoscutele in rosu | |
| 2 | Parasire cu modificari nesalvate | Avertizare | |
| 3 | Comutatoare On/Off pentru coloane si campuri; coloane gasite = initial folosite | Corect | |
| 4 | Facturile reale furnizate de tine (scanari, alte furnizori) | Tabelul si totalurile citite corect; la nepotriviri spune ce | |

### 09.10.2026 - Sablon XML cu legare vizuala, unitati, ZIP, descriere intrare, perechi cod furnizor

**Ce s-a adaugat:** Editorul de sablon XML imparte pagina in sectiuni ca editorul PDF (Legaturi cu fisierul XML, Previzualizare, Sablon descriere intrare in stoc, Salvare); elementele sablonului se leaga vizual de valorile din fisierul de proba; unitatile UN/ECE (XPP etc.) se arata in romaneste; fisierul poate fi si ZIP e-Factura; potrivirea produsului cauta si codul din denumire si retine perechea cod furnizor - produs.

**Ce face acum:** Pe un XML de proba apeseaza „Alege" la un element si apoi valoarea din arborele fisierului; la „Schimba" nu se trece la elementul urmator, iar o valoare deja legata de alt element e refuzata. Numele sablonului porneste ca „<furnizor> - xml <data>" (la PDF „... - pdf <data>"). Descrierea intrarii in stoc are etichete colorate cu spatii puse automat inainte si dupa ele (nu in operatii). La preluarea unui XML nu mai exista confirmari de verificat; cantitatea „10.000000" se arata „10". Un PDF exportat din e-Factura arata mesajul despre XML/ZIP; potrivirea slaba a sablonului (sub 30%) propune un sablon nou, iar „Nr. inregistrare" al vanzatorului din acel PDF este CUI.

| Pas | Ce faci | Ce trebuie sa vezi | Rezultat |
|---|---|---|---|
| 1 | Setari -> Facturi -> Generare sablon: incarca un XML | Sectiunile Legaturi/Previzualizare/Descriere/Salvare; butonul „+ Adauga furnizorul" doar daca furnizorul nu e ales, iar fereastra arata formularul | |
| 2 | Alege un element, apoi o valoare din arbore; apoi „Schimba" pe un element legat | Dupa „Schimba" nu se trece la urmatorul; o valoare legata de alt element da avertisment | |
| 3 | Descriere: apasa etichete si operatii | Spatiu inainte si dupa fiecare, fara spatii in operatii; previzualizarea fara spatii la capete; cursorul dupa eticheta | |
| 4 | Preluare factura cu un XML (si un ZIP e-Factura) | Fara comutatoare de verificare la numar/CUI/data; cantitatile fara zerouri; descrierea dupa sablon | |
| 5 | Preluare PDF e-Factura (de ex. telesystem) | Mesajul despre XML/ZIP; „Nr. inregistrare" apare ca CUI; la potrivire sub 30% avertizare cu „Creeaza sablon" | |
| 6 | Produs nou dintr-un XML: cod GS in denumire; la urmatoarea factura acelasi cod furnizor | Numele propus e codul din denumire; a doua oara produsul e legat din factura anterioara | |

## Fluxul de baza

1. Factura noua -> sablon -> pasul 2 cu confirmari -> pasul 3 -> intrari in stoc legate de factura.
2. Aceeasi factura din nou -> preluare partiala.
3. Verifica pe /facturi si pe pagina produsului ca intrarile exista.

## Modificari de testat - CUI furnizor la sablon (04.11.2026, Invoices 1.1.3)

**Ce s-a adaugat:** CUI-ul corectat de mana in fereastra de sablon ramane la "Salveaza sablonul"; un CUI citit prin OCR cu o cifra dublata (RO222460883 in loc de RO22460883) se corecteaza singur daca astfel cifra de control devine corecta.
**Ce face acum:** furnizorul se cauta dupa CUI-ul din formular, nu dupa cel citit initial.

| Nr | Pas | Rezultat asteptat | Rezultat |
|----|-----|-------------------|----------|
| 1 | Sablon nou din factura 682100.pdf (Telesystem) | CUI-ul pornit este RO22460883 si furnizorul e recunoscut | |
| 2 | Scrie manual alt CUI in campul "CUI/CIF furnizor", apasa "Salveaza sablonul" | "CUI retinut" ramane valoarea scrisa; mesajele nu mai rescriu CUI-ul | |
| 3 | CUI al unui furnizor care nu exista | Mesajul propune "+ Adauga furnizorul" | |

## Modificari de testat - indicator de progres (18.11.2026)

**Ce s-a adaugat:** procent si bara de progres la citirea unui PDF de factura.
**Ce face acum:** in Preluare factura si Sabloane facturi, la alegerea unui PDF apare "Se citeste ... N%" cu bara, ca la Preluare inventar (XML si ZIP nu au bara).
1. Alege o factura PDF scanata, cu mai multe pagini: procentul creste pe masura ce se citesc paginile.

## Modificari de testat - campuri proprii in sablonul XML (11.12.2026, Invoices 1.7.0)

**Ce s-a adaugat:** in editorul sablonului XML (Setari -> Facturi), sectiunea "Campuri proprii".
**Ce face acum:** pe langa campurile prestabilite poti adauga campuri cu denumirea ta, in antet (o valoare pe factura) sau pe linie (o valoare la fiecare produs), pe care le legi de orice element sau atribut din XML. Valorile apar in previzualizare, iar denumirea devine eticheta in descrierea intrarii in stoc.
1. Setari -> Facturi -> alege un sablon XML (sau face unul nou cu un XML de proba) -> Legaturi cu fisierul XML.
2. La "Campuri proprii" scrie o denumire (de ex. "Cod proiect"), alege "In antet" sau "Pe linie" si apasa "+ Adauga campul".
3. Campul apare in lista elementelor sablonului ca "nelegat": apasa "Alege", apoi apasa in arborele XML valoarea dorita. Valoarea citita apare sub nume si in previzualizare.
4. In "Sablon descriere intrare in stoc" apare eticheta cu denumirea campului; foloseste-o, salveaza sablonul si preia o factura cu el: eticheta se inlocuieste cu valoarea.
5. Verifica ca o denumire goala, repetata sau folosita deja de un element al sablonului (de ex. "Cantitate") este refuzata, iar "Scoate campul" il sterge impreuna cu eticheta din descriere.

## Modificari de testat - potrivire numar factura introdusa manual cu e-Factura (11.12.2026, Suppliers 1.3.0)

**Ce s-a adaugat:** numarul tastat manual se potriveste cu ultimul grup de cifre din numarul e-Factura (minim 3 cifre), dupa spatiu sau semn.

**Ce face acum:**
1. La introducerea manuala a unei facturi pentru un furnizor care are in e-Factura `EMPTM26 900` cu aceeasi data, tastezi numarul `900`: se continua factura preluata din e-Factura, nu se creeaza una noua.
2. La fel `387041` pentru `BVRSFV26 387041` si `958108` pentru `ATU958108`.
3. `90`, `0900` sau `26` NU se potrivesc cu `EMPTM26 900` (se creeaza factura noua).
4. Formulari sablon XML: in sablonul unei facturi RO-eFactura, "antet" = deasupra tabelului de produse, "linie" = randurile tabelului (vezi sectiunea campuri proprii de mai sus).

## Modificari de testat - cod cu valoare de parametru si etichete din descriere (16.12.2026)

**Ce s-a adaugat:** la pregatirea unui produs nou (Preluare factura OCR si RO-eFactura XML, preluare manuala, oferte, Adauga produs) aplicatia recunoaste singura valoarea de parametru scrisa la finalul codului si etichetele din descriere, si le arata intr-un panou cu revenire.

**Ce face acum:**
1. Pregateste un produs nou cu codul "DS-2CD1021-I 2,8mm" (sau "DS-2CD1021-I-2.8mm") si alege o subcategorie cu parametri care are valoarea 2,8 (ex. Camere IP, familia Lentila, parametrul Fixa): campul devine Model "DS-2CD1021-I", valoarea 2.8 mm este preselectata, iar sub cod apare panoul galben "Modificari automate ale codului" cu inainte -> dupa.
2. "Revino la codul inițial": modelul redevine codul intreg, valoarea preselectata se sterge, iar panoul arata ca s-a pastrat codul initial; "Aplică din nou" repune separarea.
3. Daca o valoare din cod nu exista in lista parametrului (ex. 6 mm), nu se separa nimic.
4. Schimba subcategoria: intre doua subcategorii cu parametri recunoasterea se reia pentru noua subcategorie; intr-o subcategorie fara parametri campul revine exact la codul din factura, fara valori ramase.
5. Daca descrierea contine numele unei etichete a subcategoriei (ex. ColorVu), eticheta este bifata si apare nota "Etichete bifate dupa descriere"; produsul pregatit isi pastreaza etichetele pana la creare.

## Modificari de testat - Preluare manuala: intrari libere (17.12.2026)

**Ce s-a adaugat:** pe pagina Preluare manuala factura noua, tabelul de produse porneste gol si are deasupra doua butoane: "Intrare noua" si "Preia intrari libere"; wizard cu 2 pasi pentru intrarile libere, cu popup separat pe produs; rand cu intrari libere in tabel (creion si cos).
**Ce face acum:** "Intrare noua" adauga randul editabil de dinainte. "Preia intrari libere" deschide wizardul: alegi un produs (filtrare la tastare), "Arata intrari libere" deschide popupul cu intrarile lui libere (bifezi una sau mai multe), "Adauga la lista"; repeti pentru alte produse; "Continua" arata verificarea, "Preia in factura" adauga in tabel cate un rand pentru fiecare cod de produs. Intrarile se leaga de factura la "Preia factura" (stocul nu se modifica).

| Nr | Pas | Rezultat asteptat | Rezultat |
|----|-----|-------------------|----------|
| 1 | Deschide Preluare manuala | Tabelul este gol, cu mesaj; "Preia factura" este dezactivat; deasupra: Intrare noua, Preia intrari libere | |
| 2 | Intrare noua | Apare randul editabil de dinainte | |
| 3 | Preia intrari libere, apasa Arata intrari libere fara produs | "Alege un produs din lista." | |
| 4 | Scrie un cod de produs, alege-l, Arata intrari libere | Popup cu intrarile libere ale produsului (si cele vechi, fara motiv); cele ale furnizorului facturii primele | |
| 5 | Adauga la lista fara nicio bifa | "Bifeaza cel putin o intrare." | |
| 6 | Bifeaza doua intrari (sau Selecteaza tot), Adauga la lista | Produsul apare in lista wizardului cu numarul de intrari si cantitatea | |
| 7 | Scrie alt cod, alege intrari, Adauga la lista | Al doilea produs in lista; jos totalul (produse, intrari, buc.) | |
| 8 | Continua | Pasul 2: pentru fiecare produs intrarile (data, buc., furnizor); mesaj "se vor genera N randuri"; avertisment daca o intrare e de alt furnizor | |
| 9 | Preia in factura | Cate un rand pentru fiecare cod de produs, cu insigna "Intrari libere (N)" si cantitatea insumata | |
| 10 | Creionul unui rand | Popup cu intrarile produsului, cele alese bifate; "Salveaza alegerea" actualizeaza cantitatea | |
| 11 | Preia intrari libere cu acelasi produs | Intrarile deja pe factura nu mai apar; ce alegi se adauga la randul existent | |
| 12 | Cosul unui rand cu intrari libere | Fereastra de confirmare; Continua scoate randul, intrarile raman libere | |
| 13 | Preia factura, alege Total sau Partial | Mesajul spune ca N randuri cu intrari libere se leaga de factura; la final mesaj cu numarul de intrari; pagina se goleste | |
| 14 | Intrari fara factura / pagina produsului | Intrarile preluate nu mai sunt libere, au factura; stocul este neschimbat | |
| 15 | Jurnal | Cate un rand "Atasare intrare la factura" pentru fiecare intrare | |
| 16 | Cu randuri in tabel, incearca sa parasesti pagina | Avertizare ca datele nu sunt salvate | |

## Modificari de testat - popup de validare la preluarea manuala (17.12.2026)

**Ce s-a adaugat:** fereastra „Completeaza formularul" pentru elementele necompletate ale facturii.
**Ce face acum:** la „Preia factura" cu date lipsa, in loc de banner, apare un popup care listeaza toate elementele necompletate deodata: antetul (furnizor, numar, data) si, pe fiecare rand, ce lipseste (produs, cantitate, pret). „Am inteles" inchide fereastra.

| Nr | Pas | Rezultat asteptat | Rezultat |
|----|-----|-------------------|----------|
| 1 | Preluare manuala factura noua -> Intrare noua, lasa totul gol -> Preia factura | Popup cu furnizor, numar, data si, pentru rand, produs, cantitate, pret; rezumat cu numarul de elemente | |
| 2 | Completeaza tot, mai putin data | Popup cu 1 element | |
| 3 | Fara niciun rand in tabel | Popup cu „Adauga cel putin un produs." | |

## Modificari de testat - popup de validare la preluarea din PDF/XML (17.12.2026)

**Ce s-a adaugat:** acelasi popup „Completeaza formularul" in fluxul de preluare din PDF/XML.
**Ce face acum:** daca „Pasul urmator" sau „Finalizeaza preluarea" nu pot continua, un popup listeaza deodata tot ce lipseste (fisier, produs ales, numar, furnizor, data, cantitati invalide, data intrarii, stoc negativ), in loc de avertismente sub buton.

| Nr | Pas | Rezultat asteptat | Rezultat |
|----|-----|-------------------|----------|
| 1 | Preluare din PDF, pasul 1 fara fisier -> Pasul urmator | Popup cu „Alege fisierul facturii." | |
| 2 | Pasul 2 fara produs, numar, furnizor, data -> Pasul urmator | Popup cu toate elementele lipsa deodata | |
| 3 | Pasul 3 fara tip de preluare | Popup „Alege daca factura se preia total sau partial." | |
| 4 | Finalizeaza preluarea cu cantitate invalida si fara data intrarii | Popup cu randul si cantitatea, plus data intrarii | |

## Modificari de testat - popup de validare in editorul de sabloane de factura (17.12.2026, Invoices 1.16.1)

**Ce s-a adaugat:** popupul „Completeaza formularul" la salvarea unui sablon de factura.
**Ce face acum:** „Salveaza" sau „Salveaza ca sablon nou" cu probleme (coloane, furnizor) listeaza toate deodata in popup, nu sub butoane; numele gol sau identic la „Salveaza ca sablon nou" apare tot in popup.

| Nr | Pas | Rezultat asteptat | Rezultat |
|----|-----|-------------------|----------|
| 1 | Setari -> Facturi -> editeaza un sablon cu o problema -> Salveaza | Popup cu problemele sablonului, fara liste sub butoane | |
| 2 | Salveaza ca sablon nou, nume gol | Popup „Sablon nou" cu mesajul despre nume | |
