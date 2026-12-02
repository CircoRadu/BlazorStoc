# Propunere: foi de pontaj generate, pastrate intr-un tabel pe luni, cu imprimare dintr-un popup

Data: 02.12.2026. Stare: DOAR PROPUNERE, nimic implementat. Branch: `pontaj`. Fisier scris fara diacritice (regula .md).

## 1. Cerinta (de la utilizator)

- Foaia de pontaj nu se mai afiseaza in pagina dupa generare.
- Foile generate intra intr-un tabel cu zone colapsabile pe luni. Pe fiecare foaie: imprimare, vizualizare, descarcare PDF, stergere.
- Daca pentru o luna se genereaza din nou foaia unui angajat care are deja una, in tabel ramane ultima generata.
- „Genereaza pentru toti” produce foi separate, cate una pe angajat, fiecare cu intrarea ei in tabel.
- Butonul „Imprima” devine „Imprima foile generate” si deschide un popup: luna, lista foilor lunii (toate bifate, cu posibilitate de scoatere) si proprietatile imprimarii.

## 2. Cum este acum

- `PontajSheetsPage.razor`: „Genereaza foile” construieste foile in memorie (`PontajSheets.LoadAsync`), le afiseaza in pagina (cate un tabel detaliat pe angajat), iar „Imprima” apeleaza `window.print()` pe pagina.
- „Export PDF” este un link spre `/api/pontaj/foi.pdf?an=&luna=&angajati=`, care regenereaza foile la fiecare cerere (`PontajSheetPdfWriter`).
- Nu se pastreaza nimic: dupa iesirea din pagina foile dispar, nu se stie ce s-a generat, cand si de cine. Jurnalul retine doar „Foaie de pontaj generata / exportata”.

Concluzie: lipseste notiunea de „foaie generata” ca obiect. Propunerea o introduce si muta afisarea, imprimarea si descarcarea pe ea.

## 3. Ce este o foaie generata

Foaia este formularul care se semneaza de mana (firma, „N. Numele”, luna, tabel Ziua / Ora sosire / Semnatura / Ora plecare / Semnatura, zilele libere in galben). Continutul ei depinde de putine date: numele firmei, numarul si numele angajatului, luna, anul si zilele libere (weekend + calendarul firmei).

**Decizie recomandata: se pastreaza un instantaneu (snapshot) al acestor date, nu fisierul PDF.** PDF-ul, vizualizarea si imprimarea se randeaza la cerere din instantaneu.

- Avantaje: ocupa cateva sute de octeti pe foaie, intra in backup fara fisiere noi, iar optiunile de imprimare (marja, scala, culori, orientare, copii) se aplica la randare.
- Foaia ramane aceeasi chiar daca se schimba apoi numele firmei sau calendarul (cum este si foaia de hartie deja semnata).
- Alternativa (PDF stocat ca fisier): mai simpla la descarcare, dar optiunile de imprimare ar trebui aplicate pe un PDF gata facut si apar fisiere noi in `assets`. Nu o recomand.

### Tabelul `pontaj_foi` (migrarea 107, doar DDL)

| Coloana | Rol |
|---|---|
| `id` | cheie |
| `employee_id` | angajatul (FK, `ON DELETE CASCADE`) |
| `sheet_year`, `sheet_month` | luna foii |
| `employee_name`, `list_number` | numele si numarul din lista lunii, la momentul generarii |
| `company_name` | numele firmei la momentul generarii |
| `off_days` | zilele libere ale lunii, ca text (de ex. `1,2,6,7,...`) |
| `generated_by`, `generated_utc` | cine si cand |

Cheie unica `(employee_id, sheet_year, sheet_month)`: o noua generare **inlocuieste** foaia existenta (acelasi `id`, `generated_*` actualizate), deci in tabel ramane ultima. Tabelul intra in lista de tabele din backup (`MariaArchiveSchema.MigratedTables`).

### Foaie depasita

La afisare se compara zilele libere ale foii cu cele de acum (calendarul firmei se poate completa dupa generare). Daca difera, randul primeste eticheta „Depasita: calendarul s-a schimbat” si optiunea de regenerare; nu se schimba nimic automat.

## 4. Pagina „Foi de pontaj”

1. **Generare** (sus, ca acum): luna, anul, angajatii cu comutator, butonul „Genereaza foile”. Fara nicio selectie se genereaza pentru toti angajatii activi in luna, cate o foaie separata. Mesaj dupa generare: „Au fost generate N foi (M inlocuite)”.
2. **Tabelul foilor generate**: grupat pe luni, cea mai noua sus, fiecare luna intr-o zona colapsabila (`details`) cu numarul de foi; luna cea mai recenta este deschisa. Coloane: Nr., Angajat, Generata (data si utilizatorul), stare (Depasita sau nu), actiuni.
3. **Actiuni pe rand** (numai iconite, conform regulii de iconite): Vizualizeaza (popup cu PDF-ul foii), Imprima (imprima doar acea foaie, cu proprietatile implicite), Descarca PDF, Sterge (confirmare, fara motiv obligatoriu).
4. **Actiuni pe luna** (in antetul zonei): „Imprima foile lunii” (deschide popupul cu luna aleasa) si „Descarca PDF luna” (un PDF cu toate foile lunii).
5. Butonul „Imprima” devine **„Imprima foile generate”**; „Export PDF” de sus dispare (descarcarea este pe rand si pe luna).
6. Tabelul este paginat si ordonat (`Paged`, `SortTh`), conform regulilor proiectului; dispare tabelul detaliat din pagina.

