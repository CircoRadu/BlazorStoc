# Taskuri finalizate

Fisier separat de TODO.md (impartit la 28.09.2026, la cererea utilizatorului). Contine taskurile finalizate, in ordine cronologica: cel mai vechi primul, cel mai nou ultimul. Se completeaza doar prin append (taskurile noi finalizate se adauga la sfarsit; intrarile existente nu se modifica decat pentru corectii explicite).

> Intrarile mai vechi sunt in `docs/arhiva/IMPLEMENTED_pana_la_06.10.2026.md` (cauta dupa titlu cu rg).

## Finalizat la 05.10.2026 10:55 - Preluare factura: corectii si facilitati in wizard, motiv generat automat la editari, tabel Secpral/Emproium

- **Preluare factura, pasul 2:** campurile de cantitate, pret, valoare, valoare cu TVA, TVA si reducere care nu se citesc ca numar au fundal rosu; sub campul denumirii apare un singur mesaj cu iconita „!" pe rand („Atentie: unele valori din acest rand nu sunt numere (campurile cu fundal rosu). Corectati-le."). Campurile numerice accepta doar cifre si o virgula (`wwwroot/numeric-field.js`, plus aceeasi regula pe server in `EditCell`); un punct tastat devine virgula. Denumirea are un camp care creste in inaltime (`NameRows`), UM e coloana cea mai scurta, campurile sunt aliniate sus. Factura preluata se poate deschide intr-o fereastra detasabila (`Components/Pages/InvoiceViewer.razor`, `/produse/preluare-factura/factura/{id}`, doar pentru proprietarul sesiunii).
- **Starea nu se pierde intre pasi:** randurile din pasul 2 sunt refolosite la intoarcerea din pasul 1 sau 3 (`PickRow.SourceKey`: corectii, produs ales sau pregatit, descrieri); la fiecare intrare in pasul 2 catalogul se reciteste si randurile se potrivesc din nou. Pasul 3 nu mai are butonul „Pasul urmator".
- **Formularul de produs:** categoriile se reciteste la deschidere (corectie: un produs pregatit dupa crearea unei categorii in popup nu vedea categoria); cautarea imaginii pe internet dupa cod (popup cu rezultatele Google Images, la produs nou si la editare).
- **Categorii si subcategorii:** formularul „Adauga subcategorie" se deschide in categorie, sub ultima subcategorie, cu categoria deschisa si pagina derulata la camp.
- **Motiv generat automat la editare** (`ChangeReasonField` cu `AutoText`, `Services/ChangeReasonSummary.cs`): alegere prin radiobox intre sumarul modificarilor (o modificare pe linie, „Camp: vechi → nou", se reface la fiecare randare, o modificare adusa la valoarea initiala dispare) si un text scris; la produs, beneficiar, utilizator, vehicul, proiect, observatie de proiect, categorie/subcategorie si editarea unei miscari de stoc. Fara modificari, motivul automat da „Nu ai facut nicio modificare.". Dialogurile de stergere si deblocare raman cu campul clasic.
- **Eroarea la salvare in pasul 3:** declansatoarele din baza locala apartineau contului `blazorstoc_restore`, care nu avea SELECT pe `BlazorStoc`; s-a dat `GRANT SELECT` (cum cer deja `local-secrets/create-restore-account.sql` si `tools/setup-dev-environment.ps1`). Jurnalul aplicatiei noteaza acum si codul erorii de baza.
- **Motorul de facturi (OCR):** (1) un antet de coloana care incepe cu o fraza din dictionar nu mai este penalizat pentru lungime („Denumirea proauseior sau a serviciilor" citit prost de OCR ramane denumire); factura Secpral isi gaseste tabelul; (2) numarul curent se citeste si cu zgomot de OCR (`ParseRunningNumber`: „„1", „|2|", primul „1" citit ca „]", „|", „l"); (3) linia dintre doua randuri fara linii desenate se pune la jumatatea spatiului dintre ultima linie de text a randului de sus si prima linie a randului care incepe la numarul urmator (`Boundary` in `RowBands`); prima linie ramane cea de jos a capului de tabel. Emproium isi separa acum randurile 1-5 dupa numarul curent (inainte 1 si 2 erau lipite).
- **Unelte si teste:** `tests/BlazorStoc.InvoiceCorpus` primeste `--header` (liniile OCR, liniile de text si fiecare candidat de antet cu scorul); proiectul principal expune internele catre el (`InternalsVisibleTo`). Teste bUnit noi (pachetul `bunit`): `ComponentChecks`, `PickupWizardChecks`, `ProductGroupsChecks`, `ReasonSummaryChecks`; se pot rula singure cu `COMPONENT_CHECKS_ONLY=1`. Suita completa: 761 de verificari trec cu `INVOICE_CORPUS_DIR` pe un director gol; cu facturile reale din `D:\_BlazTest\Facturi furnizori` verificarea pe Emproium (valori OCR ilizibile pe randul 1, „SBT") ramane picata.
- **Neverificat in browser:** formularele cu motiv automat (in afara de o pagina de proba pentru aspect), editarea unei miscari de stoc (fara test automat), fereastra cu factura, filtrul de la tastatura in aplicatia reala (verificat pe o pagina de proba), popup-ul de cautare imagini, mesajele din pasul 2 pe o factura reala.

## Motor geometric pentru tabelul facturii, laborator OCR, recitirea numerelor (05.10.2026, ramura `experiment/ocr-geometrie`)

- **Doua motoare, unul implicit:** `Services/Invoices/InvoiceEngines.cs` (`InvoiceEngineOptions`: A = valorile intra in scor, B = geometric: grila tabelului intai, valorile nu intra in scor, sensul coloanelor dedus din numere). B este motorul aplicatiei (`InvoiceEngines.Default`). `InvoiceGridDetector.cs`: liniile de date (cel putin doua cifre aliniate), antetul (liniile de etichete de deasupra primului rand, fara randul de numere de coloane), coloanele din bordurile desenate, din linii gasite pe scanare sau din golurile dintre cuvinte, fara dictionar de etichete si fara pozitii presupuse.
- **Linii desenate:** `DrawnRules` (linii vectoriale din PDF-urile cu text), `FindRuledLines`/`FindFaintLines` (scanari, linii punctate sau palide), `JoinTilted` (fragmente ale unei linii usor inclinate), `RemoveBarcodeLikeRules`, `TableBottomFromRules`.
- **Laborator OCR** (`Invoices:Lab = true`, panou in `/produse/preluare-factura`): comparare cu referinte JSON (`<nume>.reference.json`, doar geometrie: antet, coloane, linii intre randuri; scor pe linii 0,5, coloane 0,3, numar de randuri 0,2, fara valori citite), „Salveaza ca referinta", magazie de sabloane pe fisiere (`FileInvoiceTemplateStore`). `tests/BlazorStoc.InvoiceCorpus`: `--compare`, `--engine A|B|both`, `--references`, `--write-reference`, `--images`, `--reread`, `--pickup`, `--overlay <dir>`; un fisier `exclude.txt` din directorul mostrelor (un nume pe linie, `#` comentariu) scoate fisiere din verificarile pe mostre reale si din unealta de corpus.
- **Citirea paginii:** o pagina cu strat de text care nu explica cerneala paginii (24 de cuvinte tiparite din browser in jurul unei imagini de factura: Facturis.ro) se citeste prin OCR (`UncoveredInk`: 0-18% cerneala neacoperita la paginile cu text real, 96-98% la cele cu imagine; prag 70%).
- **Randuri si antete:** rand de numere de coloane citit prost de OCR („o 1 = a i. 5 6"); casete cu linii desenate fara cifre (continuarea denumirii randului de sus, nota de sub tabel, antet repetat in interior); antet cu doua linii (etichete si, dedesubt, numarul coloanei): o pagina care repeta doar randul de numere continua tabelul si coloanele se asaza dupa numere (`FindNumberHeader`, `ColumnsFromNumbers`); in pasul 1 randul de numere nu se mai lipeste de primul rand si prima linie de separare sta sub el (`SeparatorsFromRows`, `ReadBySeparators`, `ColumnsOfFollowingPage`); coloanele din pasul 1 pastreaza lungimea celor din analiza (`TableGeometryCore`).
- **Recitirea numerelor pe celule** (`InvoicePdfReader.Rereading.cs`, `IInvoiceNumberRereader`, apelata in `InvoiceAnalysisService.AnalyzeAsync`): dupa ce tabelul e gasit, celulele numerice care nu sunt numar se decupeaza din pagina (fara liniile tabelului, doar linia de text proprie, coloanele paginii curente), se citesc cu Tesseract refolosit si doar cu caracterele unui numar; in randurile care nu se potrivesc aritmetic se citesc din nou cantitatea, pretul si valoarea si se alege combinatia la care cantitate x pret = valoare. Emporium: toate cele 5 randuri corecte; Telesystem 682100: 10 cantitati lipsa citite; Secpral: 523.38; Facturis: 250.00, 80.65, 32,00.
- **Raport:** `docs/RAPORT_CODEX_DETECTIE.md` (comparatie cu detectorul de celule inchise al aplicatiei `OcrTabel`, masurat pe 19 pagini din corpus; ce s-a preluat si ce nu).
- **Teste:** suita completa 821 de verificari trec cu `INVOICE_CORPUS_DIR` pe un director gol (`GridChecks.cs`, `OcrLabChecks.cs` noi; teste noi in `InvoiceChecks.cs`, `PickupWizardChecks.cs`, `InvoiceFixtures.cs`: pagina-imagine cu text real, scanari recitite, antet cu doua linii pe doua pagini, coloanele din pasul 1). Cu mostrele reale din `D:\_BlazTest\Facturi furnizori` verificarea pe scanarea Emproium ramane picata: tabelul si suma randurilor sunt corecte (2328.64), dar CUI-ul furnizorului si „Total fara TVA" din antet nu sunt recunoscute dupa OCR.
- **Limite cunoscute:** scrisul de mana (fisele SKM) nu e citit de Tesseract; blocurile suprapuse cu acelasi antet (SKM) nu sunt unite intr-un tabel; coloane neutilizate duplicate pe overlay la unele facturi (GS, Mondoplast, Telesystem 682100: antetul gasit pe grila nu se potriveste dupa text cu cel din sablon); `model-factura-proforma.pdf`: pasul 1 citeste 2 randuri din 3; Facturis.ro -2 (captura foarte blurata); antetul bilingv (`factura-fara-tva-usd+ron-engleza.pdf`, exclus din teste cu `exclude.txt`).
- **Neverificat in browser:** panoul de laborator si pasul 1 cu factura fictiva dupa ultimele modificari, recitirea numerelor pe o factura incarcata prin interfata.

- **Un singur motor de recunoastere a tabelului (05.10.2026):** motorul A (valorile citite intra in scor, tabelul cautat dupa etichete) a fost eliminat; ramane motorul geometric (fostul B): grila tabelului intai, valorile nu intra in scor, sensul coloanelor necunoscute dedus din cantitate x pret = valoare. Dispar `InvoiceEngines`/`InvoiceEngineOptions` si parametrul `options` din `InvoiceAnalyzer.Analyze`, `InvoiceTableReader.Detect/ReadRows`, `InvoiceTemplateEngine.Apply`, `InvoicePickupReader.Read` si `RereadNumbersAsync`; dispare scorul pe valori si reincercarea coloanelor pe ordine. Acelasi motor citeste atat sablonarea (Setari -> Facturi) cat si preluarea facturii. Laboratorul OCR (`Invoices:Lab`) pastreaza referintele si masurarea citirii, fara selector de motor; unealta de corpus nu mai are `--engine`. Sabloanele existente (SC TELESYSTEM SRL, SC General Security SRL) au fost sterse din baza de dezvoltare, fiind facute cu motorul vechi; se refac cu motorul nou. Teste: 819 verificari trec (fara facturile reale).

## Finalizat la 06.10.2026 10:20 - Categorii: anularea dupa mutarea unei subcategorii inchide formularul, categoria se alege direct in formular

- **Defect:** la editarea unei subcategorii mutate in alta categorie, „Anuleaza" deschidea avertizarea de modificari nesalvate, dar „Paraseste editarea fara salvare" nu inchidea formularul: dialogul este randat de `UnsavedChangesHost` (alta componenta), iar `ProductGroups.DiscardEditAsync` schimba starea fara sa ceara re-randarea paginii.
- **Corectie:** `DiscardEditAsync` apeleaza `InvokeAsync(StateHasChanged)` (`Components/Pages/ProductGroups.razor`). La cererea utilizatorului, categoria subcategoriei nu se mai alege dintr-o lista care se deschide: este un grup de optiuni (radiobox) afisat in formular, cu stil `category-choice` in `wwwroot/app.css`.
- **Teste:** `ProductGroupsChecks.cs`: testul vechi (cu `<select>`) adaptat si un test nou pentru scenariul „muta, anuleaza, paraseste"; reproducerea fara corectie confirmata.
- **Cunoscut, neschimbat:** `ProductMovements.DiscardEditAsync` are acelasi tipar (dialog de editare) si poate avea acelasi defect; nu a fost verificat.

## Finalizat la 06.10.2026 10:20 - Corectii la motorul de facturi: total fara TVA din subsol, C.U.I. citit ca C.U.|, moneda dupa sume, sabloane doar pe acelasi furnizor, coloane initial folosite

- **Emproium (scanare):** (1) in `InvoiceValues.Normalize` o bara verticala lipita de o litera cu punct pe o parte si de alta litera cu punct pe cealalta parte este litera I (OCR: „C.U.|." = „C.U.I.", „C.|.F." = „C.I.F."); (2) `InvoiceAnalyzer.PromoteTableTotal`: un „Total" singur de sub tabel devine „Total fara TVA" daca suma lui egaleaza suma randurilor sau daca sta sub coloana de valoare (doar cand nu s-a gasit un total fara TVA dupa eticheta); (3) `InvoiceAnalyzer.AssignLeadingTaxCode`: fara CUI de furnizor gasit, primul CUI fara parte, in ordinea de citire, este al furnizorului (facturi fara antet „Furnizor" sau cu antetul citit gresit de OCR; fisier „General 06.08.2026").
- **Moneda dupa sume:** `InvoiceValues.WithoutCurrency`; `InvoiceTemplateEngine.ReadField` citeste un camp numeric fara moneda („301.41 RON" -> „301.41"), iar analiza face la fel pentru totaluri (`InvoiceFieldFinder`).
- **Verificarea cu sabloane incrucisate** (`InvoiceChecks.RealSamplesAsync`) aplica un sablon pe fisierul din care a fost facut si pe fisiere cu acelasi CUI de furnizor si aceeasi sursa (nu mai amesteca furnizori cu alt aspect: Emproium si General).
- **Coloane initial folosite:** `InvoiceTemplateDraft.FromAnalysis` porneste toate coloanele gasite pe pagina ca folosite la import, si cele cu antet nerecunoscut („Taxa verde" la `905550.pdf` devine coloana cu numele ei); utilizatorul sterge sau dezactiveaza ce nu are nevoie.
- **Teste:** `InvoiceChecks.cs` (normalizare, coloane, serviciu); suita completa 837 de verificari trec, inclusiv cele 5 facturi reale si verificarea cu sabloane incrucisate.

## Finalizat la 06.10.2026 10:20 - Preluare factura: avertizare fara sablon, creare sablon in fereastra si aplicare, sabloane pentru utilizatori obisnuiti

- **Flux:** dupa citirea facturii, pagina cauta sablonul furnizorului (CUI sau aspect) si il foloseste; daca nu exista apare o avertizare cu furnizorul citit din factura (`no-template-warning` in `InvoicePickup.razor`), nu blocanta (citirea automata ramane): „Creeaza sablon pentru acest furnizor" deschide `InvoiceTemplateWorkbench` intr-o fereastra mare peste pagina, pe sesiunea de analiza deja deschisa (parametrul `ExistingSession`: factura nu se incarca a doua oara, sesiunea apartine paginii), sau lista „foloseste un sablon existent". La salvare (`SavedRecord`) fereastra se inchide, lista de sabloane se reincarca, sablonul nou este ales si factura este recitita cu el (`ApplyTemplate`). „Inchide fara sa creezi sablonul" lasa citirea automata.
- **Acces:** orice utilizator care poate gestiona produse poate crea, modifica, redenumi, activa si dezactiva sabloane (`InvoiceTemplateService`: `EnsureProductOperatorAsync`); stergerea ramane a administratorului. `/setari` se deschide si pentru rolul „Utilizator", care vede numai tabul Facturi si nu are butonul de stergere in lista de sabloane; meniul Setari apare si pentru el. Celelalte taburi (ANAF, notificari, harta) raman numai pentru administrator (ascunse in pagina).
- **Teste:** `PickupWizardChecks.TemplateFlowAsync` (avertizare, fereastra pe fisierul deja citit, salvare si aplicare, inchidere fara salvare, tab-urile din Setari pentru utilizator obisnuit), teste de serviciu in `InvoiceChecks.cs` (operator creeaza/modifica, doar administratorul sterge, fara drept la produse nu creeaza). Verificat in browser pe `905550.pdf` (preview 5087): avertizare, fereastra, salvare, sablon detectat 100%, incarcare repetata cu detectare automata, lista din Setari. S-a creat un sablon „SC TELESYSTEM SRL" (CUI 22460883) in baza folosita de preview-ul 5087 (`blazorstoc_test`), nu in baza exportata in `database/dev-data`.

## Finalizat la 06.10.2026 10:20 - Comutatoare On/Off in locul casetelor de bifat si selectie pe randuri (fost Task 2 din TODO)

- **Regula (permanenta, in `CLAUDE.md`):** nicio casuta de bifat; orice bifare este `Components/Shared/ToggleSwitch.razor` (aspectul „Activ / Inactiv" din lista de sabloane: `Value`/`ValueChanged` sau `@bind-Value`, `Compact` fara textul starii, `Mixed` pentru selectie partiala, `OnText`/`OffText`). Inlocuite in: lista de sabloane, editorul de sabloane (campuri, coloane, „Folosit la import", „Arata toate campurile"), preluare factura, Inventar si Preluare inventar (selectii), contracte si mentenanta, ANAF, utilizatori, sabloane de notificari, selectorul de proiect. Starea partiala nu mai foloseste JS (`wwwroot/checkbox-indeterminate.js` sters).
- **Alternative alese (fara intrebari ramase):** vizibilitatea straturilor de pe pagina de factura (camp antet, cap de tabel, coloane) = butoane cu `aria-pressed`; selectia pe randuri de tabel (Inventar subcategorii, Preluare inventar, Preluare factura) = `Components/Shared/RowSelect.razor` (marcaj rotund cu bifa) + clic oriunde pe rand (`tr.selectable-row`) + „Selecteaza tot" in antet; filtrele „Arata si contractele Off" raman comutatoare.
- **Neschimbate:** comutatoarele mari `.toggle-switch` deja existente (arata parola, coordonate, activ la pinuri de harta, curatare cheie, notificari - purge).
- **Teste:** suita completa 837 de verificari; `PickupWizardChecks` (selectia pe randuri). Verificat in browser: Preluare factura si Inventar (comutator, selectie pe categorii).

## Finalizat la 06.10.2026 12:30 - Furnizori (Administrare), facturi de furnizor si intrari in stoc legate de factura

Cerut de utilizator la 06.10.2026 (verificarea fluxului, apoi deciziile: facturile se implementeaza, intrarile sunt legate de factura sau libere, CUI negasit in ANAF se accepta manual cu avertizare, furnizori externi UE acceptati, stergere doar de administrator si doar fara facturi/miscari legate).
- **Registru de furnizori:** `Services/Suppliers.cs` (reguli, validari, surse de date), `MariaSupplierRepository.cs`, pagini `Components/Pages/Suppliers.razor` (`/furnizori`: tabel cu cautare, filtru „doar cei de verificat", iconite editeaza/sterge), `SupplierEditor.razor`, `SupplierDetail.razor` (`/furnizori/{id}`: date, sursa, facturile furnizorului); intrare in meniul Administrare si card in pagina principala. Cheia furnizorului este **CUI-ul** (cifrele, fara RO si zerouri; la alt stat UE codul de TVA cu prefix de tara), nu perechea nume + CUI; numele este doar o data. Doar denumirea si CUI-ul sunt obligatorii. Cifra de control a CUI-ului se verifica (prinde greseli de tastare si de OCR). Utilizatorul obisnuit adauga si editeaza; stergerea este numai a administratorului (arhivare cu motiv) si doar daca furnizorul nu are facturi, intrari prin facturi sau sabloane de factura (dupa CUI); pictograma de stergere este dezactivata cu explicatie. Tara si CUI nu se mai schimba cat furnizorul este folosit.
- **Sursa datelor (5 stari):** preluat din ANAF (nemodificat), preluat din ANAF si editat manual (modificarea oricarui camp preluat), introdus manual - ANAF indisponibil, introdus manual - CUI negasit in ANAF, introdus manual (furnizori UE, niciodata interogati). Un furnizor nou din Romania este verificat in ANAF la salvare: daca ANAF raspunde, formularul se completeaza si se afiseaza inainte de salvare; daca nu raspunde sau nu cunoaste CUI-ul, se salveaza ca manual cu motivul. „Preia din nou din ANAF" la editare face reverificarea (jurnal propriu). `AnafService.LookupCompanyAsync` intoarce acum `AnafLookupOutcome` (Found/NotFound/InvalidCui/Unavailable); „CUI in lista notFound" se deosebeste de o pana a serviciului; interogarea din formular are termen de 12 s.
- **Facturi:** tabelul `supplier_invoices` (furnizor, numar, data emiterii; unic pe furnizor + numar, fara spatii/litere mari/mici) si `stock_movements.invoice_id` (nul = intrare libera); migrarea 13 (si `archive_suppliers`, `archive_stock_movements.invoice_id`); `Services/SupplierInvoices.cs`, `MariaSupplierInvoiceRepository.cs`. Miscarile afiseaza factura si furnizorul (pagina de miscari a produsului) si jurnalul lor le numeste.
- **Preluare factura (wizard):** numarul facturii, CUI-ul furnizorului si data emiterii se verifica in **pasul 2**, in campuri editabile marcate „neverificat"; fiecare se confirma separat cu un comutator, iar editarea unui camp il readuce la „neverificat"; fara cele trei confirmari nu se trece la pasul 3 (care arata doar rezumatul). Furnizorul se gaseste dupa CUI; daca nu e in registru se poate adauga din fereastra (formular precompletat, ANAF interogat imediat; un CUI cu cifra de control gresita este semnalat si nu se trimite la ANAF). La finalizare factura se inregistreaza o singura data si toate intrarile i se leaga.
- **Preluare partiala si erori OCR:** o factura deja preluata (acelasi furnizor si numar, in orice scriere) nu se mai refuza: preluarea continua pe ea, se listeaza ce s-a preluat, produsele deja preluate sunt marcate si se sar daca nu se alege „se preia din nou". Daca numarul nu exista dar exista unul asemanator (confuzii OCR O/0, I/1, S/5 ..., sau o cifra in plus/minus) la acelasi furnizor si aceeasi data, se ofera factura existenta („Da, este factura ..."); pentru scanari se avertizeaza sa se verifice numarul.
- **Jurnal (actiuni exacte):** „Adaugare furnizor", „Modificare furnizor" (valoare veche si noua, sursa), „Reverificare furnizor ANAF", „Inregistrare factura furnizor", plus „Stergere" arhivata; tipuri `Furnizor` si `FacturaFurnizor`, in filtrele jurnalului; evenimentele furnizorului duc la `/furnizori/{id}`.
- **Teste:** `tests/BlazorStoc.Checks/SupplierChecks.cs` (reguli, formular cu ANAF in toate cele 4 feluri, wizardul: confirmari pe camp, preluare partiala, OCR, furnizor nou) si sectiunea MariaDB „Suppliers and invoices" din `MariaExtendedChecks.cs` (cheie unica, concurenta, surse, versiuni, jurnal, facturi, intrari legate, blocari la stergere, sabloane, arhiva).
- **Neverificat / ramas:** verificarea in browser cu ANAF real (disponibil / indisponibil / CUI necunoscut), selectarea furnizorului din registru in formularul de sabloane de facturi (acolo furnizorul se scrie tot ca text), reverificarea ANAF in lot a furnizorilor „de verificat", legarea intrarilor libere existente de o factura dupa fapt; vezi `docs/TESTE_RAMASE.md`.

## Finalizat la 06.10.2026 12:20 - Beneficiari: cheia unica a CUI-ului fara prefixul RO
- `BeneficiaryRules.IdentityKey` (`Services/Beneficiaries.cs`) foloseste pentru persoana juridica cifrele CUI-ului (`SupplierRules.CuiDigits`: fara RO, spatii sau zerouri la inceput), ca la furnizori: `RO123`, `ro 123` si `123` sunt acelasi beneficiar si dau mesajul de CUI duplicat. Persoana fizica isi pastreaza cheia `PF:` + nume.
- Randurile existente se rescriu la pornirea aplicatiei (`MariaSchemaMigrator.NormalizeBeneficiaryKeysAsync`, `UPDATE IGNORE`, idempotent, cu contul aplicatiei: contul de migrare nu are drept de UPDATE, deci nu a putut fi o migrare numerotata). O pereche care ar intra in conflict isi pastreaza cheia veche si ramane de curatat manual.
- Test: `SupplierChecks.Rules` („Beneficiaries: RO123 and 123 are the same key"). Neverificat pe MariaDB: crearea unui beneficiar cu CUI existent scris altfel, in browser.

## Finalizat la 06.10.2026 11:30 - Mișcări de stoc: avertizarea de modificări nesalvate peste dialogul de editare, dialogul se închide la părăsire; reguli de economie de tokeni

- **Defecte (verificate in browser pe `/produse/1/miscari`):** (1) avertizarea „Editarea nu a fost finalizata" se desena sub dialogul de editare al miscarii (ambele `delete-overlay`, `z-index: 20`, avertizarea fiind mai sus in pagina) si nu putea fi apasata; (2) dupa „Paraseste editarea fara salvare" dialogul de editare ramanea deschis (acelasi tipar ca la categorii: `Discard` apelat din alta componenta fara re-randare).
- **Corectie:** `UnsavedChangesDialog` are clasa `unsaved-overlay` (`z-index: 70` in `wwwroot/app.css`); `ProductMovements.DiscardEditAsync` si `DiscardAddAsync` apeleaza `InvokeAsync(StateHasChanged)`. Fara test automat (dependente multe; suprapunerea nu se vede in bUnit); verificat in browser inainte si dupa.
- **Task nou in TODO:** „Robustete la erori si la caderea aplicatiei pe server" (supervizor, jurnal in fisier, ErrorBoundary, /health, sarcini fara asteptare).
- **Reguli:** `CLAUDE.md` primeste „Economie de tokeni" (iesire filtrata, teste tintite, citiri pe intervale, un singur build, verificari in browser cu text, sesiune noua cand contextul nu mai e necesar).

## Finalizat la 06.10.2026 12:00 - Valoarea unui camp citit la dreapta etichetei se opreste la bara verticala

- **Defect:** in descrierea intrarii, „Moneda" aducea si „Pagina 1 din 1" (rand de factura „Moneda: RON | Pagina 1 din 1"): `InvoiceTemplateEngine.WordsRightOf` lua tot restul randului pana la un spatiu mare.
- **Corectie:** citirea se opreste la un cuvant „|" (bordura/linia citita de OCR ca token) - `Services/Invoices/InvoiceTemplates.cs`; sabloanele deja salvate dau valoarea corecta fara refacere (citirea se face la fiecare aplicare). Test in `InvoiceChecks.cs`; suita completa 899 de verificari trec.
- **Limita:** daca OCR nu citeste bara, valoarea tot preia restul randului (se ingusteaza campul pe pagina).

## Finalizat la 06.10.2026 15:24 - Legatura sablon-furnizor, recunoasterea furnizorului si imagini ale regiunilor la pasul 2

- **Furnizor legat de sablon:** `supplier_id` pe sabloane (migrarea 14, fara UPDATE pentru migrator; legarea sabloanelor existente se face cu contul aplicatiei), redenumirea furnizorului se propaga in sablon si in descrierea intrarii; popup „+ Adauga furnizorul" in salvarea sablonului (CUI-ul din campuri devine cel al furnizorului); „Leaga de furnizor" in lista de sabloane; actiuni de jurnal exacte (`RenameInvoiceTemplateSupplier`, `LinkInvoiceTemplateSupplier`, `AddSupplierAlias`, `RemoveSupplierAlias`).
- **Recunoastere unificata:** `SupplierRecognizer` (CUI, nume fara forma juridica, alias, potrivire aproximativa tolerata la OCR) cu metoda si incredere; alias-uri (tabel `supplier_aliases`, migrarea 15), jurnal de recunoastere (`supplier_recognitions`, migrarea 16, coloana „Sablon schimbat" migrarea 17, export CSV), alias dintr-un clic, alegere automata a sablonului, cache de registru pe circuit. Tabelele noi sunt in lista de backup/restore.
- **Motorul de citire:** „Seria X nr. Y" nu mai confunda seria cu numarul; datele cumparatorului nu se mai citesc (nici in sablon: au iesit meaningurile `buyer.*`, grupul „Beneficiar", si liniile din blocul cumparatorului).
- **Pasul 2 al preluarii:** CUI-ul este verificat de la sine cand furnizorul este in registru sau tocmai a fost adaugat; numarul si data raman de verificat, cu imagine decupata din PDF a regiunii din care s-au citit (`InvoiceRegionPicture`); randurile cu valori necitite ca numar arata imaginea randului, cu celulele incadrate.
- **Mediu local:** pasul 3 pica cu `ColumnAccessDenied` cand contul `blazorstoc_restore` (definer al declansatoarelor) nu avea SELECT; s-a dat din nou `GRANT SELECT` (ca in `create-restore-account.sql`). `tools/clear-suppliers-dev.sql` goleste furnizorii, facturile si miscarile legate (rulat de utilizator, doar baza de dezvoltare).
- **Verificari:** suita completa 915 de verificari trec, 0 esecuri; neverificat in browser: imaginea randului din tabel.

## Finalizat la 06.10.2026 - Dezvoltare doar pe Release

- `BlazorStoc.csproj`: `Configurations` = Release si configuratia implicita (sau Debug) devine Release; un `dotnet build` fara parametri construieste Release. Un `-c Debug` scris explicit nu poate fi blocat din proiect, deci regula ramane: nu se mai genereaza build Debug in aceasta faza (folderele Debug generate au fost sterse).

## Finalizat la 07.10.2026 08:54 - Pagina Facturi (consultare) in Administrare si pe pagina principala

- **Ce s-a implementat:** pagina `/facturi` (`Components/Pages/Invoices.razor`), vizibila tuturor utilizatorilor autentificati, cu intrare in meniul Administrare (intre Furnizori si Vehicule) si card pe pagina principala. Lista tuturor facturilor preluate (numar, furnizor cu link, data emiterii, intrari in stoc, preluata de, la data), casete de rezumat, filtre (text, furnizor, interval de date, doar fara intrari) si, la deschiderea unui rand, intrarile din stoc ale facturii.
- **Fisiere:** `Services/SupplierInvoices.cs` (`GetAllAsync` in `ISupplierInvoiceRepository`, `SupplierInvoiceSearch.Filter`), `Services/MariaSupplierInvoiceRepository.cs`, `MainLayout.razor`, `Dashboard.razor`, depozitul din memorie al testelor.
- **Decizii (utilizator, 07.10.2026):** etapa 1 doar consultare; ulterior mutarea pe alt furnizor si, la ștergere, blocarea facturilor cu intrari in stoc; pagina vizibila tuturor.
- **Verificari:** build Release reusit; testul filtrului trece, fara esecuri in suita; neverificat in browser (aspect, deschiderea intrarilor).

## Finalizat la 07.10.2026 - Facturi: corectare, mutare pe alt furnizor si stergere (administrator)

- **Ce s-a implementat:** in `/facturi`, administratorul poate corecta numarul, data emiterii si furnizorul unei facturi (panou cu motivare, text automat din modificari) si poate sterge o factura fara intrari in stoc (dialog cu motiv). O factura cu intrari in stoc nu se sterge (butonul spune de ce). Ceilalti utilizatori raman pe consultare.
- **Fisiere:** `Services/SupplierInvoices.cs` (`UpdateAsync`, `DeleteAsync`, `SameAs`, `Changes`, mesaje), `Services/MariaSupplierInvoiceRepository.cs` (tranzactie serializabila, verificare ca factura nu s-a schimbat intre timp, duplicat dupa `NumberKey`, numararea intrarilor sub blocare), `Components/Pages/Invoices.razor`, `AuditTrail.cs`, `AuditFilters.cs`.
- **Jurnal:** „Modificare numar factura”, „Modificare data factura”, „Mutare factura la alt furnizor” (cate un eveniment pentru fiecare fel de schimbare, cu valoarea veche si noua si motivul) si „Stergere” cu identificarea facturii si motivul; actiunile sunt in filtrul paginii Audit si in `IsCreateOrEdit`.
- **Verificari:** build Release reusit; teste noi (corectare, copie veche, numar duplicat, motiv lipsa, actiuni de jurnal, stergere blocata/permisa) trec, fara esecuri; neverificat in browser si pe MariaDB reala (SQL-ul din `UpdateAsync`/`DeleteAsync` nu are test de integrare).

## Finalizat la 07.10.2026 - Facturi: produsele preluate se vad intr-o fereastra, cu link catre pagina produsului

- Pagina `/facturi`: numarul facturii este link; la apasare se deschide o fereastra (stilul `delete-overlay`) cu produsele preluate din factura (produs, cantitate, data intrarii). Numele produsului duce la pagina de intrari a produsului (`/produse/{id}/miscari`). Randul expandabil si butonul sageata au fost scoase.
- Neverificat in browser (aspectul ferestrei).

## Finalizat la 07.10.2026 09:32 - Facturi: numarul facturii ca buton (popup cu produsele)

- Numarul facturii din /facturi este buton stilizat ca link (button.link-like in app.css), nu <a href="#">: linkul cu # era interceptat ca navigare si popup-ul nu se deschidea.
- Verificat de utilizator in preview: popup-ul cu produsele preluate se deschide.

## Finalizat la 07.10.2026 10:20 - Intrari libere, furnizor/factura pe pagina de miscari, atasare la factura, factura asteptata

- Pagina produsului: coloana FURNIZOR / FACTURA, filtre Cu factura/Libere/furnizor; formular de provenienta (intrare libera cu motiv, factura existenta, factura noua manual, Preia din PDF); migrarea 18 (free_entry_type, free_supplier_id, reference, supplier_invoice_lines); avertisment cu motiv la produs repetat pe factura si la depasirea cantitatii facturate (serviciu, jurnal 'Intrare dublata pe factura (confirmat)'); atasare/detasare intrari de factura (administrator, jurnal + istoric); fila 'Intrari fara factura' pe /facturi cu asociere in lot; 'Adauga produs manual' pe fereastra facturii; potrivire la preluarea facturii (leaga intrarea libera existenta); notificare 'Factura asteptata' pe grup furnizor+data cu sablon in Setari (prag implicit 7 zile inainte de termenul de 14 zile); contor pe pagina principala.

## Finalizat la 07.10.2026 10:29 - Drepturi migrator pe blazorstoc_test si verificare intrari libere

- Contului blazorstoc_migrator i s-au acordat din nou drepturile DDL pe blazorstoc_test; migrarea 18 aplicata; sectiunea MariaDB 'Free entries' trece (951 PASS, 0 erori).

## Finalizat la 07.10.2026 11:46 - Regularizare stoc negativ, ieșiri peste stoc, scenarii de utilizare intrari/iesiri

- Operatia RegularizeNegativeStockAsync (corectie la cantitatea reala din depozit sau 0), panou comun NegativeStockPanel in formularul produsului, preluarea facturii si dialogul de produs manual; banda de regularizare pe pagina produsului; ieșirea peste stoc permisa, marcata calculat (peste stoc), filtru si nota in formular, acțiuni de jurnal exacte; taburi in selectorul de proveniență. Teste: sectiunea MariaDB Usage scenarios (15 scenarii), verificari de componenta pentru panou si selector; gasit si corectat ValueExpression lipsa in panou.

## Finalizat la 07.10.2026 12:55 - Iesiri: jurnal pe destinatie, referinta, filtre, iesire dublata, folosire din vehicul peste cantitate

- Jurnal exact pe destinatie: Iesire spre beneficiar / spre vehicul, Vanzare generica, Corectie stoc, Iesire dublata (confirmat); cand iesirea e peste stoc, detaliile contin Peste stoc: N (ExitOverStock ramane doar pentru intrarile vechi); actiunile sunt si in filtrul Audit (si cele lipsite pana acum pentru intrari libere).
- Referinta (aviz, bon, numar predare) permisa si la iesire: camp in formular si editare, afisata in tabel, in istoric si in jurnal; fisiere: Services/StockMovements.cs, MariaStockMovementRepository.cs, ProductMovements.razor.
- Filtre pe iesiri: destinatie, beneficiar, vehicul (optiunile vin din iesirile produsului); StockMovementQuery si StockMovementPage extinse.
- Iesire dublata: aceeasi iesire (produs, cantitate, destinatie, beneficiar/proiect/vehicule, ziua) cere motiv (DuplicateExitWarningException, panou in formular).
- Folosirea dintr-un vehicul peste cantitatea din masina (beneficiar, vanzare, corectie) se inregistreaza si se marcheaza peste stoc (OverStockExits tine soldul pe vehicul); transferurile si restituirile raman verificate; verificarea de negativ pe vehicul compara cu starea anterioara (EnsureVehicleStocksNotWorseAsync), deci un vehicul deja negativ nu blocheaza alte mutari.
- Verificari: sectiunea MariaDB Exit flow (9 verificari), Usage scenarios si suita in memorie (926) trec; nu s-a verificat vizual in browser.

## Finalizat la 07.10.2026 13:06 - Director Teste utilizator: ghiduri de testare pe componenta

- Director "Teste utilizator" cu 11 fisiere pe componenta (index 00_CUM_SE_FOLOSESTE.md): pasi, rezultat asteptat si coloana Rezultat pentru modificarile recente (intrari/iesiri, facturi, furnizori, preluare factura, jurnal etc.) si fluxul de baza.

## Finalizat la 07.10.2026 13:27 - Lista De regularizat, cauza iesirii peste stoc, notificare, contor, inventar, reimprospatare fara licarire

- Cauza optionala a iesirii peste stoc (enum OverStockCause: Intrare neoperata / Stoc gresit in baza; migrarea 19, coloana stock_movements.over_stock_cause): camp in formularul de iesire si de editare, afisata in tabel, Istoric si jurnal; pastrata doar daca iesirea chiar depaseste stocul (altfel se sterge). Fisiere: Services/StockMovements.cs, MariaStockMovementRepository.cs, MariaSchemaMigrations.cs, Components/Pages/ProductMovements.razor.
- Lista De regularizat: tab nou pe /produse (Components/Shared/ToRegularizeTab.razor): produse cu stoc negativ dupa iesiri peste stoc, cu cauza, data primei iesiri neacoperite si vechimea; filtre pe cauza si vechime; actiunea Regularizeaza reutilizeaza NegativeStockPanel si RegularizeNegativeStockAsync. Calcul intr-o singura trecere (StockMovementRules.UnresolvedOverStock, MariaStockMovementRepository.ReadToRegularizeAsync, GetToRegularizeAsync in IStockMovementRepository).
- Contor pe pagina principala; sursa de notificari OverStockSource (Services/OverStockNotifications.cs, cheie stoc.iesiri-peste-stoc, termen = prima iesire + 14 zile, prag implicit 7 zile, se inchide singura); inventarul listeaza primele produsele cu stoc negativ.
- Reimprospatare automata fara licarire: ProductMovements.RefreshSilentlyAsync (fara spinner, redesenare doar daca s-au schimbat datele) si UserDetail (fara spinner); celelalte pagini aveau deja reimprospatare silentioasa.
- Decizii (utilizator): 4 verificari automate (cauza, lista, notificare, regularizare), suita completa doar la commit. Neverificat: aspectul in browser, preluarea inventarului pentru produse negative.

## Finalizat la 07.10.2026 13:36 - Operatia de iesire si iesirea multipla (cosul de iesiri)

- Operatia de iesire: orice iesire apartine unei operatii (coloana stock_movements.operation_id, migrarea 20; operatia are id-ul primei iesiri, o iesire simpla este o operatie cu o linie, miscarile vechi raman fara). Jurnalul arata Operatie: #id pe fiecare iesire.
- Iesire multipla: pagina /iesiri/multipla (Components/Pages/ExitOperation.razor; meniu Produse si buton pe pagina Produse): destinatie, data si referinta comune, mai multe produse cu cantitate, sursa (depozit sau masina) si descriere; ExitDestinationPicker primeste ShowSource=false. Previzualizare (PreviewExitOperationAsync: aceleasi verificari intr-o tranzactie anulata) cu rezumat al depasirilor de stoc (cauza optionala) si al iesirilor repetate (motiv), apoi CreateExitOperationAsync: tot sau nimic, produsele blocate in ordinea id, mesajele cu numarul liniei.
- Refactorizare: CreateAsync foloseste InsertMovementAsync/RecordCreatedAsync (aceeasi logica pentru o miscare si pentru fiecare linie a operatiei).
- Unealta de teste: grupul CHECKS_ONLY=maria (run-checks.ps1 -Mode maria -Section ...) ruleaza numai sectiunile MariaDB, nu toata suita in memorie.
- Verificari: 4 verificari noi (grupare + jurnal, tot sau nimic, previzualizare fara salvare, linie repetata cu motiv si linie peste stoc); sectiunile Exit flow, Usage scenarios, Free entries trec. Neverificat in browser.

## Finalizat la 07.10.2026 13:46 - Bon de consum, storno de operatie, retur legat de iesire si consum net

- Bon de consum / aviz de predare: PDF al unei operatii de iesire (Services/ConsumptionNotePdfWriter.cs, acelasi font PT Sans ca la inventar), servit la /api/iesiri/{operatie}/bon.pdf (autentificat); buton Bon pe randul iesirii si link dupa salvarea iesirii multiple. Contine destinatia, beneficiarul cu CUI, proiectul, referinta, produsele cu cantitate si sursa, casete de semnatura, marcajul OPERATIE STORNATA cand e cazul.
- Storno de operatie: VoidExitOperationAsync (migrarea 21: voided_utc, void_reason, voided_by): toate iesirile operatiei se marcheaza stornate cu motiv, stocul se reface, cantitatile din masini se calculeaza fara randurile stornate (toate interogarile relevante exclud voided_utc), refuz daca operatia are retururi sau daca o masina ar ramane negativa; iesirile stornate raman ca urma (taiate in tabel, fara editare/stergere), istoric pe fiecare rand, jurnal Stornare operatie de iesire. Butonul StorneazÄƒ pe pagina produsului.
- Retur legat de iesire: intrarea libera Primit de la beneficiar poate fi legata de o iesire spre beneficiar (return_of_movement_id): partial permis, nu depaseste ce a ramas, jurnal Retur de la beneficiar; lista de iesiri returnabile in EntryOriginPicker. Consum net (iesiri minus retururi) pe pagina proiectului si a beneficiarului (Components/Shared/NetConsumptionSection.razor; GetNetConsumptionAsync).
- Iesirile din transferurile de pe pagina vehiculului primesc si ele o operatie (id-ul primei linii).
- Verificari: 4 verificari noi (storno, retur partial, consum net, bonul generat citit cu PdfPig) in sectiunea Storno, return, net consumption, consumption note; sectiunile Exit operation, Exit flow, Usage scenarios, Free entries, To regularize si testele de componente trec. Neverificat in browser (aspect bon, butoane, dialog storno, sectiunea Consum net).

## Finalizat la 07.10.2026 13:55 - Nomenclator: Tipuri de sisteme

- Nomenclator Tipuri de sisteme: pagina /nomenclator (Components/Pages/SystemTypes.razor, doar administrator; intrare in Administrare si card pe pagina principala): adaugare, redenumire, ordine (sus/jos), Activ/Inactiv (fara stergere), denumiri alternative (CCTV = TVCI). Nu exista nomenclator de unitati de masura (decizie utilizator).
- Fisiere: Services/SystemTypes.cs (reguli: cheie fara litere mari/mici, diacritice si separatori, valabila pentru denumiri si denumiri alternative), Services/MariaSystemTypeRepository.cs (versiune pe fiecare tip, tranzactii serializabile, scriere doar pentru administrator, citire pentru operatori; FindAsync dupa nume sau denumire alternativa), migrarea 22 (system_types, system_type_aliases).
- Jurnal exact: Adaugare tip de sistem, Modificare denumire, Activare, Dezactivare, Schimbare ordine, Adaugare/Stergere denumire alternativa; entitatea TipSistem in filtrele jurnalului, cu link catre /nomenclator.
- Verificari: 4 verificari noi (unicitate, denumiri alternative, dezactivare/ordine/versiune veche, jurnal), testele de componente trec. Neverificat in browser.

## Finalizat la 07.10.2026 14:00 - Componente pe proiect (tipuri de sisteme, stari, arhivare)

- Componente pe proiect: un proiect are componente = tipuri de sisteme din Nomenclator, alese la crearea proiectului (comutatoare in ProjectEditor, adaugate dupa salvare) si gestionate pe pagina proiectului in sectiunea Componente (Components/Shared/ProjectComponentsSection.razor): adaugare din tipurile active nefolosite, stare simpla (Ofertata, In executie, Predata, Inchisa), scoatere = arhivare cu motiv (nu stergere), reactivare, comutator pentru arhivate.
- Fisiere: Services/ProjectComponents.cs, Services/MariaProjectComponentRepository.cs (versiune pe componenta, tranzactii serializabile, drepturi ca la proiecte), migrarea 23 (project_components, FK cascada la stergerea proiectului, RESTRICT spre tipul de sistem, unic pe proiect + tip). Serviciile se rezolva la cerere (IServiceProvider) ca sa nu se strice paginile in teste.
- Jurnal exact, inregistrat la proiect: Adaugare componenta proiect, Modificare stare componenta proiect, Arhivare componenta proiect (cu motiv), Reactivare componenta proiect; filtre si link catre proiect.
- Neimplementat inca (taskurile urmatoare): oferta, necesarul/predatul/deficitul pe componenta, eliberarea rezervarilor la inchidere/scoatere. Cunoscut: componentele alese la creare se adauga dupa salvarea proiectului; la esec proiectul ramane si se adauga ulterior.
- Verificari: 4 verificari noi (adaugare cu refuz tip inactiv/repetat, stare + versiune veche, arhivare cu motiv, reactivare, jurnal); testele de componente trec. Neverificat in browser.

## Finalizat la 07.10.2026 14:17 - Oferte: sabloane de devize-oferta xlsx

- Modul Oferte, sabloane de devize-oferta (.xlsx): pagina /oferte/sabloane (Components/Pages/OfferTemplates.razor; intrare Oferte in meniu si card pe pagina principala). Lista de sabloane, editor cu previzualizarea foii (litere de coloana, coloanele alese colorate), propunere automata din fisierul de proba, Verifica pe fisier, activ/inactiv, stergere (administrator).
- Cititor xlsx propriu, fara biblioteca (Services/Offers/XlsxReader.cs): foi, texte comune/bogate/inline, numere, celule imbinate (valoarea in celula stanga-sus); .xls vechi nu se citeste (mesaj). Sablon (Services/Offers/OfferTemplates.cs): campurile de antet dupa eticheta (la dreapta sau sub ea), tabelul dupa etichetele coloanelor din antet (repetat pe sectiune), coloane alese dupa litera (Nr., Tip produs, Denumire, Unitate, Cantitate; preturile si TVA nu se citesc), sectiuni importate/neimportate dupa nume, randuri ignorate (Total, Fara TVA; potrivire pe cuvinte, Totalizator nu e ignorat), unitate folosita doar ca sa se recunoasca liniile pe bucati (restul: in afara stocului), alegerea automata a sablonului dupa etichete.
- Persistenta: Services/Offers/MariaOfferTemplateRepository.cs, migrarea 24 (offer_templates, definitia ca JSON, versiune pe sablon, nume unic fara litere mari/mici si diacritice); jurnal exact: Creare, Modificare (cu ce s-a schimbat), Activare, Dezactivare, Stergere sablon oferta; entitatea SablonOferta in filtre, cu link.
- Verificat pe cele 5 oferte reale .xlsx de proba din D:\_BlazTest (OFFER_SAMPLES_DIR, nu sunt in repository): un sablon propus din prima le citeste pe toate. RaportOferta Efr.xls este in format vechi (neacceptat, cum cere taskul: initial doar xlsx).
- Verificari: 4 verificari in memorie (cititor, aplicare sablon, sectiune necunoscuta/coloane propuse, alegere dupa etichete; fixtura generata in teste) + 2 pe MariaDB (salvare/refuz/jurnal, modificare/versiune veche/dezactivare); testele de componente trec. Neverificat in browser (editorul).

## Finalizat la 07.10.2026 14:29 - Oferte: preluarea devizului-oferta (asistent, beneficiar, proiect, componenta, linii, revizii)

- Preluarea devizului-oferta: asistent in 5 pasi /oferte/preluare (Components/Pages/OfferPickup.razor, meniu Oferte): fisier + sablon ales dupa etichete, beneficiar, proiect + componenta, linii, rezumat. Beneficiarul se recunoaste dupa denumiri alternative din oferte anterioare sau se propune dupa asemanare (OfferBeneficiaryMatcher: forme juridice ignorate, la persoane fizice se arata CUI-ul), cu cautare in toti beneficiarii si â€žBeneficiar nouâ€ in fereastra cu formularul existent (BeneficiaryEditor primeste InitialName). Denumirea din oferta se poate retine ca denumire alternativa.
- Proiect existent sau nou (titlul ofertei), componenta din categoria ofertei prin Nomenclator (tip de sistem sau denumire alternativa); componenta se adauga la proiect sau se reactiveaza. Liniile in bucati: potrivire cu catalogul pe tot textul denumirii (OfferProductMatcher: codurile de model cantaresc triplu, numele intreg continut = 100%), legaturi retinute din oferte anterioare (offer_line_matches), produs nou prin formularul existent de produs, â€žde achizitionatâ€ implicit; liniile cu alta unitate sunt marcate â€žin afara stoculuiâ€ (stocul tine doar bucati).
- Revizii: acelasi numar de oferta = revizia urmatoare, cu diferentele afisate (adaugate, scoase, cantitate schimbata; OfferDiffRules); iesirile existente ale proiectului nu se leaga automat. Persistenta: Services/Offers/MariaOfferRepository.cs (oferta si liniile intr-o tranzactie), migrarea 25 (offers, offer_lines, offer_line_matches, beneficiary_aliases). Jurnal la proiect: Preluare oferta, Revizie oferta (cu diferentele), Legare linie oferta de produs (cate una pe linie), Adaugare denumire alternativa beneficiar.
- Verificari: 1 verificare in memorie (potrivire produse, beneficiari, diferente) + 3 pe MariaDB (preluare cu proiect/componenta/linii/jurnal, revizie cu diferente si potriviri retinute, refuzuri); testele de componente trec. Neverificat in browser (asistentul), iar proiectul/componenta se creeaza chiar la â€žPreia ofertaâ€, imediat inaintea ofertei.

## Finalizat la 07.10.2026 14:43 - Situatia proiectului pe componente

- Pagina /proiecte/{id}/situatie: pe fiecare componenta si linie din ultima revizie a ofertelor, necesar, predat (iesiri minus retururi, repartizat pe liniile care cer produsul), din stoc (stoc negativ = 0), deficit si stare (Acoperit/Partial/Lipsa/In afara stocului); produsele predate care nu sunt in oferta apar la "In afara ofertei" la nivel de proiect (iesirile nu sunt inca legate de componente); lista de achizitie grupata pe ultimul furnizor al produsului (factura sau intrare libera), fara pret.,Export PDF /api/proiecte/{id}/situatie.pdf si CSV /api/proiecte/{id}/situatie.csv; link in ProjectPage; coloana "Predat X din Y" in ProjectComponentsSection. Fisiere: Services/ProjectSituation.cs (reguli pure, CSV), MariaProjectSituationReader.cs, ProjectSituationPdfWriter.cs, Components/Pages/ProjectSituationPage.razor, Program.cs. Fara migrare noua, fara eveniment de jurnal (citire).,Verificari: -Group offers (3 verificari noi pure) si -Mode maria -Section "Offer import" (o verificare noua cu iesire, retur, stoc) trecute; neverificat in browser.

## Finalizat la 07.10.2026 14:55 - Legarea iesirilor de componente si regula de scoatere a componentei

- Migrarea 26: stock_movements.project_component_id, outside_offer, component_settled. O iesire spre beneficiar cu proiect se leaga de componenta: aleasa de utilizator (selectorul Componenta din formularul de iesire si din Iesire multipla, ExitComponentChoice.razor), automat daca produsul e in oferta unei singure componente, "in afara ofertei" daca proiectul are oferte dar produsul nu e in niciuna, refuzata cu mesaj daca e in mai multe si nu s-a ales. Alegerea explicita acopera si produsul echivalent.,Scoaterea componentei cu iesiri nelamurite (ramas la beneficiar > 0) e blocata (ProjectComponentHasExitsException); dialogul din ProjectComponentsSection cere pe fiecare produs: retur in depozit (intrare legata de iesire), ramas la beneficiar, mutat pe alta componenta sau consumat; patru actiuni noi de jurnal (AuditActions.ComponentExit*, in filtru). Situatia proiectului foloseste legatura pentru predat/in afara ofertei pe componenta. Intrarile NU se leaga de oferta (ramane nefacut).,Verificari: -Mode maria -Section "Offer import" (11 trecute, 3 noi: legare automata/in afara ofertei, produs in mai multe componente + blocare, lamurire cu cele 4 optiuni), "Storno" si "omponent" trecute; migrarea 26 aplicata pe blazorstoc_test; neverificat in browser.

## Finalizat la 07.10.2026 15:13 - Rezervari pe proiect si avertismente la iesire

- Migrarea 27: project_reservations (proiect, componenta optionala, produs, cantitate); rezervarea nu schimba stocul, scade stocul liber = stoc - rezervari (niciodata sub zero). Services/Reservations.cs (reguli Free/Touched, ReservationChoice, ReservationWarningException), MariaReservationRepository.cs (Reserve cu capToFree = "Rezerva cat se poate", Reduce cu motiv), 6 actiuni noi de jurnal (Rezervare stoc, Scadere rezervare, Eliberare rezervare, Rezervare consumata prin iesire, Scadere rezervare la iesire, Rezervare eliberata la scoaterea componentei).,Iesirea din depozit spre beneficiar/vanzare consuma intai rezervarea proiectului ei; restul se compara cu stocul liber si, daca ar lua bucati rezervate de alte proiecte, arunca avertisment (nu blocheaza): continua fara sa atinga rezervarile, scade rezervarea unui proiect (cantitate + motiv) sau renunta; Iesirea multipla arata avertismentele in rezumatul de previzualizare, pe linie (ReservationWarningChoice.razor). Scoaterea componentei elibereaza rezervarile ei.,Situatia proiectului: coloanele Din care rezervat si Intrat pt. oferta, butoane Rezerva cat se poate, rezervare manuala, lista rezervarilor cu scadere; pagina produsului: Rezervat/stoc liber (ProductReservationsInfo), propuneri de rezervare dupa intrare (ReserveSuggestions), intrarea poate fi legata de oferta (EntryComponentChoice, project_component_id pe intrare).,Verificari: -Mode maria -Section "Reservations" (9 trecute: rezervare/stoc liber, consum la iesire, avertisment si scadere, eliberare la componenta, doua iesiri simultane), -Group offers (1 verificare noua pura), "Offer import" si "Storno" trecute; migrarea 27 aplicata pe blazorstoc_test; neverificat in browser. Nefacut: legarea intrarii de oferta si propunerile in fluxul de preluare a facturii (ramas ca task in TODO).

## Finalizat la 07.10.2026 15:17 - Rezervari si legarea de oferta la preluarea facturii

- Selectorul "Pentru oferta" (EntryComponentChoice, refactorizat cu ComponentId/ComponentIdChanged) in pasul 3 al preluarii facturii (InvoicePickup, camp ComponentId pe rand, trimis ca ProjectComponentId la intrare) si in InvoiceManualEntryDialog; dupa finalizarea preluarii, propunerile de rezervare (ReserveSuggestions) pentru fiecare produs preluat. Produsele noi din factura nu au selectorul (nu pot fi in oferta).,Verificari: -Mode maria -Section "Offer import" (13 trecute, o verificare noua: intrare legata de componenta, componenta scoasa refuzata, aparitia in situatie ca Intrat pt. oferta, propuneri nevide); neverificat in browser.

## Finalizat la 08.10.2026 08:45 - Completari stoc: iesire rapida, Unde sunt bucatile, completare vehicul la nivel, stoc minim, export consum, notificari de stoc

- Iesire rapida: butonul de pe fiecare rand din lista de produse deschide formularul de iesire multipla intr-un dialog (ExitOperation cu parametrii Embedded, InitialProductId, OnClosed; dialogul in Home.razor).
- Unde sunt bucatile: cardul ProductWhere pe pagina produsului (depozit, fiecare masina, predat pe beneficiar/proiect = iesiri minus retururi); IProductPlacementReader / MariaProductPlacementReader.
- Completare vehicul la nivel: tabelul vehicle_target_levels (migrarea 28), IVehicleTargetRepository / MariaVehicleTargetRepository, sectiunea Nivel tinta pe VehicleEquipmentPage; Completeaza la nivel deschide iesirea multipla cu masina si liniile lipsa (parametrul ?vehicul=); jurnal Setare/Eliminare nivel tinta vehicul.
- Stoc minim: tabelul product_min_stock (migrarea 29), ProductMinStockField pe cardul produsului, notificarea Stoc sub minim (MinStockSource; expira la data ultimei miscari sau a setarii minimului, prag implicit 0 zile; stocul comparat este cel total); jurnal Setare/Eliminare stoc minim.
- Notificari noi: Rezervare fara miscare (StaleReservationSource, 30 de zile fara modificare) si Deficit la un proiect cu termen apropiat (ProjectDeficitSource: termen setat pe pagina situatiei proiectului, tabelul project_deadlines, deficit = lista de achizitie nevida; prag implicit 14 zile); jurnal Setare/Eliminare termen proiect. Sabloanele se creeaza ca la celelalte surse (Setari -> Notificari).
- Export consum: pagina /consum (meniul Produse), filtre beneficiar, proiect, perioada, tabel si CSV la /api/consum.csv (MariaConsumptionReader, ConsumptionExportRules.ToCsv).
- Verificari: build Release; -Mode components 185 trecute; -Mode maria 1518 trecute (sectiuni noi: Vehicle target levels, Stock alerts; verificare noua in Reservations); migrarile 28 si 29 aplicate pe BlazorStoc, tabelele create direct pe blazorstoc_test.

## Finalizat la 08.10.2026 08:57 - Aliniere estetica in formulare si liste derulante fara contur gros

- wwwroot/app.css: comutatoarele din .editor-grid/.anaf-grid stau pe linia casetelor (min-height 39px, align-self end); randurile .filters au casetele pe aceeasi linie (align-items flex-end, ex. filtrele din Facturi); select:focus fara contur gros, doar bordura verde subtire.
- Reguli noi in CLAUDE.md (elemente alaturate in formulare; liste derulante fara contur gros).
- Verificari: parcurgere automata cu script in browser a formularelor si filtrelor din 11 pagini (editoare deschise), fara nealiniere ramasa; ANAF/Notificari/Utilizator confirmate vizual de utilizator.

## Finalizat la 08.10.2026 09:02 - Campuri de editare active fara contur gros

- wwwroot/app.css (reguli comune la sfarsit): input/select/textarea la focus fara outline, cu bordura verde 1px si umbra 1px; .search-box si campul interior evidentiate pe container (:focus-within); .clipboard-zone/.file-drop/.mark-field la fel; butoane si linkuri cu inel de 2px la :focus-visible; forced-colors pastreaza conturul sistemului.
- Regula in CLAUDE.md (inlocuieste regula doar pentru select).
- Verificat in browser pe Jurnal: campul de cautare nu mai are inel exterior (computed style); celelalte pagini de verificat vizual.

## Finalizat la 08.10.2026 09:04 - Pagina principala: intrari Mentenanta si Notificari cu semnalizare

- Dashboard.razor: carduri Mentenanta (/mentenanta) si Notificari (/notificari) in ordinea din meniu; cardul Notificari are data-notification-nav si triunghi ⚠, rosu cand IExpiryNotificationService.AlertCountAsync > 0 (aceeasi sursa ca meniul).
- wwwroot/notification-watch.js: apply() actualizeaza toate elementele data-notification-nav (meniu + card) la sondajul din 60 s; app.css: stil rosu pentru cardul .nav-alert.
- Decizie: Mentenanta nu semnaleaza separat (notificarile de mentenanta sunt deja in Notificari).
- Verificari: Release publicat; in browser, cu raspuns simulat count=3, meniul si cardul devin rosii fara reincarcare; fara alerte nu apare semnul.

## Finalizat la 08.10.2026 09:05 - Sabloane de facturi: scanari slabe si linii desenate (inchis, deja implementat)

- Verificat in cod la 08.10.2026: taskul era depasit de motorul geometric din 05.10.2026.
- 5.1 contrast: InvoicePdfReader (calea OCR) intinde contrastul cand InkContrast < FaintInkContrast (varianta "contrast stretched" si "stretched, without ruled lines", aleasa doar daca citeste mai bine); test cu scanare palida reala in Program.cs (~linia 1716).
- 5.2 linii desenate: InvoicePdfReader.DrawnRules (PdfPig, curse vectoriale si dreptunghiuri subtiri) si FindFaintLines (scanari) alimenteaza grila tabelului (InvoiceGridDetector, GridChecks.cs).
- Nu s-a scris cod nou; scanarea reala palida suplimentara ramane la N28 din docs/TESTE_RAMASE.md.

## Finalizat la 08.10.2026 09:09 - Robustete la erori: jurnal in fisier, /health, ErrorBoundary, sarcini fara asteptare

- Services/Robustness.cs: RollingFileLoggerProvider (logs/blazorstoc-yyyyMMdd.log, avertismente si erori cu stack trace, retentie 14 zile configurabila), handlere AppDomain.UnhandledException si TaskScheduler.UnobservedTaskException, Task.FireAndForget(logger, descriere); AddFileLogging in Program.cs; logs/ in .gitignore.
- Program.cs: /health anonim (SELECT 1; 200 sau 503 fara detalii), /health/live ramane.
- MainLayout.razor: ErrorBoundary in jurul @Body cu buton Reincarca pagina, refacut la schimbarea paginii. FireAndForget aplicat in paginile cu sondaje periodice, Home (bataia de inima), layout si UnsavedChangesHost; nu exista async void in cod.
- Supervizor: doar reteta (Task Scheduler/NSSM, systemd) in docs/SUPERVIZOR_SI_JURNAL.md; nu s-a instalat niciunul (locul instalarii neclarificat).
- Verificari: tests RobustnessChecks (4 PASS), /health 200 in preview, pagina Produse se afiseaza normal.

## Finalizat la 08.10.2026 09:24 - Robustete la erori: completari dupa verificarea in browser (08.10.2026)

- Verificat: cu MariaDB oprita /health da 503 si /health/live 200; aplicatia pornea gresit cu baza oprita (cadea in MariaArchiveSchema.InitializeAsync) - corectat in Program.cs (MySqlException la pornire se logheaza, aplicatia porneste; lipsa tabelelor ramane fatala); la repornirea bazei /health revine 200 fara repornirea aplicatiei.
- Verificat: ErrorBoundary-ul din layout NU vedea erorile paginilor (layout static, fiecare pagina este insula interactiva proprie); inlocuit cu Components/Shared/PageBoundary.razor, pus in jurul continutului celor 40 de pagini. O eroare intr-o componenta copil a paginii arata "Eroare in aceasta pagina" fara sa inchida circuitul (verificat); o eroare in codul paginii insesi (handler/randare proprie) inchide in continuare circuitul (limitare Blazor Server, bannerul "Conexiunea intrerupta" ramane).
- Verificat: jurnalul in fisier nu scria (ClearProviders din Program.cs il sterge) - AddFileLogging mutat dupa; acum scrie avertismentele/erorile (confirmat cu baza oprita).
- Verificat: supervizor simulat (script de repornire) - proces omorat, repornit in ~5 s, /health 200. Blocarea de produs luata, server omorat: blocarea expira singura la 90 s si produsul se poate edita din nou.
- Teste: RobustnessChecks 7 PASS (jurnal, retentie, FireAndForget, fiecare pagina are PageBoundary, fara "_ =" la sondajele periodice); suita componente 189 PASS.
- Tinta de instalare: container (docs/SUPERVIZOR_SI_JURNAL.md, restart policy + healthcheck).

## Finalizat la 08.10.2026 10:15 - Backup pe NAS: configurare in Setari, copiere dupa backup, backup programat

- Services/NasBackup.cs: MariaNasBackupStore (setari, parola criptata cu Data Protection), NasBackupCopier (test conexiune, copiere sub nume temporar, verificare marime si SHA256, redenumire; nimic nu se sterge pe NAS), NetworkShareConnection (WNetAddConnection2 pe Windows), NasCopyingBackupService (decorator: copiaza dupa orice backup reusit, nu si pre-restaurare), SystemAccess, BackupScheduler (backup zilnic la ora aleasa, retry la 15 min).
- Migrarea 30 backup_nas_settings (si in MariaArchiveSchema.MigratedTables); BackupKind.Scheduled si Manual (pagina Restaurare); actiuni de jurnal Modificare configurare backup NAS / Testare conexiune NAS / Copiere backup pe NAS.
- UI: Components/Shared/BackupNasSettings.razor, tab Backup NAS in Setari (administrator). CSS: .catalog-body (margine interioara in carduri), regula in CLAUDE.md; corectat si in Suppliers (recunoasterea furnizorului), OfferTemplates (editor) si ConsumptionExportPage.
- Verificari: NasBackupChecks 7 PASS (reguli de cale, copiere fisier, decorator), sectiune Maria 8 PASS (parola criptata in DB, doar administrator, jurnal fara parola). Testul pe NAS-ul real cu EspStoc nu s-a facut (parola nu se introduce de agent).

## Finalizat la 08.10.2026 11:01 - Backup NAS: corectii dupa testul pe NAS-ul real (08.10.2026)

- Confirmat de utilizator: Fa backup acum face pachetul si il copiaza pe NAS (EspStoc, \\192.168.100.50\BackupStocDepozit); backup-ul programat a urcat si pachetele vechi lipsa.
- Corectat: conectarea la share cu LogonUser NEW_CREDENTIALS + impersonare (nu mai da eroarea 1219); tools/start-preview.ps1 trimite caile mariadb-dump/mariadb (fara ele orice backup esua); Fa backup acum copiaza numai pachetul nou (butonul Copiaza pachetele lipsa urca restul); mesajul unui backup esuat spune cauza reala (BackupRules.FailureMessage); pagina Setari ramane pe loc cat ruleaza backup-ul (data-operation-driver in maintenance-watch.js) - inainte era mutata pe pagina de asteptare si operatia se anula.
- De verificat la instalarea pe server: Database:MariaDumpExecutablePath si MariaClientExecutablePath setate la calea reala; backup programat zilnic pe ceas real; cazurile de eroare (parola gresita, NAS oprit).

## Finalizat la 08.10.2026 11:15 - Notificari pentru backup lipsa si copie pe NAS lipsa

- Services/BackupAlerts.cs: sursele de expirare BackupMissingSource (Sistem / Backup lipsa: expira la data ultimului pachet + 2 zile; fara backup, ceasul porneste de la prima utilizare) si NasCopyMissingSource (Sistem / Copie pe NAS lipsa: numai cand copierea este activa; ultima incercare esuata = restanta de la data ei, reusita = + 2 zile), MariaBackupAlertReader (ultimul .zip din directorul de backup, setarile NAS), BackupAlertRules; chei in ExpirySourceKeys, inregistrare in Program.cs.
- Se inchid singure la un backup nou / o copiere reusita (motorul inchide notificarea cand data se muta). Pragul implicit 0 zile; administratorul creeaza cate un sablon pentru fiecare in Setari -> Notificari, ca la celelalte surse.
- Verificari: 3 teste de reguli si surse (NasBackupChecks), 1 pe baza de test; suita componente 203 PASS.

## Finalizat la 08.10.2026 11:23 - Notificari backup: vechime configurabila, model needitabil, numai cu backup NAS activ

- Migrarea 31 (backup_nas_settings: max_age_days, last_error_utc, last_error). Setari -> Backup NAS: camp „Notificare backup lipsa dupa (zile)” 1-30, jurnalizat (Vechime maxima backup), plus modelul needitabil al notificarii (subiect, text, data ultimului backup, data si cauza ultimei erori).
- Sursele Backup lipsa si Copie pe NAS lipsa dau instante numai cand Copiere pe NAS este Activ. Decoratorul NasCopyingBackupService retine cauza si ora oricarui backup esuat (INasBackupCopier.RecordBackupFailureAsync); marcajele noi <ultima eroare backup>, <vechime maxima>, <cauza copiere>.
- Verificari: teste de reguli/sursa/model (NasBackupChecks) si pe baza de test (setare, limite 1-30, cauza pastrata) trec; pagina Setari nu a fost vazuta in browser dupa modificare.

## Finalizat la 08.10.2026 11:49 - Notificari: tab pe categorie si sabloane de pornire

- Sabloane notificari: tab pentru fiecare categorie; migrarea 32 (notification_template_seeds); DefaultNotificationTemplates creeaza o data, la pornire, un sablon activ din textul implicit al fiecarui eveniment fara sablon; drepturi noi pe tabela pentru utilizatorul aplicatiei la instalare

## Finalizat la 08.10.2026 12:08 - Backup unificat in Setari: pagina Backup, tabel server+NAS, pastrare, NAS redus

- Setari -> Backup: programare, vechime notificare, stergere automata locala (ultimele 4 pachete pastrate, cu NAS numai pachete copiate), tabel server+NAS cu restaurare inclusiv din NAS; migrarea 33 (backup_settings); pagina Restaurare scoasa; copierea pe NAS la preluarea de inventar in fundal; Backup lipsa nu mai depinde de NAS; nimic nu se sterge pe NAS din aplicatie

## Finalizat la 08.10.2026 12:11 - Iconite pe randurile tabelelor (regula + aplicare) si numar in paranteze pe taburile de sabloane

- Clasa comuna row-icon edit/delete (SVG din CSS) pentru editare/stergere/scoatere pe randurile tabelelor, in 15 fisiere (28 butoane); regula in CLAUDE.md; taburile de categorii arata Categorie (n)

## Finalizat la 08.10.2026 12:52 - Backup: stergere la salvare, verificare ora pe internet, setari NTP

- Stergerea automata a pachetelor vechi ruleaza si pe loc la salvarea unui prag nou, dupa confirmarea listei (BackupSettingsPanel, BackupRetentionService); se aplica tuturor tipurilor de pachete, inclusiv prerestaurare.
- Ceasul serverului se compara cu ora de pe internet (TrustedClock: NTP, doua servere trebuie sa fie de acord, apoi antet Date HTTPS). Stergerea asteapta cand ceasul difera cu peste 5 min sau ora nu se poate verifica.
- Backup: ceas decalat peste 15 min = data pachetului de pe internet (manifest TimeSource Internet); ora imposibil de verificat = pachet Unverified, exclus din stergerea automata si din ultimele 4, sters doar manual de administrator. Backup-ul zilnic urmeaza ora de pe internet (verificare la 10 min).
- Setari -> Backup: sectiunea Verificare ora (3 servere NTP precompletate, lista de 6, server propriu, Verifica acum); migrarea 34 (ntp_check_enabled, ntp_servers, clock_issue_utc, clock_skew_minutes); sablon nou Ceas server decalat (Sistem).
- Verificari: build Release, grup nas 24 PASS, sectiunea maria backup 19 PASS, componente 216 PASS

## Finalizat la 08.10.2026 12:59 - Setari Backup: categorie principala cu sub-taburi si zilele saptamanii

- Setari -> Backup este un tab principal cu sub-taburile Backup si restaurare, Backup NAS, Verificare ora (BackupSettingsPanel cu Section; legatura veche tab=backup-nas ramane valabila; notificarile trimit la sub-tabul potrivit).
- Backup-ul programat se poate face doar in anumite zile ale saptamanii (migrarea 35, schedule_days, masca Luni=1..Duminica=64); notificarea Backup lipsa asteapta cel putin intervalul maxim dintre doua backup-uri programate.
- Fiecare sub-tab salveaza doar campurile lui (restul se iau din valorile salvate).
- Verificari: build Release, grup nas 25 PASS, sectiunea maria 21 PASS, componente 217 PASS

## Finalizat la 08.10.2026 14:01 - Pagina produsului: taburi, filtre, aspect; ANAF 404; butoane colorate; padding

- Pagina de miscari: Intrare/Iesire sunt taburi (verde/rosu/alb), trecerea goleste formularul; filtrele radio inlocuite cu camp de text (StockMovementQuery.Text, cautare in descriere, referinta, factura, furnizor, beneficiar, proiect, vehicul) si etichete de coloana care deschid panouri de alegeri, cu etichete pentru filtrele active.
- Aspect: cardurile paginii in doua coloane (produs stanga, restul dreapta) fara spatiu in plus; total stoc cu padding si culori vizibile; padding implicit pentru orice element pus direct intr-un .catalog; filtre cu select simplu nu mai strivesc cautarea; summary de card pliabil cu padding.
- Butoane: clasele act-confirm/reload/nav/edit/close/export pentru toate butoanele refresh albe (84 de butoane), regula in CLAUDE.md.
- Cantitate reala la stoc negativ: validare la fiecare tasta (negativ/zecimal refuzat), butonul Regularizeaza se activeaza imediat.
- ANAF: HTTP 404 cu corpul notFound inseamna CUI inexistent, nu adresa gresita (AnafService.SendAsync).
- SystemTypes: buton Adauga langa denumirea alternativa.
- Verificari: build Release, suita 971 in memorie, componente 221, sectiunile Maria Suppliers si Stock movements trecute; verificat in browserul din aplicatie: taburi, filtre, spatii.

## Finalizat la 08.10.2026 14:46 - ANAF: reguli pe camp, dialog de diferente, versiuni cu slider si stergere; filtre ca in jurnal; liste de alegere; cautare

- ANAF: politici pe camp aplicate in formulare (AnafApplyRules, dialog AnafDifferencesDialog), coloana Folosit in, politica Goleste eliminata, implicite pe camp; HTTP 404 cu corp notFound = CUI inexistent.
- Versiuni configuratie ANAF: coloana Creata prin, slider Activa (ActivateVersionAsync), stergere cu motiv (DeleteVersionAsync), actiuni de jurnal noi; id-urile versiunilor nu se refolosesc.
- Pagina produsului: filtre ca in Jurnal activitate (camp de cautare, liste, etichete Filtre active, valori filtrabile in tabel, stare in adresa, filtru pe zi).
- Liste de alegere (beneficiar, produs, furnizor) se deschid peste card (overflow vizibil); fonturi uniformizate (campuri 14 px); fieldset fara chenar; cutie de cautare cu lupa SVG centrata; insigne count-badge; spatiu dupa randuri de butoane; sliderul pentru stergerea notificarilor rezolvate; tooltip pe butoane cu o glifa.
- Verificari: build Release, suita 979 in memorie, componente 229, jurnal 151; verificat in browserul din aplicatie: selectii cu click real, spatii, chenar.

## Finalizat la 09.10.2026 08:07 - Sablon de import factura de tip XML

- InvoiceXmlMapping/InvoiceXmlReader/InvoiceXmlRules (Services/Invoices/InvoiceXml.cs): cai de elemente (nume locale, @atribut, //Nume, alternative cu |), UBL standard implicit, UM UN/ECE -> buc, data dd.mm.yyyy; DTD interzis, limita 5 MB.
- Sablonul XML se salveaza ca restul sabloanelor (invoice_templates, source_kind xml, campul Xml din definitie; fara migrare), cu jurnalul existent; exclus din propunerile pentru PDF.
- Setari -> Facturi -> Sabloane salvate: buton Sablon XML nou, fereastra InvoiceXmlTemplateEditor (cai, UBL standard, proba pe fisier); creionul unui sablon XML deschide aceeasi fereastra.
- Preluare factura accepta .xml: IInvoiceAnalysisService.OpenXmlAsync, sablonul furnizorului ales dupa CUI, altfel UBL standard cu avertisment; restul asistentului neschimbat (fara pagina/liniile de demarcare).
- Verificari: build Release, 19 verificari noi (InvoiceXmlChecks: UBL complet, linii lipsa, XML invalid/DTD/prea mare, mapare proprie, JSON, wizard cu si fara sablon). Neverificat in browser; netestat: duplicat de factura XML (logica existenta din asistent).

## Finalizat la 09.10.2026 13:36 - Sabloane XML si preluare facturi XML/PDF, categorii, liste de alegere

- Sablon XML: editor pe sectiuni ca cel PDF (Legaturi, Previzualizare, Descriere intrare, Salvare), legare vizuala a elementelor cu arborele fisierului (InvoiceXmlLinker, InvoiceXmlTree), antet de fisier, zona de proba ascunsa dupa incarcare; schimbarea unei valori legate nu trece la urmatorul element si refuza o valoare legata de alt element; nume propus "<furnizor> - xml/pdf <data>" (si la PDF); butonul Adauga furnizorul doar daca furnizorul nu e ales (popup-ul era gol: lipsea using-ul SupplierEditor).
- Unitati UN/ECE Rec 20 (Services/Invoices/InvoiceUnitCodes.cs, 2162 coduri, echivalente scurte: buc, set, kg...); fisier ZIP e-Factura; numere XML afisate fara zerouri inutile (10.000000 -> 10, preturi cu minimum 2 zecimale).
- Descriere intrare in stoc la XML (InvoiceXmlDescription): etichete = elementele legate, aceleasi operatii ca la PDF; spatii automate inainte/dupa etichete si operatii (nu in operatii), trim la capete in previzualizare si salvare (mark-field.js); fontul campurilor cu etichete egalat cu fundalul (cursorul nu mai pleca de la text).
- Potrivirea produsului: cod din denumire, perechi cod furnizor - produs (tabela supplier_product_codes, migrarea 36, jurnal propriu, backup), nume propus la produs nou; refactorizarea preluarii in componente (PickupXmlTemplateBar, PickupPdfTemplateBar, PickupProductCell, InvoicePickup.*.cs).
- Preluare factura: mesajele de eroare/motivele apar si sub butoane si doar dupa o incercare (butoane blocked, fara erori la pagina proaspata); la XML nu mai exista confirmari Verificat; reparat spatiul gol si insignele duble din Datele facturii, decupaje fara randuri vecine.
- PDF: trepte de potrivire a sablonului (sub 30% propune sablon nou, 30-60% avertizeaza), recunoasterea PDF-ului exportat din e-Factura (InvoiceEFacturaPdf) cu mesaj despre XML/ZIP, Nr. inregistrare = CUI in acel PDF.
- Categorii: nume unice impreuna (categorii + subcategorii), stergerea categoriilor/subcategoriilor goale cu motiv (DeleteCategoryAsync/DeleteSubcategoryAsync, actiuni de jurnal Stergere categorie/subcategorie goala), iconite pe antetul categoriei si pe randuri, categoria subcategoriei aleasa cu SearchableSelect doar la mutare.
- Liste de alegere: SearchableSelect alege la mousedown (clicul real nu mergea in Brave); filtre Furnizor/Beneficiar la Miscari, Furnizor la Intrari libere si Furnizor din editorul XML convertite in liste cu cautare.
- ANAF: butonul Salveaza si activeaza configuratia testata; beneficiar: telefonul complet care se termina cu partea locala din ANAF nu mai face datele manuale, insigna listeaza campurile diferite.
- Verificari: build Release, suita completa 1038 trecute, sectiunea Maria Categories (5) si Supplier product codes (6) trecute; verificat in browser: popup furnizor, alegere din liste, ANAF beneficiar; restul neverificat in browser.

## Finalizat la 09.10.2026 16:19 - Parametri obligatori pe subcategorie, variante la preluarea facturii si caractere nesigure

- Parametri obligatori pe subcategorie (migrarea 37: subcategory_parameters, parameter_values, product_parameter_values, products.base_model): numar (cu unitate) sau text liber; produsul se salveaza ca "<model> - <valoare> - <valoare>" in ordinea parametrilor si nu se salveaza fara model si valorile tuturor parametrilor. Fisiere: Services/ProductParameters.cs, MariaProductParameterRepository.cs, MariaProductRepository.Parameters.cs, DemoProductParameterRepository.cs, ProductInput (BaseModel, Parameters), Components/Shared/SubcategoryParametersPanel.razor si ParameterValueEditDialog.razor (butonul Parametri pe pagina Categorii), campuri in ProductEditor.
- Reguli: orice utilizator adauga parametri si valori si sterge valorile nefolosite; doar administratorul editeaza parametri si valori; o valoare folosita se modifica numai de administrator, cu previzualizare si redenumirea atomica a produselor (refuz la conflict de cod, fara combinare de variante). Produsele existente ale subcategoriei raman blocate pentru miscari de stoc pana li se aleg valorile (LockProductAsync, storno permis); marcaj in lista de produse. Actiuni de jurnal proprii (Adaugare/Modificare/Stergere parametru, Adaugare/Stergere/Modificare valoare, Redenumire produs).
- Preluare factura (etapa 2): un rand al carui cod este modelul unor produse cu parametri arata variantele (InvoiceVariants, PickupProductCell); varianta se propune dupa denumirea randului, apoi dupa legatura furnizorului; Varianta noua pregateste produsul in aceeasi subcategorie; avertisment pe produse incomplete.
- Corectie citire factura scanata: inmultirea cantitate x pret depasea limita decimal-ului (InvoiceTableReader.AddsUp) si oprea citirea; acum randul e doar marcat.
- Caractere nesigure din OCR (InvoiceAmbiguity): rand marcat in pasul 1/sablon, celula marcata in pasul 2; cod si descriere marcate in formularul de produs (toate cele trei locuri de creare). Camp "Scrisa de mine" ascuns pana la selectare (ChangeReasonField).
- Verificari: suita MariaDB completa 1703 trecute (+35 la sectiunea parametri), grupuri componente/pickup/xml/pdf trecute; vezi docs/TESTE_RAMASE.md pentru ce ramane in browser.

## Finalizat la 10.10.2026 10:05 - Ordinea categoriilor, preluare factura cu produse deja preluate, popup harta, padding insigne

- Organizare catalog: ordinea categoriilor se schimba prin drag and drop (manerul de la inceputul cardului, doar administrator; sageti sus/jos pe maner); migrarea 38 adauga categories.sort_order; GetGroupsAsync ordoneaza dupa sort_order, nume; meniul lateral foloseste aceeasi ordine; categoria noua merge la sfarsit; actiune de jurnal "Reordonare categorii" (ordinea veche si noua). Fisiere: ProductGroups.razor, wwwroot/category-order.js, MariaProductGroups.cs, DemoProductGroups.cs, MariaSchemaMigrations.cs, AuditTrail.cs, AuditFilters.cs.
- Parametru nou: tipul (Text liber / Numar) se alege cu doua comutatoare On/Off intr-un chenar Tip (pornirea unuia il opreste pe celalalt); SubcategoryParametersPanel.razor.
- Harta mentenantei: detaliile punctului se deschid intr-un popup (inchidere cu x, clic pe fundal, Escape); harta pe toata latimea; MaintenanceMapView.razor.
- Padding: insignele si chip-urile (contract-state, due-chip, notification-state, uncertain-badge, count-badge, placeholder-chip, filter-chip etc.) au minim 6 px sus/jos si 12 px lateral, regula din CLAUDE.md; wwwroot/app.css.
- Preluare factura: la pasul 1 avertizarea "deja preluat" (factura si produsele deja preluate de pe ea), randurile cu produse deja preluate pornesc cu selectorul oprit (o singura data pe rand); la pasul 2 selectorul de randuri (aceeasi alegere ca la pasul 1), randurile oprite sunt estompate si nu intra in pasul 3; InvoicePickup.razor, .Blockers.cs, .Xml.cs.
- Date locale: din baza de dezvoltare s-au sters categoriile, subcategoriile si produsele in afara de TVCI si Control Acces (cu miscarile de stoc, istoricul lor si o linie de factura legate de produsele sterse), la cererea utilizatorului.
- Verificari: suita in memorie 1065 trecute, 0 esecuri; testele pentru ordinea categoriilor si pentru comutatoarele Tip adaugate/actualizate; testul preluarii repetate de factura ia randurile deja preluate cu Selecteaza tot. Suita MariaDB blazorstoc_test nerulata; migrarea 38 nu e aplicata pe blazorstoc_test.

## Finalizat la 10.10.2026 11:58 - Refactorizare fara schimbari de functionalitate

- Acces la baza de date: Services/MariaDb.cs (OpenAsync, Command, WriteAsync cu tranzactie Serializable, retry la deadlock, traducerea erorilor); toate repository-urile si serviciile Maria* il folosesc, conturile Migrator/Backup/Restore raman separate.
- Program.cs de la 456 la ~230 de randuri: Startup/ServiceRegistration.cs (extensii pe module, ordinea IExpirySource pastrata) si Startup/PrivateConfiguration.cs.
- Date scoase din cod: Assets/Data/unit-codes-names.tsv (2162) si unit-codes-short.tsv (75) citite de EmbeddedData; migrarile 1-38 in Assets/Migrations/NNN.sql citite de MariaSchemaMigrations (MariaSchemaMigrations.All neschimbat; 38 migrari, 83 instructiuni, 393 coloane, 0 diferente fata de varianta veche).
- Dublurile Demo* mutate in tests/BlazorStoc.Checks/Demo/. Paginile ProductMovements, InvoicePickup, InvoiceTemplateWorkbench impartite in clase partiale pe subiecte (sabloanele Razor raman in .razor).
- Metode lungi desfacute: InvoiceRowScan (ReadRows), InventoryPickupOcr.ScanPageAsync (+ SettleNumbers), MariaStockMovementRepository.GetPageAsync/InsertMovementAsync (+ OverStockOf), StockMovements.Validated. Fisierele de teste impartite: FullRun.*.cs, MariaExtendedChecks.*.cs, TestSupport.cs.
- Schimbari de comportament voite: retry la deadlock si pentru Project, ProjectComponent, Offer, OfferTemplate, SystemType; Project verifica IsAllowedDatabase; anularea se verifica inainte de deschiderea conexiunii; IArchiveService injectat in WorkPoint, ServicePhoto, ServiceContract, ServiceIntervention.
- Incident prins si reparat: un script de impartire a taiat primul caracter (@) din 3 fisiere .razor (rutele se pierdeau, dar build-ul si testele treceau); fisierele au fost refacute si verificate, iar StructureChecks (grupul structure, 23 de verificari) pazeste acum rutele, SettleNumbers si OverStockOf; verificarea de rute a picat corect la o mutatie de proba.
- Verificari: suita in memorie 1089 trecute, MariaDB 1744 trecute, 0 esecuri; raportul pe cele 30 de PDF-uri reale (D:\_BlazTest) si dump-ul OCR al fixturilor identice cu cele dinainte; migrarea 38 aplicata si pe blazorstoc_test.

## Finalizat la 10.10.2026 13:19 - Analize de risc (punct de lucru, reinnoiri, notificare de expirare)

- Analiza de risc legata de beneficiar si punct de lucru: numar de inregistrare (unic pe beneficiar), intocmit de (text liber), data inregistrarii, data ultimei reinnoiri (la analiza noua = data inregistrarii), valabilitate in luni (implicit 36, 1-120), On/Off cu o singura analiza activa pe punct (cheie unica active_work_point_id) si istoric de reinnoiri (anulare doar pentru ultima).
- Migrarea 39 (risk_analyses, risk_analysis_renewals, archive_risk_analyses); Services/RiskAnalyses.cs, MariaRiskAnalysisRepository.cs, RiskAnalysisNotificationSources.cs (sursa analiza-risc.expirare, categoria Analize de risc, prag 60 zile, sablon implicit semanat); stergere arhivata cu reinnoirile ca relatii; refuz la stergerea punctului de lucru sau a beneficiarului cu analize.
- Interfata: pagina /analize-risc (meniu), sectiunea de pe fisa beneficiarului (RiskAnalysesSection, RiskAnalysisEditor, RiskAnalysisRenewalForm), coloana Analiza de risc in tabelul punctelor de lucru.
- Jurnal: Adaugare, Modificare, Modificare valabilitate, Reinnoire, Anulare reinnoire, Activare, Dezactivare analiza de risc (AuditActions, filtru Audit, IsCreateOrEdit) + Stergere arhivata.
- Verificari: build Release; MariaDB sectiunea Risk analyses 45 trecute (migrarea 39 aplicata pe blazorstoc_test); grupurile structure+ui 337 trecute; sectiunile Journal, Work points, Beneficiaries, Maintenance trecute. Propunere si decizii: docs/PROPUNERE_ANALIZE_RISC.md.

## Finalizat la 10.10.2026 14:29 - Tipuri de utilizatori cu permisiuni

- Setari -> Tipuri de utilizatori (doar administrator): tipuri cu permisiuni pe module si actiuni (catalog modul.actiune), un tip per utilizator, drepturi aplicate imediat; tipuri de sistem Administrator (toate drepturile, nemodificabil) si Utilizator (drepturile de pana acum); migrarea 40; politici pe pagini si endpoint-uri, verificari pe server in repository-uri, meniu si butoane dupa permisiuni, pagina Acces refuzat; jurnal cu actiuni specifice (Acordare/Revocare permisiune, Schimbare tip utilizator, Acces refuzat),Verificari: suita in memorie 1094 trecute, MariaDB 1819 trecute

## Finalizat la 10.10.2026 16:23 - Permisiuni pe operatii, modul Stoc, ordinea subcategoriilor si corectii

- Modulul Stoc (vizualizare, intrare, iesire, modificare, stornare, stoc minim, rezervare) separat de Produse (catalog); fiecare operatie din registre cere cheia ei, citirea cere orice permisiune; parametrii categoriilor sub Editare; pagina principala cu carduri pe permisiuni; aranjarea subcategoriilor prin tragere (migrarea 41, jurnal Reordonare subcategorii); butoane radio unitare si grupuri pliabile in matrice; corectat 500 la bonul de consum PDF si la exporturi (utilizatorul se ia din cererea HTTP in afara circuitului Blazor)
- Verificari: suita in memorie 1094, MariaDB 1852, componente 341 trecute

## Finalizat la 12.10.2026 10:08 - Drepturi dependente, module admin si import din baza veche

- Furnizori: crearea cere furnizori.add, nu preluare-factura.add; preluarea de factura cere facturi.add (pagina se opreste la intrare, repository facturi cere facturi.add). Butoanele + Adauga furnizorul apar numai cu dreptul.
- Permissions.Requires (preluare-factura.add -> facturi.add, facturi.add -> furnizori.view), MissingRequirements: ecranul Tipuri de utilizatori semnaleaza si blocheaza salvarea; UserTypeInput.Validated refuza.
- Setari ANAF si Backup rezervate administratorului (AdminOnlyModules, GrantableKeys, filtrare in MariaUserPermissions).
- Pagina de intretinere: [Authorize] simplu, /Error exceptata (bucla 414).
- Import din baza veche ESP_Stoc: tests/BlazorStoc.EspImport (simulare/--apply), 370 produse cu stoc, 9 categorii, 82 subcategorii, 1777 bucati, imagini; subcategoriile cu nume repetat primesc categoria in paranteza. Baza golita inainte (produse, facturi preluate, oferte, jurnal); copie in data/manual-backups.

## Finalizat la 15.10.2026 13:37 - Module: contract, izolare de erori, pilot Analize de risc, worker OCR, supervizor

- Contract de modul: Modules/Modules.cs (IModule, [Module], IExpectedAnswer, ModuleUnavailableException) si Modules/ModuleRegistry.cs (stari Healthy/Degraded/Disabled, circuit breaker: 3 erori consecutive scot modulul 30 s, dupa pauza o eroare il scoate din nou imediat; raspunsurile modulului, anularea, timeout si MySqlException nu sunt defectiuni). Inregistrare izolata pe modul (esecul unuia nu opreste pornirea), Modules:<id>:Enabled=false, inlocuitori RegisterUnavailable pentru serviciile injectate de alte pagini, /health/modules.
- Pilot Analize de risc: tot codul in Modules/RiskAnalyses/ (repository sub circuit breaker, sursa de notificari), meniul din registru, Routes.razor inlocuieste paginile modulului oprit cu ModuleUnavailable, ModuleGate pe fisa beneficiarului si pagina principala, citirile din alt modul prin registry.TryRunAsync. Schema, URL-urile, permisiunile si jurnalul neschimbate.
- Worker OCR: Modules/Ocr/ - citirea facturilor PDF (si recitirea numerelor) si inventarul scanat ruleaza intr-un proces BlazorStoc.dll --ocr-worker <folder job>, cu timeout 300 s, heap 2 GB, cel mult 2 in paralel, omorarea arborelui la timeout/anulare, folder de job sters mereu, Ocr:Mode=InProcess ca drum inapoi; un worker mort e defectiune a modulului ocr, un fisier refuzat nu.
- Supervizor: tools/supervisor.ps1 (run/status/stop/install/uninstall; repornire cu backoff, repornire la /health/live nereceptiv, nu la /health 503, renuntare dupa 10 caderi in 10 minute, -WithMariaDb); tools/test-supervisor.ps1 si tests/supervisor/ (aplicatie si baza false). install NU a fost rulat (configuratie persistenta).
- Corectii descoperite la verificarea in aplicatie: pornirea tolereaza blocajul de mentenanta (MaintenanceInProgressException); limita de login numara doar trimiterea formularului (Startup/LoginRateLimit.cs; inainte consumau permise si paginile Razor, de aici 'Prea multe incercari' la prima eroare); etichetele <Shared.X/> din Routes.razor; inregistrarile vechi din ServiceRegistration care suprascriau modulul OCR.
- Verificari: suita in memorie 1198 PASS (grupuri noi: modules 58, ocrworker 36); MariaDB Risk analyses 45 PASS; tools/test-supervisor.ps1 23 PASS; in aplicatie: module defect simulat (date corupte), sursa de notificari, baza oprita, workeri OCR omorati, supervizor (cadere, blocare, baza oprita, oprire curata). Esec preexistent in MariaDB, identic pe commitul de baza: User types (A user moved to the Administrator type has the role and every key).

## Finalizat la 15.10.2026 14:06 - Vizibilitate: jurnal pentru module si caderi, ecran de stare, login, reconectare; supervizor cu preluare

- Jurnal de activitate (Startup/RunTracking.cs): ModuleJournal scrie 'Oprire modul' / 'Revenire modul' (utilizator sistem, o intrare per iesire din functiune; modulele oprite la pornire sunt scrise la prima abonare, ModuleRegistry.Subscribe); RunMarker + RunTrackingService scriu un marcaj de rulare (reimprospatat la 30 s, sters la oprirea normala), iar un marcaj gasit la pornire inseamna 'Oprire neasteptata aplicatie' in Jurnal (ultima activitate, pornire, proces, cauza de la supervizor); scrierea se reincearca (JournalWithRetry) cat baza nu raspunde. Entitati noi Modul/Aplicatie, actiuni noi in AuditActions si in filtrul paginii Jurnal.
- Setari -> Module (doar administrator, permisiunea setari-module.view/.retry, adaugata la AdminOnlyModules): Components/Shared/ModulesPanel.razor (stare, de cand, cauza, erori la rand, iconita Reincearca = ModuleRegistry.Retry, scrisa in Jurnal ca 'Reincercare modul') si ModuleAlertBanner.razor (banner pentru administrator in MainLayout cu modulele oprite).
- Login: Pages/Account/LoginMessages.cs - baza oprita / backup in curs / timeout au mesaj propriu, nu 'Utilizator sau parola incorecta'. Reconectare: mesaj nou in dialogul Blazor si in #blazor-error-ui; wwwroot/romanian-ui.js sectiunea 3 reincarca pagina cand /health/live raspunde din nou (cel mult o data la 20 s).
- Supervizor (tools/supervisor.ps1): preia aplicatia ramasa orfana de un supervizor mort (pid si ora de pornire din fisierul de stare), seteaza App__RunMarkerPath, scrie <marcaj>.exit cu codul de iesire si motivul si sterge marcajul la oprirea ceruta; -Action install adauga un declansator repetat la 5 minute pe langa cel de la autentificare (RestartCount al sarcinii nu reactioneaza la un proces omorat) - declansatorul periodic NU e inca instalat in sarcina existenta (necesita install din nou, cu acordul utilizatorului). tools/test-supervisor.ps1: 30 PASS.
- Verificari: suita in memorie 1254 PASS (grup nou runtracking, 56 verificari: jurnal, reincercare, marcaj, serviciu, ecrane bUnit, login); MariaDB 2009 PASS cu aceeasi singura sectiune care pica si pe commitul de baza (User types, A user moved to the Administrator type has the role and every key). Verificari in browser ramase: vezi docs/TESTE_RAMASE.md.
- Corectii dupa verificarea in aplicatie (15.10.2026): scriptul de recuperare din wwwroot/romanian-ui.js (sectiunea 3) s-a dovedit inutil (Blazor reincearca singur si reincarca pagina la revenire) si a fost scos; supervizorul sterge acum nota <marcaj>.exit doar la oprirea ceruta, nu la pornirea aplicatiei (inainte aplicatia nu gasea cauza opririi si Jurnalul arata ''Motiv: -''), cu test care pazeste asta; sarcina programata BlazorStocSupervisor-5087 reinstalata cu declansatorul periodic de 5 minute, build-ul din artifacts\notif-build republicat.

## Finalizat la 15.10.2026 14:36 - Module: verificari in browser, corectie Detalii, cauza opririi, republicare

- Verificat in browser: Setari -> Module cu un modul oprit din configurare (banner + stare) si cu o defectiune reala (rand cu date 0000-00-00 in baza de test: 3 vizite scot modulul, iconita Reincearca doar la el, Jurnalul are Oprire modul si Reincercare modul); login cu baza oprita (mesaj propriu); cauza opririi in Jurnal (o singura data, exited with code -1).
- Defect corectat: butonul Detalii din ModuleAlertBanner nu facea nimic cand adresa /setari?tab=module era deja aplicata (utilizatorul trecuse pe alta fila); acum link-ul poarta parametrul reaplica (SettingsNavigation.ModulesUrl), Settings il include in semnatura link-ului. Textul din fila Module da un exemplu concret al setarii Modules:analize-risc:Enabled = false.
- Supervizor: nota .exit nu se mai sterge la pornirea aplicatiei (cauza ajungea goala in Jurnal); ExitInfo nu mai dubleaza codul de iesire; scriptul propriu de recuperare din romanian-ui.js a fost scos (Blazor reincarca singur pagina).
- Teste: grupul runtracking 60 PASS (test nou pentru Detalii); suita completa rulata inainte de commit.

## Finalizat la 15.10.2026 15:15 - Modulul Vehicule (al doilea modul, dupa Analize de risc)

- Modules/Vehicles: VehiclesModule (id vehicule), GuardedVehicleRepository / GuardedVehicleTargetRepository (circuit breaker), inlocuitori Unavailable* pentru cand modulul e oprit, VehicleNotificationSources (cele trei surse ITP/asigurare/rovinieta, mutate din ExpiryNotifications.cs); mutate in modul: Vehicles.cs, VehicleTargets.cs, Maria*Repository, paginile Vehicles/VehiclePage/VehicleEquipmentPage/VehicleEditor si componentele VehicleTabs/VehicleExpiryDialog/VehicleTransferDialog (cu @namespace-ul vechi, ca rutele si tipurile sa nu se schimbe). Paginile au [Module(vehicule)].
- Consumatori: Iesire multipla si miscarile unui produs citesc vehiculele prin ModuleRegistry.TryRunAsync (lista goala cand modulul e oprit); ExitDestinationPicker spune ca modulul e oprit in loc de "Adauga un vehicul in pagina Vehicule"; meniul Administrare arata Vehicule doar cat modulul functioneaza; ServiceRegistration inregistreaza modulul (AddModules) si nu mai inregistreaza repository-urile si sursele.
- Teste: VehicleModuleChecks (15 verificari: circuit breaker pe cele 5+3 puncte de intrare, raspunsurile modulului nu sunt defectiuni, sursele de notificari refuza cu circuitul deschis, inregistrare, paginile marcate, inlocuitorii, TryRunAsync, arhitectura) legat in grupul modules; suita in memorie 1273 PASS; MariaDB sectiunile Vehicles (31) si Vehicle target levels (4) PASS.
- Verificat in browser pe un build separat: modul oprit din configurare (Vehicule = Modul indisponibil, Iesire multipla si miscarile produsului 55 se deschid cu nota, Notificari fara erori, meniu fara Vehicule) si modul pornit (lista, fisa, echipamente).

## Finalizat la 15.10.2026 15:25 - Modulul Mentenanta (al treilea modul)

- Modules/Maintenance: MaintenanceModule (id mentenanta, Nav /mentenanta), GuardedServiceContractRepository / GuardedServiceInterventionRepository / GuardedMapConfigurationService / GuardedMaintenanceNotificationReader (circuit breaker, 8+5+6+2 puncte de intrare), inlocuitori Unavailable* pentru cand modulul e oprit; mutate in modul: ServiceContracts.cs, ServiceInterventions.cs, Maria*Repository pentru contracte si interventii, MaintenanceNotificationSources.cs, MaintenanceMap.cs, MapConfiguration.cs, MapOptions.cs, paginile /mentenanta, harta si fereastra hartii, sectiunile si editoarele de contracte si interventii, MaintenanceMapView, MapEngineEditor, MapPinTypesEditor (cu @namespace-ul vechi). Paginile au [Module(mentenanta)]. Punctele de lucru si pozele lor ramane in nucleu (le folosesc fisa beneficiarului, analizele de risc si contractele).
- Consumatori: BeneficiaryDetail citeste contractele prin TryRunAsync si arata sectiunile Contracte si Interventii in ModuleGate; Setari -> Harta are continutul in ModuleGate; meniul foloseste Nav al modulului (linia scrisa in MainLayout a fost scoasa), tile-ul de pe pagina principala e in ModuleGate; AddModules inregistreaza modulele in ordinea Vehicule, Mentenanta, Analize de risc (ordinea surselor de notificari si a meniului ramane cea de dinainte); ServiceRegistration nu mai inregistreaza contractele, interventiile, harta si sursele de mentenanta.
- Teste: MaintenanceModuleChecks (20 de verificari: circuit breaker pe cele 21 de puncte de intrare, raspunsurile modulului nu sunt defectiuni, sursele de notificari refuza cu circuitul deschis, inregistrare, paginile marcate, pagina de asteptare la backup nu e in modul, inlocuitorii, TryRunAsync, ordinea modulelor, fisa beneficiarului si Setari in poarta modulului, arhitectura) legat in grupul modules (93 PASS); suita in memorie PASS; MariaDB sectiunile Maintenance contracts (47), interventions (58), notifications (13), Expiry notifications (58), Risk analyses (45) PASS.
- Verificat in browser pe un build separat: modul oprit din configurare (/mentenanta = Modul indisponibil, meniu si tile fara Mentenanta, fisa beneficiarului 2 cu punctele de lucru si analizele de risc dar fara contracte si interventii, Setari -> Harta cu nota) si modul pornit (/mentenanta, harta, fisa cu contract, Setari -> Harta motor si overlay).

## Finalizat la 15.10.2026 19:36 - Modulul Oferte, banner reimprospatat, defectiuni reale pentru Vehicule si Mentenanta, cont de test pentru agent

- Modules/Offers: OffersModule (id oferte, Nav /oferte), GuardedOfferRepository (7 puncte de intrare) si GuardedOfferTemplateRepository (5), inlocuitori Unavailable*; mutate in modul: Offers.cs, OfferTemplates.cs, XlsxReader.cs, MariaOfferRepository, MariaOfferTemplateRepository, paginile OfferPickup (/oferte, /oferte/preluare) si OfferTemplates (/oferte/sabloane), cu @namespace-ul vechi si [Module(oferte)]. OfferException, OfferTemplateException si XlsxFormatException sunt IExpectedAnswer (greselile utilizatorului nu opresc modulul). Meniul foloseste Nav al modulului, tile-ul e in ModuleGate; ProjectSituationPage spune ca modulul e oprit, iar ProjectComponentsSection lasa coloana goala; AddModules: Vehicule, Oferte, Mentenanta, Analize de risc.
- Banner module oprite: ModuleRegistry.Changed (oprire, revenire, Reincearca, circuit redeschis) si un ceas de 10 s (expirarea pauzei de 30 s nu emite nimic); ModuleAlertBanner implementeaza IDisposable. Teste noi in RunTrackingChecks (4).
- Defectiuni reale pe baza de test (vehicul cu date 0000-00-00 si contract cu data corupta): Vehicule si Mentenanta au iesit din functiune dupa erori repetate (InvalidCastException), Iesire multipla si fisa beneficiarului au mers cu nota de modul oprit, bannerul a scos singur Vehicule dupa pauza, ambele au revenit dupa restaurarea datelor, Jurnalul are Oprire modul si Revenire modul. Datele de test au fost restaurate.
- Cont de test pentru agent: local-secrets/test-login.private.json (utilizator claude.test, Administrator, creat in baza de test; comis in repo-ul privat); login verificat prin HTTP pe instanta de test; in baza de dezvoltare contul se creeaza din aplicatie.
- Teste: OfferModuleChecks (15) in grupul modules; suita in memorie 1312 PASS; MariaDB Offer import (13), Offer templates (5), Project components (10), Reservations (10) PASS. Verificat in browser cu Oferte oprit din configurare (pagina, meniu, tile, situatia proiectului, fisa beneficiarului) si pornit (preluare, sabloane, situatie).

## Finalizat la 15.10.2026 19:48 - Modulul Inventar (al cincilea modul)

- Modules/Inventory: InventoryModule (id inventar), GuardedInventoryReportBuilder / GuardedInventoryPickupBuilder / GuardedInventoryPickupApplier (circuit breaker); mutate in modul: Inventory.cs, InventoryPdfWriter.cs, InventoryPickup.cs, InventorySelectionState.cs si paginile /inventar si /inventar/preluare (cu @namespace-ul vechi si [Module(inventar)]). InventoryOperationException e deja raspuns asteptat (nume *OperationException). Fara inlocuitori: doar paginile modulului folosesc serviciile.
- Extras comun: Services/PdfFonts.cs (fontul PT Sans si rezolvatorul lui) folosit de scriitorii PDF ai inventarului, notei de consum si situatiei proiectului, de InventoryPdfLayout si de fixturile de test; InventoryPickupOcr (motorul OCR) si InventoryPdfLayout raman in Services (le folosesc modulul Ocr si citirea facturilor).
- Meniul: sectiunea Inventar din MainLayout si cele doua tile-uri de pe pagina principala apar doar cat modulul functioneaza (ModuleGate / IsAvailable); ServiceRegistration inregistreaza modulul si nu mai inregistreaza serviciile de inventar.
- Teste: InventoryModuleChecks (grupul modules): circuit breaker pe cele 3 puncte de intrare, raspunsurile modulului nu sunt defectiuni, inregistrare, paginile marcate, oprire din configurare, arhitectura (surse, meniu, tile-uri, PdfFonts); suita in memorie 1327 PASS. Verificat in browser cu modulul oprit din configurare (pagini, meniu) si pornit (Inventar, Preluare inventar).

## Finalizat la 15.10.2026 19:54 - Modulul ANAF (al saselea modul)

- Modules/Anaf: AnafModule (id anaf), GuardedAnafService (circuit breaker), UnavailableAnafService; mutate in modul: AnafLookup.cs (serviciul, AnafStore, regulile) si AnafConfigurator.razor (Setari -> ANAF, in ModuleGate, cu @namespace-ul vechi). AnafApply.cs si AnafDifferencesDialog raman la editoarele de beneficiari si furnizori. AnafException e IExpectedAnswer.
- ANAF nu arunca exceptii, raspunde Unavailable: LookupCompanyAsync raporteaza raspunsul Unavailable ca defectiune (AnafUnavailableException) si gasit/negasit/CUI invalid ca succes; cu circuitul deschis raspunde imediat Unavailable cu explicatie, fara sa apeleze ANAF. Cu modulul oprit, stand-in-ul raspunde Unavailable, deci editoarele merg pe fluxul existent (introdus manual, ANAF indisponibil). Metodele de configurare trec prin RunAsync.
- Teste: AnafModuleChecks in grupul modules (circuit deschis de raspunsuri Unavailable, refuz imediat fara apel, 8 metode de configurare refuza, revenire dupa pauza, raspunsurile nu sunt defectiuni, inregistrare, oprire din configurare, arhitectura); suita in memorie 1340 PASS; MariaDB Suppliers and invoices (65) PASS. Verificat in browser cu modulul oprit (Setari -> ANAF, editorul de furnizor) si pornit (Setari -> ANAF).

## Finalizat la 16.10.2026 09:05 - Modulul Preluare factura (al saptelea modul), IBelongsToModule, banner interactiv

- Modules/Invoices: InvoicesModule (id preluare-factura), GuardedInvoiceAnalysisService (5 puncte de intrare, inclusiv membrii sincroni in memorie), GuardedInvoiceTemplateService (11), inlocuitori Unavailable* (RenameSupplierAsync intoarce 0, Get intoarce null) si un InvoiceAnalysisStore gol pentru endpointul media; mutate in modul: InvoiceAnalysisService, InvoiceTemplateStore, FileInvoiceTemplateStore, InvoiceLab, InvoiceReference, InvoiceRegionPicture, InvoiceVariants, InvoiceXmlDescription, InvoiceXmlTree, paginile InvoicePickup (+ partiale) si InvoiceViewer, InvoiceTemplateWorkbench (+ partiale), InvoiceTemplatesList, InvoiceXmlTemplateEditor, InvoiceXmlLinker, Pickup*TemplateBar, PickupProductCell (cu @namespace-urile vechi). Motorul de citire/analiza ramane in Services/Invoices (folosit si de modulul Ocr; InvoiceRowSeparators e partial al InvoiceTableReader), la fel InvoiceProductMatcher (Oferte, coduri furnizor) si StagedProduct.
- Consumatori: Settings -> Facturi in ModuleGate; link-ul din meniul Produse, tile-ul si butonul Preia din PDF (EntryOriginPicker) apar doar cat modulul merge; MariaSupplierRepository ignora ModuleUnavailableException la redenumirea furnizorului in sabloane.
- ModuleRegistry: IBelongsToModule (Modules.cs) - o exceptie atribuita unui modul (OcrWorkerException -> ocr) se numara doar la acel modul; analiza de facturi apeleaza citirea OCR si nu mai preia vina.
- Corectie (gasita in browser): ModuleAlertBanner nu se reimprospata niciodata in aplicatia reala fiindca layout-ul se reda static; acum este insula interactiva (@rendermode in MainLayout) si dispare in sub 0,5 s dupa Reincearca; test de arhitectura pentru asta + test bUnit pentru clic pe Reincearca in panou.
- Teste: InvoiceModuleChecks (21 de verificari) in grupul modules, 2 verificari noi pentru banner, 1 pentru EntryOriginPicker cu modulul oprit; suita in memorie 1365 PASS (xml si pdf incluse); MariaDB 2117 PASS cu aceeasi sectiune care pica de la inceput (User types). Verificat in browser pe baza de test (cont claude.test): modul oprit din configurare, defectiune reala (definitie de sablon cu JSON invalid, JsonException x3) cu iesire din functiune, OCR neatins, furnizorii si intrarile merg, revenire si Reincearca, Jurnal.

## Finalizat la 16.10.2026 09:25 - Preluare factura: descrierea intrarii propusa automat

- La pasul 3 al preluarii (PDF), cand sablonul nu are descriere pentru intrare sau fisierul nu are sablon, descrierea nu mai ramane goala: InvoicePickup.Finish (PdfEntryDescription) foloseste textul simplu "Factura <numar> - <furnizor> (preluata din PDF)", deja folosit la XML ("preluata din XML"); textul vine dintr-o functie pura InvoiceProductDescription.PlainEntry (numarul confirmat la pasul 2 sau cel citit, furnizorul din registru, fara spatii goale, maximum 500 de caractere); descrierea scrisa de utilizator ramane neatinsa. Inainte, intrarea era refuzata (Completeaza campul Descriere) iar finalizarea se salva partial (factura si produsul da, intrarea nu).
- Teste: 3 verificari pe InvoiceProductDescription.PlainEntry (InvoiceChecks) si una pe pasul 3 al asistentului (PickupWizardChecks); suita in memorie 1369 PASS. Verificat in browser pe baza de test (PDF Dipol, sablon fara descriere): descriere propusa, finalizare din prima, intrarea salvata cu descrierea propusa.

## Finalizat la 16.10.2026 09:45 - Modulul Notificari (al optulea modul)

- Modules/Notifications: NotificationsModule (id notificari), GuardedExpiryNotificationService (13 puncte de intrare prin RunAsync si 3 conveniente - GetThresholdDaysAsync, AlertCountAsync, EvaluateAsync - prin TryRunAsync, cu default-ul zilelor propuse / 0 alerte / nimic evaluat), UnavailableExpiryNotificationService; mutate in modul: clasa ExpiryNotificationService (scoasa din ExpiryNotifications.cs), MariaExpiryNotificationRepository, DefaultNotificationTemplates, pagina Notifications (/notificari), NotificationTemplatesEditor si NotificationSettingsEditor (cu @namespace-urile vechi, pagina cu [Module]). Contractul (IExpirySource, IExpiryNotificationService, ExpiryInstance, ExpiryTemplateRules, ExpirySourceKeys, recordurile) si NotificationSettings raman in nucleu; sursele domeniilor nu s-au atins.
- Consumatori neatinsi: layout-ul, pagina principala, fisa beneficiarului, harta, Mentenanta, Analizele de risc si endpointul /api/notifications/alerts primesc default-urile de la wrapper / inlocuitor. Editate doar: fila Setari -> Notificari (ModuleGate), linkul din meniu si tile-ul (doar cat modulul merge), Program.cs (sabloanele implicite se creeaza doar cat modulul functioneaza), ServiceRegistration.
- Teste: NotificationModuleChecks (18 verificari) in grupul modules; suita in memorie 1387 PASS; MariaDB 2142 PASS cu aceeasi sectiune care pica de la inceput (User types). Verificat in browser pe baza de test: oprit din configurare (pagina, meniu, tile, fila din Setari, endpointul de alerte = 0, fisa beneficiarului) si pornit, cu o defectiune reala (expiry_date 0000-00-00 intr-o notificare): InvalidCastException din navigarea obisnuita a scos modulul, nicio pagina nu a cazut, revenire singura dupa restaurare, Jurnal Oprire/Revenire modul.
## Finalizat la 16.10.2026 10:34 - Serviciile de fundal nu mai opresc aplicatia (AddHostResilience)

- Verificare de izolare a serviciilor de fundal (BackupScheduler, ChangeEventRelay, RunTrackingService, ChangesHub): buclele lor prind deja erorile, dar implicit .NET opreste TOT host-ul cand un BackgroundService arunca din ExecuteAsync. Startup/HostResilience.cs (AddHostResilience, inregistrat in Program.cs) seteaza HostOptions.BackgroundServiceExceptionBehavior = Ignore: serviciul care cade se opreste singur, host-ul continua si eroarea ramane in log. RunMarker.ReadPrevious prinde acum si UnauthorizedAccessException (marcaj de rulare ilizibil), care ar fi oprit aplicatia la pornire.
- Teste (RunTrackingChecks): un BackgroundService care arunca dupa pornire - fara setare host-ul se opreste (control), cu AddHostResilience ramane pornit - si Program.cs inregistreaza setarea; grupul runtracking 69 PASS, suita in memorie 1372 PASS.

## Finalizat la 16.10.2026 11:27 - Backup, restaurare si copiere NAS intr-un proces separat (modulul backup)

- Modulul backup (Modules/Backup/, al zecelea): backup-ul, restaurarea si copierea pe NAS ruleaza in BlazorStoc.dll --backup-worker, cu aceleasi clase motor din Services/. Cerere pe stdin (o linie JSON, apoi eventual cancel), raspuns pe stdout (progress, apoi result / answer / cancelled), fara folder de job ca parola NAS tastata sa nu ajunga pe disc. Workerul isi citeste configuratia ca aplicatia (fisiere, variabile de mediu, argumente), ia singur lacatul comun si actioneaza/jurnalizeaza ca utilizatorul trimis de aplicatie; programul zilnic merge prin acelasi IBackupOperations. Limite Backup:* (timp, rugaminte de oprire apoi omorarea arborelui, paralelism, memorie); la orice oprire lacatul workerului se sterge pe loc, iar pachetul pe jumatate scris, fisierul cu parola contului de dump si folderul despachetat se sterg. Backup:Mode=InProcess ramane calea inapoi.
- Corectie: MaintenanceInProgressException (apel al altei sesiuni in timpul unui backup) nu mai este defectiune de modul; inainte paginile deschise in timpul unui backup scoteau din functiune Notificari. Setari -> Backup arata nota in loc de tabelul de pachete cat modulul e oprit.
- Teste: grupul backupworker (46 verificari, workerul jucat de scripturi PowerShell), sectiunea MariaDB Backup worker (backup real, lacat, anulare, restaurare pana la comutare, NAS oprit), verificare noua in ModuleChecks; in browser pe baza de test: backup din Setari, jurnal, pagina de asteptare, defectiune reala (limita de timp), backup programat de la sistem.

## Finalizat la 16.10.2026 13:57 - Furnizorii si facturile de furnizor ca modul (furnizori)

- Modules/Suppliers (al unsprezecelea modul): paginile /furnizori, /furnizori/{id}, /facturi si cele patru servicii (furnizori, facturi de furnizor, coduri de produs, jurnal de recunoastere) cu circuit breaker si stand-in-uri; meniul si tile-urile urmeaza modulul; SupplierEditor ramane in nucleu. Stocul citeste tabelele direct prin SQL, deci istoricul intrarilor arata factura si furnizorul si cu modulul oprit.
- Consumatori: originea unei intrari ofera doar intrarea libera cat modulul e oprit, preluarea facturii spune ca furnizorii sunt indisponibili si dezactiveaza incarcarea, endpoint-ul CSV raspunde 503.
- Teste: SupplierModuleChecks, ComponentChecks (originea intrarii); suita in memorie 1453 PASS, MariaDB 2232 PASS, supervizor 30 PASS; browser pe baza de test: modul oprit din configurare si defectiune reala (data corupta la un furnizor), revenire dupa 30 s.

## Finalizat la 17.10.2026 17:54 - Restaurare completa prin worker si pagina de asteptare la backup/restaurare

- Restaurare completa (comutarea schemelor _bak / _old cu contul blazorstoc_restore) rulata prin workerul de backup pe baza locala BlazorStoc: reusita (72 tabele, 370 produse, 18 triggere, BlazorStoc_old pastrata, Jurnal "Restaurare"); prima incercare s-a oprit inainte de comutare la verificarea copiei de siguranta, din cauza a doua aplicatii care se luptau pentru portul 5087 (instanta start-preview + supervizorul programat) si scriau "Oprire neasteptata aplicatie" in Jurnal.
- Defect corectat: in timpul unui backup/restaurare, paginile cu politici perm:* dadeau 500 cu corp gol (redirectul spre /intretinere era dupa UseAuthorization, iar permisiunile se citesc din baza). Program.cs: redirectul vine inaintea autentificarii; Services/UserPermissions.cs: cat tine lacatul (MaintenanceInProgressException) se folosesc ultimele chei cunoscute ale utilizatorului, altfel cele ale rolului, fara cache.
- Teste: StructureChecks (ordinea redirectului fata de autorizare) si FullRun.BackupAndMaintenanceGate (permisiuni cat tine lacatul); grupul structure 39 PASS; suita completa in memorie vezi PROJECT_STATE.
- Descoperit: procesele pornite din aplicatia Claude (MSIX) vad un %LOCALAPPDATA% virtualizat, deci instanta pornita de agent si cea a supervizorului au pachete de backup si setari NAS diferite.
- Neverificat: copierea pe un NAS real prin worker (parola NAS nu e salvata pe instanta supravegheata) si pagina de asteptare in browser dupa republicare; pasii in Teste utilizator/09 (17.10.2026) si docs/TESTE_RAMASE.md.

## Finalizat la 19.10.2026 12:10 - Oprire si pornire manuala a modulelor (Setari -> Module)

- Registru: ModuleRegistry.Stop/Start/ApplyStopped/CanToggle/IsManuallyStopped; indicator ManualStop independent de circuit breaker (esecurile, succesele, Retry si cooldown-ul nu il ating); origine noua "oprit de administrator"; jurnalul nu se poate opri (ModuleRegistry.Protected); un modul care nu a pornit sau e oprit din configurare cere repornirea aplicatiei.
- Persistenta: migrarea 42 (tabelul module_state), MariaModuleStateStore si ModuleStateRestorer (serviciu de fundal: pune la loc opririle la pornire, reincearca la 10 s cat baza nu raspunde); module_state adaugat in MariaArchiveSchema.MigratedTables (backup/restaurare).
- Operatia: Modules/ModuleControl.cs (permisiunea noua setari-module.toggle, doar administrator; motiv obligatoriu; salvare -> registru -> Jurnal, cu anularea pasilor facuti daca unul esueaza). Jurnal: actiunile "Oprire manuala modul" / "Pornire manuala modul" pe numele administratorului (stare veche/noua, motiv, durata opririi), in filtrul paginii Jurnal; registrul nu mai trimite schimbare catre ModuleJournal pentru ele.
- Interfata: comutator Pornit pe fiecare modul in ModulesPanel cu confirmare si motiv (ChangeReasonField cu parametrul nou Hint), avertisment specific pe modul; placa gri a paginii principale (ModuleTile, inlocuieste ModuleGate Notice=false; se actualizeaza singura) pentru orice modul oprit; ModuleUnavailable spune "Modul oprit temporar" pentru o oprire manuala; BackupScheduler asteapta cat modulul Backup este oprit (un rand in log la pauza si la reluare).
- Verificari: suita completa in memorie (1564 PASS), toate sectiunile MariaDB (2353 PASS, inclusiv sectiunea noua "Module state"), migrarea 42 aplicata pe baza de dezvoltare si pe cea de test; browser pe instanta de test (baza de test): oprire fara motiv refuzata, oprire cu motiv, banner, placa gri 467x145 ca celelalte, pagina directa "Modul oprit temporar", Jurnal pe numele administratorului, oprirea ramane dupa repornirea aplicatiei, pornire cu durata in Jurnal, modul oprit din configurare (comutator dezactivat, placa gri "Indisponibil momentan"), pauza si reluarea programarii backup in log. Vizualizarea cu un utilizator obisnuit este acoperita de teste de componente (nu s-a creat un cont de test).

## Finalizat la 19.10.2026 14:13 - Help contextual - etapa 1 (infrastructura si topicuri pilot, branch feature/help)

- Decizii utilizator 19.10.2026 in docs/PROPUNERE_HELP.md sectiunea 7 (format text .help, fara filtrare pe drepturi, cautare numai din pagina principala, doar romana, fara help la confirmari, actualizare la rebuild, help si pe Login/AccessDenied, ordinea meniului).,Cod: Services/Help (HelpModel, HelpParser, HelpCatalog cu rute/taburi/cautare, HelpRenderer), Startup/HelpEndpoints.cs (/ajutor/fereastra, /ajutor/subiect, /ajutor/cautare, /ajutor/imagine), wwwroot/help.js (dialog nativ, listener delegat; MainLayout este randat fara interactivitate, deci nu s-a folosit componenta Blazor interactiva), Components/Shared/HelpButton.razor, iconita in MainLayout/PopoutLayout/Login/AccessDenied, CSS .help-* in wwwroot/app.css, resurse incorporate Assets/Help/*.help si img/.,Topicuri: Pagina principala, Produse si stocuri (Catalog), De regularizat, Istoricul modificarilor, Autentificare, Acces refuzat; restul in ordinea meniului (lista Pending din tests/BlazorStoc.Checks/HelpChecks.cs).,Verificari: grupul help (parser, catalog, randare, acoperirea paginilor, referinte); browser pe instanta de test 5089 (pagina principala cu cautare, tab De regularizat, Acces refuzat, fereastra separata a hartei, ajutor peste un dialog); pasii in Teste utilizator/17_Help.md.

## Finalizat la 19.10.2026 14:20 - Help contextual - topicuri Preluare factura, Iesire multipla, Export consum, Inventar

- Topicuri noi in Assets/Help: preluare-factura, preluare-factura-fereastra, iesire-multipla, export-consum, inventar, inventar-previzualizare, inventar-preluare; HelpButton in dialogurile de previzualizare inventar si confirmare preluare inventar.,Lista Pending din HelpChecks.cs a scazut cu aceste pagini. Verificari: grupul help, grupul components (840 PASS), browser pe preview 5089; pasii in Teste utilizator/17_Help.md.

## Finalizat la 19.10.2026 14:28 - Help contextual - topicuri Administrare

- Topicuri noi in Assets/Help pentru Categorii (+ parametri obligatori), Beneficiari (lista, fisa, formular beneficiar, formular proiect, formular punct de lucru, Date diferite in ANAF), Furnizori (lista, fisa, formular), Facturi (lista, Intrari fara factura, editare, factura deschisa, produs manual, legare intrari), Vehicule (lista, fisa, echipamente, formular, expirare, transfer), Utilizatori (lista, fisa, formular), Nomenclator.,HelpButton adaugat in antetul formularelor/dialogurilor corespunzatoare (dialog-head sau heading-actions). Un test din PickupWizardChecks cauta primul buton din antetul editorului; a fost restrans la button.danger.,Lista Pending din HelpChecks.cs: raman Oferte, Mentenanta, Analize de risc, pagina produsului si miscarile, proiecte, Notificari, Jurnal, Setari. Verificari: grupurile help si components, suita completa in memorie; pasii in Teste utilizator/17_Help.md.

## Finalizat la 19.10.2026 14:49 - Help contextual - topicuri pe toate ferestrele ramase (Oferte, Mentenanta, Analize de risc, Produs, Proiecte, Notificari, Jurnal, Setari)

- Topicuri noi in Assets/Help pentru toate paginile si formularele/dialogurile ramase; HelpButton in antetul lor. Lista Pending din HelpChecks.cs este goala: orice pagina noua fara topic esueaza testul.,HelpChecks: verifica si ca pictogramele din topicuri exista in app.css, ca eticheta de tab ignora numarul din coada ("Registru 12"), si ca fiecare fisier cu fereastra peste pagina are HelpButton sau e pe lista de exceptii (confirmari/invelisuri). HelpCatalog.CleanTab ignora numarul de la sfarsitul etichetei.,Corectat: eticheta "Registru interventii" din Mentenanta arata text brut (text lipit de @if); un test din PickupWizardChecks restrans la butonul Inchide (butonul de ajutor din antetul editorului).,Verificari: suita completa in memorie (1600 PASS), grupul components; browser pe preview 5089 (Setari cu toate sectiunile si subsectiunile, Notificari, Analize de risc).

## Finalizat la 19.10.2026 16:12 - Help: capturi de ecran cu chenar pulsatil

- Fiecare topic de fereastra are captura (1920x1080) in sectiunea Elementele ferestrei si tabelul elementelor; clic pe un rand = chenar pulsatil pe element (doar cat randul e ales), marire, iconita Arata pe pagina (wwwroot/help.js, help-match.js).
- Unealta tools/help-capture.mjs (CDP, Edge) genereaza imaginile si hartile; date demo fictive: tools/help-demo-db.ps1 + tests/BlazorStoc.HelpDemo (baza blazorstoc_demo).
- Verificari: grupul help 61 PASS; chenar, Escape, marire si Arata pe pagina verificate in browser pe 5089; 81 capturi (7,7 MB), 8 topicuri fara captura (lista WithoutCapture).

## Finalizat la 19.10.2026 17:02 - Help: capturi pentru sabloanele de factura, fereastra facturii si harta

- Inca 7 topicuri au captura: Generare/Editare/Camp/Coloana/Salveaza ca nou/XML (sabloane de factura), fereastra separata a facturii preluate, punctul de pe harta; acum 88 capturi (9 MB), singurul topic fara captura este Date diferite in ANAF (aplicatia cheama numai serverul real ANAF).
- Unealta: pasi noi upload/jsclick/visit/popup, ferestrele .invoice-modal sunt recunoscute de help-match.js, captura ferestrei se ia asa cum e pe ecran; --prepare salveaza si un sablon de factura; tests/BlazorStoc.HelpDemo --files scrie PDF si XML demo.
- Verificari: grupul help 61 PASS.

## Finalizat la 19.10.2026 17:11 - Help: captura pentru Date diferite in ANAF

- Fereastra ANAF are captura, facuta cu CUI-ul real RO9178894 (Electric Standard Prest Simeria, ales de utilizator; apel real catre ANAF, cere internet); toate cele 89 de topicuri au captura, lista WithoutCapture este goala.

## Finalizat la 20.10.2026 13:50 - Setari -> Baza de date (stare, conexiune, conturi, sesiuni, server si porturi)

- Acces pe rolul Administrator (fara dependenta de administratorul configurat); tab-ul Baza de date nu depinde de permisiunile din baza, deci ramane utilizabil cand baza e oprita. Reconfirmare cu parola contului propriu (blocare 1 minut dupa 5 greseli); toate operatiile care schimba ceva se fac in ferestre cu parola administratorului.
- Stare (conexiune, schema, versiune, port salvat/aplicat, sesiuni deschise cu fereastra de detalii si inchidere de catre administrator, numar de sesiuni corect) si Conexiune (host, port de conectare, cont, parola, SSL; test; salvare cu verificare dupa aplicare si revenire automata; revenire la configurarea de baza). Fisier de suprascriere criptat in `%ProgramData%\BlazorStoc` (`App:DataRoot`, mutare cu `tools\migrate-data-root.ps1`), citit si de procesul de backup.
- Conturile bazei: catalog de patru conturi fixe `ESPGestiuneStoc_*`, verificare (conectare si drepturi exacte), schimbare parola (pe cont si toate, proprii sau generate, in doua faze), resetare cu contul de administrare, export/import criptat cu fraza-parola (root inclus implicit), somare cu blocare cat timp exista parole implicite; ferestre cu verificarea live a repetarii parolelor si frazelor-parola.
- Serverul bazei (serviciul Windows `BlazorStocMariaDB`, `tools\install-mariadb-service.ps1`): pornire, oprire (cuvant de confirmare), repornire, schimbare port cu copie `my.ini`, revenire la portul vechi daca nu porneste si urmarirea portului de catre conexiune si contul de administrare; portul ocupat de alt program este numit (nume, PID) cu port liber propus; `tools\sync-dev-port.ps1`. Aplicatia: port si interfata propri, repornire reala sub supervizor (cod 75) cu deschiderea automata a adresei noi; supervizorul respecta portul salvat si nu mai porneste MariaDB.
- Jurnal: actiuni exacte (Oprire/Pornire/Repornire server baza de date, Modificare port server baza de date, Repornire aplicatie, Modificare port aplicatie, conturi, sesiuni, export/import); filtre in Jurnal.
- Help: topicurile `setari-baza-stare`, `-conexiune`, `-sesiuni`, `-conturi-operatii`, `-server-operatii` cu capturi regenerate doar pentru ferestrele modificate.
- Verificari: `dbsettings` 150 PASS, help 61, componente 1018, MariaDB 2534 (inaintea ultimelor modificari de interfata). Pe calculator, cu serviciul real: repornire server din pagina, port 3307 -> 3308 -> 3307, portul tinut de alt program (numit, port propus), port aplicatie 5089 -> 5090 -> 5089 sub supervizor cu deschidere automata. Doua defecte gasite si corectate in browser (chei duplicate la reafisare, parola pierduta intre salvare si repornire), fiecare cu test.

## Finalizat la 20.10.2026 14:22 - Utilizatori mutati in Setari

- Lista de utilizatori iese din meniul Administrare si devine Setari -> Utilizatori (subtab Utilizatori, alaturi de subtab Tipuri de utilizatori); fila veche Tipuri de utilizatori este acum subtab.
- Fisiere: Components/Shared/UsersPanel.razor (nou, din Pages/Users), Shared/UserEditor.razor (mutat din Pages), Pages/Users.razor (doar redirect), Pages/Settings.razor, Layout/MainLayout.razor, Dashboard, UserDetail, UserNavigation.ListUrl, topicurile .help.
- Verificari: componente 1018 PASS, help 61 PASS; browser pe instanta de test (baza demo): tab, subtab-uri, editor, ?edit=, redirect /utilizatori, adresa veche tipuri-utilizatori; capturi help refacute pentru utilizatori, utilizatori-detaliu, utilizatori-editor, setari-tipuri-utilizatori.

## Finalizat la 20.10.2026 15:00 - Actualizarea aplicatiei, etapa 1: versiune, registrul migrarilor, date in afara codului

- Versiunea aplicatiei (AppVersion, <Version> 0.5.0 in csproj) in /health, /health/modules, Setari -> Module si subsolul meniului; migrarea 43 cu registrul schema_migrations (MariaSchemaLedger, scris cu contul app), MariaSchemaMigrator.Plan (baseline la prima rulare, apoi doar migrarile in asteptare, reparatie la coloana pierduta), checksum SHA-256 si drift (--migrate-schema cod 3); configurarile ANAF si harta si jurnalul in fisier in radacina datelor (AppDataRoot.DataFile, DefaultLogFolder, copiere o singura data din data\ vechi); schema_migrations adaugata in lista de tabele a backup/restore.
- Fisiere: Services/AppVersion.cs, MariaSchemaLedger.cs, MariaSchemaMigrations.cs, Startup/AppDataRoot.cs, Assets/Migrations/043.sql, Program.cs, ModulesPanel.razor, MainLayout.razor, setari-module.help (+captura), tests UpdateChecks si sectiunea MariaDB Schema ledger; docs/PROPUNERE_ACTUALIZARE.md.
- Verificari: suita in memorie 1794 PASS, MariaDB 2597 + 29 PASS (sectiunea Database accounts cu MARIA_ADMIN_CNF pe portul 5088), grupul update 19; migrarea reala pe baza BlazorStoc: baseline 43 randuri, rerulare 0 aplicate, migrare in asteptare aplicata ca applied, drift detectat (cod 3) si refacut; browser pe instanta demo: linia de versiune si subsolul; captura setari-module refacuta. Corectie fata de propunere: migrarile raman fisiere SQL incorporate (exista deja), nu clase C#.

## Finalizat la 20.10.2026 15:08 - Actualizarea aplicatiei, etapa 2: pachet semnat si verificarea lui

- Pachetul de actualizare semnat: tools/release.ps1 (verificari, publish win-x64 framework-dependent, descrierea release-ului, cheia masinii, pachet, verificare din fisier) si proiectul tools/BlazorStoc.Updater (comenzile keygen, fingerprint, pack, verify): cheie ECDSA P-256 protejata cu DPAPI in %LOCALAPPDATA%/BlazorStoc-release, manifest.json semnat, zip .bsu cu manifest, semnatura, cheia publica si app/; verificatorul citeste fara sa extraga (nume sigure, semnatura pe octetii manifestului, hash si dimensiune pe fiecare fisier, nimic in plus sau lipsa, limite de citire, lista de semnatari de incredere: valid dar necunoscut = neinstalabil). BlazorStoc.dll --describe-release da versiunea, schema si migrarile cu checksum.
- Defect gasit si corectat: dotnet publish copia in iesire tot local-secrets/ (parolele conturilor) si data/ (configurarile masinii) si 874 MB de runtime-uri ale tuturor platformelor; BlazorStoc.csproj le exclude acum, packer-ul refuza orice pachet cu fisiere private (local-secrets, data, keys, logs, *.private.json, .env), iar publish-ul pentru server e win-x64.
- Fisiere: tools/release.ps1, tools/BlazorStoc.Updater/*, Services/ReleaseDescription.cs, Program.cs, BlazorStoc.csproj, tests PackageChecks (grupul package, 19), docs/PROPUNERE_ACTUALIZARE.md, TODO.md (Task 2 = etapele 3-5).
- Verificari: suita in memorie 1813 PASS; release real 0.5.0 end-to-end: 302 fisiere, 100 MB, semnat si verificat din fisier, fara fisiere private in pachet.

## Finalizat la 20.10.2026 15:38 - Actualizarea aplicatiei, etapa 3: Updater care instaleaza, rollback, supervizor pe current.txt

- Updater-ul care instaleaza (tools/BlazorStoc.Updater): comenzile init, install, rollback, status, trust; layout de instalare (releases/<versiune>/app, current.txt, previous.txt, state/, updater/, private/); UpdateEngine: verificare cu lista de semnatari de incredere (cheie noua = confirmare a amprentei de catre administrator), compatibilitate (platforma, versiune, MinFromVersion, downgrade doar cu --allow-downgrade), spatiu pe disc, despachetare cu hash langa versiunea care ruleaza, oprire, backup cu versiunea care ruleaza, comutarea atomica a pointerului, migrari cu versiunea noua si contul migrator din private/, pornire, poarta de sanatate pe /health cu versiunea noua, rollback automat (pointer, restaurarea bazei daca migrarile pornisera, repornirea versiunii vechi), rollback manual, reparatie cu install --reinstall, retinerea ultimelor versiuni, blocaj contra a doua actualizari, stare si istoric pentru aplicatie.
- Supervizorul porneste versiunea din current.txt la fiecare pornire (tools/supervisor.ps1 -InstallRoot). In aplicatie: --schema-status, Database:MigrateAtStartup (pe server schema o schimba doar Updater-ul), fisierul contului migrator ilizibil nu mai opreste pornirea, BackupKind.PreUpdate (insigna Pre-actualizare, nu se sterge din aplicatie), help setari-backup si captura refacute.
- Verificari: suita in memorie 1851 PASS (grupul package: 38 de verificari ale motorului cu gazda si unelte false), MariaDB 2683 PASS, supervizor 36 PASS; procese reale pe o instalare de proba (instalare noua, actualizare cu backup real, actualizare cu migrare in asteptare aplicata de contul migrator, versiune care nu raspunde -> rollback, backup esuat -> rollback, rollback manual, status, trust).
- Defecte gasite si corectate in rularea reala: backup worker-ul anuleaza lucrarea daca intrarea lui se inchide (Updater-ul tine stdin deschis); redenumirea unui folder poate fi refuzata cateva secunde de un scanner/clientul de sincronizare (se reincearca ~10 s); un blocaj ocupat nu mai arunca exceptie.

## Finalizat la 20.10.2026 15:46 - Actualizarea aplicatiei, etapa 3: verificarile ramase si protejarea instalarii

- Verificarile ramase ale etapei 3 au fost facute: (1) init rulat ca administrator pe un folder de proba: updater/ si private/ nu mai pot fi citite sau scrise de un utilizator obisnuit, iar Updater-ul elevat citeste si scrie lista de chei; (2) restaurarea reala: update cu migrare in asteptare + versiune care nu raspunde -> baza restaurata automat din backup-ul facut inainte (9 beneficiari, 370 produse, la fel), versiunea veche repornita; (3) pornirea prin sarcina programata: Action start porneste sarcina, care porneste supervizorul, care porneste versiunea din current.txt (sarcina de proba, stearsa dupa).
- Gaura de securitate gasita si corectata: radacina unei instalari sub C:/ mosteneste Authenticated Users: modify, deci orice utilizator local putea repointa current.txt sau schimba o versiune (cod rulat cu contul aplicatiei). Acl.ProtectInstallation (apelat de init ca administrator): Administrators si SYSTEM controleaza, Users citesc si executa, scriu numai in updates/staged, logs/ si state/supervisor/; verificat cu un utilizator obisnuit (scriere in current.txt si releases/ refuzata, in cele trei locuri permisa).
- Eroare de compilare introdusa de o editare de mesaj in UpdateEngine (ghilimele neescapate), gasita la reconstruirea pachetelor si corectata.

## Finalizat la 20.10.2026 17:57 - Actualizarea aplicatiei, etapa 4: Setari -> Actualizare

- Tab Setari -> Actualizare (doar administrator, permisiunile setari-actualizare.view/.apply): incarcare pachet .bsu, verificare de catre Updater (semnatura, semnatar de incredere, versiune, platforma, spatiu, schema si migrari noi, note), confirmare cu motiv, anunt pentru toti utilizatorii cu numaratoare (Update:NoticeSeconds, 60 s) si anulare, urmarirea etapelor, revenire automata, banda de eroare cu luare la cunostinta, istoric.
- Aplicatia nu are drepturi asupra instalarii: lasa request-<id>.json in updates/staged si porneste sarcina programata BlazorStocUpdater-<hash> (inregistrata de init ca administrator), care ruleaza Updater run-requests; cererea nu e de incredere (pachet = nume de fisier, verificare repetata, fara downgrade, reinstalare sau cheie noua din aplicatie).
- Jurnal: opt actiuni noi (Actualizare aplicatie, Anulare actualizare aplicatie, Actualizare reusita, Actualizare esuata, Actualizare refuzata, Revenire la versiunea anterioara, Actualizare aplicatie (installer), Confirmare esec actualizare); rezultatul se scrie din state/update-history.jsonl o singura data (marker in radacina datelor), si pentru installer.
- Cod: Services/Update/, UpdatePanel.razor, UpdateBanner.razor, Updater UpdateRequests.cs si UpdaterTask.cs, tools/updater-task.ps1, init --env, supervisor.ps1 seteaza App__InstallRoot. Help: Assets/Help/setari-actualizare.help + captura.
- Corectii gasite la verificarea reala: scripturile supervizorului sunt in scripts/ (nu in updater/, inchis contului aplicatiei); mediul sarcinii Updater-ului vine din settings.json; jurnalul asteapta linia de istoric a actualizarii care a adus versiunea; banner-ul se actualizeaza dupa luarea la cunostinta.
- Verificat: suita 1916 PASS, grupul package 122 PASS, help 61 PASS, MariaDB (sectiunea Database accounts 29 PASS pe portul 5088), supervizor 36 PASS, plus server de proba real (supervizor si sarcini reale, cont neelevat): incarcare 100 MB, anulare, actualizare reusita de patru ori, refuz dupa confirmare, revenire automata, cheie necunoscuta, sarcina lipsa, installer manual cu intrare in Jurnal. Curatat dupa verificare.

## Finalizat la 20.10.2026 18:42 - Actualizarea aplicatiei, etapa 5: installer si documentatie de operare

- Installerul BlazorStoc-Actualizare-<versiune>.exe, produs de tools\release.ps1 langa pachetul .bsu (circa 114 MB): un lansator mic (tools\BlazorStoc.Installer, self-contained, un fisier, trimmed) la coada caruia BlazorStoc.Updater make-installer adauga un zip cu pachetul, Updater-ul acelei versiuni (cu scripturile) si installer.json, apoi lungimea si un marcaj (Installer\InstallerPayload.cs). Lansatorul scoate Updater-ul si pachetul intr-un folder temporar inchis (doar Administrators/SYSTEM) si ruleaza dotnet BlazorStoc.Updater.dll: logica de decizie ramane a Updater-ului, deci merge si cu aplicatia moarta. Fara drept de administrator se reporneste elevat.
- Optiuni: actualizare (implicit), --repair, --rollback [--restore-db], --status, --check (fara administrator; release.ps1 il ruleaza), --init (primul pas pe un server nou, fara instalare; apoi se inregistreaza supervizorul si se ruleaza din nou), --trust (amprenta completa), --allow-downgrade, --yes, --install-root. Radacina instalarii se gaseste din HKLM\SOFTWARE\BlazorStoc\InstallRoot (scris de init), BLAZORSTOC_INSTALL_ROOT sau --install-root. Dupa un rezultat bun, comanda refresh inlocuieste Updater-ul si scripturile din instalare cu cele din installer. Coduri de iesire proprii 10-16; rollback reusit intoarce 0.
- Updater: comenzile make-installer si refresh, Cli public cu EngineFactory (testele ii dau o aplicatie falsa), init scrie radacina in registru. Corectii gasite la rularea reala: repararea unei versiuni stricate era refuzata (acum current.txt care o numeste e de ajuns), un rollback esuat la restaurarea bazei lasa aplicatia oprita (acum porneste din nou versiunea care rula), mesajele de confirmare spun ce se intampla de fapt.
- Documentatie de operare: docs\OPERARE_ACTUALIZARE.md (prima instalare, actualizare, aplicatie moarta, restaurare din backup server/NAS, chei de incredere, limite, depanare). Pasii utilizatorului: Teste utilizator\09.
- Verificat: grupul package 169 PASS (payload, argumente, runner si linia de comanda a Updater-ului pe o aplicatie falsa), suita completa 1962 PASS; cu fisierele reale facute de release.ps1 (lansator real, dotnet, supervizor si sarcini programate reale, cont neelevat, instalare protejata, baza de test): --init, prima instalare, actualizare cu aplicatia pornita si backup, rollback cu restaurarea reala a bazei, repair pe versiune stricata cu aplicatia oprita, status, pachet cu cheie necunoscuta refuzat, repornire elevata, sarcina Updater-ului dupa refresh, intrarile din Jurnal. Curatat dupa verificare (sarcini, registru, folder de proba, cont de restaurare de test).

## Finalizat la 20.10.2026 20:44 - Backup si restaurare cu imaginile si fisierele aplicatiei

- Orice backup (la cerere, programat, la preluarea inventarului, pre-restaurare, pre-actualizare) contine acum, pe langa baza de date, imaginile si fisierele aplicatiei: product-images, project-files, service-photos si archive-files. Nu intra cheile Data Protection, pachetele de backup si run-state (pachetul ajunge pe NAS). In pachet: assets/<folder>/<cale>, assets.json (lista cu marime si SHA-256) si, in manifest, doar numarul de fisiere, marimea si o semnatura a listei (FileCount, FilesBytes, AssetsSha256), ca listarea pachetelor sa ramana ieftina.
- Backup: pachetul se scrie intr-un singur zip; fisierele se listeaza inainte si dupa si un fisier schimbat in timpul copiei opreste backup-ul; verificarea de spatiu tine cont de marimea imaginilor. Restaurare: pasul 1b verifica lista, semnatura si fiecare fisier; pachetul e "identic" numai daca si fisierele coincid; fisierele se pregatesc langa foldere, folderele se schimba, apoi baza, iar daca baza nu se schimba folderele vechi revin; mesajul de dupa restaurare spune cate fisiere au fost restaurate (RestoreResult.Note). Un pachet mai vechi, fara fisiere, restaureaza numai baza si lasa imaginile.
- Cod: Services/BackupAssets.cs (nou), DatabaseBackup.cs, DatabaseRestore.cs, BackupPackagesTable.razor, RestoreConfirmationDialog.razor; help setari-backup.help; docs/OPERARE_ACTUALIZARE.md; Teste utilizator/09.
- Verificat: grupul backupassets 26 PASS (format, verificare, semnatura, pregatire, schimbare cu rollback, nume nesigure, manifest vechi), suita completa 1989 PASS, suita MariaDB toate sectiunile PASS (sectiunea Backup worker 26 PASS, cu fisiere de proba in pachet) in afara sectiunii Database accounts, care are portul vechi 3307 in admin.private.cnf (nu are legatura cu schimbarea), si rulare reala pe baza de test cu workerul: backup cu fisiere, restaurare care readuce baza si fisierele exact, pachetul pre-restaurare cu fisierele inlocuite, pachet cu fisier stricat refuzat fara modificari, pachet vechi restaurat doar ca baza, baza identica cu fisiere diferite restaurata. Constatari: triggerele bazei apartin, dupa o restaurare, contului de restaurare (nu se sterge acel cont); un pachet mai vechi decat schema curenta este refuzat ca structura diferita.

## Finalizat la 21.10.2026 08:33 - Installerul instaleaza tot si alege porturile libere

- --init (BlazorStoc-Actualizare-<v>.exe) face acum instalarea completa pe un server nou: verifica la momentul instalarii porturile initiale ale aplicatiei (5087) si ale bazei de date (3307) si, daca sunt ocupate, alege urmatoarele libere (PortSelector, ascultatori TCP pe orice adresa; cele doua porturi nu coincid); le scrie in updater/settings.json (port, databasePort, mariaServiceName), my.ini, application-connection.private.json si sarcina supervizorului; a doua rulare pastreaza porturile.
- Serverul de baze de date il face installerul (tools/provision-database.ps1): MariaDB 11.4.13 (descarcat cu SHA-256 fixat, --maria-zip sau --maria-bin), serviciul Windows BlazorStocMariaDB (cont virtual, pornire automata, repornire dupa esec, drept de pornire/oprire pentru contul aplicatiei), baza, cele 4 conturi cu parole generate, schema de baza + triggere (scripturile si catalogul de conturi calatoresc cu Updater-ul), fisierele private in folderul de date si contul de migrare in private/. Apoi supervizorul si prima versiune, intr-o singura comanda.
- Optiuni noi: --db-port, --maria-bin, --maria-zip, --no-database, --no-service, --no-supervisor, --no-install (doar pregatirea). Dublu clic pe un server fara instalare intreaba folderul (Enter = C:\BlazorStoc). Fisiere: PortSelector.cs, ServerProvisioner.cs, Program.cs (init), InstallerRunner/InstallerArguments, provision-database.ps1, csproj Updater; docs/OPERARE_ACTUALIZARE.md sectiunea 3, Teste utilizator/09.
- Verificari: grupul package (176 teste trecute, 11 noi: porturi ocupate mutate, pastrate la a doua rulare, instalare completa intr-o comanda, esec baza, --no-database, intrebarea de la dublu clic, PortSelector); rulare reala a init pe acest calculator (5087/5088 ocupate -> 5089; MariaDB real fara serviciu, 4 conturi, 28 tabele, migrarile 1-43 aplicate cu contul de migrare, a doua rulare idempotenta, server oprit si curatat).

## Finalizat la 21.10.2026 08:46 - Installerul recunoaste singur prima instalare (fara --init)

- Pe un server fara instalare inregistrata, o rulare simpla a installerului (sau dublu clic) face singur instalarea completa (porturi libere, baza de date ca serviciu, supervizor, prima versiune) in C:\BlazorStoc sau in folderul gol dat cu --install-root; un folder cu alt continut nu devine instalare din greseala (acolo --init explicit). IInstallerHost.DefaultInstallRoot; intrebarea de folder de la dublu clic a fost inlocuita de confirmarea obisnuita.
- Verificari: grupul package, 178 teste trecute (instalare simpla in folderul implicit, anulare cu n, folder gol dat cu --install-root, folder cu alt continut refuzat). Documentatie: OPERARE_ACTUALIZARE.md sectiunea 3, Teste utilizator/09.

## Finalizat la 21.10.2026 09:04 - Installerul acorda singur increderea cheii de semnare la prima instalare

- La prima instalare (--init cu versiune), installerul verifica pachetul din fisier si ii trece semnatarul in lista celor de incredere (updater install --trust); nu se mai tasteaza amprenta. Spune in consola ce amprenta a acceptat si ca fisierul trebuie comparat cu SHA-256 din release.ps1. Un pachet ulterior cu alta cheie ramane refuzat pana la confirmare; --init --no-install nu acorda increderea. --trust explicit are prioritate.
- Verificari: grupul package, 179 teste trecute (instalare simpla fara --trust: cheia ajunge in trusted-keys). Docs: OPERARE_ACTUALIZARE.md sectiunea 3, Teste utilizator/09.

## Finalizat la 21.10.2026 09:27 - Installerul cere si creeaza contul de administrator al aplicatiei

- La prima instalare (--init), inainte de orice, installerul cere la consola utilizator, parola si parola repetata (parolele apar ca *; la repetare o linie spune pe masura ce tastezi daca parolele coincid), cu regulile aplicatiei (nume 3-100 caractere, parola minim 8). Dupa instalarea primei versiuni, updater create-admin porneste BlazorStoc.dll --create-administrator (detaliile pe intrarea standard, parola si numele in mediul procesului, niciodata pe linia de comanda) care face utilizatorul cu rol Administrator in web_users prin MariaUserRepository (aceeasi validare si hash ca pagina Utilizatori); jurnal: actiune noua Creare cont administrator la instalare (actor sistem, motiv Instalarea aplicatiei), adaugata in AuditActions, IsCreateOrEdit si filtrul Jurnalului.
- Fara consola: --admin-user + BLAZORSTOC_ADMIN_PASSWORD; --no-admin; utilizator existent pastrat (cod 4) cu mesaj; esec la creare nu anuleaza instalarea (mesaj cu calea spre admin din configurare). Contul admin din configurare ramane ultima solutie. Fisiere: Installer/AdministratorPrompt.cs, InstallerRunner/Arguments/ConsoleInstallerHost, Program.cs (create-admin), ProcessReleaseTools, Services/AdministratorBootstrap.cs, Program.cs al aplicatiei.
- Verificari: grupul package + toate grupurile fara facturi (1250 teste trecute; teste noi: prompt cu taste simulate si verificarea live, reguli, parola din mediu, utilizator existent, esec); rulare reala pe MariaDB real: schema + migrari 1-43, create-admin (creat, a doua oara cod 4, nume invalid cod 5), rol/tip Administrator, hash ASP.NET Identity, intrare in jurnal, autentificare reala prin pagina de login cu parola corecta (intra) si gresita (refuzata) si cu admin din configurare.

## Finalizat la 21.10.2026 09:39 - Installerul aduce si instaleaza dependentele (.NET 9, ASP.NET Core 9, Visual C++)

- Installerul contine acum installerele Microsoft dotnet-runtime-9.0.20, aspnetcore-runtime-9.0.20 (versiunea 9.0.x de pe calculatorul de build) si vc_redist.x64 (payload prerequisites/, InstallerPayload.PrerequisiteFiles/ExtractPrerequisitesAsync, make-installer --prerequisites). Pe server, inainte de orice, daca lipseste dotnet sau unul din cele doua runtime-uri 9 sau runtime-ul Visual C++ nu e inregistrat (registry VC\Runtimes\x64), installerul verifica semnatura Authenticode a fiecarui fisier (valida, semnatar O=Microsoft Corporation; altfel nu il ruleaza, cod 18) si il instaleaza silentios (/install /quiet /norestart; coduri acceptate 0, 1638, 1641, 3010). --check nu instaleaza nimic. Verificarea din RuntimeProblemAsync cere acum si Microsoft.AspNetCore.App 9.
- release.ps1 descarca fisierele o data in artifacts/prerequisites (cu semnatura Microsoft verificata; -SkipPrerequisites le omite); installerul ajunge la circa 177 MB. Calea completa a lui dotnet se scrie in updater/settings.json, iar supervisor.ps1 cauta dotnet si in Program Files\dotnet (un PATH de sesiune veche nu il stia).
- Verificari: grupul package, 198 teste trecute (payload cu dependente, instalare in ordine, doar ce lipseste, semnatura nevalida refuzata, cod de eroare, cod 3010, --check, installer fara dependente; verificarea REALA a semnaturii: dotnet.exe acceptat, copie modificata/nesemnat/lipsa refuzate). O eroare a verificarii semnaturii (argumentele dupa -Command nu ajung in $args) a fost gasita la proba pe fisierele reale si corectata (calea merge prin variabila de mediu).

## Finalizat la 21.10.2026 10:05 - Installer cu fereastra (GUI)

- Dublu clic pe BlazorStoc-Actualizare-<v>.exe (sau --gui) deschide o fereastra Windows Forms in romana, cu cerere de drepturi de administrator o data la deschidere: pagina de folder + setari avansate (porturi, baza instalata sau existenta), contul de administrator (utilizator, nume afisat, parola, parola repetata cu verificarea live Parolele coincid / nu coincid inca, Continua activ numai cand e valid), rezumat si progres cu jurnal (Copiaza jurnalul, Deschide aplicatia); pe un server cu instalare propune Actualizeaza sau Repara. Foloseste acelasi InstallerRunner (GuiInstallerHost citeste iesirea Updater-ului in jurnalul ferestrei); parola ajunge prin mediu. --gui-preview arata fereastra fara instalare; optiunile date dupa --gui completeaza fereastra sau merg mai departe.
- Launcher: net9.0-windows + UseWindowsForms, fara trimming (46 MB), fisierul total circa 210 MB; fisiere noi Gui/GuiInstallerHost.cs, InstallerForm.cs, GuiProgram.cs, ConsoleInstallerHost.OwnsConsole.
- Defect gasit la proba reala si corectat: supervizorul pornit de sarcina programata nu primea variabilele din --env (App__DataRoot), updater/ fiind inchis contului obisnuit; init scrie acum scripts/environment.json, citit de supervisor.ps1.
- Verificari: grupul package, 198 teste; fereastra condusa cu UI Automation (capturi pentru toate paginile, verificarea live a parolelor, butoane); instalare COMPLETA reala printr-o fereastra elevata in folder de proba (dependente, MariaDB, supervizor, versiunea 0.5.0, /health 200, cont boss.admin, autentificare cu parola tastata reusita si cu una gresita refuzata), apoi curatenie completa.

## Finalizat la 21.10.2026 10:30 - Acces din retea implicit si dezinstalare (cu pachet de restaurare)

- Aplicatia instalata asculta implicit pe toate adresele (Hosting:DefaultBindAll din supervisor.ps1 cu -InstallRoot; alegerea salvata de administrator in pagina Conexiune are prioritate) si installerul creeaza regula de firewall BlazorStoc (port n): intrare TCP, toate profilurile, doar subreteaua locala (scripts/firewall.ps1; --no-firewall o omite).
- Dezinstalare: BlazorStoc-Actualizare --uninstall (si butonul Dezinstaleaza... din fereastra, cu dialog): doar aplicatia (supervizor, sarcini, regula de firewall, serviciul bazei, folderele, registrul; raman folderul instantei MariaDB si fisierele aplicatiei) sau stergere totala --remove-data (STERGE la consola, doua confirmari in fereastra), cu --backup-to <folder> care salveaza inainte pachetul de restaurare (backup-ul aplicatiei: baza de date + asseturi) si opreste totul fara sa stearga nimic daca pachetul nu se poate face; la consola intreaba folderul. Scripturi noi uninstall-database.ps1, firewall.ps1; updater uninstall; uninstall-database opreste si un server pornit fara serviciu.
- Verificari: package + toate grupurile fara facturi (1268 teste, 7 noi pentru uninstall); proba reala elevata intr-un folder de proba: /health 200 pe adresa LAN 192.168.100.20, ascultare 0.0.0.0, regula de firewall, apoi uninstall --remove-data --backup-to (pachet facut: dump.sql, assets.json, manifest.json; instalare, date, sarcina, firewall, registru sterse; porturi inchise) si serviciul bazei (serviciu de proba): oprit/sters, folder pastrat sau sters; dialogul de dezinstalare condus automat cu capturi. Defecte gasite si corectate la proba: serverul pornit fara serviciu nu era oprit la dezinstalare; folderul logs din folderul de date nu se stergea.

## Finalizat la 21.10.2026 11:07 - Numele admin rezervat la contul de administrator din installer

- Installerul (fereastra si consola) refuza numele de utilizator admin (orice litere), administratorul din configurare: la logare acel nume se verifica doar cu parola generata, deci un utilizator din baza de date cu acest nume nu s-ar putea autentifica. Regula este in AdministratorRules.UsernameProblem (mesaj tradus in fereastra); si --create-administrator il refuza (ADMIN-INVALID), comparand cu Authentication:Username.
- Verificari: grupul package, 206 teste (admin, Admin, ADMIN refuzate; admin2 si alex.admin acceptate).

## Finalizat la 21.10.2026 12:08 - Script de stergere completa a BlazorStoc de pe un server (remove-blazorstoc.ps1)

- tools/remove-blazorstoc.ps1: script independent (nu cere installerul; merge pe orice instalare, veche sau noua), rulat intr-o consola de administrator. Gaseste singur instalarea (registru, -InstallRoot, C:\BlazorStoc), arata ce va face (-DryRun nu schimba nimic), cere cuvantul STERGE (-Yes il sare), apoi opreste si scoate sarcinile BlazorStocSupervisor-*/BlazorStocUpdater-* ale instalarii, procesele pornite din ea, regulile de firewall BlazorStoc*, serviciul bazei (numai daca programul lui este in instalare), serverul de baze pornit fara serviciu, intrarea din registru, folderul instalarii cu baza de date si datele aplicatiei (folderul implicit ProgramData\BlazorStoc intreg; un folder ales de administrator doar ce a facut instalarea). -KeepData pastreaza baza de date si datele.
- Verificari: instalare reala in folder de proba (consola ridicata), apoi -DryRun (nu schimba nimic) si rulare reala -Yes: sarcina, regula de firewall, procesele aplicatiei si ale bazei, registrul, folderul instalarii si datele sterse, porturile inchise. Descoperit la proba: update-journal.json ramanea in folderul de date (adaugat in lista, si in Updater).

## Finalizat la 21.10.2026 12:29 - Scripturile bazei de date nu ating un serviciu al altei instante

- uninstall-database.ps1 si provision-database.ps1 refuza sa opreasca, sa stearga sau sa preia un serviciu Windows cu acelasi nume al carui program nu este in folderul instantei (o alta baza BlazorStoc sau o baza de dezvoltare). Descoperit cand o proba reala de dezinstalare a sters serviciul real BlazorStocMariaDB al calculatorului de dezvoltare (acelasi nume implicit); serviciul a fost refacut cu tools/install-mariadb-service.ps1 si preview-ul 5087 este sanatos (health 200).

## Finalizat la 21.10.2026 12:59 - Supervizorul si sarcina Updater-ului ruleaza fara fereastra

- Pe un server cu Windows Terminal ca terminal implicit sarcina programata a supervizorului deschidea o fereastra de consola vizibila (-WindowStyle Hidden nu o ascunde acolo). supervisor.ps1 -Action install si updater-task.ps1 inregistreaza acum sarcina ca conhost.exe --headless powershell.exe ... (Windows 10 1809 / Server 2019 si mai noi; pe versiuni mai vechi ramane powershell.exe -WindowStyle Hidden).
- Verificari: sarcina reala inregistrata de supervisor.ps1 a rulat supervizorul (jurnalul scris) fara nicio fereastra de consola vizibila. Pe un server existent sarcina se corecteaza cu: supervisor.ps1 -Action install (sau comanda din raspuns), apoi stop/start.

## Finalizat la 21.10.2026 22:18 - Help: fiecare element are chenar pe imaginea din help

- Butonul "Arata pe pagina" scos (HelpRenderer, help.js, app.css); iconita de pe rand incadreaza elementul numai pe captura din help (data-help-locate, doar la randurile cu chenar).,Capturi noi/refacute pentru toate topicurile (pasii asistentelor preluare oferta/factura, ferestre, stari de eroare reale, liste cu pagini, regularizare, a doua preluare, actualizare aplicatie, furnizor din factura cu ANAF real, insigna proprie, setari hartii salvate, sablon fara furnizor, zona coloanei); set complet regenerat (200 imagini, calitate 58, 20 MB, limita de test 24 MB).,Unelte: tools/help-capture.mjs (pasii node, upload ... in <css>, adresa absoluta a unei a doua instante, inaltime maxima 3600), tools/help-demo-start.ps1 (-Second pe 5090), tools/help-demo-updater.mjs (instalare simulata + updater fals + sarcina programata), seeder extins (analize, rezervari, oferte, contracte, 30 interventii, vehicul cu ITP expirat, formulare de inventar), tools/allow-wireguard.ps1 pentru clienti WireGuard.,Test nou in grupul help: fiecare element al unui topic este incadrat pe o imagine (lista UnframedElements: Copiaza pe NAS si Rezultatul ultimei operatii la conturile bazei de date, care cer un NAS cu cont si conturile dedicate); parserul accepta adresa http://127.0.0.1:port la Captura.,Verificari: run-checks.ps1 -Group help trecut (63); toate capturile masurate cu --report (0 elemente fara chenar in afara listei); nimic comis.

## Finalizat la 22.10.2026 15:52 - Versiunea 0.5.5: IP si conectari esuate in jurnal, lipire imagine cu Ctrl+V, meniu cu scroll

- Jurnal: evenimentele Conectare/Deconectare contin adresa IP (AuditRecorder.FormatAddress, IPv4 mapat afisat ca IPv4); operatie noua "Conectare esuata" (nume tastat, motiv: parola gresita / cont inactiv / utilizator sau parola incorecte, IP, fara parola), in filtrul Operatie; erorile de baza de date nu se jurnalizeaza ca refuz.
- Pagina de autentificare afiseaza versiunea reala a aplicatiei (AppVersion.Current), nu "0.3" scris de mana.
- Formular produs: butonul "Preia imaginea din clipboard" si caseta de lipire scoase; langa "Alege imaginea" apare textul cu Ctrl + V; lipirea functioneaza oriunde in formular (ascultare pe document). Meniul din stanga are zona de scroll (overflow-y).
- Help: jurnal.help si produse-editor.help actualizate, capturile produse-editor refacute; Teste utilizator 01 si 10 completate.
- Regula noua (CLAUDE.md): teste tintite la preview/task, suita completa numai inainte de commit.
- Verificari: suita in memorie 2033 PASS, MariaDB 2867 PASS, grupul help, grupul modules (verificari noi in JournalModuleChecks); browser pe instanta demo 5089 (IP, conectare esuata, lipire, scroll).

## Finalizat la 23.10.2026 08:30 - Versiunea 0.5.6: Pastreaza-ma autentificat

- Pagina de autentificare: comutator On/Off "Pastreaza-ma autentificat" (implicit oprit). Pornit: cookie persistent 30 de zile (AuthenticationProperties.IsPersistent + ExpiresUtc, LoginModel.RememberDays); oprit: cookie de sesiune (8 ore, se pierde la inchiderea browserului). Evenimentul Conectare din Jurnal spune "pastrat autentificat 30 zile".
- Help: autentificare.help (element nou + pas), capturile autentificare.pagina/eroare refacute; Teste utilizator/11 completat.
- Verificari: suita in memorie 2034 PASS, MariaDB 2868 PASS, grupurile modules+help; pe instanta demo 5089 cookie fara expirare vs expira peste 30 de zile.

## Finalizat la 23.10.2026 16:55 - Preluare tichete ActivityApp: etapele 5-7 (flux pe tichete), Setari ca panou, versiunile 0.5.7-0.5.11

- Etapa 5 corespondenta campurilor; etapa 6 cuvinte cheie de mentenanta in Nomenclator, sincronizare la interval sau la ore fixe, Importa acum; etapa 7 flux pe tichete: citire incrementala (marcaj + Reciteste tot), clienti preluati la nevoie si verificati in ANAF, coada beneficiarilor de verificat (Beneficiari -> De verificat, notificare), tichete in asteptare, verificare umana a mentenantei cu discard si reactivare. Migrarile 044-050; ICompanyDataLookup si IBeneficiaryCheckService in nucleu.,Telefonul beneficiarului optional; persoanele fizice nu se preiau; Setari ca panou de tile-uri, pagina principala cu acelasi aspect, meniu cu bara verde; istoric de actualizari cu paginare; changelog pe versiune.,Verificari: suita in memorie 2039 PASS, MariaDB 3009 PASS, 0 esecuri; pachetul 0.5.11 facut si verificat din fisier.

## Finalizat la 24.10.2026 - Tema dark, ajutor unificat, Setari -> Jurnal activitate, versiuni pe module (versiunea 0.5.17)

- Tema dark cu comutator in bara de sus (tokenuri `--c-<hex>` in `app.css`, `wwwroot/theme-dark.css`, `wwwroot/theme.js`, alegere in localStorage, implicit light); iconite pe tile-urile Setarilor; bara verde pe meniuri, sub-meniuri si taburi.
- Ajutor unificat: intrare in meniu si placa pe pagina principala, cuprins pe sectiuni (`/ajutor/cuprins`, `HelpContents`), cautare in orice fereastra de ajutor; help si capturile refacute (doar tema light).
- Setari -> Jurnal activitate: numarul de evenimente recente afisate implicit (50-50 000, implicit 500), migrarea 51 (`journal_settings`), cheia `setari-jurnal`, actiunea `Modificare evenimente afisate in jurnal`; nimic nu se sterge.
- Versiuni pe module: `Modules/module-versions.json`, `tools/module-version.ps1`, grupul `moduleversions`; Preluare factura 1.1.0 (zona CUI), Jurnal 1.1.0.
- Editor sabloane PDF: „Selecteaza zona CUI" cand analiza nu gaseste CUI-ul furnizorului.

## Finalizat la 24.10.2026 - Corectii tema dark (versiunea 0.5.18)

- Tema dark nu se pierde la navigarea intre pagini (navigarea enhanced a lui Blazor stergea `data-theme` de pe `<html>`; `wwwroot/theme.js` il pune la loc cu un MutationObserver).
- Paleta dark: mapare pe puncte a luminozitatii (fundaluri apropiate, texte discrete lizibile), butoane `primary`/`danger` cu verde si rosu adanc, campuri de text fara fundal implicit gri, imaginea generica de produs si placile hartii adaptate; verificare automata a zonelor deschise la culoare pe toate paginile, dialogurile si ferestrele separate.
- Tehnic: `Modules/module-versions.json` nu se schimba (nicio schimbare in directoarele modulelor); `tools/module-version.ps1 -Refresh` pastreaza versiunea unui modul editat in aceeasi lucrare.


## Finalizat la 25.10.2026 - Preluare oferta in pasi, sectiuni inchise pe beneficiar, corespondenta campurilor la deschidere (versiunea 0.5.19)

- Preluare oferta: indicator de pasi (`wizard-steps`) si bara `wizard-nav` comuna (Pasul precedent / Pasul urmator, „Preia oferta” la pasul 5), cu pasul blocat si mesajul lipsei; in locul taburilor si al butoanelor din fiecare pas. Offers 1.1.0.
- Pagina beneficiarului: sectiunile pliabile pornesc inchise (`StartOpen=false` pentru Consum net si Analize de risc, folosite si pe alte pagini). Maintenance 1.0.1, RiskAnalyses 1.0.1.
- Preluare ActivityApp: `GetFieldChoicesAsync(readSource)`; corespondenta salvata se arata la deschidere fara interogarea ActivityApp. ActivityImport 0.2.0.

## Finalizat la 25.10.2026 - Incarcarea pachetului de actualizare prin HTTP direct (versiunea 0.5.20)

- Pachetul .bsu (~113 MB) nu mai trece prin conexiunea paginii Blazor (sute de mii de schimburi mici: peste 6 minute pe telefon); `wwwroot/update-upload.js` il trimite cu XMLHttpRequest la `POST /api/actualizare/pachet` (permisiunea de aplicare, antet `X-Requested-With`, limita de corp ridicata la 1 GB), cu procentul afisat; pagina primeste rezultatul prin `UploadProgress`/`UploadFinished` si citeste raportul cu `GetReportAsync`.

## Finalizat la 26.10.2026 08:51 - Cautare coordonate dupa adresa si harta cu pin in punctul de lucru

- Setari -> Harta -> Motor harta: sectiune Cautare adrese (Geoapify) cu comutator, cheie pastrata pe server (nu apare in browser/jurnal), Testeaza cheia; salvare jurnalizata ca Modificare cautare adrese harta (GeocodingSettings, SaveGeocodingAsync, AuditActions.EditMapGeocoding).
- Editor punct de lucru: panou Strada/Numar/Localitate/Judet precompletat din adresa (AddressParser), cautare structurata Geoapify de pe server, doar la cerere, se trimit numai cele 4 campuri (GeoapifyRequest.BuildUrl); rezultate cu potrivire; fallback text liber; atribuire Geoapify/OSM.
- Harta noua reutilizabila Components/Shared/MapHolder.razor + wwwroot/map-holder.js: un pin tras sau pus prin clic, eticheta permanenta cu nume, adresa, coordonate; sincronizata cu campul de coordonate; foloseste furnizorul de dale din Setari -> Harta.
- Module: Maintenance 1.1.0, Journal 1.1.1. Teste: grupul geocoding (parser, URL, raspuns, setari, jurnal fara cheie, refuzuri) si moduleversions/modules/help/structure trecute; build Release.

## Finalizat la 26.10.2026 09:45 - Registru beneficiari: coloana Coordonate GPS

- Beneficiari: coloana COORDONATE GPS cu iconita bifa verde (toate punctele de lucru ale beneficiarului au coordonate) sau X rosu; titlul iconitei spune cate puncte au coordonate. Date dintr-o singura interogare (IWorkPointRepository.GetCoordinateCountsAsync, WorkPointCoordinateCount); un esec ascunde doar valorile (liniuta). Stil nou .state-icon in app.css.
- Verificari: build Release; test MariaDB pe sectiunea Work points (numaratoarea 1 din 2) trecut.

## Finalizat la 26.10.2026 09:56 - Cautare dupa adresa: buton vizibil dar inactiv cand nu e configurata

- Editor punct de lucru: butonul Cauta coordonate dupa adresa se vede mereu (cu Coordonate pornit); fara cheie/dezactivata/modul oprit e inactiv si afiseaza mesajul de eroare cu pasii de configurare (IAddressGeocoder.GetUnavailableReasonAsync). Teste: grupul geocoding si modules trecute.

## Finalizat la 26.10.2026 10:13 - Fundal satelit optional pe harta cu comutator Harta/Satelit

- Setari -> Harta -> Motor harta: Fundal satelit (adresa dalelor cu {key}, atribuire, cheie satelit pastrata pe server si nejurnalizata, Testeaza satelitul). Harta mentenantei si MapHolder primesc comutator Harta/Satelit (L.control.layers, alegerea in localStorage); schimbarea setarii se aplica la reimprospatarea de 30 s. Exemplu: ArcGIS World Imagery cu token={key}.
- Module: Maintenance 1.2.0. Teste: grupurile geocoding (validare, jurnal fara cheie) si modules/moduleversions/help/structure trecute; comutatorul verificat in browser pe pagina de proba (strat, atribuire, alegere pastrata).

## Finalizat la 26.10.2026 10:24 - Satelit: zoom nativ maxim (dalele nu mai dispar la zoom mare)

- Setari -> Harta -> Fundal satelit: camp Zoom nativ maxim satelit (0 = fara limita); peste el Leaflet mareste ultima dala (maxNativeZoom) in loc sa ceara dale inexistente. Jurnalizat, validat 0-20. Maintenance 1.2.1; teste geocoding/modules trecute.

## Finalizat la 26.10.2026 10:56 - Satelit: adaptare automata a zoom-ului nativ

- Cand 3 dale satelit esueaza la un zoom desi la un nivel mai mic s-au incarcat, stratul isi seteaza singur maxNativeZoom la nivelul anterior si mareste ultima dala (maintenance-map.js, setBaseLayers); setarea Zoom nativ maxim satelit ramane pentru valoare fixa. Verificat in browser pe server de proba fara imagini peste zoom 17 (la zoom 19 se afiseaza dalele de la 17). Maintenance 1.2.2.

## Finalizat la 26.10.2026 11:06 - Parametri obligatori ai subcategoriei: popup

- Panoul Parametri obligatori din Categorii se deschide acum ca popup (delete-overlay + subcategory-parameters-dialog, latime 1000 px, derulabil); confirmarile si dialogurile de editare raman deasupra. Doar aspect/fluxul de deschidere.

## Finalizat la 26.10.2026 11:53 - Parametri obligatori: tip Interval si familii de parametri

- Tip Interval (ParameterKind.Interval): valori start-end (2.8-12), reguli in ProductParameterRules (Interval, IntervalParts), campuri De la/Pana la (IntervalInputs.razor) in panou, dialogul de valoare si formularul de produs; unitate de masura ca la Numar.
- Familii de parametri (migrarea 52: parameter_families + subcategory_parameters.family_id): minim 2 membri, un produs are exact unul activ; grupare permisa numai fara conflicte (produse cu doua valori in familie sunt listate); desfacere, editare, stergerea unui membru desface familia sub 2 membri. Slots/Problems/CodeOrder pentru cod si completitudine; SQL de incomplet si EnsureParametersCompleteAsync tin cont de familii; formularul de produs are alegerea membrului activ.
- Jurnal: Adaugare/Modificare/Desfacere familie de parametri cu produsele devenite incomplete. Teste: grupul parameters (reguli), groups (pagina de categorii), components (formularul de produs), sectiunile MariaDB Parameter families (30) si Required parameters (35); journal 1.1.2. Test DB: migrarea 52 aplicata cu administratorul local pe blazorstoc_test; EnsureTestSchemaCurrentAsync in teste.

## Finalizat la 27.10.2026 15:37 - Parametri, familii, etichete si popup produs (0.5.24-0.5.27)

- Parametri: tip Valoare fixa (doar in familie), schimbare tip, stergere cu produse, produse incomplete blocate in stoc cu storno permis; catalog cu coloana PARAMETRI, filtre si editare in popup,Etichete pe subcategorie (migrarea 53): On/Off pe produs, filtre in catalog, jurnal; fereastra Parametri si etichete cu trei sectiuni colapsabile; numarul de randuri pe pagina se pastreaza in browser,Verificari: in memorie 2064 PASS, MariaDB 3115 PASS, browser pe 5087

## Finalizat la 28.10.2026 12:07 - Interfata: iconite, reflow, popup categorii, descriere produs

- Butoanele de actiune au revenit la text (script de iconite scos 28.10.2026, la cererea utilizatorului); reguli de reflow si defilare orizontala in app.css; tabele infasurate in table-scroll (6 fisiere)
- Pagina produsului: card Descriere sub Produs, spatiu 5px; meniul Stoc nu se mai restrange la clic pe nume (collapsible.js)
- Categorii: adaugare/editare in popup, doar numele la subcategorie, culori pe nivel si linii de separare
- Module: Invoices 1.1.2, Maintenance 1.3.1, RiskAnalyses 1.0.2
- Verificari: build Release, browser pe instanta de test; suita completa inainte de commit
## Finalizat la 28.10.2026 - Catalog: arhivare, definitii pe categorie, relocare, mutare cu pastrarea definitiilor, tragere pe niveluri (0.5.29)

- Arhivare: parametri, familii si etichete folosite nu se sterg; textul valorii se coace la sfarsitul `products.base_model`, legatura ramane cu `archived=1`; restaurare cu probleme listate si redenumire; fila "Nefolosite" cu stergere definitiva si istoric (`parameter_usage_log`); retentie 30-360 zile in Setari -> Catalog (migrarea 056)
- Definitii pe categorie (`category_id`), mostenite de toate subcategoriile; `IDefinitionRelocation` (planificator pur + executie in tranzactie, previzualizare = rulare anulata); "Preia de la copil" (`TakeFromChildDialog`)
- Mutarea unei ramuri pastreaza definitiile mostenite (`BranchMovePlanner`, `BranchMoveDialog`, `MoveNeedsVerificationException`); refuzurile vechi dispar
- Tragere pe niveluri: explicatie dinamica (`category-order.js`), fasii intre categorii, frunza -> categorie (`PreviewPromotionAsync` / `PromoteAsync`, mod `Promote` in `BranchMoveDialog`), jurnal "Promovare subcategorie in categorie"; nedeschis: retrogradarea categorie -> subcategorie si scurtaturile Ctrl+sageti
- Module: Journal 1.4.0; versiunea aplicatiei 0.5.29 (changelog completat); butoanele de actiune raman cu text (scriptul de iconite scos la cererea utilizatorului)
- Verificari: suitele tintite pe fiecare etapa, browser pe instanta 5099 cu contul claude.dev (date de test sterse); suita completa inainte de commit
## Finalizat la 29.10.2026 - Preluare ActivityApp: persoane fizice, parteneri fara tichete, coada unica, notificare agregata, comutatoare (0.5.31)

- Persoanele fizice se preiau automat (dupa nume, fara ANAF); sincronizarea preia si partenerii fara tichete (`ApplyNewAsync`, la rulare manuala sau cel mult o data la 6 ore); tie-urile "ignorat" ale versiunilor vechi se replanifica
- Toate problemele de partener (adresa, ANAF, CUI/nume repetat, date refuzate) merg in coada Beneficiari -> De verificat (motive noi `repeated_identity`, `invalid_data`, `awaiting_acceptance`; detaliul in `note`); notificarea `sistem.beneficiari-activityapp-de-verificat` este agregata
- Migrarea 57: `take_partners`, `auto_accept_partners`; comutatoare in sectiunea 3 a panoului; import automat oprit = coada de acceptare manuala (`AcceptPartnerAsync`)
- Module: ActivityImport 0.3.0; versiune 0.5.31

## Finalizat la 30.10.2026 14:52 - Coada de validare tichete ActivityApp, fisiere atasate, analizor de risc, interventii (0.5.33-0.5.36)

- Tichetele ActivityApp intra in coada de validare (tip mentenanta sau cuvant cheie din nomenclator), niciunul nu se inregistreaza singur; operatii in popup; mentenanta fara contract (migrarea 060); notificare agregata si taburi Tichete/Beneficiari de validat cu permisiuni noi; paginare la tabelele de notificari.
- Fisiere atasate la puncte de lucru, contracte, interventii si analize de risc (previzualizare, redenumire, confirmare simpla).
- Nomenclator: sectiunea Analizor de risc si alegerea analizorului la analiza de risc; fisa beneficiarului: vizualizare interventie in popup cu tichetul si schimbarea felului; script tools/reset-activity-tickets.ps1.
- Verificari: suita completa 2153 PASS, sectiuni MariaDB, browser pe instanta separata. Pachete 0.5.34-0.5.36.

## Finalizat la 04.11.2026 - Import tichete (executanti, GPS, Finalizat), taburi in Notificari, popup la adaugare, analiza de risc, CUI sablon

- Import ActivityApp: executantul = agentii atasati evenimentului (`AgentiAtasatiEvenimente`, `Agenti`); se preiau doar evenimentele Finalizat (Label = 2); GPS-ul evenimentului completeaza punctul de lucru fara coordonate (0,0 ignorat, virgule zecimale acceptate, 6 zecimale; migrarea 61, coloana `gps`); tichetul din coada se actualizeaza cand se schimba raportul/executantii; mesaj explicit la data in viitor.
- Notificari: taburile "Tichete de validat" (cu "Tichete discardate") si "Probleme import" (scoase din Setari -> Import ActivityApp).
- Adaugarea de beneficiar, furnizor si vehicul in popup; analiza de risc fara "Intocmita de", "Data intocmirii"; butoanele Inchide/Anuleaza functioneaza pe /analize-risc (lipsea UnsavedChangesHost).
- Module oprite: `ModuleGate` la panourile Backup/Jurnal din Setari; mesaje dedicate la ANAF si la legarea intrarii de factura.
- Sablon factura: CUI-ul corectat manual nu mai e rescris la salvare; CUI citit prin OCR cu cifra dubla se corecteaza dupa cifra de control.
- Module: ActivityImport 0.8.0, Notifications 1.2.0, RiskAnalyses 1.3.0, Invoices 1.1.3, Suppliers 1.0.1, Vehicles 1.0.2, Maintenance 1.7.1. Teste: componente 1615, facturi 280, MariaDB 3400 PASS.

## Finalizat la 04.11.2026 - Modul Elcomtur: balante de plata pe beneficiar (0.5.38)

- Administrare -> Preluare Elcomtur (`/preluare-elcomtur`): incarcare HTTP directa a backup-ului `.elc` (ZIP cu tabele dBase), simulare si aplicare; citeste doar `clienti`, `vinzari` si `casa` ale firmei alese (folderele `firma<N>`, implicit firma1); potrivire dupa CUI cu beneficiarii persoane juridice, fara beneficiari noi.
- Balanta = facturat - incasat (casa, FEL 1, conturi 4111*); verificata pe Spitalul Zam (118.077,60 la 30.09.2026) si pe tot fisierul (coincide cu restul de pe facturi la 96% dintre clienti).
- Fisa beneficiarului: sectiunea "Balanta Elcomtur" (verde "Nu sunt plati restante" / rosiatic cu suma si numarul facturilor cu termen depasit si in termen, doua tabele); Notificari: tab "Balante restante" cu sortare dupa sold; migrarea 62; permisiuni `elcomtur.view` / `elcomtur.import`; jurnal "Preluare date Elcomtur".
- Module: Elcomtur 1.0.0, Notifications 1.3.0, Journal 1.4.5. Help nescris (la cerere, vezi docs/HELP_DE_REGENERAT.md). Teste: 1630 componente, 3408 MariaDB, citire pe fisierul real.

## Finalizat la 06.11.2026 15:35 - Versiunea 0.5.46: autentificare in doi pasi (TOTP), branch claude/autentificare-2fa

- Setari -> Autentificare: mod (niciodata / doar din exterior / pentru toti), retea interna, tabel de autentificatoare; card Autentificator pe pagina utilizatorului; autentificatorul il asociaza administratorul (QR, cod de confirmare, 10 coduri de recuperare), schimbarea telefonului atomica, revocare, coduri noi, deblocare; login pe o singura pagina cu mesaj generic, blocare pe nume (5 incercari, 10 min, dublu), cod refolosit refuzat; inactivarea suspenda autentificatorul, stergerea utilizatorului il sterge; modificarile pentru administratori doar de pe server; comanda --reset-authenticator; scos Pastreaza-ma autentificat.
- Fisiere: Services/TwoFactor.cs, AccessSecuritySettings.cs, AuthenticatorReset.cs, Pages/Account/Login + TwoFactor, Components/Shared/AccessSecurityPanel + AuthenticatorActions, migrarile 69-71, pachet QRCoder. Documentatie: docs/AUTENTIFICARE_2FA.md.
- Verificat: teste tintite (dbsettings, help, runtracking, modules, moduleversions) 643 fara esecuri, sectiunea MariaDB Users, flux real pe instanta separata. Journal 1.4.12. Neverificat cu telefon real si proxy real; help nescris (docs/HELP_DE_REGENERAT.md).

## Finalizat la 06.11.2026 17:23 - Versiunea 0.5.47: parola de schimbat la prima autentificare, politica de parola, meniul contului

- Schimbarea parolei la prima autentificare (migrarea 72, pagina /Account/ChangePassword cu bilet cookie de 10 min), politica de parola pentru orice parola (8 caractere, litera mica, mare, cifra, caracter special), meniul contului (nume in bara de sus: Autentificatorul meu, Schimba parola, Deconectare), jurnal Stabilire parola de catre administrator / Schimbare parola la prima autentificare / Schimbare parola proprie.
- Fisiere: Services/WebUsers.cs (PasswordPolicy), OwnAccount.cs, MariaUserRepository.cs, Pages/Account/ChangePassword + AccountSession, Components/Shared/AccountMenu + ChangePasswordDialog. Instalatorul aplica aceeasi politica.
- Verificat: suita completa in memorie 2209, sectiunea MariaDB Users, flux real pe instanta separata. Journal 1.4.14. Neverificat: 2FA + parola de schimbat in browser; help neactualizat (docs/HELP_DE_REGENERAT.md).

## Finalizat la 06.11.2026 17:39 - Versiunea 0.5.48: conditiile parolei live si Arata parola

- Parola noua: comutatorul Arata parola, cele cinci conditii pe randuri separate verificate la tastare (verde/rosu), verificarea coincidentei si a diferentei fata de parola actuala; butonul de salvare activ doar cand totul e indeplinit. Pagina primei autentificari foloseste wwwroot/password-rules.js, fereastra din meniu PasswordRulesList; reguli ca date in PasswordPolicy.Rules.
- Verificat: tema dark (contraste peste 6:1), browser pe ambele pagini, teste tintite (521) si suita completa la release. Pagina primei autentificari nu are tema dark (paginile de autentificare sunt mereu light).

## Finalizat la 06.11.2026 17:53 - Versiunea 0.5.49: conditiile parolei live in editorul de utilizatori

- Editorul de utilizatori (Setari -> Utilizatori): lista conditiilor parolei pe randuri separate, verificate la tastare, si Arata parola ca intrerupator (UserEditor.razor, PasswordRulesList.razor). Modificarile facute si in alte panouri din Setari (conturile bazei de date, parolele conexiunii, NAS, ActivityApp, Elcomtur) au fost retrase: cererea privea doar utilizatorii.
- Verificat: suita completa la release (rulata de release.ps1).

## Finalizat la 07.11.2026 16:16 - Versiunea 0.5.50: raportare erori si salvarea codurilor de recuperare

- Modul nou Raportare erori (Modules/BugReports, migrarea 73): intrarea Raporteaza o eroare in meniu deasupra de Ajutor, fereastra cu sectiuni explicative inchise implicit, captura automata a paginii (din DOM), Ctrl+V, Rapoartele mele; Setari -> Rapoarte erori (filtre, stare + nota, stergere, export ZIP). Permisiuni setari-bug-raport.*; jurnal cu actiuni proprii.
- Fereastra Coduri de recuperare (AuthenticatorActions): mai lata, codurile se rup la margine, buton Salveaza codurile (.txt).
- Module: BugReports 1.0.0, Journal 1.4.15, Elcomtur 1.3.1 (versiune restanta din 0.5.49).
- Verificat: suita completa in memorie 2210, MariaDB 3550, browser pe instanta separata (trimitere, captura, Ctrl+V, administrare, export ZIP, stergere). Neverificat cap-la-cap: descarcarea .txt a codurilor (cere asocierea unui autentificator real); help doar minim (docs/HELP_DE_REGENERAT.md).

## Finalizat la 07.11.2026 16:50 - Versiunea 0.5.51: banner modul oprit cu utilizatorul si rolul

- Notificarea Modul oprit temporar (ModuleUnavailable.razor), bannerul de sus (ModuleAlertBanner.razor) si randul din Setari -> Module (ModulesPanel.razor) numesc utilizatorul si rolul celui care a oprit modulul (ModuleOrigins.StoppedByText); motivul ramane ascuns utilizatorilor obisnuiti. Rolul se salveaza in module_state.stopped_role (migrarea 74); un stop salvat inainte arata doar numele contului.
- Corectat in teste: panoul Elcomtur automat are doua intrerupatoare (verificarea astepta unul).
- Verificat: suita completa la release (rulata de release.ps1); neverificat vizual in browser pe instanta separata.

## Finalizat la 09.11.2026 - Versiunea 0.5.52: mentenanta cu componente, scadente pe componenta si acte aditionale

- Contracte cu data de referinta si componente (familii On/Off, componente discrete), inghetare la date incomplete, tab Notificari Contracte incomplete (migrarea 76 -> 77 dupa renumerotare: migrarile de mentenanta sunt 75-80); scadente pe punct x componenta (78), interventii cu componente (79), acte aditionale cu referinta si componente (80); nomenclator Componente mentenanta (76) si acte aditionale (75).
- Verificat: suita completa (memorie si MariaDB), browser pe instanta separata (formular contract, lista, tab Notificari, interventie cu componente, act aditional). Neverificat in browser: anularea / stergerea actului, tabelul de verificare a interventiilor, fereastra tichetului cu componente; help doar minim (docs/HELP_DE_REGENERAT.md).

## Finalizat la 09.11.2026 14:56 - Taskuri: prioritate, ordonare, editare de utilizator; popup-uri uniforme (0.5.58-0.5.60)

- Prioritate la taskuri (Scazut/Mediu/Ridicat, culori), migrarea 82, jurnal Modificare prioritate task; ordonare pe Prioritate/Creat/Termen; Taskurile mele cu stare afisata si autor la Creat; vizualizare + editare de catre utilizator (stare, fisiere proprii); adaugare task in popup; meniu Taskuri utilizator.,Popup-uri: bara deasupra ferestrei cu Raporteaza o eroare si cerc rosu de inchidere, titluri Operatiune - Obiect, dialog de parasire cu obiectul, mesaj de sectiune indisponibila cu numele; rapoarte erori cu file Nerezolvate/Rezolvate; raport docs/RAPORT_ANTET_POPUP.md.,Verificari: suita completa 2218 trecute, MariaDB Task 53, componente 1765; pachetele 0.5.58, 0.5.59, 0.5.60.

## Finalizat la 09.11.2026 15:54 - Modulul Propuneri (0.5.61)

- Modul nou Propuneri: popup Propune o modificare (formular cu captura, imagini si marire, propuneri asemanatoare, Propunerile mele, Toate propunerile, fir de raspunsuri), Setari -> Dezvoltare cu file Erori/Propuneri (stari Active/Inchise, versiune implementare, raspuns, export ZIP), fila Propuneri in Notificari, jurnal si chei proprii, migrarea 83.,Fara Sustine si fara buton de creare task (deciziile din 09.11.2026); doar imagini ca atasamente.,Verificari: MariaDB Proposals (22 noi), componente 1765, help; browser pe instanta separata (formular, trimitere, liste, administrare, notificari, bara popup).

## Finalizat la 09.11.2026 17:12 - Bara popup-ului ancorata de popup (BUG-0006)

- Bara cu Raporteaza o eroare / Propune / cerc de inchidere se pozitioneaza fata de popup si se muta odata cu el la derulare (nu mai ramane la marginea de sus a ecranului); in colt cand nu e loc deasupra; iese din ecran odata cu popup-ul. Modificare in wwwroot/bug-report.js, nepachetata (dupa 0.5.61).

## Finalizat la 10.11.2026 09:51 - Tichet exemplu: fereastra usoara prin retea

- Fereastra Tichet exemplu (TicketSampleDialog) nu se mai redeseneaza la fiecare randare a panoului: ShouldRender dupa semnatura a ceea ce afiseaza; Folosit pentru si listele de tinte calculate o data per actualizare.
- Coloana Foloseste pentru are butonul Alege... care deschide lista doar pe randul ales (inainte: o lista pe fiecare coloana cu text); teste actualizate (ActivityFieldSettingsChecks, ActivityImportPanelChecks).
- Verificari: grupul activityimport trecut.

## Finalizat la 10.11.2026 09:51 - Preluarea tichetelor separata de modulul Mentenanta

- Decizia pe un tichet se pastreaza in activity_ticket_outcomes (migrarea 84, stari pending/applying/applied/failed); tichetul iese din coada si ramane legat in harta si cu Mentenanta oprita.
- Interventia si scadentele se inregistreaza prin TicketOutcomeApplication (la decizie, daca Mentenanta ruleaza) sau de TicketOutcomeWorker din Mentenanta (fiecare minut, in ordinea datelor, la pornirea modulului) prin ITicketOutcomeProcessor din Services; mesaje de in asteptare/refuzate in Validare tichete; audit cu Inregistrare in Mentenanta.
- Calea veche (tichet cu interventie la cerere existenta) cere in continuare Mentenanta. ActivityImport 0.14.1, Maintenance 1.11.1.
- Verificari: sectiunea MariaDB Activity import (170, inclusiv scenariul cu Mentenanta oprita), grupurile activityimport, modules (arhitectura), moduleversions, help.

## Finalizat la 10.11.2026 09:51 - Taskuri: taburi pe utilizator, ordine proprie, stadiu si jurnal al taskului

- Pagina Taskuri utilizator: tab Nepreluate (global) si un tab pe utilizator cu taskuri (UserTaskTabs), taskuri active numerotate cu ordine proprie (maner de tragere task-order.js si sageti), finalizate dedesubt cu comutator de ascundere, taskuri finalizate editabile.
- Camp nou Stadiu / note de lucru (SetNoteAsync, utilizator sau administrator, si dupa finalizare), Jurnalul taskului pliabil in detalii (GetHistoryAsync din audit_events cu regula de vizibilitate a taskului), actiuni de jurnal Modificare stadiu task si Reordonare taskuri utilizator; Taskurile mele arata numarul curent. Migrarea 85 (sort_order, progress_note; numerotarea taskurilor vechi o face aplicatia, migratorul nu are drepturi pe date). Tasks 1.2.1, Journal 1.4.21.
- Verificari: sectiunea MariaDB User tasks (70), grupul usertasks (tabs si detalii, 14), help, moduleversions, package.

## Finalizat la 10.11.2026 10:52 - Popup-uri lente si pierderea conexiunii: bucla in bug-report.js

- Cauza: moveHeadingClose scria din nou clasa popup-close-moved pe butonul de inchidere la fiecare trecere (classList.add pe o clasa existenta tot scrie atributul), iar MutationObserver-ul barei popup-ului relua place() fara sfarsit cat era un popup deschis: 237.000 de mutatii in 3 secunde, blocari de pana la 6 secunde, selectii care se deschid greu, inchidere lenta, pierderea conexiunii (pachetele 0.5.60-0.5.62).
- Corectie: clasa se scrie doar daca butonul nu o are (wwwroot/bug-report.js); masurat pe instanta separata (baza de test): 0 mutatii in 3 secunde cu popup deschis, fara sarcini lungi, popup-ul se inchide imediat. Test nou: grupul popupscript.
- Nepachetata: necesita pachet nou (0.5.63).

## Finalizat la 10.11.2026 12:40 - Corespondenta tichet ActivityApp: mutare, camp nou, sumar, suspendarea importului

- Tichet exemplu: optiuni "Tichet - nume" / "Eveniment - nume"; o informatie are o singura coloana, alegerea unei coloane deja asignate o muta (informatia obligatorie care o avea o preia pe cea ramasa libera, cea optionala se opreste) cu mesaj; "Camp suplimentar nou" deschide fereastra de nume si destinatie; campurile suplimentare nu mai au limita si numele lor se pot repeta; un camp existent se poate muta pe alta coloana; lista lor are paginare.
- Sumar la finalul ferestrei: informatie, coloana sursa, valoare, destinatie + observatiile intervenției.
- Importul tichetelor se suspenda la orice schimbare a structurii (coloana noua, disparuta, alt tip): nimic nu se preia, rularea e "suspended", fara numaratoare de esecuri; notificarea ceruta existenta spune ca preluarea e suspendata; "Corespondenta verificata" o reia (ordinea datelor). Actiune noua in jurnal: Suspendare preluare ActivityApp: structura schimbata (o data).
- Module: ActivityImport 0.15.0, Journal 1.4.22; versiune 0.5.64 (fara migrare). Teste: grup activityimport 253 PASS, MariaDB sectiunea tichete 52 PASS.

## Ferestre unitare: componenta AppDialog (10.11.2026, versiune 0.5.65)
- `Components/Shared/AppDialog.razor` (+ `AppDialogSize.cs`, `wwwroot/app-dialog.js`, CSS la finalul `wwwroot/app.css`): structura fixa fundal > cadru > [bara rezervata de 56 px | panou (antet cu titlu + HelpButton, corp care deruleaza, subsol optional)]. Parametri: Title/TitleContent, TitleId, HelpTopic/HelpAbout, Size (Auto/S/M/L/XL), OnClose, Footer, PanelClass, BackdropClass, OnKeyDown, OnBackdropClick/MouseDown, ShowModuleActions, ShowClose, Native+Id (un <dialog> deschis cu showModal din script: ferestrele raportului, propunerii si deconectarii).
- Butoanele barei vin din registrul `Services/DialogBarActions.cs` (`DialogBarAction`, inregistrate de module cu `services.AddDialogBarAction`): BugReports "Raporteaza o eroare" (ordin 10) si Proposals "Propune" (ordin 20); se afiseaza doar pentru modulele care functioneaza si se actualizeaza singure (ModuleRegistry.Changed) si in ferestrele deschise. Niciun modul nu refera altul.
- Butonul rotund de inchidere apeleaza OnClose; fara OnClose apasa butonul de inchidere pe care il are fereastra (data-head-close / act-close / cuvintele sigure) prin app-dialog.js, deci fluxul "Inchide" (avertizare modificari nesalvate) ramane acelasi. Escape inchide fereastra de sus (un singur listener pe document, fara observatori).
- Sub 720 px butoanele barei devin iconite rotunde de 32 px cu simbolul centrat si eticheta pastrata pentru cititoare de ecran.
- Migrare integrala: toate ferestrele din Components, Modules si Pages (64 de fisiere, aproximativ 100 de ferestre) folosesc AppDialog; testul `-Group appdialog` (PopupScriptChecks) interzice delete-overlay, role="dialog", <dialog> si fundaluri de modal scrise de mana in afara AppDialog.razor si cere ca scripturile sa nu aiba MutationObserver.
- `wwwroot/bug-report.js`: scoase makeBar/place/reposition/moveHeadingClose/observer si clasele CSS vechi; ramane captura paginii (data-bug-popup / data-proposal-popup).
- Verificat in browser (instanta separata pe baza de test): ferestre de tipuri diferite pe 1280x720 si pe mobil 375 px (iconite rotunde), ferestre suprapuse (intrebarea de modificari nesalvate peste editor), Escape, ferestrele native (raport, propunere, deconectare), oprirea/pornirea unui modul cu fereastra deschisa; 0 mutatii DOM si 0 long tasks in 5 secunde cu fereastra deschisa.
- Module: ActivityImport 0.15.1, BugReports 1.1.4, Inventory 1.1.1, Invoices 1.1.5, Maintenance 1.11.2, Notifications 1.5.2, Offers 1.1.2, Proposals 1.0.2, RiskAnalyses 1.3.2, Suppliers 1.0.2, Tasks 1.2.2, Vehicles 1.0.4; versiune 0.5.65 (fara migrare).

## Finalizat la 10.11.2026 14:44 - Setari: Spatiu pe disc, popup propuneri/erori, marcarea zonelor, mutare/redimensionare ferestre (0.5.67)

- Fila Spatiu in Baza de date (DiskUsageService), sectiuni restranse Stare/Conexiune/ANAF, tabele propuneri/erori cu actualizare automata (LiveRefresh), popup mutabil si redimensionabil (app-dialog.js), marcarea zonelor numerotate pe imagini (ImageAnnotator), detaliul propunerilor/erorilor in popup cu vizualizare/editare si iconite edit/export pe randuri (PROP-0003, 0004, 0005, 0007, 0009, 0012, BUG-0009, 0010, 0011, 0013),Verificari: build Release, teste modules/appdialog/help/moduleversions, browser pe instanta de test (baza de test) cu date de test sterse

## Finalizat la 10.11.2026 15:44 - Dezvoltator (cont), stergere in bloc, popup propunere fara taburi, editare continut, capturi mari (0.5.68)

- Migrarea 86 (web_users.is_developer), comutator Dezvoltator pe randul si pagina contului, sub-tab Dezvoltatori, Setari -> Dezvoltare si filele Bugs/Propuneri din Notificari doar pentru dezvoltatori, fila Bugs noua, Sterge toate cele rezolvate (rapoarte si propuneri, definitiv, jurnalizat), popup propunere fara taburi, editare titlu/descriere/motivare + imagini adaugate, capturi pana la 3200 px, spatieri Setari (PROP-0013, 0014, 0015, BUG-0014),Verificari: build Release, suita completa, MariaDB (rapoarte, propuneri, tipuri de utilizatori), browser pe instanta de test cu date de test sterse

## Finalizat la 10.11.2026 16:07 - Ferestre unitare: bara de prindere, redimensionare, Ajutor si marcare pe structura comuna (0.5.69)

- AppDialog da bara de prindere ferestrelor fara titlu, redimensionarea muta cadrul si panoul umple cadrul, fereastra de Ajutor (help.js) si ImageAnnotator folosesc structura AppDialog (mutare/redimensionare din app-dialog.js), test care impune structura comuna (BUG-0015),Verificari: build Release, suita completa, browser pe instanta de test (analize de risc, Ajutor, marcare zone)

## Finalizat la 10.11.2026 18:09 - Bara ferestrelor template v2 pentru toate dialogurile (0.5.70)

- Bara din margine in margine cu pictograma de mutare, denumirea ferestrei si ajutor; padding mutat din panou in corp (variabile --dlg-*), titlul din continut copiat in bara (appDialog.syncTitle); verificat pe 32 de clase de ferestre si pe ferestre reale

## Finalizat la 11.11.2026 - Ferestre, marcare zone la editare, sablonarea tichetului, changelog pe categorii (0.5.72)

- Ajutorul din bara ferestrelor este buton dreptunghiular "Ajutor"; titlul si ajutorul din continut trec in bara, randul gol de sus dispare (BUG-0016, PROP-0016); BUG-0015 retras de utilizator.
- Editarea rapoartelor de eroare si a propunerilor permite marcarea de zone peste imaginile salvate si adaugate; fereastra de marcare are zoom (-, +, Potriveste, Ctrl + rotita).
- Sablonarea preluarii tichetului ActivityApp (BUG-0017): liste pliabile Tichet / Eveniment / Client cu comutator "Folosit", lista "Folosite" (descriere, rol, destinatie, detasare), coloane de orice tip, CUI client mereu preluat, observatii "descriere: valoare"; baza permanenta de test ActivityApp_test (tools/load-activityapp-test-db.ps1).
- Changelog pe categorii Functionalitati noi / Bugs / Diverse (PROP-0019): migrarea 87 (bug_reports.resolved_version), parser si dialog, release.ps1 pastreaza categoriile, tools/changelog-draft.ps1.
- Teste: suita de componente 1883 PASS, MariaDB (rapoarte de eroare) 29 PASS.

## Finalizat la 11.11.2026 - Puncte de lucru arondate (componente ale punctului de lucru)

- **Date:** migrarea 88 - `work_point_attached` (nume unic per punct de lucru, adresa si/sau coordonate GPS, telefon, persoana de contact; CHECK: cel putin adresa sau coordonatele, coordonate ambele sau niciuna; adresa NU se mosteneste de la punct) si `archive_work_point_attached`. Stergerea unui punct arondat, a unui punct de lucru sau a unui beneficiar le arhiveaza (la punct/beneficiar ca relatii ale arhivei).
- **Interfata (totul in popup):** coloana "ARONDATE" in tabelul punctelor de lucru; popup-ul listei (adaugare, editare, stergere intr-un pas) si popup-ul de editare cu nume + iconite "+" pentru Coordonate GPS, Adresa, Telefon, Persoana de contact; fiecare informatie are iconite de editare si stergere; ultima informatie de locatie (adresa sau GPS) nu se poate sterge singura.
- **Jurnal:** "Adaugare punct arondat", "Modificare punct arondat", stergerea arhivata (entitate PunctArondat).
- **Cautare extinsa beneficiari:** cauta si in numele, adresa, telefonul si contactul punctelor de lucru si ale punctelor arondate (fara diacritice, fara majuscule); rezultatul spune de ce apare ("punct arondat: X (la Y)"). Cautarea simpla ramane neschimbata.
- **Harta:** pin separat pentru fiecare punct arondat cu coordonate (culoare proprie, legenda, titlu Beneficiar / Punct de lucru / Punct arondat); apar cat timp nu e setat filtru de scadenta, contract sau perioada.
- **Preluare ActivityApp:** la o rulare completa, un punct de lucru din ActivityApp cu nume asemanator unui punct arondat al aceluiasi beneficiar da o notificare de verificare in lista problemelor deschise (entitate attached-similar), fara a opri importul sau a invalida ceva; cele marcate rezolvate nu se mai ridica.
- **Nota "Preluat din ActivityApp" / "Legat cu ActivityApp" pe beneficiar:** calculata din legaturile importului (`activity_import_map`), fara coloana noua; in lista si in fisa beneficiarului (punctele de lucru aveau deja nota in descriere).
- Module: ActivityImport 0.17.0, Maintenance 1.12.0, Journal 1.5.1.
- Teste: grupul attachedpoints (39 verificari), sectiunea MariaDB "Attached work points" (20), suita de componente 1922 PASS. Verificat in aplicatie pe baza de test (adaugare, editare, stergere, cautare extinsa, pin si panou pe harta).

## Finalizat la 11.11.2026 - Antete unitare, ordonare din antet si memorare pe sesiune (BUG-0018)

- **Antet unic:** regula globala pentru `th` in `wwwroot/app.css` cu tokenurile `--th-size`, `--th-weight`, `--th-spacing`, `--th-color` (majuscule); regulile locale de font ale tabelelor `save-summary`, `help-table`, `database-accounts-table` scoase; celulele-antet de rand (`tbody th`, `scope=row`) raman text normal. Regula permanenta in CLAUDE.md.
- **Ordonare:** componenta `SortTh` (in `Paged`, interfata `IPagedSort`): clic = crescator, descrescator, ordinea initiala; text fara diferenta de majuscule/diacritice, golurile la sfarsit; `DefaultSortKey`/`DefaultDescending` pentru ordinea de pornire.
- **Memorare:** `Paged` retine marimea paginii si ordonarea fiecarui tabel (adresa paginii + Id) numai cat ramane deschis tabul browserului (sessionStorage, `wwwroot/table-state.js`); nu retine pagina curenta, nimic pe server.
- **Liste cu ordonare:** Beneficiari, Utilizatori, Notificari (active si rezolvate), Balante Elcomtur (si facturile unui beneficiar), Analize de risc, facturi furnizori, sabloane de facturi, contracte si interventii de mentenanta, rapoarte si propuneri (administrare si "Rapoartele mele"), puncte de lucru, analizori de risc, tipuri de utilizatori, module. Facturile, contractele, interventiile, analizele si sabloanele de facturi au primit si paginare (25 implicit).
- **Raman fara ordonare:** jurnalul de activitate (paginat pe server), inventarul, ofertele (previzualizari), cateva liste mici paginate (sesiuni deschise, pachete backup, fisiere beneficiar, importul ActivityApp); mutarea ordonarii vechi (miscari, taskuri, pagina principala) pe `SortTh` nu s-a facut.
- Module: Elcomtur 1.3.3, Notifications 1.6.2, BugReports 1.4.3, Proposals 1.4.1, RiskAnalyses 1.3.4, Suppliers 1.0.3, Invoices 1.1.6, Maintenance 1.12.1. Teste: 7 verificari noi in PagedChecks; verificat in browser (Beneficiari).

## Finalizat la 11.11.2026 - Titlul si numarul tichetului din orice coloana (BUG-0019)

- Fereastra "Tichet exemplu": randurile Titlu si Numar din lista "Folosite" au lista de coloane (orice coloana text din Tichet); rolurile "Titlul/Numarul tichetului" apar in lista "Rol" a coloanelor text; la coliziune informatia obligatorie trece pe coloana lasata libera, iar un camp liber care citea coloana este scos, cu mesaj. Salvarea si jurnalul neschimbate. Teste: 2 verificari in ActivityImportPanelChecks.

## Finalizat la 11.11.2026 - Fara taburi in raportul de eroare si "+" aliniat (BUG-0020)

- "Raporteaza o eroare": bara de taburi inlocuita cu butonul "Rapoartele mele" / "Raport nou" (formularul de propunere nu avea taburi). Analize de risc: butonul "+" de langa analizor centrat pe linia select-ului. RiskAnalyses 1.3.3.

## Finalizat la 11.11.2026 - Descarcarea pachetelor de backup (PROP-0020)

- Setari -> Backup: iconita de descarcare pe fiecare pachet; endpoint `GET /api/backup/{nume}` (dreptul `setari-backup.edit`): pachetul simplu se trimite ca atare, cu fisierul `.sha256` alaturi vine intr-o arhiva `<nume>-cu-suma-de-control.zip` (stocata, temporar sters la final); un pachet doar pe NAS este adus intai pe server (acelasi pas ca la restaurare). Jurnal: "Descarcare pachet backup" (Journal 1.6.0). Teste: grupul backupdownload (11 verificari); endpoint verificat in browser.

## Finalizat la 11.11.2026 15:46 - Preluare stoc ESPStoc (modulul import-espstoc, punct zero)

- Modulul Modules/EspImport: analiza exportului vechi .sql/.zip, lista pe categorii cu insigne clicabile, parametri propusi din codul vechi, produse preluate inghetate, aplicare ca punct zero (miscari, facturi, oferte, rezervari, copii de siguranta si jurnal sterse; stoc, produse si imagini preluate)
- Fisiere: Modules/EspImport/*, NasBackup.cs (DeleteFilesAsync), ProductInput/StockMovements (AllowIncomplete, SkipParameterCheck), Settings.razor, Permissions.cs, AuditTrail.cs; teste EspImportChecks (grupul espimport)
- Verificari: espimport/moduleversions/help/components/parameters, Maria Required parameters, browser pe baza de test cu exportul BStoc; versiunea 0.5.74

## Finalizat la 12.11.2026 09:34 - BUG-0021, BUG-0022, BUG-0023 (versiunea 0.5.75)

- BUG-0021: previzualizarea PDF a inventarului avea iframe fara inaltime in AppDialog; corpul dialogului este acum flex (app.css).
- BUG-0022: apasarea pe numele unei intrari deschise din meniul de produse o inchide (collapsible.js, closedNodes in MainLayout.razor).
- BUG-0023: titlul si numarul tichetului din orice coloana citibila, numar obligatoriu fara valoare implicita (NumberChosen), bloc Coloane obligatorii si fereastra flotanta Cum arata tichetul preluat; ActivityImport 0.18.0.
- Verificari: grupurile activityimport, moduleversions, help, sectiunile MariaDB Activity; BUG-0021/0022 in browser; fereastra flotanta pe macheta.

## Finalizat la 12.11.2026 10:49 - BUG-0024, informatii obligatorii si format observatii (versiunea 0.5.76)

- BUG-0024: marginea ferestrei flotante pe cadru, bara proprie pentru fiecare fereastra.
- Coloane obligatorii: ID ticket, ID eveniment, Data finalizarii evenimentului (coloana de tip data); observatii **eticheta**: valoare cu rand liber, obligatoriile primele, ordine prin drag and drop (ActivityFieldMap.Order, NotesMarkup); ActivityImport 0.19.0, Maintenance 1.12.2.
- Verificari: activityimport, MariaDB Activity, moduleversions, help; pozitiile butoanelor pe macheta in browser.

## 12.11.2026 - versiunile 0.5.77-0.5.81: ferestre, preluare ActivityApp, actualizare imediata
- 0.5.77: BUG-0025 (fereastra Tichet exemplu mai lata), BUG-0026 (fara randuri goale in valorile din observatii), buton "Actualizare imediata" (fara banner si intarziere) + "Actualizeaza cu notificare utilizatori".
- 0.5.78: vizualizarea tichetului de validat completa (ID-uri, data finalizarii, campuri extra, observatii), BUG-0027 (bara de butoane a ferestrelor cu latime in %), PROP-0018 (tichete discardate colapsabile).
- 0.5.79: BUG-0028 (notificarile de validat duc in Notificari), BUG-0029 (titlul containerului de discardate cu badge).
- 0.5.80: BUG-0030 ("Deschide obiectul" deschide tab-ul de validare in aceeasi pagina).
- 0.5.81: BUG-0031 (drag and drop al randurilor din Folosite, `notes-order.js`), PROP-0022 (linii "Arondat: nume" in descrierea punctului de lucru).

- 13.11.2026 - Versiunile 0.5.82-0.5.86 si anunt de actualizare cu fereastra: PROP-0023..0032, BUG-0032..0043 (fisiere beneficiar live, iconite pe punctele de lucru, export sablon, taburi in fisa beneficiarului, taburi Notificari cu numar, captura paginii in raport) si fereastra "Aplicatia se actualizeaza" pentru ceilalti utilizatori (Am inteles / Inchide / Am nevoie de mai mult timp = intrerupe actualizarea, mesaj pentru cel care a pornit-o, jurnal "Intrerupere actualizare aplicatie"; modulul Jurnal 1.6.2). Motivul la actualizare este optional.

## Finalizat la 14.11.2026 17:05 - Versiunea 0.5.87: ANAF cu sub-taburi (Preluare date firme, E-Factura) si ajutorul actualizat

- Setari -> ANAF are doua sub-taburi: Preluare date firme (configuratorul existent) si E-Factura (autentificare OAuth2 in ANAF: client id, client secret criptat, adresa de raspuns HTTPS, mediu, Autentifica-te / Reinnoieste tokenul / Deconecteaza; fluxul trece prin /anaf/autentificare/raspuns cu verificarea starii; Modules/Anaf/AnafAuth.cs si AnafAuthPanel.razor; jurnal: Modificare setari autentificare ANAF, Autentificare in ANAF, Reinnoire token ANAF, Deconectare autentificare ANAF).,Ajutorul: text actualizat pentru toate componentele din docs/HELP_DE_REGENERAT.md (topicuri noi: setari-preluare-activityapp, setari-preluare-elcomtur, elcomtur-preluare, setari-espstoc, setari-catalog, setari-baza-spatiu, setari-dezvoltare, setari-autentificare) si capturi refacute pe baza demo (scenarii reparate pentru fisa beneficiarului cu file, selectorul arborescent de categorie si panourile restranse ale bazei de date; seederul HelpDemo corectat pentru analizorul de risc). Module: Anaf 1.1.0, Journal 1.6.3.

## Finalizat la 16.11.2026 - Versiunea 0.5.88: ordinea la preluarea inventarului, citire OCR cu linii intrerupte, vizualizarea unei miscari

- Preluare inventar: lista de revizuire respecta ordinea situatiei de inventar (categorii alfabetic, subcategorii in ordinea arborelui, stocurile negative primele, apoi dupa cod); modulul Inventar 1.1.2.
- Citirea scanului (OCR): o linie de tabel intrerupta de scris de mana era detectata mai scurta si cele doua randuri vecine dispareau tacut din lista (pe un scan real 8 randuri din 341); liniile se extind acum pana la marginile obisnuite ale paginii (`NormalizeLineExtents`, test in `StructureChecks`).
- Produse -> Intrari/iesiri: iconita "Vezi" pe fiecare rand; fereastra cu toti parametrii miscarii, buton Editeaza in dreapta sus si istoricul modificarilor in sectiune pliabila (inchisa implicit) cu insigna numarului; topic de help `produse-miscare-vizualizare` (captura la cerere).
- Anaf 1.1.1: registrul de versiuni resincronizat (sursele nemodificate).

## Finalizat la 16.11.2026 18:37 - Invatare OCR la preluarea inventarului (etapele 1-3)

- OCR pastreaza poza celulei si cifrele citite (casete, top 3, imagine 28x28); la preluarea confirmata se compara valoarea citita cu cea trimisa si se salveaza corectiile (cifra / segmentare) in ocr_learning_sessions si ocr_learning_samples (migrarea 089, max 1000 esantioane)
- Pagina /inventar/invatare-ocr: lista cu captura, filtre, decizii globale ale administratorului (Invata / Ignora / Marcheaza nou / Reseteaza); jurnal cu actiuni proprii; module Inventory 1.2.1, Journal 1.6.4
- Verificari: grupurile structure, help, moduleversions, ocrlearning; sectiunea MariaDB OCR learning (16); browser pe instanta de test cu esantioane seed (lista, invatare, resetare, jurnal)

## Finalizat la 16.11.2026 19:11 - Invatare OCR etapa 4 si 5 (calibrare pe cifre, teste)

- Citirea unui formular nou aplica corectiile marcate Invatat (OcrCalibrationRules: cifra sub 90% incredere inlocuita daca invatata de >=2 ori, >=50% din ce s-a invatat pentru cifra si in top 3), rand marcat de verificat cu nota; Inventory 1.3.0
- Verificari: grupurile structure, help, moduleversions, ocrlearning, ocrworker (196); MariaDB OCR learning (17); scanare reala cu captura cifrelor; browser pe pagina de preluare cu scan real si produse de test (citire, potrivire, selectie, dialog de confirmare)

## Finalizat la 18.11.2026 10:11 - Teme de culori, progres facturi/oferte, PROP-0039/40/41/42 (versiunea 0.5.99)

- Temele de culori aduse din BlazorStoc-rel: 20 de palete (6 mai deschise galben/rosiatic/verde), aplicate imediat prin themePalette.set si data-palette pe app-shell; ProgressBar si StreamProgress: progres la citirea PDF facturi (worker OCR cu FileProgress) si la incarcarea xlsx oferte; PROP-0039 text Factura, PROP-0040 buton Adauga produs in subcategorie, PROP-0041 Mergi la proiect, PROP-0042 coloane Nr. crt. si Subcategorie; fix iconite la colaps categorie,

## Finalizat la 18.11.2026 11:40 - Bonuri de consum ale proiectelor (versiunea 0.6.1)

- Bonul se genereaza doar la apasare din iconita proiectului (tabele consumption_notes si consumption_note_lines, migrarea 93, pornesc goale cu numerotarea de la 1); bonuri active/inactive/sterse, fara editare; sectiune pliabila in beneficiar si pagina Administrare -> Bonuri de consum (cautare dubla); bonul vechi pe operatie scos; jurnal cu actiuni proprii; PDF nou cu data miscarii; versiune noua 0.6.1 si regula de numerotare

## Finalizat la 18.11.2026 12:25 - Tab Retur, echipamente proiect cu istoric, bon pe cantitatea neta (versiunea 0.6.1)

- Retur din proiect (FreeEntryType.ReturnFromProject, intrare cu beneficiar si proiect, limitat la netul produsului pe proiect) si retur din vehicul (TransferFromVehicleAsync cu descriere si data); protectii la storno/stergere/modificare iesire; calcul net unic (iesiri minus retururi legate de iesiri minus retururi din proiect); IProjectEquipmentRepository (istoric, proiecte care au produsul); pagina Echipamente proiect cu lista neta si istoric pliabil; bonul de consum pe produs net cu data ultimei iesiri; butonul de bon doar pe proiecte cu echipamente

## Finalizat la 20.11.2026 15:14 - PROP-0043, PROP-0044, PROP-0045 (versiunea 0.6.3)

- Iesire multipla: buton + Proiect nou langa campul Proiect (popup cu ProjectEditor, proiectul creat se alege); fisiere ExitOperation.razor, ExitDestinationPicker.razor.
- Unde sunt bucatile: doar Stoc total, Stoc depozit, Stoc masini (ProductWhere.razor).
- Wizard Genereaza bon de consum (/consum/bon, ConsumptionNoteWizard.razor): fiecare proiect ales primeste bon numerotat in registrul existent (consumption_notes, fara migrare noua); bon total = ConsumptionNoteTotalWriter peste bonurile proiectelor; endpointuri /api/bonuri/arhiva.zip, toate.pdf, total.pdf; Descarca toate cu folder (File System Access) sau ZIP; helper unic de nume ConsumptionNoteFiles folosit si de tabelul de bonuri; meniu Produse, breadcrumb, topic help bon-consum.
- Verificari: teste tintite (bonuri, MariaDB, help, structura, module, pachet); wizard in browser pe baza demo (un bon, separate, total).

## Finalizat la 20.11.2026 15:42 - Eroare preluare factura EMPORIUM 827 cu sablon dintr-un scan

- Cauza: (1) ancorele zonelor de coloana ale sablonului erau caractere OCR (| = -) care se potriveau cu zgomot din alt scan si dadeau zone cu sfarsit deasupra inceputului; (2) titlurile citite diferit de OCR nu se potriveau cu cele din sablon, motorul cadea pe pozitia absoluta a antetului din fisierul model si randurile 1-2 ramaneau deasupra.
- Remediere in Services/Invoices/InvoiceTemplates.cs: ancorele fara litere/cifre nu mai sunt ancore (InvoiceTemplateEngine.HasContent, AnchorAbove/AnchorBelow le sar), zonele incoerente sunt respinse, iar coloanele fara eticheta potrivita se potrivesc dupa pozitie cu celulele antetului gasit in fisier.
- Verificari: raportul corpus pe factura 827 cu sablonul exportat citeste cele 7 randuri (ca analiza automata); 3 teste noi in InvoiceChecks.cs; grupul pdf 223 verificari trecute; raportul corpus arata si zonele coloanelor.

## Finalizat la 21.11.2026 15:49 - Modulul Anunturi 1.3.1 si pachetele 0.6.5-0.6.16

- Modul nou Anunturi (Setari -> Anunturi): editor cu formatare si poze, previzualizare, draft, publicare/republicare, coloana Activ, lista cine a citit, ZIP import/export; fereastra dupa logare cu categorii General/Obligatoriu, Am citit, Publicat de; preferinta in meniul contului; migrarile 98-99; curatare HTML pe server si teste de securitate
- Dashboard fix in meniul lateral, rotita tabelelor deasupra antetului, Iesire multipla (latimi coloane), slidere dashboard (latime disponibila, spatiu intre randuri)
- Verificari: suita completa, sectiunea MariaDB Announcements, browser pe instanta proprie; pachete 0.6.5-0.6.16

## Finalizat la 21.11.2026 16:09 - Dashboard personalizat: culoare la spatii si zone pe randuri diferite (0.6.17-0.6.18)

- Spatiile libere din caroiaj au culoare aleasa de utilizator; zonele au campul Asezare (langa zona dinainte, pe rand nou centrata/stanga/dreapta) cu latimea necesara tile-urilor; migrarea 100 (user_dashboard_zones.placement)
- Verificari: teste DashboardChecks + sectiunea MariaDB Dashboard, browser pe instanta proprie

## Finalizat la 21.11.2026 17:02 - Zone dashboard: asezare si latime (0.6.18-0.6.19); anunt general o singura data

- Zonele au camp Asezare si slidere de latime (global si pe zona, migrarile 100-101); culoare la spatii; un anunt general se marcheaza vazut in clipa afisarii (modulul Anunturi 1.3.2)
- Verificari: teste DashboardChecks si MariaDB Dashboard, grupurile announcements/help/package/moduleversions, browser pe instanta proprie; pachet 0.6.19

## Finalizat la 02.12.2026 - Pontaj: pontaj cu cursorul, Excel, foi generate; PROP-0056 dashboard de sectiune; retentie NAS (0.6.34-0.6.36)

- Pontaj lunar: pensula si radiera (formularul "Pontează zile" scos), legenda cu descriere in fereastra, export Excel .xlsx cu tipurile de zile in dreapta, tooltip cu numele sarbatorii; foi de pontaj generate pe luni (migrarea 107), nume firma in Setari (106), culori libere la tipurile de zile.
- PROP-0056: pagina de sectiune /sectiune/{slug} pentru Produse, Inventar, Pontaj, Administrare (clasa SectionPages); Backup: stergere automata de pe NAS cu prag propriu (migrarea 108); spatiere 2 px in meniul principal.
- Verificari: suita completa la release (2376), browser pe instanta proprie; pachetul 0.6.36
- 03.12.2026: Pontaj - concediu de odihna pe an (drept, report, castigate din weekend/sarbatori, efectuate, valori manuale, export Excel), zile de recuperat create din invoire, solduri pe angajat cu taburi, meniu reorganizat (migrarea 109, Pontaj 1.9.0, versiunea 0.6.37)
- 04.12.2026: Eliminat din cod modulul de preluare ESPStoc (Setari -> Preluare stoc ESPStoc, punctul zero) si proiectul unic `tests/BlazorStoc.EspImport`: preluarea s-a facut o singura data. Scoase: modulul `EspImport`, permisiunea `setari-import-espstoc`, intrarea de meniu, entitatea si operatiile de jurnal ale punctului zero (randurile vechi din jurnal raman), stilurile `esp-*`, steagurile `AllowIncomplete` si `SkipParameterCheck`, testele si topicul de ajutor. Nu s-a atins nicio migrare si nimic din baza de date.
- 04.12.2026: Integritatea fisierelor instalate (verify-install, repair, fallback, mod sigur, supervizor), migrarea 112 (audit doar pentru adaugare), runbook de recuperare, utilitar pentru mediu de recuperare, export/import criptat al cheii de semnare, lacat pe pachetele de backup, fereastra angajatului din Pontaj; pachetul si instalatorul 0.6.45.
- 09.12.2026: Teme (versiunile 0.6.51-0.6.53): Setari -> Teme (administrator) cu tema globala (mod, paleta, decor; migrarea 115, jurnal 'Modificare tema globala'), Setari afisare -> Tema mea (suprascriere pe utilizator, 'Ca in aplicatie'), butonul de mod din bara de sus salvat pe cont (POST /api/tema/mod), tema randata de server pe <html>; decorul de Craciun (zapada cu troiene, mos, brad cu luminite, cadou, ghirlande, caciula pe litera firmei) disponibil tuturor din 0.6.52, animatiile nu se mai opresc la revenirea din alta aplicatie (0.6.53). Mockup in docs/mockup-tema-craciun. Teste: grup themes + sectiunea MariaDB Global theme; verificat in browser pe instanta proprie cu baza de test.
- 09.12.2026: e-Factura (Setari -> ANAF -> E-Factura, modulul Anaf 1.4.5): lista facturilor din e-Factura cu token OAuth (api.anaf.ro), CUI-ul firmei din Setari -> Date firma (tab redenumit din Nume firma; migrarea 116, jurnal 'Modificare CUI firma'), coloane Nume emitent / Valoare totala citite din XML, CSV si ZIP, lista pastrata pe server; clic pe factura = Preluare factura prin sablonul emitentului (fereastra de definire a sablonului daca lipseste); coloana Sursa in Facturi (manual / OCR / e-Factura, migrarea 117); verificarea facturilor deja preluate (potrivire pe cifre in cadrul furnizorului, coloana Preluata, fereastra Preluata / Preluare partiala / Preluare totala, legatura efactura_id, migrarea 118, jurnal 'Legare factura de e-Factura'); buget de apeluri catre ANAF (ZIP pe disc, lista cu pauza de 5 minute si max 200/zi, prag intern 5 descarcari/zi per mesaj, oprire la limita depasita).
- 12.12.2026: Flux nou de preluare factura (branch claude/preluare-facturi-flux): meniul Facturi (Preluare din PDF, Preluare manuala factura noua, Preluare din RO-eFactura, Facturi inregistrate mutat din Administrare); pagina de preluare manuala; tip preluare Total/Partial (migrarile 120-121, facturile existente = total, jurnal 'Stabilire tip preluare factura'); pe produs raman Intrare libera/Factura existenta/Retur; campul Categorie si subcategorie din editorul de produs este lista cu filtrare la tastare si alege frunza nou creata; decorul de Craciun in prim plan. Module: Invoices 1.8.0, Suppliers 1.4.0, EFactura 1.2.2, Anaf 1.14.1, Journal 1.11.3.
- 14.12.2026: Pachetele 0.6.57-0.6.62 (branch claude/preluare-facturi-flux): teme Luminos/Intunecat cu 8 palete intunecate noi (PROP-0070; BUG-0062 paletele intunecate se vad distinct in Setari -> Teme); legenda unitara a iconitelor deasupra tuturor tabelelor (IconLegend, icon-legend.js, in afara de Pontaj lunar); retentia facturilor RO-eFactura descarcate (90-365 zile de la descarcare, curatare zilnica odata cu backup cleanup) si a fisierelor Elcomtur, cu popup de avertizare; defalcarea spatiului pe disc include RO-eFactura, Elcomtur, ActivityApp; insigna cu stocul total in meniul Produse (toggle in Setari afisare); lista RO-eFactura arata toate facturile descarcate pe server (arhiva + ZIP pe disc), cu numarul facturii (link spre ce s-a preluat) in locul CUI-ului emitent; Facturi inregistrate cu coloane compacte, centrate, antet Actiuni, badge Totala/Partiala; PDF-ul salvat din vizualizarea facturii RO-eFactura incepe cu furnizorul (fara SRL/SA) (PROP-0071); BUG-0059/0060/0061; RO-eFactura iese din test view (modulul EFactura 1.5.0, pachetul 0.6.62). Anunt: artifacts/anunturi/preluare-efactura.zip.
- 15.12.2026: Pachetele 0.6.63-0.6.65 (branch claude/preluare-facturi-flux): PROP-0072 editare sabloane XML (popup, doar pentru preluari viitoare), ZIP efactura-numar-data-furnizor, cautare in lista RO-eFactura, coloana Preluata cu insigna Total/Partial si data, coloana Sursa cu insigne, "Preluata de" in fereastra facturii, intrarile punct zero ascunse din Intrari fara factura, sabloane salvate in taburi OCR/XML cu cautare, PROP-0073 drepturi noi disponibile in tipurile de utilizatori; teste reparate (Nomenclator, Paged, data fixa e-Factura, alertdialog).
- 18.12.2026: Migrare la .NET 10 (pachet 0.6.71, branch claude/preluare-facturi-flux): toate proiectele pe net10.0, Microsoft.Data.SqlClient 6.1.7 si System.Security.Cryptography.Pkcs 10.0.16 (audit NuGet curat), installerul si updater-ul cer runtime 10, programul cu fereastra tools/BlazorStoc.RuntimeInstaller instaleaza runtime-ul .NET 10 pe server (hash SHA-512 + semnatura Microsoft), teste de installer si de restaurare parametri aduse la zi. Pasul pe serverul live: docs/OPERARE_ACTUALIZARE.md, sectiunea "Migrare la .NET 10".

- 18.12.2026: Actualizare de securitate (pachet 0.6.72, branch claude/preluare-facturi-flux): scripturile tools/provision-database.ps1 si tools/setup-dev-environment.ps1 instaleaza MariaDB 11.4.14 (SHA-256 9D9B410E...6650DF, confirmat cu sha256sums.txt de pe archive.mariadb.org) in locul 11.4.13; docs/SETUP_DEZVOLTARE.md la zi. nginx 1.30.9 si MariaDB 11.4.14 pe masina de dezvoltare si pe serverul live prin utilitarul BlazorStoc-Actualizare-Securitate.exe (cod in branch NGINX_test, tools/BlazorStoc.SecurityUpdater). Ramas: C# MariaTimeText.cs si DatabaseBackup.cs mai pomenesc mariadb-11.4.13 (neschimbat deliberat).
- 18.12.2026: Obiectivele beneficiarului si fila Proiecte cu doua tabele (branch claude/obiective, pachet 0.6.73 pentru obiective; PROP-0074 si PROP-0077): migrarile 123 (beneficiary_objectives, projects.objective_id, unicitatea numelui de proiect pe obiectiv) si 124 (projects.work_point_id); un proiect nou se leaga de un obiectiv SAU de un punct de lucru existent (nu se creeaza din pagina proiectului), obiectivul General (pus de aplicatie proiectelor vechi) nu se poate alege pentru proiecte noi, proiectele obligatorii din Nomenclator nu au obiectiv; popup de obiectiv din fila Obiective, din formularul de proiect si din preluarea ofertei; numele proiectului in liste = Proiect - Obiectiv/Punct de lucru; jurnal: Adaugare/Modificare/Stergere obiectiv, Schimbare obiectiv proiect, Schimbare punct de lucru proiect; fila Proiecte are tabelele Proiecte generice si Proiecte particulare (Nr., Obiectiv, Data creare, Ultima modificare cu ordonare, paginare). Un punct de lucru cu proiecte nu se sterge. Help/capturi de refacut: docs/HELP_DE_REGENERAT.md.
- 18.12.2026: Pontaj: normare pe zi sau pe luna si luna precompletata (PROP-0076 si PROP-0075, branch claude/preluare-facturi-flux): migrarile 125 (pontaj_angajati.norm_kind, monthly_norm_hours; functiile existente raman pe zi) si 126 (pontaj_luni_precompletate); PrefillMonthAsync completeaza o singura data, doar luna curenta si cele viitoare, doar zilele lucratoare goale, cu norma zilnica; o functie normata pe luna ramane necompletata si nu are sold zilnic; pagina /pontaj este tabelul anului (Nr., luna, angajati) cu vizualizare PDF, imprimare si editare in ferestre (grila lunii este componenta PontajMonthEditor); PDF nou al lunii (PontajMonthPdf, /api/pontaj/luna.pdf); jurnal: Precompletare pontaj lunar, Modificare normare functie pontaj (constanta definita), Pontaj lunar tiparit, Pontaj lunar exportat PDF. Help de refacut: docs/HELP_DE_REGENERAT.md.
- 18.12.2026: Pontaj: bonuri de masa: comutatorul 'Genereaza bon de masa' pe functia angajatului (migrarea 127, pontaj_angajati.meal_vouchers, implicit Nu; jurnal: Modificare bon de masa functie pontaj); o zi pontata ca lucrata = un bon (si in weekend/sarbatori); tab nou 'Bonuri de masa' in Sold angajat (selector de an, tabel cu luni, iconita de vizualizare) cu fereastra lunii (zile lucratoare, lucrate, alt pontaj cu explicatie pe date) si export Excel/PDF/imprimare, nume de fisier Nume-Functie-Situatie bonuri de masa-LL-AAAA; endpoint /api/pontaj/bonuri-masa.pdf|xlsx; jurnal: Situatie bonuri de masa tiparita/exportata. Verificat: sectiunea Maria 'Pontaj meal vouchers', browser pe instanta de test.
- 18.12.2026: Beneficiar -> Proiecte: iconita de editare pe randurile proiectelor particulare (PROP-0078); editarea se face in popup, cu ProjectEditor (Original = proiectul), acelasi flux ca pe pagina proiectului.
- 18.12.2026: Pontaj: Situatie bonuri de masa pe firma (PROP-0079): intrare noua in meniul Pontaj (/pontaj/bonuri-masa), tabel cu cele 12 luni ale anului (angajati cu bon, total bonuri) si fereastra lunii cu angajatii (cate un rand pe functie cu bon de masa), zile lucrate si bonuri, cu Imprima / Export Excel / Export PDF; nume de fisier Nume firma-Situatie bonuri de masa-LL-AAAA; endpoint /api/pontaj/bonuri-masa-firma.pdf|xlsx; jurnal: reutilizeaza Situatie bonuri de masa tiparita/exportata.
