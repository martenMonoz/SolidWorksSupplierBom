# Starten met SOLIDWORKS 2024

Versie 0.6.2 voor SOLIDWORKS 2024 (Windows x64).

Heb je het **kant-en-klare pakket** (met een map `plugin`)? Dan bouwt INSTALLEREN.cmd niets en installeert het direct; Build Tools zijn dan niet nodig.

## Installeren in één stap

1. Pak de ZIP uit (rechtermuisknop > **Alles uitpakken**).
2. Dubbelklik in de uitgepakte map op **INSTALLEREN.cmd** en klik **Ja** bij de Windows-melding.

Dat is alles. Het script:

- vraagt zelf om beheerdersrechten;
- wacht tot SOLIDWORKS gesloten is;
- installeert zo nodig de gratis Microsoft Build Tools (vraagt eerst toestemming, ca. 2 GB);
- bouwt de plugin uit je eigen SOLIDWORKS 2024-API en draait de 33 regressietests;
- installeert en registreert de plugin en zet automatisch laden aan.

Start daarna SOLIDWORKS 2024. Je vindt de plugin rechts in de Task Pane (stuklijst met oranje vrachtwagentje) en onder **Tools > Stuklijst per leverancier**.

Bij een **update**: pak de nieuwe versie uit en dubbelklik opnieuw op **INSTALLEREN.cmd**.
**Verwijderen**: dubbelklik op **VERWIJDEREN.cmd**.

Gaat er iets mis? Het venster blijft open met de foutmelding. De bouwuitvoer staat ook in **build-log.txt**; stuur die mee.

Staat SOLIDWORKS 2024 niet in de standaardmap? Open een opdrachtprompt in de projectmap en geef de API-map mee:

~~~bat
INSTALLEREN.cmd "D:\SOLIDWORKS 2024\api\redist"
~~~

## Eerste gebruik

1. Open een samenstelling en klik in de Task Pane op het stuklijst-pictogram.
2. Kies bij **BOM-type** bijvoorbeeld **Parts only** en daarna een leverancier.
3. Voeg bij **Instellingen > Leveranciers** je leveranciers toe. Onderdelen en assemblies met een naam als `Blum-71B3550` krijgen dan automatisch leverancier en artikelnummer. Met **Invullen vanuit bestandsnaam** zet je die ook als Custom Property in de bestanden.
4. Voor Google Sheets-export: stel de Google OAuth-client in volgens **LEESMIJ.md**, onderdeel 4.

De handmatige route (START-BUILD.cmd, Build.ps1, Test.ps1, Install.ps1) staat in **LEESMIJ.md** en werkt nog steeds.