## 5. Popupul de imprimare

Se deschide din „Imprima foile generate” (sau din „Imprima foile lunii”).

- **Luna**: lista derulanta cu lunile care au foi generate (implicit luna cea mai recenta).
- **Foile lunii**: lista angajatilor, toti bifati (comutatoare On/Off), cu „Selecteaza toti / Deselecteaza toti”; numarul foilor selectate si al paginilor.
- **Proprietatile imprimarii** (se aplica la randarea PDF-ului):
  - orientare: portret (implicit) sau peisaj;
  - dimensiunea hartiei: A4 (implicit) sau A5;
  - marginile: normale / inguste / late;
  - scala: 100% sau „potrivit pe pagina”;
  - culoare: zilele libere in galben (implicit), in gri sau fara evidentiere (economie de toner);
  - numarul de exemplare ale fiecarei foi (1–10);
  - optional: randuri mai inalte (spatiu mai mare pentru scris de mana).
- Butoane: „Imprima” (genereaza PDF-ul cu proprietatile alese si il trimite la imprimanta prin dialogul browserului), „Descarca PDF”, „Renunta”.
- Proprietatile alese ultima data se retin per utilizator, in browser (`localStorage`, doar o conveniență).
- Imprimarea se face din PDF intr-un `iframe` ascuns (`print()` pe PDF), nu din pagina: proprietatile alese in popup se vad in rezultat, iar pagina nu se mai încarca cu foi. Dialogul de imprimare al browserului ramane pentru imprimanta, duplex etc.

## 6. Permisiuni si jurnal

- Permisiuni existente ale modulului: vizualizare (`pontaj.view`) pentru tabel si vizualizare; generare, stergere, imprimare si descarcare cer `pontaj.export` (ca acum); stergerea unei foi cere `pontaj.delete`.
- Actiuni noi de jurnal, exacte (regula proiectului): „Generare foaie de pontaj”, „Inlocuire foaie de pontaj” (cu data foii inlocuite), „Stergere foaie de pontaj”, „Tiparire foi de pontaj” (luna, angajatii, proprietatile), „Descarcare PDF foi de pontaj”. Actiunile existente „Foaie de pontaj generata / exportata” sunt inlocuite de acestea; sunt adaugate la filtrul paginii Audit.

## 7. Etape

1. **Date**: migrarea 107 (`pontaj_foi`), `IPontajSheetStore` (generare cu inlocuire, listare pe luni, stergere), actiunile de jurnal, tabelul in lista de backup, teste MariaDB (generare, inlocuire, stergere, drepturi, jurnal, foaie depasita).
2. **Randare**: `PontajSheetPdfWriter` primeste instantaneul si optiunile de imprimare (orientare, hartie, margini, scala, culoare, exemplare); endpointuri `/api/pontaj/foi/{id}.pdf` si `/api/pontaj/foi.pdf?ids=` (cu optiuni); teste de randare.
3. **Pagina**: formularul de generare, tabelul pe luni colapsabile, actiunile de rand si de luna, popupul de vizualizare, stergerea; se scoate afisarea foii din pagina.
4. **Popup de imprimare** cu proprietati si imprimare prin iframe.
5. **Finalizare**: topicuri help (`pontaj-foi` actualizat, popupul de imprimare nou), lista `docs/HELP_DE_REGENERAT.md`, fisierul din `Teste utilizator/`, versiunea modulului Pontaj, verificare in browser pe instanta de test.

Etapele 1–3 dau deja tabelul functional; etapa 4 adauga popupul.

## 8. Intrebari de lamurit inainte de implementare

1. **Instantaneu sau PDF stocat?** Recomand instantaneu (sectiunea 3).
2. **Regenerarea pentru o foaie existenta**: inlocuire directa cu mesaj, sau intrebare de confirmare? Recomand inlocuire directa, cu mesaj si cu jurnal; foile sunt formulare goale, fara date introduse de utilizator, deci nu se pierde nimic.
3. **Proprietatile imprimarii**: lista din sectiunea 5 este suficienta? De scos sau de adaugat?
4. **Stergerea unei luni intregi** dintr-o data (pe langa stergerea pe foaie)? Recomand da, cu confirmare.
5. **Foile mai vechi de un numar de luni**: se pastreaza pana la stergerea manuala (recomandat) sau se curata automat?
