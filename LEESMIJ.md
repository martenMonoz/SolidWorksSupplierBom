# SOLIDWORKS 2024: stuklijst per leverancier

Versie 0.11.0 — C#-broncode voor een SOLIDWORKS 2024-add-in op Windows x64, met Top-level only, Parts only en Indented, instelbare kolommen, automatisch invullen van leverancier en artikelnummer vanuit de bestandsnaam, Monoz Task Pane-icoon, Google Sheets-export, prijzen van onderdelen uit webshops of een eigen prijslijst, en een Task Pane-tab met vergelijkingen (Equations).

**Snel installeren:** pak de ZIP uit en dubbelklik op **INSTALLEREN.cmd**. Dat bouwt, test, installeert en zet automatisch laden aan. Zie **SNELSTART-2024.md**. De handmatige route hieronder blijft beschikbaar.

**Status:** het project is hier niet gecompileerd of in SOLIDWORKS uitgevoerd. Deze omgeving heeft geen Windows, SOLIDWORKS, MSBuild of .NET-compiler. De projectbestanden en bronverwijzingen zijn lokaal gecontroleerd. De meegeleverde C#-tests en de integratieproef hieronder moeten op Windows worden uitgevoerd. Er zit daarom nog geen geteste installatie-DLL in dit pakket.

## Wat de add-in doet

- Een venster openen vanuit **Tools > Stuklijst per leverancier > Stuklijst openen**.
- De stuklijst als tab aan de rechterkant tonen via **Tools > Stuklijst per leverancier > Taakvenster tonen**, of via het nieuwe pictogram in de Task Pane.
- De actieve configuratie van de actieve samenstelling uitlezen.
- Artikelen tonen en filteren op leverancier.
- Gelijke bestanden met dezelfde configuratie optellen; bij Indented gebeurt dit binnen dezelfde bovenliggende tak. Verschillende bestanden blijven aparte regels, ook bij een gelijk artikelnummer.
- De gekozen leverancier of alle leveranciers exporteren naar een **nieuw** Google Sheets-bestand.
- Een overzichtstab en een tabblad per leverancier maken, met kopregels, filters en vaste kopregels.
- Onderdelen zonder leverancier tonen onder **(Geen leverancier ingevuld)**.
- Artikelcodes, waaronder voorloopnullen, en positienummers als tekst schrijven. Aantallen en structuurniveaus zijn getallen.

De kolommen zijn: leverancier, artikelnummer, omschrijving, configuratie, aantal, materiaal en bestandsnaam. Indented voegt een vaste positiekolom toe aan het venster; de export voegt positie, bovenliggende positie en niveau toe. Volledige lokale CAD-paden worden niet in de Google-export opgenomen.

## Task Pane gebruiken

Bij het laden van de add-in verschijnt rechts in de SOLIDWORKS Task Pane een tab met een stuklijst-pictogram (oranje vrachtwagentje) en de tooltip **Stuklijst per leverancier**. Open deze tab of gebruik **Tools > Stuklijst per leverancier > Taakvenster tonen**.

Bij het activeren van de tab wordt de actieve samenstelling uitgelezen. Zonder actieve samenstelling verschijnt een aanwijzing om er één te openen. Klik na wijzigingen aan het model op **Vernieuwen**.

Het compacte paneel heeft een leveranciersfilter, instellingen, aantallen en Google Sheets-export. Sleep de Task Pane breder of gebruik de horizontale schuifbalk om de extra kolommen te zien.

### BOM-type kiezen

Kies **BOM-type** direct onder het leveranciersfilter. De keuze wordt opgeslagen en de actieve samenstelling wordt opnieuw uitgelezen. Dezelfde keuze staat bij **Instellingen > Bronvelden en Google**.

| BOM-type | Gedrag |
| --- | --- |
| Top-level only | Alleen direct geplaatste onderdelen en subassemblies. De inhoud van een subassembly wordt niet uitgelezen. |
| Parts only — standaard | Alle onderdelen op alle niveaus worden verzameld en per bestand/configuratie opgeteld. Subassemblies worden altijd doorzocht, ook wanneer ze zelf een leverancier hebben; de subassembly zelf verschijnt niet als artikel. |
| Indented | Subassemblies met daaronder hun onderdelen, ingesprongen en met posities zoals 1, 1.1 en 1.1.1. Gelijke componenten worden binnen dezelfde bovenliggende tak samengevoegd. Hetzelfde onderdeel onder verschillende takken blijft op aparte regels staan. |

Voor alle onderdelen van één leverancier: kies **Parts only** en selecteer daarna die leverancier. Er wordt gefilterd nadat de volledige benodigde structuur is doorzocht. De leverancier op een subassembly begrenst het zoeken niet en wordt niet geërfd door onderdelen zonder eigen leverancier.

