# NetTrawler 0.1.1

## Förbättrad namnupptäckt

- DNS kompletteras med frågor till gatewayens DNS, mDNS och NetBIOS på lokala nät.
- Den egna datorns namn hämtas direkt utan krav på omvänd DNS.
- Detaljraden och CSV visar namnets källa eller varför namn saknas.
- Äldre .netscan-filer kan fortfarande öppnas.
- Namnfrågor har begränsad väntetid och avbryts med skanningen.

Vissa enheter saknar namn eller blockerar namnfrågor. Namn är uppgifter från nätverket, inte verifierad enhetsidentitet. Testerna använder konstruerade protokollsvar och loopback; fler namn i ett visst nät kan inte garanteras.

## Ursprungliga funktioner

Första förhandsversionen av Rossolutions fristående IP-skanner för Windows.

- IPv4-intervall och CIDR, värdnamn, lokal MAC, ping och öppna TCP-portar.
- Portprofiler, löpande resultat, sökning, sortering och avbrott.
- Egna namn och anteckningar som sparas lokalt.
- Högerklicksmeny med kopiering, webbgränssnitt, RDP, SSH och ping.
- Sparade skanningar med jämförelse per IP och gemensamt kontrollerade portar.
- CSV-export samt ljust och mörkt tema.

Ladda ned ZIP-filen, packa upp och starta NetTrawler.exe.
Kräver Windows 10/11 x64 med .NET Framework 4.8. Programmet är inte digitalt signerat.

MAC är normalt bara tillgänglig lokalt. Tjänstenamn bygger på portnummer.
Testerna ansluter bara till loopback, inte till andra enheter.
