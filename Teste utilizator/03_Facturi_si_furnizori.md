# Furnizori si facturi de furnizor (/furnizori, /facturi)

Fluxul: Administrare -> Furnizori (registru dupa CUI) -> facturile se inregistreaza la preluarea facturii sau manual din pagina produsului -> /facturi le arata, le corecteaza (administrator) si leaga intrarile libere.

## Modificari de testat

### 15.12.2026 - Lista RO-eFactura, fereastra facturii, intrari fara factura

**Ce s-a adaugat:** cautare dupa furnizor/numar in lista RO-eFactura, titlu cu numele firmei, coloana "Preluata" cu insigna Total/Partial si data preluarii, coloana "Sursa" cu insigne text, "Preluata de" in fereastra facturii, ZIP cu nume efactura-numar-data-furnizor, intrarile "Punct zero - preluare din ESPStoc" ascunse din Intrari fara factura.

**Ce face acum:**
1. Preluare din RO-eFactura: deasupra tabelului apare campul de cautare (furnizor sau numar factura, fara diferenta de majuscule/diacritice); "N din M", butonul de stergere si mesajul "Nicio factura nu se potriveste" functioneaza. Comutatorul "Arata si emitentii exclusi" sta deasupra campului, aliniat la stanga cu el.
2. Titlul listei arata numele firmei din Setari -> Date firma (CUI doar daca numele nu e setat); coloana "Data" se numeste "Data incarcarii in RO-eFactura".
3. Coloana "Preluata": o factura preluata are insigna Total sau Partial inaintea glifei si, dedesubt, data si ora preluarii; "Posibil preluata"/"Nepreluata" raman doar cu glifa. Legenda iconitelor explica insigna.
4. Facturi inregistrate: coloana "Sursa" arata OCR / RO-eFactura / Manual (insigne). Fereastra unei facturi arata sub furnizor "Preluata de <utilizator> la <data ora>"; titlul ferestrei de vizualizare RO-eFactura contine si furnizorul.
5. ZIP-ul descarcat din lista se numeste efactura-<numar>-<dd.MM.yyyy>-<furnizor>.zip.
6. Tabul "Intrari fara factura" nu mai listeaza intrarile cu descrierea "Punct zero - preluare din ESPStoc (...)", nici la filtrul "Nespecificat".

### 14.12.2026 - Facturi inregistrate si lista RO-eFactura

**Ce s-a adaugat:** coloane compacte si centrate in Facturi inregistrate (antet "Actiuni", badge verde Totala / roz Partiala, numar, furnizor si data pe un singur rand); in Preluare din RO-eFactura tabelul arata toate facturile descarcate pe server, cu numarul facturii in locul CUI-ului emitent (link spre ce s-a preluat); PDF-ul salvat porneste cu furnizorul.
**Ce face acum:** tabelul RO-eFactura nu mai depinde de intervalul ales (acesta decide doar ce se descarca); numarul unei facturi preluate deschide fereastra cu produsele preluate.

| Nr | Pas | Rezultat asteptat | Rezultat |
|----|-----|-------------------|----------|
| 1 | Facturi inregistrate | Coloanele sunt cat continutul, patru centrate, ultima "Actiuni" cu iconitele la dreapta | |
| 2 | Tip preluare | Badge verde "Totala", roz "Partiala" | |
| 3 | Preluare din RO-eFactura, interval "azi" | Raman si facturile descarcate mai demult | |
| 4 | Numarul unei facturi preluate | Link; se deschide lista produselor preluate | |
| 5 | Vizualizeaza factura, Salveaza PDF | Numele fisierului: factura-<furnizor fara SRL/SA>-<numar>.pdf | |

### 16.10.2026 - Furnizorii si facturile de furnizor ca modul

**Verificat de agent 19.10.2026** (pe instanta de test, baza de test; vezi `docs/TESTE_RAMASE.md`, „Verificare completa a modulelor”).

**Ce s-a adaugat:** registrul de furnizori, fisa furnizorului si registrul facturilor (/facturi) sunt modulul "Furnizori si facturi de furnizor" (Setari -> Module).

**Ce face acum:** in mod normal nimic nu se schimba. Daca modulul iese din functiune, intrarile Furnizori si Facturi dispar din meniu si de pe pagina principala, paginile lor arata "Modul indisponibil", intrarile de stoc se pot face doar ca "intrare libera", iar preluarea unei facturi spune ca furnizorii sunt indisponibili; stocul, produsele si restul aplicatiei merg, iar istoricul intrarilor arata in continuare factura si furnizorul.

