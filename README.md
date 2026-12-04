# PostaPrint

Magyar postai nyomtatvány- és borítéknyomtató Windows-alkalmazás (.NET 10, WPF).

- Könyvelt küldemény feladóvevénye (3000220) – előnyomott lapra (csak adatok) vagy üres papírra a
  hivatalos nyomtatvánnyal; nemzetközi tértivevény (CN 07).
- Borítékok (C7, C6, C6/5, DL, C5, C4, C3, B6, B5, B4, Monarch, US #10, egyedi) a Magyar Posta
  „Helyes címzés” (4.0) szabályai szerinti zónákkal; ablakos borítékhoz címirat; etikettív.
- Élő előnézet, amely ugyanazt a mm-alapú geometriát rajzolja, mint a PDF-export és a nyomtatás.
- Feladói profilok, címjegyzék (ékezetfüggetlen keresés, CSV/XLSX/vCard import), tömeges levelezés,
  küldeménynapló, importált küldeményazonosítók nyilvántartása, sablonszerkesztő, nyomtatóprofilok
  (Xerox VersaLink C7125 előbeállítással), kalibrációs varázsló, biztonsági mentés.
- Offline, telemetria nélkül; az adatok helyben (`%APPDATA%\PostaPrint` vagy hordozható mappa).

![Sablonszerkesztő (világos téma)](docs/kepernyokep-sablonszerkeszto.png)

![Küldeménynapló (sötét téma)](docs/kepernyokep-naplo-sotet.png)

A képeken kitalált bemutató-adatok szerepelnek.

Dokumentáció (`docs/`):

- [Felhasználói kézikönyv](docs/Felhasznaloi-kezikonyv.md)
- [Xerox VersaLink C7125 beállítás](docs/Xerox-VersaLink-C7125-beallitas.md)
- [Hardverteszt-ellenőrzőlista](docs/Hardverteszt-ellenorzolista.md)
- [Nem ellenőrzött funkciók és korlátok](docs/Nem-ellenorzott-funkciok.md)
- [Források, mérések és tervezési döntések](docs/forrasok-es-meresek.md)
- [Licencek](docs/Licencek.md)

## Fordítás

Szükséges: Windows 10/11 x64 és a .NET 10 SDK (más nem: Office, Node.js, WiX nem kell).

```powershell
.\build.ps1
```

A szkript megkeresi a .NET 10 SDK-t (PATH, `%USERPROFILE%\.dotnet`, Program Files), lefordítja a
megoldást, futtatja a teszteket, és az `artifacts\` mappába készíti:

- `PostaPrint-<verzió>-portable-win-x64.zip` – hordozható változat (`portable.json` → adatok a program
  melletti `Adatok` mappában),
- `PostaPrint-<verzió>-Setup.exe` – felhasználói szintű telepítő (rendszergazdai jog nélkül,
  `%LOCALAPPDATA%\Programs\PostaPrint`, Start menü és asztali parancsikon, eltávolítás a Windows
  „Alkalmazások” listájából; `/S` csendes telepítés).

Kézi parancsok:

```powershell
dotnet build PostaPrint.sln -c Release
dotnet test tests\PostaPrint.Tests -c Release
dotnet run --project src\PostaPrint.App -- --data C:\PostaPrintDemo
```

Parancssori kapcsolók: `--data <mappa>` (külön adatkönyvtár), `--page <oldal>`, `--theme light|dark`,
`--screenshot <fájl.png>` (önellenőrzés: képernyőkép, majd kilépés).

Tesztek: 118 automatikus teszt (egységek, geometria, forgatás, kalibráció, ékezetek, tördelés,
borítékkorlátok, PDF-méretek, előnézet–nyomtatás egyezés, sablon-oda-vissza alakítás, migráció,
CSV/XLSX import, ismétlődő azonosító, nyomtatási hiba, mentés/visszaállítás, nyomtatási jegy XML,
felületi füstteszt minden oldallal és párbeszédablakkal, teljes nyomtatási folyamat a szimulált nyomtatón). Opcionális környezeti változók: `POSTAPRINT_FORMS_DIR` (letöltött hivatalos PDF-ek
mappája – háttér-tesztek), `POSTAPRINT_EFJ_XSD` (a Posta EFJ XSD-je – XML-validálás),
`POSTAPRINT_TICKET_PRINTER` + `POSTAPRINT_TICKET_REPORT` (valódi nyomtatóillesztő nyomtatási jegyének
validálása, **nyomtatás nélkül**).

## Szerkezet

| Projekt | Tartalom |
|---|---|
| `PostaPrint.Core` | mm-geometria, affin transzformációk, kalibráció, címformázás és -ellenőrzés, küldeménymodell, azonosítók |
| `PostaPrint.Templates` | sablonmodell (JSON, verziózott), beépített sablonok, adatmezők, feltételek, sablon-csomagok |
| `PostaPrint.Rendering` | elrendezés (megjelenítési lista mm-ben), WPF-rajzoló, PDF-író, Code 128, etikettív |
| `PostaPrint.Printing` | nyomtatási backend-absztrakció, Windows (System.Printing) és szimulált backend, Xerox-előbeállítás |
| `PostaPrint.Data` | SQLite (migrációk), tárolók, biztonsági mentés, adatkönyvtár/hordozható mód |
| `PostaPrint.Integrations` | CSV/XLSX/vCard, címzettimport, azonosító-import, EFJ-export (kísérleti), feladójegyzék |
| `PostaPrint.App` | WPF-alkalmazás (Fluent téma, világos/sötét, 11 oldal) |
| `PostaPrint.Setup` | telepítő |
| `tests/PostaPrint.Tests` | xUnit-tesztek |

## Fontos korlátok

A program valós nyomtatón nem lett kipróbálva, nem generál küldeményazonosítót, nem automatizálja az
ePostakönyvet, és nem tartalmazza a Posta nyomtatványait. Részletek:
[Nem ellenőrzött funkciók](docs/Nem-ellenorzott-funkciok.md).