Bij Indented blijven de bovenliggende assemblies van geselecteerde onderdelen zichtbaar als grijze structuurregels, met een leeg aantal. Deze contextregels worden niet geëxporteerd. De positie verwijst naar de volledige stuklijst en blijft gelijk tijdens leveranciersfiltering. Op een leverancierstab in Google Sheets kan de bovenliggende positie naar een regel van een andere leverancier verwijzen.

**Aantal is altijd het totaal in de hoofdsamenstelling**, ook bij Indented. Twee identieke subassemblies met elk drie bouten geven een assemblyregel met aantal 2 en een onderliggende boutregel met aantal 6. Tel assemblyregels en onderdeelregels niet bij elkaar op. Het Google-overzicht telt in Indented alleen onderdeelinstanties op; het aantal regels kan ook assemblyregels bevatten.

Bij een update vanaf 0.3 of ouder vervalt de oude inkoopmodus. De standaard wordt **Parts only**, zodat onderdelen binnen een subassembly met leverancier worden meegenomen. Je bestaande veldnamen, kolomkeuze en Google-aanmelding blijven behouden.

### Velden en kolommen aanpassen

Open **Instellingen** vanuit de Task Pane of het losse venster:

- **Bronvelden en Google**: stel bij Leverancier, Artikelnummer, Omschrijving en Materiaal de namen van je SOLIDWORKS Custom Properties in. Meerdere alternatieven scheid je met een puntkomma, bijvoorbeeld `Omschrijving;Description`. Configuratiespecifieke eigenschappen krijgen voorrang op algemene eigenschappen. Aantal wordt berekend; Bestand en Configuratie komen uit de samenstelling.
- **Getoonde kolommen**: vink kolommen aan of uit. Selecteer een kolom en klik **Omhoog** of **Omlaag** voor de volgorde. Minimaal één kolom moet zichtbaar blijven.

Klik **Opslaan** en vervolgens **Vernieuwen**. De kolomkeuze blijft bewaard en geldt voor de Task Pane en het losse venster; een al geopend tweede venster neemt de keuze over bij vernieuwen. Google Sheets behoudt alle bestaande exportvelden. Nieuwe vrije Custom Property-kolommen worden in deze versie niet ondersteund.

De Task Pane-tab gebruikt een icoon in SOLIDWORKS-stijl: een stuklijst met blauwe kopregel en een oranje vrachtwagen. De zes 24-bit BMP-formaten zitten in de DLL; puur wit is doorzichtig. Opnieuw tekenen kan met `tools/Draw-TaskPaneIcons.py`. De icooncache heeft een nieuwe naam zodat bestaande installaties het bijgewerkte icoon laden.

Via **Stuklijst openen** gebruik je de weergave in een los venster. Beide weergaven gebruiken dezelfde instellingen. Instellingen die je in de andere weergave hebt gewijzigd worden bij het vernieuwen opnieuw ingelezen. Er wordt één export tegelijk uitgevoerd; een export uit de tweede weergave wacht totdat de eerste klaar is.

De zes pictogramformaten zitten in de DLL. Bij het laden worden ze uitgepakt onder **%LOCALAPPDATA%\SolidWorksSupplierBom\taskpane-icons-v0.6.2**.

## 1. Bouwen op je SOLIDWORKS-pc

Benodigd:

- 64-bits Windows met SOLIDWORKS 2024 en de lokale API-interopbestanden uit diezelfde 2024-installatie.
- .NET Framework 4.8.
- Visual Studio 2022 of Visual Studio Build Tools met de workload voor .NET desktop-builds en het .NET Framework 4.8 targeting pack.
- Windows PowerShell 5.1, 64-bits.

Dit project is gericht op SOLIDWORKS 2024. De bouw- en installatiescripts controleren dat SolidWorks.Interop.sldworks.dll een API-assembly met hoofdversie 32 is. Ook rechtstreeks bouwen via Visual Studio voert die versiecontrole uit. Dit is een controle van de gekozen referentiebestanden; compilatie en werking in SOLIDWORKS 2024 moeten nog op je Windows-pc worden getest.

Pak de ZIP uit en dubbelklik op **START-BUILD.cmd** in de projectmap. De starter roept MSBuild rechtstreeks aan, bouwt de plugin en voert de 33 regressietests uit. Het venster blijft na afloop open. De volledige uitvoer wordt tijdens het draaien opgeslagen in **build-log.txt** en verschijnt na afloop in het venster.

De standaardstarter gebruikt geen PowerShell-scripts. Daardoor kan een blokkade op niet-ondertekende PowerShell-scripts het starten van de build niet meer tegenhouden.

Voor handmatig gebruik vanuit een al geopend PowerShell-venster:

~~~powershell
.\Build.ps1
.\Test.ps1
~~~

**START-BUILD.cmd** voert zowel de build als de regressietests uit. **Build.ps1** en **Test.ps1** blijven beschikbaar voor handmatig gebruik.