| Pas | Ce faci | Ce trebuie sa vezi | Rezultat |
|---|---|---|---|
| 1 | Furnizori, Facturi, fisa unui furnizor, adaugare furnizor | Ca pana acum | |
| 2 | Aplicatia pornita cu `Modules__furnizori__Enabled=false` | Meniul si pagina principala fara Furnizori / Facturi; /furnizori si /facturi: "Modul indisponibil"; Produse, miscari, Jurnal merg; intrare noua: doar "Intrare libera"; Preluare factura: mesaj si incarcare dezactivata; Jurnalul are "Oprire modul" | |

### 15.10.2026 - ANAF ca modul (cautarea firmelor dupa CUI)

**Verificat de agent 19.10.2026** (pe instanta de test, baza de test; vezi `docs/TESTE_RAMASE.md`, „Verificare completa a modulelor”).

**Ce s-a adaugat:** interogarea ANAF (date firme dupa CUI) si configuratorul ei (Setari -> ANAF) sunt un modul. Daca ANAF nu raspunde de mai multe ori la rand, modulul se opreste scurt (30 s) si cautarile urmatoare raspund imediat ca "ANAF indisponibil", fara sa astepte de fiecare data timeout-ul; apoi se reincearca singur.

**Ce face acum:** in editorul de furnizor si de beneficiar, "Preia date din ANAF" cu ANAF cazut spune ca ANAF nu raspunde si ca datele se pot introduce manual (furnizorul ramane marcat pentru verificare), cu modulul oprit din configurare mesajul este "Modulul ANAF este oprit momentan"; un CUI negasit sau invalid da mesajele de pana acum si nu opreste modulul. Setari -> ANAF arata nota de modul oprit cat timp modulul e oprit.

Pasi:

1. Cu modulul pornit (normal): Setari -> ANAF si "Preia date din ANAF" in editorul de furnizor merg ca pana acum.
2. Porneste aplicatia cu `Modules__anaf__Enabled=false`: Setari -> ANAF arata nota de modul oprit; in editorul de furnizor, "Preia date din ANAF" spune "Modulul ANAF este oprit momentan" si furnizorul se poate salva manual; Setari -> Module arata ANAF "Oprit (oprit din configurare)".
3. Cu ANAF nereachabil (fara internet): dupa trei cautari esuate, urmatoarea raspunde imediat "ANAF nu raspunde si interogarile sunt oprite pentru scurt timp"; dupa 30 s se reincearca.

### 07.10.2026 - Preluarea facturii: intrare legata de oferta si propuneri de rezervare

**Ce s-a adaugat:** in pasul 3 al preluarii facturii (PDF) si in dialogul "Adauga produs la factura", fiecare produs din catalog care apare in oferta unui proiect are selectorul **Pentru oferta** (propunere automata cand e intr-o singura componenta; se poate lasa nelegat). Dupa finalizarea preluarii apar propunerile **"Rezerva N buc. pentru proiectul X"** pentru produsele facturii al caror necesar e acoperit de stocul liber, dar nerezervat; nimic nu se rezerva fara clic. Pasi: 1) preia o factura cu un produs aflat intr-o oferta de proiect; in pasul 3 alege/lasa propunerea la "Pentru oferta"; 2) finalizeaza: in Situatia proiectului, linia are "Intrat pt. oferta"; 3) daca stocul liber acopera necesarul, apare propunerea de rezervare dupa finalizare. (Produsele noi din factura nu au inca oferta, deci nu au selectorul.)


