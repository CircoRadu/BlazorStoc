# Server de pachete (Setari -> Dezvoltare -> Server de pachete; Setari -> Actualizare)

Fluxul: serverul de pachete ruleaza pe un calculator (porneste odata cu el) si tine pachetele de actualizare, ale propunerilor si ale bug-urilor. Aplicatia il foloseste din Setari -> Dezvoltare (conexiune, trimitere, tabele) si din Setari -> Actualizare (verificare manuala a versiunilor noi). Doar conturile marcate „Dezvoltator” vad sectiunea din Dezvoltare.

## Modificari de testat

### 29.11.2026 - Modul nou Server de pachete

**Ce s-a adaugat:** serverul de pachete (program separat, `tools\install-package-server.ps1`), fila „Server de pachete” in Dezvoltare, iconita de urcare pe fiecare propunere si bug, tabelele „Pachete pe server” din Erori si Propuneri (descarcare si preluare), sectiunea „Pachete de pe server” din Actualizare.

**Ce face acum:** pachetele propunerilor si bug-urilor se trimit pe server la creare si la fiecare modificare, se scot cand sunt implementate / rezolvate sau sterse, cu coada de reincercare cand serverul nu raspunde; pachetele de actualizare de pe server se pot verifica manual si, daca alegi una, trece prin procedura existenta (cu anunt sau imediat).

**Pasi:**
1. Ruleaza ca administrator `tools\install-package-server.ps1 -ReplaceOld -MigrateFrom <folder cu .bsu vechi>`; noteaza cele trei tokenuri afisate. Dupa repornirea calculatorului serverul trebuie sa raspunda pe portul 8099 fara sa te autentifici.
2. Marcheaza-ti contul ca dezvoltator (Utilizatori), deschide Setari -> Dezvoltare -> Server de pachete, scrie adresa, portul, tokenul „Write” si numele instalarii, apasa „Salveaza” si „Testeaza conexiunea”.
3. Porneste „Trimitere automata”. Creeaza o propunere si un bug din meniu: dupa cateva secunde pachetele apar in tabelele „Pachete pe server” din Erori si Propuneri (`<instalare>_PROP-xxxx.zip`, `<instalare>_BUG-xxxx.zip`).
4. Modifica propunerea (notita, stare): pachetul se innoieste. Marcheaz-o „Implementata”: pachetul dispare de pe server. La fel „Rezolvat” la bug si stergerea manuala.
5. Opreste serverul, modifica o propunere: operatia ramane in coada (Trimitere si sincronizare arata cate asteapta); porneste serverul si apasa „Sincronizeaza acum”.
6. Pe un rand din tabelul de propuneri sau bug-uri apasa iconita de urcare: pachetul ajunge pe server; pe un element implementat iconita este dezactivata. „Urca toate” trimite tot ce nu e implementat / rezolvat.
7. In tabelul „Pachete pe server”: descarca un pachet (ZIP) si preia unul de la alta instalare („Preia”): apare o propunere / un bug nou cu textul si imaginile lui; a doua preluare a aceluiasi pachet este refuzata.
8. Setari -> Actualizare: „Verifica pe server” arata versiunile de pe server (mai noua / instalata / mai veche); „Descarca si verifica” duce in raportul obisnuit, apoi „Actualizeaza cu notificare” sau „imediat”. Sectiunea apare doar pe o instalare gestionata (cu Updater).
9. Jurnal activitate: „Setari server de pachete modificate”, „Pachet trimis pe server”, „Pachet sters de pe server”, „Pachet preluat de pe server”, „Pachet de actualizare descarcat de pe server”.

**Ce trebuie sa vezi:** mesaje clare cand serverul nu raspunde sau tokenul e gresit; tokenul nu se afiseaza niciodata; tabelele au paginare si ordonare. Rezultat: ...

## Modificari de testat (08.12.2026): Chei de amprentare (etapa 1)