De standaardmap is **C:\Program Files\SOLIDWORKS Corp\SOLIDWORKS\api\redist**. Bij een andere installatiemap van SOLIDWORKS 2024:

Open een opdrachtprompt in de projectmap en gebruik:

~~~bat
START-BUILD.cmd "D:\SOLIDWORKS\api\redist"
~~~

De map moet deze drie bestanden bevatten:

- SolidWorks.Interop.sldworks.dll
- SolidWorks.Interop.swconst.dll
- SolidWorks.Interop.swpublished.dll

De build komt in **src\SupplierBom\bin\Release**. Er worden geen NuGet-pakketten gebruikt. De SOLIDWORKS-DLLs worden lokaal uit je installatie betrokken en zijn niet meegeleverd in de ZIP.

## 2. Installeren

Bij een update: pak het nieuwe pakket in een nieuwe map uit, bouw opnieuw met **START-BUILD.cmd**, sluit SOLIDWORKS en voer de installatie opnieuw uit. Gebruik de **Install.ps1** uit de nieuwe projectmap.

Sluit SOLIDWORKS. Open **64-bits Windows PowerShell als administrator** in de uitgepakte projectmap:

~~~powershell
Unblock-File -LiteralPath '.\Install.ps1'
Unblock-File -LiteralPath '.\tools\Assert-SolidWorks2024.ps1'
.\Install.ps1
~~~

Het script plaatst de DLLs in **C:\Program Files\SolidWorksSupplierBom** en registreert de add-in met de 64-bits RegAsm. De broncode is een ongetekend prototype; RegAsm kan daarbij een waarschuwing over /codebase en ondertekening geven.

Start SOLIDWORKS 2024, open **Tools > Add-Ins**, en vink **Stuklijst per leverancier** aan. Je kunt daar ook zelf automatisch laden bij opstarten kiezen.

De geïnstalleerde map moet op zijn plaats blijven staan. De uitgepakte broncode kun je bewaren voor wijzigingen.

Verwijderen, met SOLIDWORKS gesloten en een verhoogde PowerShell:

~~~powershell
Unblock-File -LiteralPath '.\Uninstall.ps1'
.\Uninstall.ps1
~~~

## 3. Leveranciersvelden instellen

Open het stuklijstvenster en klik op **Instellingen**.

| Gegeven | Standaard gezochte Custom Properties |
| --- | --- |
| Leverancier | Leverancier;Supplier;Vendor |
| Artikelnummer | Artikelnummer;PartNumber;Part Number |
| Omschrijving | Omschrijving;Description |
| Materiaal | Materiaal;Material |

De add-in probeert eerst alle opgegeven veldnamen in de gerefereerde configuratie. Daarna volgen dezelfde veldnamen bij de algemene documenteigenschappen. Lege waarden vallen door naar de volgende naam. Zonder artikelnummer wordt de bestandsnaam zonder extensie gebruikt.

Materiaal is in deze versie een Custom Property. Koppel die in SOLIDWORKS eventueel aan het toegewezen materiaal.

Kies een van de drie BOM-types zoals beschreven bij **BOM-type kiezen**. De leverancier wordt gelezen op het onderdeel of de assemblyregel zelf.

Onderdrukte componenten en **Exclude from BOM** worden overgeslagen, inclusief hun onderliggende tak. Envelope-componenten tellen alleen mee als je dat inschakelt. Verborgen maar geladen onderdelen tellen wel mee.

De telling betreft **componentinstanties in stuks**. Dit is een eigen leveranciersstuklijst op basis van de samenstellingsstructuur. Tekening-BOM-opmaak, Hide/Promote-instellingen van bestaande BOM-tabellen, alternatieve BOM-eenheden, laslijsten, plaatwerklengtes, PDM-gegevens en component-specifieke leveranciersoverrides worden niet verwerkt.

## Nieuw in 0.11.0