**Ce face acum:** La preluarea facturii, intrarea poate fi legata de componenta ofertei pe care o aproviziona (si apare in Situatie ca „Intrat pt. oferta"), iar dupa finalizare vezi cine poate rezerva din stocul liber.
### 06.10.2026 - Furnizori

**Ce s-a adaugat:** registrul de furnizori (Administrare -> Furnizori, cheia este CUI-ul), cu preluare din ANAF si 5 surse de date (ANAF, ANAF editat, manual ANAF indisponibil, manual CUI negasit, manual UE), verificarea cifrei de control a CUI-ului, stergere doar de administrator si doar fara facturi/intrari; beneficiarii folosesc aceeasi cheie CUI fara prefixul RO.

**Ce face acum:** Furnizorii au lista proprie (cautare, filtru „de verificat"), facturile lor se preiau cu verificarea furnizorului in pasul 2, iar un furnizor cu facturi nu se poate sterge.

| Pas | Ce faci | Ce trebuie sa vezi | Rezultat |
|---|---|---|---|
| 2 | Furnizor nou cu CUI real, ANAF activ | Formularul se completeaza; sursa "Date preluate din ANAF"; modifici adresa -> "Preluate din ANAF, editate manual" | OK - Preia date din ANAF pe RO9178894: denumire, adresa, telefon, Reg. Com., cod postal, CAEN completate si marcate Date preluate din ANAF; salvarea nu a fost rulata (24.10.2026) |
| 3 | ANAF oprit sau dezactivat din Setari | Se salveaza ca "Introdus manual (ANAF indisponibil)" | |
| 4 | CUI valid dar necunoscut ANAF | "CUI negasit", se accepta manual cu avertizare | |
| 5 | Furnizor UE (de ex. DE + 9 cifre) | Se accepta fara interogare ANAF | |
| 6 | CUI cu cifra de control gresita | Mesaj de eroare | |
| 7 | Sterge un furnizor cu facturi, apoi unul fara | Primul: iconita dezactivata cu explicatie; al doilea: se sterge cu motiv (doar administrator) | |
| 8 | Cont "Utilizator": adauga si editeaza furnizor | Merge; stergerea nu e disponibila | |
| 9 | Beneficiari: creeaza cu CUI RO12345678, apoi 12345678 si "ro 12345678" | Mesaj de CUI duplicat | |

### 07.10.2026 - Pagina Facturi

**Ce s-a adaugat:** pagina /facturi (Administrare si pagina principala): registru de facturi preluate cu casete de rezumat si filtre, fereastra cu produsele unei facturi (numarul facturii e buton), corectarea numarului/datei/furnizorului si stergerea unei facturi fara intrari (administrator, cu motiv), jurnal cu actiuni exacte.

**Ce face acum:** Vezi si filtrezi toate facturile de furnizor (text, furnizor, date, doar cele fara intrari) si deschizi intrarile fiecareia; administratorul le poate corecta sau sterge.

| Pas | Ce faci | Ce trebuie sa vezi | Rezultat |
|---|---|---|---|
| 1 | Deschide /facturi din meniu Administrare si de pe pagina principala | Casete de rezumat, tabel (numar, furnizor cu link, data, intrari, preluata de) | |
| 2 | Filtre: text, furnizor, interval de date, "doar fara intrari" | Rezultate corecte | |
| 4 | Administrator: corecteaza numarul, data, furnizorul (cu motiv) | Jurnal: "Modificare numar factura", "Modificare data factura", "Mutare factura la alt furnizor" | |
| 5 | Numar deja existent la acelasi furnizor | Mesaj de duplicat | |
| 6 | Sterge o factura fara intrari; incearca la una cu intrari | Prima dispare (si din pagina furnizorului); a doua are butonul dezactivat cu explicatie | |
| 7 | Cont limitat | Nu apar iconitele de editare si stergere | |
| 8 | Fila "Intrari fara factura", "Adauga produs manual" pe fereastra facturii | Functioneaza; intrarea apare in stoc legata de factura | |
| 9 | Latime de telefon | Fara depasiri orizontale | |

### 07.10.2026 - Factura asteptata

**Ce s-a adaugat:** sursa de notificari „Factura asteptata” pe grup furnizor + data (termen 14 zile, prag implicit 7), sablon in Setari, contor pe pagina principala; se inchide singura cand intrarile primesc factura.

**Ce face acum:** O intrare „factura asteptata" ramane in urmarire si o notificare te anunta daca factura furnizorului intarzie; se inchide cand intrarea se leaga de factura.

| Pas | Ce faci | Ce trebuie sa vezi | Rezultat |
|---|---|---|---|
| 1 | Fa intrari libere de la acelasi furnizor si aceeasi data si asteapta (sau muta data in setari) pragul de 7 zile | Apare notificarea "Factura asteptata"; contor pe pagina principala | |

## Fluxul de baza

1. Furnizor nou -> factura prin preluare -> intrari legate de factura.
2. Corectare numar pe /facturi -> jurnal.
3. Furnizor -> pagina lui -> lista facturilor.

## Modificari de testat - adaugarea in popup (04.11.2026)

**Ce s-a adaugat:** adaugarea unui furnizor se face intr-un popup peste pagina; editarea ramane in pagina.
**Ce face acum:** butonul de adaugare deschide popup-ul; salvarea si inchiderea functioneaza ca inainte.

| Nr | Pas | Rezultat asteptat | Rezultat |
|----|-----|-------------------|----------|
| 1 | Apasa "Adauga furnizor" | Se deschide popup-ul cu formularul | |
| 2 | Scrie ceva si apasa "Inchide" | Intrebarea "Parasesti editarea?" | |
| 3 | Salveaza | furnizor apare in lista | |
| 4 | Creion pe un rand existent | Editarea se deschide in pagina (nu in popup) | |

## Modificari de testat - flux nou de preluare factura (12.12.2026)

**Ce s-a adaugat:** meniul Facturi (sub Produse) cu Preluare din PDF, Preluare manuala factura noua, Preluare din RO-eFactura (in test) si Facturi inregistrate (mutat din Administrare); pagina de preluare manuala; alegerea Total/Partial la preluare; campul Categorie si subcategorie ca lista cu filtrare la tastare.
**Ce face acum:** pe un produs raman doar originile Intrare libera, Factura existenta, Retur; o factura noua se preia din meniul Facturi.

| Nr | Pas | Rezultat asteptat | Rezultat |
|----|-----|-------------------|----------|
| 1 | Deschide un produs, Intrare noua | Doar 3 taburi de origine; fara "Factura noua" si fara "Preia din PDF" | |
| 2 | Meniu Facturi | 4 intrari; Facturi inregistrate nu mai e in Administrare | |
| 3 | Preluare manuala: alege furnizor, numar, data, moneda; adauga un rand cu produs, cantitate, pret | Descrierea intrarii se completeaza singura (pret, moneda, descriere comuna) | |
| 4 | Sterge un rand completat | Popup de avertizare; Continua il elimina, Anuleaza il pastreaza | |
| 5 | Preia factura | Popup Total/Partial obligatoriu; apoi intrarile apar in stoc, pagina se goleste | |
| 6 | Facturi inregistrate | Coloana "Tip preluare" (facturile vechi: Totala) | |
| 7 | Preluare din PDF | 4 pasi; pasul 3 cere Total/Partial | |
| 8 | Produs nou: scrie in campul Categorie si subcategorie | Lista se filtreaza la tastare | |
| 9 | Produs nou: Adauga categorie / subcategorie, creeaza o frunza, inchide fereastra | Frunza noua este selectata pentru produs | |

## Modificari de testat - atasarea intrarilor la factura in 2 pasi (17.12.2026)

**Ce s-a adaugat:** fereastra "Atasaza intrarea la factura" (Facturi -> Intrari fara factura, si pe pagina produsului) este acum un wizard cu 2 pasi; pasul 2 cere daca intrarile acopera factura total sau partial.
**Ce face acum:** pasul 1 ramane cel de dinainte (furnizor, factura, motivare), cu butonul "Continua"; pasul 2 arata rezumatul si comutatorul Total/Partial, iar factura primeste tipul de preluare ales. Detasarea ramane intr-un singur pas.

| Nr | Pas | Rezultat asteptat | Rezultat |
|----|-----|-------------------|----------|
| 1 | Intrari fara factura: alege o intrare, "Atasaza la factura" | Fereastra cu indicator in 2 pasi; pasul 1 are Continua si Anuleaza | |
| 2 | La pasul 1 apasa Continua fara factura, apoi fara motivare | Mesaj "Alege factura." / mesajul de motivare lipsa; nu se trece la pasul 2 | |
| 3 | Alege furnizor, factura, motivare; Continua | Pasul 2: rezumat (furnizor, factura, nr. intrari si bucati), comutator Total (implicit, sau Partial daca factura era deja partiala) | |
| 4 | Muta comutatorul pe Partial | Textul de sub el spune "Preluare partiala" (galben/rosu), la Total "Preluare totala" (verde) | |
| 5 | Inapoi, apoi Continua | Furnizorul, factura si motivarea raman completate | |
| 6 | Atasaza cu Partial | Mesaj "... Factura este preluata partial."; in Facturi inregistrate coloana Tip preluare = Partiala | |
| 7 | Jurnal | "Atasare intrare la factura" si "Stabilire tip preluare factura" (Totala -> Partiala) | |
| 8 | Atasaza cu Total o factura deja Totala | Niciun rand nou "Stabilire tip preluare factura" in jurnal | |
| 9 | Pagina produsului: Editeaza intrarea legata -> Detaseaza de la factura | Un singur pas, fara indicator de pasi (ca inainte) | |

## Modificari de testat - popup de validare la formularul de furnizor (17.12.2026)

**Ce s-a adaugat:** popupul „Completeaza formularul" la formularul de furnizor.
**Ce face acum:** la „Salveaza furnizorul" cu CUI/denumire lipsa sau gresite (si fara motivare la modificare) apar toate mesajele deodata intr-un popup, nu un rezumat deasupra formularului.

| Nr | Pas | Rezultat asteptat | Rezultat |
|----|-----|-------------------|----------|
| 1 | Furnizori -> Adauga furnizor, lasa gol -> Salveaza | Popup cu CUI si denumire | |
| 2 | Editeaza un furnizor, sterge denumirea, fara motiv -> Salveaza | Popup cu denumirea si motivarea | |
