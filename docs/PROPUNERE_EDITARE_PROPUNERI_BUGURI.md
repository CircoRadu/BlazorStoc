# Propunere (analiza PROP-0063): elementele deja aplicate nu se mai editeaza; se propune un element nou

Data: 8 decembrie 2026. Stare: analiza si propunere, neimplementata. Sursa: PROP-0063 de pe serverul de pachete (autor radu, versiunea 0.6.45).

## 1. Cererea si ce s-a scos din ea

Textul cererii are trei idei:
1. Editarea unei propuneri / bug actualizeaza pachetul de pe serverul de propuneri si bug-uri.
2. Un element deja cuprins intr-un `.bsu` aplicat nu mai poate fi editat.
3. La incercare, aplicatia avertizeaza ca elementul a fost deja aplicat si propune crearea unui element nou, cu textul preluat si numele (titlul) existent, salvat cu numar nou.

**Decizie 08.12.2026 (autorul): punctul 1 se elimina**, pentru ca editarea deja reimprospateaza pachetul de pe server. Verificat in cod: `MariaProposalService.UpdateContentAsync` si `BugReportService.UpdateContentAsync` se termina in `Changed(id)` (`GuardedProposals` / `GuardedBugReports`), care apeleaza `IPackageSyncHook.OnChangedAsync`; acesta pune in coada `Put` cu pachetul reconstruit, iar pachetul de pe server il inlocuieste pe cel vechi (nume `<instalare>_PROP-xxxx.zip`). Raman punctele 2 si 3.

## 2. Ce inseamna "aplicat" in cod

Nu exista o stare "aplicat pe server". Elementul ajunge la dezvoltator prin pachet, iar dezvoltatorul il marcheaza:
- propunere: stare **Implementata** + `implemented_version` (versiunea care o contine);
- bug: stare **Rezolvat** + `resolved_version` (migrarea 87).
In aceste stari `RemoveFromServer` este adevarat: pachetul se sterge de pe server (`ProposalPackages`, `BugReportPackages`), iar un `.bsu` cu acea versiune aduce lucrarea pe instalari. Aceasta este propunerea de definitie: **element aplicat = Implementata / Rezolvat**. (Alternativa mai stricta, "versiunea instalata >= versiunea implementarii", cere ca instalarea sa stie ce versiune a primit elementul; la clientul care a creat elementul starea ramane cea de acolo pana o schimba un administrator, deci nu aduce nimic in plus acum.)

Azi: editarea continutului (titlu, descriere, motivare, imagini adaugate) este permisa in orice stare, doar cu dreptul `setari-propuneri.edit` / bug (dezvoltator sau administrator); un element implementat se poate edita, dar modificarea nu mai ajunge nicaieri (pachetul este sters de pe server si `OnChangedAsync` pune `Delete`). Aceasta este problema reala: text corectat pe un element care nu mai circula.

## 3. Comportamentul propus

- **Element aplicat (Implementata / Rezolvat):** butonul de editare a continutului nu mai modifica elementul. In locul lui apare un avertisment: "Propunerea PROP-0042 a fost deja implementata (versiunea 0.6.40) si nu mai poate fi modificata. Poti crea o propunere noua cu acest text." cu butoanele "Creeaza propunere noua" si "Renunta". Aceeasi forma pentru bug ("Bugul BUG-0031 a fost deja rezolvat ...").
- **Creeaza propunere noua:** se deschide formularul cu titlul existent si descrierea / motivarea / imaginile elementului vechi preluate (cele adaugate acum sunt noi), pentru editare; la salvare se creeaza un element nou cu **numar nou** (`PROP-xxxx` / `BUG-xxxx` urmator), stare Noua, autor = cel care salveaza, versiunea aplicatiei curente, zona = cea veche (sau cea curenta). Se face prin `ProposalService.CreateAsync` / `BugReportService.CreateAsync` existente (se urca singur pe server prin hook-ul normal). Elementul vechi ramane neschimbat.
- **Legatura intre ele:** nota automata pe elementul nou: "Preluat din PROP-0042 (implementata in 0.6.40)"; optional si o nota pe cel vechi: "Reluata ca PROP-0057". Utila la citire; fara coloane noi (doar note, care exista).
- **Alte stari:** Noua, In analiza, Acceptata, Planificata, Amanata, Respinsa / Nou, In analiza, Respins raman editabile ca azi (pachetul se reimprospateaza). Respinsa si Amanata raman pe server, deci editarea lor are efect.
- **Regula se aplica si in serviciu, nu doar in interfata:** `UpdateContentAsync` refuza (`ProposalException` / `BugReportException`) un element aplicat cu mesajul de mai sus; altfel un apel direct l-ar putea modifica.

## 4. Interactiuni de verificat

- **Stare schimbata concurent:** utilizatorul incepe editarea cat timp un dezvoltator marcheaza elementul Implementata; la salvare serviciul refuza, interfata arata avertismentul si pastreaza textul scris pentru "Creeaza propunere noua" (nu se pierde).
- **Revenire din Implementata:** daca un administrator readuce elementul in alta stare (azi se poate), el redevine editabil si pachetul este urcat din nou de hook-ul normal (nu e nevoie de logica noua).
- **Imagini:** la elementul nou se copiaza si imaginile existente (limita `MaxImages`); la depasire se spune cate au fost preluate.
- **Jurnal:** actiune distincta "Propunere reluata dintr-una implementata" / "Bug reluat dintr-unul rezolvat" (cu numerele ambelor), plus refuzul de editare nu se jurnalizeaza (nu modifica date).
- **Pachetul de pe server al celui nou** poarta numele noului numar, deci nu se suprapune cu cel vechi (care a fost sters la implementare).

## 5. Ce implica implementarea

- Module `Proposals` si `BugReports`: verificarea starii in `UpdateContentAsync` (+ exceptie cu mesaj), metoda de reluare (`ReopenAsync` = citeste elementul vechi, creeaza unul nou cu titlul si textul dat, adauga nota de legatura, jurnal), reguli in `ProposalRules` / `BugReportRules` (`IsApplied(state)`).
- Interfata: `ProposalsPanel` si `BugReportsPanel` (butonul de editare de pe element aplicat deschide avertismentul), fereastra de avertisment cu "Creeaza ... noua" care deschide formularul de editare/creare cu textul preluat (mecanism de ciorna existent la `ProposalDialog`).
- Teste: refuz in serviciu pe stare aplicata, reluare cu numar nou si titlu preluat, nota de legatura, imagini copiate, editare normala neschimbata; MariaDB + componente; verificare in browser. Versiuni de modul (Proposals minor, BugReports minor), jurnal, `Teste utilizator/`, lista de help (ferestre schimbate).
- Efort: o etapa.

## 6. De hotarat

1. Definitia "aplicat": Implementata / Rezolvat (recomandat) sau si "Respinsa" (nu: respinsa ramane pe server si poate fi corectata)?
2. Elementul nou preia toate imaginile vechi sau doar textul?
3. Zona elementului nou: cea veche sau pagina curenta?
4. Nota pe elementul vechi ("Reluata ca ...") da / nu?