**Ce s-a adaugat:** sub-tab nou Setari -> Dezvoltare -> Chei de amprentare (modulul Server de pachete 1.1.0).
**Ce face acum:** pe calculatorul de dezvoltare arata calculatorul, contul Windows, folderul cheii si amprenta cheii de semnare (aceeasi cheie pe care o foloseste `tools\release.ps1`); daca nu exista cheie, butonul „Amprenteaza acest calculator" o face o singura data (nu inlocuieste una existenta). Pe un server instalat prin Updater nu semneaza nimic si arata doar lista semnatarilor de incredere (doar citire).
**Pasi:**
1. Ca dezvoltator, deschide Setari -> Dezvoltare -> Chei de amprentare: compara amprenta cu cea tiparita la sfarsitul lui `release.ps1`.
2. Pe un calculator fara cheie (folder `%LOCALAPPDATA%\BlazorStoc-release` lipsa): apasa „Amprenteaza acest calculator"; apare amprenta, iar in Jurnal „Amprentare calculator de dezvoltare".
3. Pe server (instalat prin Updater): tabul arata amprentele de incredere si nu are butonul de amprentare.
Rezultat: ...

## Modificari de testat (08.12.2026): Chei de amprentare, etapele 2-3 (modulul Server de pachete 1.2.0)

**Ce s-a adaugat:** cerere de incredere (.bsr), aprobare cu declaratie (.bst), nume ale calculatoarelor (migrarea 113), identificatorul serverului, incarcarea declaratiei pe server (doar de pe 127.0.0.1) si comenzile `BlazorStoc.Updater trust server-id | export | import`.
**Ce face acum:** un calculator de dezvoltare nou isi face cheia din aplicatie, descarca o cerere `.bsr`; pe un calculator deja de incredere se citeste cererea, se verifica amprenta (primele 8 caractere), se alege serverul (id din tabul serverului) si valabilitatea, si se descarca `.bst`; pe server, deschizand aplicatia pe 127.0.0.1, se incarca `.bst`, iar Updater-ul adauga cheia o singura data, doar pe acel server.
**Pasi:**
1. Pe calculatorul nou (Setari -> Dezvoltare -> Chei de amprentare): „Amprenteaza acest calculator", apoi scrie numele si apasa „Descarca cererea (.bsr)".
2. Pe serverul de productie: noteaza „Identificatorul acestui server" din acelasi tab (apare dupa prima rulare a Updater-ului).
3. Pe un calculator deja de incredere: „Citeste cererea" (alege `.bsr`), compara amprenta cu cea de pe calculatorul nou, scrie primele 8 caractere, completeaza identificatorul serverului si apasa „Semnează declarația (.bst)".
4. Pe server, in browser la `http://127.0.0.1:<port>` (nu prin proxy invers): tabul Chei de amprentare -> „Incarca declaratia"; in cateva secunde lista de incredere arata calculatorul nou. O a doua incarcare a aceluiasi fisier, sau de pe alt IP / prin proxy, este refuzata.
5. Pachetul `.bsu` semnat de calculatorul nou este acum acceptat la Setari -> Actualizare.
6. Mutarea pe alt server: pe cel vechi `BlazorStoc.Updater trust export <fisier>`, pe cel nou `trust import <fisier>` (consola de administrator).
7. Jurnal activitate: „Amprentare calculator de dezvoltare", „Generare cerere de incredere", „Aprobare calculator de dezvoltare", „Incarcare declaratie de incredere", „Modificare nume ..." / „Stergere nume ...".
Rezultat: ...

## Modificari de testat (08.12.2026): numele calculatorului in lista serverului si revocarea unei chei (modulul Server de pachete 1.3.0)

**Ce s-a adaugat:** pe un server instalat, lista de incredere arata numele calculatorului langa amprenta (numele vine din declaratia `.bst` sau din consola: `trust add <amprenta> --name <nume>`, `trust name <amprenta> <nume>`); fiecare cheie are iconita de revocare, cu confirmare. Revocarea o face Updater-ul la cererea aplicatiei (aplicatia nu scrie lista), doar de pe 127.0.0.1, iar ultima cheie de incredere nu se poate revoca.
**Pasi:**
1. Pe server, in consola de administrator: `BlazorStoc.Updater trust name <amprenta> "ESP-2-RADU"`; reincarca tabul: apare numele in coloana Calculator. Cheile fara nume arata „(fara nume)".
2. Cu doua chei in lista, la http://127.0.0.1:<port>: iconita de revocare a unei chei -> apare confirmarea cu numele si amprenta; „Renunta" nu schimba nimic; „Revoca cheia" o scoate din lista si arata mesajul.
3. Cu o singura cheie in lista: revocarea e refuzata cu mesajul despre singura cheie de incredere.
4. Din alt calculator (nu 127.0.0.1): revocarea e refuzata.
5. Jurnal activitate: „Revocare cheie de incredere" cu numele si amprenta.
Rezultat: ...
