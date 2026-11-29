# Pontaj (/pontaj)

Fluxul: operatorul de pontaj completeaza pontajul lunar dupa foile primite de la angajati, tine evidenta zilelor de recuperat si a celor lucrate in plus si scoate foile de pontaj (imprimare sau PDF). Meniul "Pontaj" are ca fisiere copii: Pontaj lunar, Solduri (De recuperat, Lucrat in plus, Sold pe angajat), Foi de pontaj, Nomenclator (Angajati, Tipuri de zile, Zile nelucratoare). Modulul este vizibil doar utilizatorilor cu permisiunea "Pontaj" (administratorul o are implicit).

## Modificari de testat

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