- **Prijzen in de stuklijst.** Twee nieuwe kolommen: **Stukprijs** en **Totaal** (stukprijs × aantal). Onder de lijst staat de **Totaalprijs** van de selectie, met het aantal artikelen zonder prijs. Bij Indented tellen alleen onderdelen mee, zodat een assembly en haar onderdelen niet dubbel tellen. Wijs een prijs aan voor de bron, de datum en de link.
- **Website per leverancier.** Bij **Instellingen > Leveranciers** heeft de lijst nu een kolom **Website voor prijzen**. Vul de webshop in, bijvoorbeeld `www.shop.nl`. De plugin zoekt daar op het artikelnummer (via de gangbare zoekadressen van Shopify, Lightspeed, Magento, WooCommerce en dergelijke), opent zo nodig het gevonden product en leest de prijs uit de standaard productgegevens van de pagina (schema.org, die webshops voor Google publiceren). Alleen een product waarvan het artikelnummer overeenkomt wordt gebruikt.
- Werkt zoeken op een site niet (bijvoorbeeld omdat de site zoekresultaten met JavaScript laadt), vul dan een zoek- of productlink in met `{artikelnummer}`, zoals `https://www.shop.nl/zoeken?q={artikelnummer}`. De reden staat in de tooltip van de prijs.
- **Eigen prijslijst.** Bij **Instellingen > Prijzen** kies je een CSV-bestand of plak je een link naar een als CSV gepubliceerde Google Sheet, met de kolommen `Leverancier;Artikelnummer;Prijs` (optioneel `Valuta` en `Link`). Een prijs uit de prijslijst gaat altijd voor de website.
- **Bijwerken bij opstarten.** Prijzen worden bewaard in `%LOCALAPPDATA%\SolidWorksSupplierBom\prices.json`. Bij het opstarten van SOLIDWORKS en bij het vernieuwen van de stuklijst worden ontbrekende en verouderde prijzen (standaard ouder dan 7 dagen) op de achtergrond opgehaald; SOLIDWORKS en de stuklijst wachten daar nooit op. **Prijzen bijwerken** haalt alle prijzen van de stuklijst direct opnieuw op. De plugin vraagt hooguit één pagina per seconde per website.
- De Google Sheets-export krijgt kolommen Stukprijs, Totaal, Valuta en Prijsbron, en een totaalprijs per leverancier in het overzicht, zodra er prijzen bekend zijn. Kopiëren neemt de prijskolommen mee.
- Uitzetten of de geldigheid aanpassen: **Instellingen > Prijzen**. De prijzen zijn zoals de website ze toont (meestal inclusief btw, zonder jouw inkoopkorting).

## Nieuw in 0.10.1

- **Nieuwe variabele toevoegen werkt nu ook met een = vooraan**, zoals `=("length"/2)-50`: de = wordt weggelaten. Namen tussen aanhalingstekens krijgen de schrijfwijze van de bestaande variabele (`"length"` wordt `"Length"`).
- Lukt toevoegen of wijzigen niet, dan toont het paneel de volledige vergelijking die naar SOLIDWORKS ging, en welke namen onbekend zijn.

## Nieuw in 0.10.0

- **Tab Vergelijkingen in de Task Pane.** Een tweede tab (blad met oranje Σ, tooltip **Vergelijkingen (Equations)**) toont de globale variabelen en vergelijkingen van het actieve part of de actieve assembly: naam, uitdrukking, berekende waarde, opmerking en soort (Globaal, Maat of Overig). Ook via **Tools > Stuklijst per leverancier > Vergelijkingen tonen**.
- **Bewerken:** klik een regel aan, pas onder de lijst de uitdrukking of opmerking aan en klik **Toepassen** (of Enter). SOLIDWORKS herbouwt daarna zelf. **Nieuwe variabele** voegt een globale variabele toe voor alle configuraties; **Verwijderen** en het rechtermuisknopmenu (onderdrukken/activeren, kopiëren) werken op de geselecteerde regel. Sla het document op om wijzigingen te bewaren.
- **Alleen globale variabelen** verbergt de maat- en andere vergelijkingen. De lijst ververst bij het wisselen van document en bij het openen van de tab; klik anders op **Vernieuwen**. De naam van een bestaande regel wijzig je in het eigen Equations-venster van SOLIDWORKS, zodat verwijzingen niet breken.
- Wijzigingen worden alleen doorgevoerd als de regel nog precies zo in het document staat als bij het inlezen; anders vraagt het paneel om te vernieuwen.
- Iconen opnieuw tekenen: `tools/Draw-EquationIcons.py`.

## Nieuw in 0.9.0

- **Afwijkingen van de bestandsnaam zichtbaar.** Heet een bestand `Alux-3030x590` maar staat er een ander artikelnummer (of een andere leverancier) in de Custom Properties, bijvoorbeeld omdat het part van `Alux-3030x100` is gekopieerd? Dan wordt de regel in de stuklijst **oranje**; wijs hem aan voor de details.
- **Corrigeren met Invullen vanuit bestandsnaam.** De knop toont nu ook de afwijkende velden (oud → nieuw) en vraagt: **Ja** = lege velden invullen én afwijkingen corrigeren, **Nee** = alleen lege velden invullen. Het automatisch invullen bij openen overschrijft nooit iets.

## Nieuw in 0.8.2

- De automatische update stopte ten onrechte op de waarschuwing **RegAsm : warning RA0000**. Die waarschuwing is onschuldig; de installatie kijkt nu alleen naar de exitcode van RegAsm.

## Nieuw in 0.8.1

- Na het invullen (automatisch of met de knop) herbouwt de plugin het actieve document zelf (zoals Ctrl+B) en markeert het als gewijzigd. Zo verschijnen de waarden direct in het Custom Properties-paneel, ook bij een net geopend part, en hoef je niet eerst zelf te herbouwen.

## Nieuw in 0.8.0

