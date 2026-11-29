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
