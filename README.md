# NetTrawler

*Discover what's on your network.* Ett fristående Windows-verktyg från Rossolution.

**[Ladda ned senaste versionen](https://github.com/StefanNaven/NetTrawler/releases)** · [Byggstatus](https://github.com/StefanNaven/NetTrawler/actions/workflows/release.yml)

Starta `dist\NetTrawler.exe`. Välj nätverkskort, kontrollera IP-intervallet och klicka på **Skanna nätverket**. Programmet startar ingen skanning automatiskt. Ingen installation eller administratörsbehörighet behövs. Kräver 64-bitars Windows med .NET Framework 4.8.

## Funktioner

- IP-adress, värdnamn via DNS, gatewayens DNS, mDNS eller NetBIOS, lokal MAC-adress, svarstid för ICMP och öppna TCP-portar.
- Markering av den egna datorn och gateway enligt Windows nätverksinställningar.
- CIDR (`192.168.1.0/24`), intervall (`192.168.1.10-192.168.1.50`) eller en enskild IPv4-adress. Högst 4 096 adresser. För /0–/30 utesluts nät- och broadcastadressen; /31 och /32 behålls i sin helhet.
- Profiler för vanliga tjänster, webb och Windows. Egna portar som `22,80,443,8000-8010`, högst 256 portar. Timeout 100–3 000 ms per nätverksförsök.
- Löpande resultat, avbrott, kolumnsortering och sökning efter IP, namn, MAC, roll, status eller tjänst. **Endast upptäckta** döljer adresser utan aktivt svar eller lokal ARP-post.
- CSV med samtliga färdigkontrollerade adresser oavsett filter, UTF-8 med BOM och semikolon för svensk Excel. Pågående och avbrutna skanningar märks **Delresultat**. Text som kan tolkas som en kalkylbladsformel får ett inledande apostroftecken.
- Ljust och mörkt tema. Temavalet sparas i `%LOCALAPPDATA%\Rossolution\NetTrawler\theme.txt`. Skanningsresultat sparas på disk när du väljer **Spara skanning** eller exporterar CSV.

## Namn, snabbåtgärder och historik

Dubbelklicka på en enhet eller välj **Namn och anteckning…** i högerklicksmenyn. Det egna namnet visas i tabellen; DNS-namnet finns kvar i detaljraden och verktygstipset. Sökningen omfattar även egna namn och anteckningar. Töm båda fälten för att ta bort märkningen. CSV innehåller egna namn och anteckningar.

Märkningar sparas automatiskt i `%LOCALAPPDATA%\Rossolution\NetTrawler\devices.xml`. När MAC finns följer märkningen MAC-adressen även om IP ändras. Utan MAC knyts den till IP och nätverk. En sådan IP-märkning överförs inte automatiskt om en MAC senare hittas, för att undvika att fel enhet får namnet. MAC-adresser kan ändras eller återanvändas; märkningen är ingen verifierad enhetsidentitet. En oläsbar anteckningsfil skrivs inte över.

Högerklicksmenyn kan kopiera IP, MAC eller en hel rad, öppna webbgränssnitt på upptäckta vanliga webbportar samt starta RDP, SSH eller kontinuerlig ping. Åtgärderna startas först när du väljer dem. SSH kräver att OpenSSH-klienten är installerad. Stäng pingfönstret eller tryck Ctrl+C för att avsluta.

**Spara skanning** skapar en `.netscan`-fil med resultat, tidpunkt, mål, kontrollerade portar, timeout och markering för delresultat. **Öppna skanning** återläser resultat utan att skanna nätverket. Egna namn och anteckningar förvaras separat i den lokala anteckningsfilen; de följer med vid CSV-export men ingår inte i `.netscan`. Spara båda filerna om du vill flytta historik och märkningar till en annan dator.

**Jämför…** väljer en tidigare sparad skanning att jämföra med det aktuella resultatet. Rapporten jämför per IP-adress och visar nya svar, uteblivna svar, ändrad MAC eller DNS samt ändrade öppna portar. Om en adress inte kontrollerades i båda skanningarna markeras den som ej jämförbar. Portar jämförs endast när de valts i båda skanningarna och enheten svarar i båda. Inget svar innebär inte säkert att enheten är borta, och en port utan bekräftad anslutning behöver inte vara stängd. Delresultat och respektive timeout visas i rapporten.

Nätverkskontexten består av den valda adapterns IPv4-nät och gateway; utan adapter används manuell kontext. Jämförelse mellan olika kontexter avvisas. Samma privata adresser kan förekomma i helt olika nätverk, så välj skanningar från samma faktiska nätverk. En enhet som bytt IP kan visas som ändringar på två adresser; jämförelsen följer inte enheten mellan adresser.

## Hur resultat ska tolkas

**Svarar** innebär att ICMP besvarats, en TCP-anslutning lyckats eller en TCP-anslutning uttryckligen avvisats. **Inget svar** betyder att inget av försöken gav ett bekräftat svar inom timeout; det bevisar inte att adressen är ledig. Öka timeout vid långsamma nätverk. TCP kontrolleras även om ping inte besvaras.

MAC hämtas från Windows lokala IPv4 ARP-cache efter anslutningsförsöken eller från den egna nätverksadaptern. MAC är normalt inte tillgänglig genom routrar. En befintlig ARP-post kan vara gammal: utan aktivt svar visas **ARP (ej bekräftad)**. Vid överlappande nät via flera adaptrar väljer Windows routingtabell väg; nätverksvalet fyller i målintervallet men binder inte anslutningarna till en adapter.

**Slå upp värdnamn** provar först Windows namnuppslagning via DNS, med högst 1,5 sekunders väntetid. Om den inte ger ett namn provas gatewayens DNS (UDP 53), mDNS (UDP 5353) och NetBIOS node status (UDP 137) parallellt på direktanslutna IPv4-nät, med högst 1,2 sekunders väntetid. mDNS-frågor skickas på rätt lokal adapter och ber om enhetens namn för den aktuella IP-adressen. Den egna datorns namn läses direkt från Windows. Detaljraden, verktygstipset och CSV visar namnkälla eller förklaring när namn saknas. Funktionen kan stängas av med kryssrutan.

Ett hemnät kan sakna omvända DNS-poster, och vissa enheter svarar inte på någon lokal namnfråga. Namn kan därför inte garanteras. De är inte verifierad enhetsidentitet och behöver inte motsvara visningsnamnen i routern eller andra appar. Egna namn och anteckningar fungerar även när nätverksnamn saknas.

Tjänstenamn är förslag utifrån portnummer, exempelvis 443 → HTTPS. Programmet verifierar inte protokoll eller programversioner. Det finns ingen generell UDP-portskanning, IPv6-skanning, operativsystemsidentifiering eller tillverkardatabas.

Protokollreferenser: [mDNS, RFC 6762](https://www.rfc-editor.org/rfc/rfc6762.html) och [NetBIOS node status, RFC 1002](https://www.rfc-editor.org/rfc/rfc1002.html).

Högst 32 adresser behandlas samtidigt, med högst fyra samtidiga TCP-försök per adress. Vid avbrott behålls färdigkontrollerade adresser; en adress som fortfarande undersöktes kan behöva skannas igen. Bara de valda portarna kontrolleras. Skanna nätverk du äger eller har tillåtelse att inventera.

## Bygga och testa

Från projektets rot:

```powershell
.\build.ps1
.\test.ps1
.\test.ps1 -Gui
```

Byggskriptet använder Windows .NET Framework-kompilator och externa paket behövs inte. Om programmet körs kan en separat fil byggas med `-OutputName NetTrawler-new.exe`.

Testerna kontrollerar IP-/portvalidering, en verklig öppen och stängd TCP-port på loopback, skanningsflödet, avbrott, inläsning av ARP-tabellen och CSV. Gränssnittet testas också med en riktig loopback-skanning, sökfilter, återställda knappar och avbrott under skanning. Historiktesterna kontrollerar filåterläsning, atomisk ersättning, portjämförelser, okontrollerade adresser, XML-validering och märkningar efter omstart. Testerna använder isolerade temporära inställningar och ansluter bara till loopback, inte till andra enheter. `-Gui` sparar dessutom bilder för båda teman, minsta fönsterstorlek och de nya dialogerna under `test-output`; enheterna i bilderna är exempeldata.

## Releaser

`./package.ps1` bygger, testar och skapar `release/NetTrawler-windows-x64.zip`, `NetTrawler.exe` och `SHA256SUMS.txt`. ZIP-filen innehåller programmet och `LAS-MIG.txt`. Programmet är inte digitalt signerat.

GitHub Actions **Build and release** kör tester vid push till `main` och pull requests. En `v*`-tagg, till exempel `v0.1.1`, bygger och publicerar en release. Flödet kan också startas manuellt under **Actions → Build and release → Run workflow**: ange version, välj **publish** och välj om det ska vara en förhandsversion. Versioner med `0.` blir förhandsversioner vid taggning.

En release kan även startas via en commit på `main` vars första rad är exakt `Release v0.1.1` (anpassa versionen). Versionen måste matcha filen `VERSION`; övriga commits kör bara byggning och tester. Detta alternativ fungerar även när koden hanteras genom GitHubs API. Versioner med `0.` markeras som förhandsversioner även med detta alternativ.

Publiceringen skapar först ett utkast, laddar upp ZIP, EXE och kontrollsummor och verifierar varje uppladdad fils SHA-256 innan utkastet blir publikt. Befintliga publika versioner skrivs inte över. Inga extra tokens eller hemligheter behöver konfigureras; flödet använder GitHubs inbyggda token. `./test-release.ps1` testar publiceringsfel med en simulerad GitHub-CLI utan att publicera något.