- **Updates installeren zichzelf.** De knop **Update naar vX.Y.Z** downloadt en uitpakt het nieuwe pakket in `%LOCALAPPDATA%\SolidWorksSupplierBom\update`. Daarna kies je:
  - **Ja:** SOLIDWORKS sluit af (met de gewone vraag om je werk op te slaan), de update wordt geïnstalleerd en SOLIDWORKS start opnieuw.
  - **Nee:** de update wordt geïnstalleerd zodra je SOLIDWORKS later zelf afsluit.
  - Windows vraagt bij het installeren één keer om beheerdersrechten. Een logboek staat in `update.log` in de updatemap.
- Een geladen add-in kan niet worden vervangen terwijl SOLIDWORKS draait; een herstart blijft dus nodig.

## Nieuw in 0.7.5

- Na **Invullen vanuit bestandsnaam** in een part verschijnt niet langer de melding dat je eerst een samenstelling moet openen.

## Nieuw in 0.7.4

- Na **Invullen vanuit bestandsnaam** vraagt de plugin of je de bijgewerkte bestanden meteen wilt opslaan. Kies je Ja, dan worden precies die bestanden opgeslagen; bij Nee blijven ze gewijzigd open staan.

## Nieuw in 0.7.3

- **Update-knop.** Bij het openen kijkt de plugin op GitHub of er een nieuwere release is. Zo ja, dan verschijnt bovenin de knop **Update naar vX.Y.Z** (vanaf 0.8.0 installeert die zelf; zie hierboven). Zonder internet of bij een fout gebeurt er niets en werkt de plugin gewoon. De controle werkt alleen als de repository openbaar is.

## Nieuw in 0.7.2

- **Laatste export openen** is nu een knop in plaats van een link.
- De knop **Vernieuwen** staat alleen nog in beeld als er een samenstelling actief is; in een part valt hij weg.

## Nieuw in 0.7.1

- **Invullen werkt nu met je Custom Properties-sjabloon.** Bestaan er in het bestand al velden met een van de ingestelde namen, bijvoorbeeld **Vendor** en **PartNo** per configuratie, dan vult de plugin precies die velden, in elke configuratie waar ze leeg zijn. Zo verschijnen leverancier en artikelnummer ook in het Custom Properties-paneel. Alleen als zo'n veld nergens bestaat, maakt de plugin een algemeen veld aan met de eerste naam uit de instellingen.
- **PartNo** staat nu standaard in de lijst met namen voor het artikelnummer.
- Het Custom Properties-paneel van SOLIDWORKS ververst niet altijd direct; sluit en open het bestand opnieuw als je de waarden daar nog niet ziet.

## Nieuw in 0.7.0

- **Custom Properties automatisch invullen in een part.** Open of activeer je een part of assembly met een naam als `Blum-71B3550`, en staat de leverancier in de lijst bij **Instellingen > Leveranciers**? Dan vult de plugin direct de lege velden **Leverancier** en **Artikelnummer** in de Custom Properties (algemeen, op documentniveau). In de statusbalk van SOLIDWORKS staat wat er is ingevuld.
  - Bestaande waarden worden nooit overschreven. Alleen-lezen en niet-uitgecheckte bestanden worden overgeslagen.
  - Het bestand wordt **niet** automatisch opgeslagen; sla het zelf op (Ctrl+S) om de waarden te bewaren.
  - Per SOLIDWORKS-sessie gebeurt dit één keer per bestand. Maak je een veld bewust leeg, dan blijft het die sessie leeg.
  - Uitzetten: **Instellingen > Leveranciers > Custom Properties automatisch invullen bij het openen van een part of assembly**.
- De knop **Invullen vanuit bestandsnaam** werkt nu ook in een part: dan wordt alleen dat bestand ingevuld. In een samenstelling blijven alle onderdelen worden meegenomen.

## Nieuw in 0.6.2

- **Task Pane-icoon in SOLIDWORKS-stijl**: een stuklijst met blauwe kopregel en een oranje vrachtwagen (leverancier), met donkere omlijning zoals de standaardicoontjes. Elk formaat (20 tot 128 pixels) is apart op exacte pixels getekend en wordt als 24-bit BMP meegeleverd.
- **Bestand openen werkt nu ook vanuit de Task Pane.** Dubbelklik op een regel, selecteer een regel en druk Enter, klik **Openen**, of kies **Bestand openen in SOLIDWORKS** in het rechtermuisknopmenu. Het onderdeel of de assembly opent in een eigen venster.
- Let op bij eigen icoonaanpassingen: de Task Pane behandelt **puur wit (255,255,255) als doorzichtig**. Het vorige icoon gebruikte wit voor de m, waardoor die vlekkerig werd. Het tekenscript staat in `tools/Draw-TaskPaneIcons.py`.

## Nieuw in 0.6.1

