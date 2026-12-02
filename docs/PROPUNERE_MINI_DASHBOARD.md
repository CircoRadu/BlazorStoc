# PROP-0056 - Mini dashboard pe intrarile principale cu copii (analiza si propunere)

Cerinta (radu, Administrator, 02.12.2026): cand din meniul principal se alege o intrare care are copii, se deschide o pagina tip dashboard cu tile-uri pentru operatiile disponibile ca si copii; titlul foii este al parintelui; vizibilitatea si formatarea respecta setarile utilizatorului si dreptul de acces setat de administrator.

## Situatia de azi

- Intrarile cu copii (Produse, Inventar, Pontaj, Administrare, Setari) sunt `CollapsibleSection` in `MainLayout.razor`: click pe antet doar deschide/inchide lista; nu exista pagina a parintelui.
- Copiii sunt scrisi de mana in `MainLayout.razor` (cu `AuthorizeView` pe permisiune si `Modules.IsAvailable`), iar `MenuCatalog.Entries` are aceleasi intrari cu `Group`, `Title`, `Href`, `Icon`, `Permission`, `ModuleId`. Pontaj nu este in catalog (copii fara iconita).
- Tile-urile dashboard-ului principal (`Dashboard.razor`, `DashboardLayout`) se randeaza deja cu regulile de acces si de modul (`AuthorizeView` pe permisiune, `ModuleId`, AdminOnly) si cu formatarea din setarile utilizatorului (palete, dimensiuni).

## Propunere

1. **Pagina de sectiune** `/sectiune/{grup}` (ex. `/sectiune/produse`), componenta `SectionDashboard.razor`: titlu = numele parintelui, eyebrow "SPATIU DE LUCRU", sub el aceleasi tile-uri (`dash-tile`) ca pe Dashboard, cate unul pentru fiecare copil.
2. **Sursa copiilor**: `MenuCatalog.Entries` filtrate pe `Group` si `Kind == Menu` (actiunile de tip "Adauga ..." nu sunt copii in meniu; pot aparea intr-o a doua zona "Actiuni rapide" doar daca utilizatorul le are in dashboard-ul lui - de decis, implicit nu). Pontaj si Setari se completeaza in catalog ca sa existe o singura lista, iar `MainLayout` ramane cum este.
3. **Reguli de vizibilitate**: refolosim exact verificarile tile-urilor din `Dashboard.razor` (permisiune, `Modules.IsAvailable`, test view dezvoltator, AdminOnly). Un parinte fara niciun copil vizibil nu apare in meniu (ca acum); cu un singur copil vizibil se merge direct la el (fara pagina cu un tile).
4. **Formatare**: aceeasi clasa de grila si aceleasi setari de utilizator ca Dashboard (dimensiune tile, palete); fara personalizare separata pe sectiune in prima versiune.
5. **Meniu**: antetul parintelui devine link catre pagina sectiunii, iar sageata/chevronul din dreapta ramane butonul de deschidere/inchidere a listei (doua tinte distincte: textul deschide pagina, sageata deschide lista). Pe sectiunea activa parintele ramane evidentiat; breadcrumb "Meniu principal > Produse".
6. **Produse** are un meniu special (categorii) activ pe `/produse`; pagina `/sectiune/produse` listeaza Stoc, Preluare factura, Iesire multipla, Export consum, Bon de consum, fara a afecta meniul de categorii.
7. **Teste**: verificare ca fiecare grup din catalog cu mai mult de un copil are pagina, ca un utilizator fara permisiune nu vede tile-ul, ca modulul oprit nu apare; ajutor `sectiune-dashboard.help`; versiune de modul pentru Core/Layout nu e necesara (nu e modul), doar changelog.

## Decizii de luat

- Parintele cu un singur copil vizibil: salt direct (recomandat) sau pagina cu un tile?
- Actiunile rapide ("Adauga produs" etc.) pe pagina sectiunii: nu (recomandat) / da.
- Antetul parintelui: text = link, sageata = deschide lista (recomandat) / tot antetul = link.
