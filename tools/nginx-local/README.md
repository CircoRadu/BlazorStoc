# nginx local cu certificat propriu in fata BlazorStoc

Scop: aplicatia ramane pe portul ei (5087, HTTP) iar nginx pune HTTPS in fata ei (443) cu un certificat dintr-o autoritate locala. Adresa ANAF devine
`https://gestiune.esp-solutions.ro/anaf/autentificare/raspuns`. Nu trebuie deschis niciun port in router (acces doar din reteaua interna).
Mai tarziu se poate trece pe un certificat de la o autoritate publica schimband doar cele doua linii `ssl_certificate*` din `nginx.conf`.

## Faze

- **Faza 1 (evaluare, branch NGINX_test):** nginx de pe serverul live (192.168.100.126) serveste o copie de DEZVOLTARE a aplicatiei de pe alt PC (de exemplu
  192.168.100.20). Aplicatia live nu se atinge: nu se opreste, nu se reconfigureaza, nu i se schimba firewall-ul. Se genereaza cu `-AppHost 192.168.100.20 -AppPort <port>`.
- **Faza 2 (dupa confirmare):** aceeasi configuratie cu `-AppHost 127.0.0.1 -AppPort 5087` (aplicatia live), plus setarea "HTTPS prin proxy" in aplicatia live.

### Faza 1: ce trebuie pe PC-ul cu aplicatia de dezvoltare
1. Aplicatia ruleaza si asculta pe reteaua locala (nu doar 127.0.0.1), de exemplu `ASPNETCORE_URLS=http://0.0.0.0:<port>`.
2. Firewall-ul PC-ului permite portul numai de la server: `New-NetFirewallRule -DisplayName "BlazorStoc dev pentru nginx" -Direction Inbound -Protocol TCP -LocalPort <port> -RemoteAddress 192.168.100.126 -Action Allow`.
3. In aplicatia de dezvoltare: Setari -> Baza de date -> Conexiune -> "HTTPS prin proxy" pornit, cu `192.168.100.126` in lista proxy-urilor de incredere (altfel adresa clientilor si schema HTTPS nu ajung corect).
4. Din serverul live, portul PC-ului trebuie sa raspunda: `Test-NetConnection 192.168.100.20 -Port <port>`.

## 1. Pe un PC de dezvoltare sau pe server: se genereaza materialul

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\make-local-cert.ps1 -Name gestiune.esp-solutions.ro -Ip 192.168.100.126
```

Rezultat in `out\` (folder ignorat de git):
- `out\ca\` autoritatea locala (`rootCA.pfx` + `ca-password.txt`): PASTRATA PRIVAT, nu pe serverul web. Se reutilizeaza la rulari ulterioare, deci
  la reinnoirea certificatului serverului (aceeasi comanda, la cel mult ~2 ani) PC-urile nu au nevoie de un nou certificat radacina.
- `out\nginx\conf\` `nginx.conf`, `gestiune\server.pem`, `gestiune\server.key`
- `out\nginx\html\gestiune\` pagina de pe portul 80, `rootCA.cer`, `install-gestiune-esp-solutions-ro.cmd`

## 2. Pe server: nginx

1. Descarca nginx pentru Windows (zip stabil, de pe nginx.org) si dezarhiveaza in `C:\nginx`.
2. Copiaza `out\nginx\conf\*` in `C:\nginx\conf\` (suprascrie `nginx.conf`) si `out\nginx\html\gestiune\` in `C:\nginx\html\gestiune\`.
3. Testeaza si porneste: `cd C:\nginx` apoi `.\nginx.exe -t` si `.\nginx.exe`.
4. Ca serviciu Windows (porneste la repornirea serverului): cu NSSM `nssm install nginx C:\nginx\nginx.exe` (director de lucru `C:\nginx`), apoi `nssm start nginx`.
5. Firewall (PowerShell ca administrator):
   ```powershell
   New-NetFirewallRule -DisplayName "nginx HTTPS 443" -Direction Inbound -Protocol TCP -LocalPort 443 -Action Allow
   New-NetFirewallRule -DisplayName "nginx HTTP 80 (pagina certificat)" -Direction Inbound -Protocol TCP -LocalPort 80 -Action Allow
   ```
6. Verifica porturile inainte: `tools\check-port.ps1 -Port 443,80` (443 si 80 erau libere pe server la 09.12.2026).

## 3. In aplicatie

Setari -> Baza de date -> Conexiune -> "HTTPS prin proxy": comutator Pornit si, in lista proxy-urilor de incredere, `127.0.0.1` (nginx e pe aceeasi masina).
Apoi Setari -> ANAF -> E-Factura: adresa de raspuns `https://gestiune.esp-solutions.ro/anaf/autentificare/raspuns` (aceeasi adresa se inregistreaza la ANAF).
Daca vrei ca nimeni sa nu ocoleasca HTTPS, in firewall nu mai permite 5087 din retea (nginx ajunge la aplicatie pe 127.0.0.1).

## 4. Pe fiecare PC client

Intra pe `http://192.168.100.126/` (pagina de pe portul 80): verifica daca browserul are incredere in certificat; daca nu, ofera `install-gestiune-esp-solutions-ro.cmd`
(un singur fisier: instaleaza certificatul radacina in magazinul Windows si adauga linia `192.168.100.126 gestiune.esp-solutions.ro` in `hosts`;
cere confirmarea de administrator). Dupa instalare: browserul se inchide si se redeschide, apoi `https://gestiune.esp-solutions.ro/`.
Firefox are magazin propriu: import manual al lui `rootCA.cer` (pasii sunt pe pagina de pe portul 80).

## Note

- Din afara retelei adresa nu duce nicaieri: numele nu exista in DNS-ul public (si, chiar adaugat, 192.168.100.126 nu e rutabil din internet).
- ANAF nu se conecteaza la server: browserul celui care se autentifica este redirectionat la adresa de raspuns, deci adresa trebuie sa se deschida de pe acel PC.
- Nu a fost testat pe un server real: `nginx.conf` si `install-*.cmd` nu au fost rulate (nginx lipsea pe masina de dezvoltare); certificatul si cheia au fost verificate cu OpenSSL
  (lant valid pana la autoritate, cheia corespunde certificatului, SAN pe nume si IP).