- **Exclude from Bill of Materials** wordt betrouwbaarder herkend. De plugin controleert de uitsluiting voor de configuratie van de bovenliggende assembly en, als die configuratie actief is, ook via twee extra routes van de SOLIDWORKS-API. Zegt één daarvan "uitgesloten", dan verschijnt het onderdeel (en bij een subassembly de hele tak) niet in de lijst.
- **Nieuw Task Pane-icoon**: een rondere, minder platte m. Op de kleinste formaten staat alleen de m, zodat hij scherp en leesbaar blijft.

## Nieuw in 0.6.0

- **De stuklijst stopt niet meer bij één probleem.** Kan een onderdeel of de inhoud van een subassembly niet worden uitgelezen (niet geladen, SpeedPak, een veld dat niet actueel is), dan verschijnt die als **rode regel** bovenaan met de reden in de tooltip. De rest van de stuklijst werkt gewoon. Rode regels tellen nergens mee en gaan niet mee in de export; vóór een export met rode regels krijg je een waarschuwing.
- **Kopiëren**: kopieert de getoonde leverancier (zonder rode regels) als tabel naar het klembord, met de kolommen uit je instellingen. Plak direct in een mail, Excel, Google Sheets of een webshop.
- **Dubbelklik op een regel** opent dat onderdeel of die assembly in SOLIDWORKS, zodat je snel een ontbrekende leverancier kunt invullen. Kies bij Leverancier **(Geen leverancier ingevuld)** voor alles wat nog mist.
- **Kant-en-klaar installatiepakket**: via GitHub Actions (`.github/workflows/build.yml`) wordt de plugin gebouwd met de SOLIDWORKS 2024-API uit NuGet. Dat pakket bevat een map `plugin` en installeert met **INSTALLEREN.cmd** zonder Build Tools.

## Leverancier en artikelnummer uit de bestandsnaam (nieuw in 0.5.0)

Heet een onderdeel of assembly volgens de opbouw **Leverancier-artikelnummer**, dan vult de add-in de leverancier en het artikelnummer automatisch in. Voorbeelden met de leveranciers Blum en Hettich in de lijst:

| Bestandsnaam | Leverancier | Artikelnummer |
| --- | --- | --- |
| Blum-71B3550.sldprt | Blum | 71B3550 |
| hettich - 9.071.234-01.sldasm | Hettich | 9.071.234-01 |
| Blumotion-123.sldprt | — (geen streepje direct na de naam) | — |
| Grass-123.sldprt | — (Grass staat niet in de lijst) | — |

**Leveranciers beheren:** open **Instellingen > Leveranciers**. Typ een naam en klik **Toevoegen** of druk op Enter. Meerdere namen tegelijk plakken mag, gescheiden door een puntkomma of een nieuwe regel. Selecteer namen en klik **Verwijderen** of druk op Delete. Hoofdletters maken niet uit; de schrijfwijze uit de lijst wordt gebruikt in de stuklijst. Staan zowel `Hettich` als `Hettich-NL` in de lijst, dan wint de langste naam die past. Het artikelnummer mag zelf streepjes en punten bevatten.

**In de stuklijst:** met het vinkje *Leverancier en artikelnummer automatisch invullen vanuit de bestandsnaam* (standaard aan) worden lege velden bij het vernieuwen aangevuld. Een ingevulde Custom Property gaat altijd voor. Het artikelnummer uit de naam wordt alleen gebruikt als de leverancier overeenkomt, zodat een artikelnummer nooit aan een andere leverancier wordt gekoppeld. Aangevulde waarden staan cursief in de tabel en de statusregel toont hoeveel artikelen zijn aangevuld. Dit verandert niets aan je bestanden.

**In de bestanden zelf:** klik **Invullen vanuit bestandsnaam** in de Task Pane of het venster. De add-in zoekt in alle (niet onderdrukte) onderdelen en assemblies van de actieve samenstelling, en de samenstelling zelf, naar lege velden. Je ziet eerst een overzicht en bevestigt daarna. De waarden worden geschreven als algemene Custom Property, onder de eerste veldnaam uit de instellingen (standaard `Leverancier` en `Artikelnummer`). Bestaande waarden worden nooit overschreven en alleen-lezen of niet uitgecheckte bestanden worden overgeslagen. De bestanden worden **niet** automatisch opgeslagen: sla ze daarna op met **Bestand > Alles opslaan**. Zo komen de waarden ook in SOLIDWORKS-tekeningen en BOM-tabellen terecht.

## 4. Google Sheets eenmalig instellen

1. Maak of selecteer een project in [Google Cloud Console](https://console.cloud.google.com/).
2. Schakel voor dat project de **Google Sheets API** in.
3. Stel het OAuth-toestemmingsscherm / Google Auth Platform in.
4. Gebruik voor een intern Workspace-project de passende interne doelgroep. Gebruik bij een extern testproject je eigen Google-account als testgebruiker.
5. Maak een **OAuth-client van het type Desktop-app**.
6. Download het JSON-clientbestand en bewaar dat buiten deze broncodemap.
7. Kies dat bestand bij **Instellingen > Google OAuth JSON**.

Een API-key of serviceaccountbestand werkt niet met deze implementatie.

Bij de eerste export opent je standaardbrowser voor aanmelding en toestemming. De app vraagt alleen de **drive.file**-scope: toegang tot bestanden die je met deze app gebruikt of maakt. De export maakt een nieuw spreadsheet via de Sheets API; er is geen Drive API-aanroep of handmatige sheet-ID nodig.

De aanmelding gebruikt PKCE, een willekeurige state-waarde en een tijdelijke callback op 127.0.0.1. Het hernieuwingstoken wordt lokaal versleuteld met Windows DPAPI voor de aangemelde Windows-gebruiker bewaard. De Desktop-app-clientgegevens worden uit het gekozen JSON-bestand gelezen.

Via **Aanmelding vergeten** verwijder je de lokale tokenopslag voor die OAuth-client. Toegang intrekken bij Google kan via de gekoppelde apps van je Google-account. In een extern testproject kan Google opnieuw aanmelden verlangen wanneer het testtoken verloopt.

## 5. Gebruiken

1. Open een opgeslagen, volledig geladen samenstelling.
2. Activeer de gewenste configuratie en herbouw waar nodig.
3. Open **Tools > Stuklijst per leverancier > Stuklijst openen**.
4. Controleer de instelling voor subassemblies.
5. Kies een leverancier of **Alle leveranciers**.
6. Klik **Selectie naar Google Sheets**.
7. Meld je zo nodig aan bij Google.
8. Open het resultaat via **Laatste export openen**.

Direct vóór een export wordt de actieve samenstelling opnieuw gelezen. Is intussen een ander document of een andere configuratie actief, dan verschijnt eerst de nieuwe stuklijst ter controle.

Ontbrekende modelgegevens, niet geladen verborgen componenten en niet uitvouwbare SpeedPak-configuraties leiden tot een foutmelding wanneer die tak nodig is. Bij Top-level only is de inhoud van een subassembly niet nodig; bij Parts only en Indented wel.

Een exportaanvraag is begrensd tot circa 1,8 MB. Exporteer bij grotere stuklijsten per leverancier. De huidige versie splitst een grote leverancier niet automatisch over meerdere aanvragen.

Bij verbindingsverlies na het versturen kan het bestand toch zijn aangemaakt. Controleer dan je Google Drive voordat je opnieuw exporteert. De add-in herhaalt een bestandsaanmaak niet automatisch.

Instellingen en versleutelde tokens staan onder **%LOCALAPPDATA%\SolidWorksSupplierBom**. De deïnstallatie bewaart die persoonlijke instellingen.

## 6. Validatie op Windows

**Test.ps1** bouwt en draait 33 regressietests voor de drie BOM-types, aantallen op meerdere niveaus, herhaalde subassemblies, structuur bij leveranciersfiltering, export zonder contextregels, migratie van oude instellingen, configuraties, uitsluitingen, ontbrekende leveranciers, falende takken, botsende tabnamen, letterlijke tekst, exportgrootte en het herkennen van leverancier en artikelnummer in bestandsnamen. Hiervoor is SOLIDWORKS niet nodig; MSBuild en het .NET Framework targeting pack zijn wel nodig. Deze tests moeten op Windows worden uitgevoerd; ze zijn hier niet gedraaid.

Voer vervolgens deze integratieproef in SOLIDWORKS 2024 uit:

| Proef | Verwachte uitkomst |
| --- | --- |
| Onderdeel Bolt, leverancier A, drie keer in één subassembly; plaats die subassembly twee keer | Zes stuks Bolt |
| Hetzelfde onderdeel met twee verschillende gerefereerde configuraties | Twee aparte regels |
| Twee verschillende bestanden met hetzelfde artikelnummer | Twee aparte regels |
| Subassembly twee keer geplaatst, leverancier B; Top-level only | Twee stuks subassembly, zonder de interne onderdelen |
| Dezelfde proef, Parts only, onderdelen hebben leverancier A | Alle interne onderdelen worden opgeteld en verschijnen bij leverancier A |
| Dezelfde proef, Indented | Assemblyregel aantal 2; daaronder onderdeelregels met totale aantallen en posities |
| Indented, leverancier A kiezen terwijl bovenliggende assemblies leverancier B hebben | Onderdelen van A met grijze bovenliggende structuurregels; export bevat alleen regels van A |
| BOM-type in de andere weergave wijzigen terwijl een export wacht | Nieuwe weergave verschijnt; export vraagt eerst opnieuw controle bij een gewijzigd BOM-type |
| Onderdeel onderdrukt of Exclude from BOM aangezet | Onderdeel ontbreekt in de stuklijst |
| Uitsluiting verschilt per gerefereerde subassemblyconfiguratie | Uitsluiting volgt de betreffende ouderconfiguratie |
| Leverancier alleen algemeen ingevuld, artikelnummer configuratiespecifiek | Juiste leverancier en configuratiespecifiek artikelnummer |
| Artikelnummer 00123 en omschrijving die begint met = | Google Sheets bewaart beide als tekst |
| Leverancier ontbreekt | Aparte zichtbare groep en apart tabblad |
| Ontbrekend model of verborgen niet geladen onderdeel in een benodigde tak | Export geblokkeerd met een foutmelding |
| Aanmelden, annuleren, opnieuw aanmelden en tweede export | Afhandeling zonder blokkade van SOLIDWORKS |
| Configuratie of actieve assembly wisselen vóór export | Nieuwe stuklijst ter controle; geen automatische export van de andere assembly |
| Add-in laden zonder geopende samenstelling | Task Pane-tab beschikbaar, met aanwijzing om een samenstelling te openen |
| Via het menu Taakvenster tonen kiezen en daarna de tab rechtstreeks activeren | Hetzelfde Task Pane-paneel wordt gebruikt, zonder extra tabs |
| Task Pane smaller en breder maken | Filter en acties blijven bereikbaar; alle kolommen zijn horizontaal te bekijken |
| Zowel het losse venster als de Task Pane openen | Beide tonen een bruikbare stuklijst en kunnen de leveranciersselectie aanpassen |
| Een export starten en tijdens die export de andere weergave laten exporteren | De tweede export wacht; annuleren van de wachtende export onderbreekt de eerste niet |
| Instellingen in de ene weergave aanpassen en de andere vernieuwen | De andere weergave gebruikt de bijgewerkte instellingen |
| Materiaal en Bestand uitvinken; Aantal boven Artikelnummer plaatsen; opslaan, vernieuwen en SOLIDWORKS herstarten | De gekozen kolommen en volgorde blijven bewaard in beide weergaven |
| Alle kolommen uitvinken en opslaan | Instellingen blijven open met een aanwijzing om minimaal één kolom te kiezen |
| Bij enkele verborgen kolommen exporteren naar Google Sheets | Alle bestaande exportvelden blijven aanwezig |
| Bestaande versie bijwerken en SOLIDWORKS herstarten | Het stuklijst-icoon met oranje vrachtwagen verschijnt op de Task Pane-tab |
| Add-in uitschakelen en weer inschakelen | De eigen Task Pane-tab wordt opgeruimd en daarna één keer opnieuw toegevoegd |

Controleer bij deze proef ook of de oorspronkelijke modelconfiguraties na het uitlezen actief blijven.

## Bronverwijzingen

- [SOLIDWORKS ISwAddin.ConnectToSW](https://help.solidworks.com/2021/english/api/swpublishedapi/SOLIDWORKS.Interop.swpublished~SOLIDWORKS.Interop.swpublished.ISwAddin~ConnectToSW.html)
- [SOLIDWORKS samenstellingsstructuur via GetChildren](https://help.solidworks.com/2023/English/api/sldworksapi/SolidWorks.Interop.sldworks~SolidWorks.Interop.sldworks.IComponent2~GetChildren.html)
- [SOLIDWORKS Custom Properties via Get6](https://help.solidworks.com/2018/english/api/sldworksapi/SolidWorks.Interop.sldworks~SolidWorks.Interop.sldworks.ICustomPropertyManager~Get6.html)
- [SOLIDWORKS 2024 GetExcludeFromBOM2](https://help.solidworks.com/2024/English/api/sldworksapi/SolidWorks.Interop.sldworks~SolidWorks.Interop.sldworks.IComponent2~GetExcludeFromBOM2.html)
- [SOLIDWORKS CreateTaskpaneView3](https://help.solidworks.com/2025/English/api/sldworksapi/SolidWorks.Interop.sldworks~SolidWorks.Interop.sldworks.ISldWorks~CreateTaskpaneView3.html)
- [SOLIDWORKS Task Pane met 64-bits controlhandle](https://help.solidworks.com/2020/English/api/sldworksapi/SOLIDWORKS.Interop.sldworks~SOLIDWORKS.Interop.sldworks.ITaskpaneView~DisplayWindowFromHandlex64.html)
- [SOLIDWORKS Task Pane-activering](https://help.solidworks.com/2023/English/api/sldworksapi/Add_Buttons_to_Task_Pane_Example_CSharp.htm)
- [Google Desktop OAuth](https://developers.google.com/identity/protocols/oauth2/native-app)
- [Google Sheets API scopes](https://developers.google.com/workspace/sheets/api/scopes)
- [Google spreadsheets.create](https://developers.google.com/workspace/sheets/api/reference/rest/v4/spreadsheets/create)
- [SOLIDWORKS 2024 BOM-types](https://help.solidworks.com/2024/english/SolidWorks/sldworks/HIDD_DVE_INSERT_BOM.htm)

Documentatie geraadpleegd op 29 oktober 2026.

