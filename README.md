<div align="center">

<img src="src/PostaPrint.App/Assets/postaprint.png" width="96" alt="PostaPrint ikon">

# PostaPrint

**Magyar postai nyomtatvány- és borítéknyomtató Windowsra**

Feladóvevény · CN 07 tértivevény · borítékok a „Helyes címzés” szabályai szerint · címjegyzék ·
tömeges levelezés · küldeménynapló · sablonszerkesztő · nyomtatókalibráció

[![CI](https://github.com/danzig666/PostaPrint/actions/workflows/ci.yml/badge.svg)](https://github.com/danzig666/PostaPrint/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/danzig666/PostaPrint?label=kiad%C3%A1s)](https://github.com/danzig666/PostaPrint/releases/latest)
[![Licenc: MIT](https://img.shields.io/badge/licenc-MIT-green.svg)](LICENSE)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)
![Windows 10/11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6)

[Letöltés](https://github.com/danzig666/PostaPrint/releases/latest) ·
[Kézikönyv](docs/Felhasznaloi-kezikonyv.md) ·
[Xerox-beállítás](docs/Xerox-VersaLink-C7125-beallitas.md) ·
[Korlátok](docs/Nem-ellenorzott-funkciok.md) ·
[English summary](#english-summary)

</div>

> [!IMPORTANT]
> **Független, nem hivatalos program.** Nem áll kapcsolatban a Magyar Posta Zrt.-vel vagy a Xerox
> Corporationnel, és azok nem támogatják. A hivatalos nyomtatványok (3000220, 3000400) és az
> irányítószám-jegyzék a Magyar Posta tulajdonai: a build a posta.hu-ról tölti le és a programba építi őket,
> a forrástároló nem tartalmazza őket.
> A program valódi nyomtatón még nem lett kipróbálva:
> éles használat előtt végezze el a [hardvertesztet](docs/Hardverteszt-ellenorzolista.md) és a kalibrációt.

<p align="center">
  <img src="docs/kepernyokep-sablonszerkeszto.png" width="49%" alt="Sablonszerkesztő, világos téma">
  <img src="docs/kepernyokep-naplo-sotet.png" width="49%" alt="Küldeménynapló, sötét téma">
  <br><sub>A képeken kitalált bemutató-adatok szerepelnek.</sub>
</p>

## Tartalom

- [Funkciók](#funkciók)
- [Letöltés és telepítés](#letöltés-és-telepítés)
- [Első lépések](#első-lépések)
- [Fordítás forrásból](#fordítás-forrásból)
- [Tesztek](#tesztek)
- [Felépítés](#felépítés)
- [Adatvédelem](#adatvédelem)
- [Ismert korlátok](#ismert-korlátok)
- [Dokumentáció](#dokumentáció)
- [Közreműködés](#közreműködés)
- [Licenc és jogi nyilatkozat](#licenc-és-jogi-nyilatkozat)

## Funkciók

### Nyomtatványok és borítékok

- **Könyvelt küldemény feladóvevénye (3000220)** – a hivatalos PDF-ből mért mezőhelyekkel; előnyomott
  lapra csak az adatok, vagy üres papírra a teljes nyomtatvány (hátoldallal).
- **Nemzetközi tértivevény (CN 07, 3000400)** – a visszaküldési cím a feladói profilból.
- **Borítékok**: C7, C6, C6/5, DL, C5, C4, C3, B6, B5, B4, Monarch, US #10 és egyedi méret, a Magyar Posta
  „Helyes címzés” (4.0) útmutatója szerinti zónákkal (feladó 40 mm, bérmentesítés 74 mm, kódolósáv és
  oldalsáv 15 mm, címtartomány 5 mm csendes zónával, legalább 10 pt Arial). Ablakos borítékhoz A4 címirat.
- **Etikettek és etikettív** – sor/oszlop, méretek, közök, margók, kezdőpozíció a részben használt ívhez.
- **Élő előnézet a valódi nyomtatvánnyal** – a kitöltött adatok a programba épített hivatalos
  nyomtatványon (feladóvevény elő- és hátoldal, CN 07); ugyanazt a mm-alapú geometriát rajzolja, mint a PDF-export és a nyomtatás:
  nagyítás, 1:1 valós méret (képernyő-kalibrációval), vonalzó, rács, postai zónák, háttér, nyomtatható terület.
- **PDF-export** – teljes nyomtatvány vagy csak adatok; vegyes oldalméretek egy fájlban; testreszabható
  fájlnévsablon (pl. `2026-12-04_KoszeghyArt_Mintavaros_Onkormanyzat_Boritek_C5.pdf`) és almappák.

### Munkafolyamat és adatok

- **Új küldemény**: feladó → címzett → típus (ajánlott, tértivevényes, hivatalos irat, nemzetközi …) →
  boríték → előnézet → nyomtatás → mentés. A tértivevény automatikusan ajánlott.
- **Lépésenkénti nyomtatás papírcsere-szünetekkel**, grafikus adagolási útmutatóval; külön állapot a
  „sorba küldve”, a „kinyomtatva (megerősítve)” és a „feladva”.
- **Irányítószám → település** – a Magyar Posta beépített irányítószám-jegyzéke alapján a település
  magától kitöltődik (több település esetén listából választható), és fordítva; minden címmezőnél.
- **Utcanév-javaslatok** – a közterület mezőbe gépelve legördülő, szűkülő lista kínálja a település
  (és irányítószám) közterületeit; választáskor a jelleg (utca, út, tér …) is kitöltődik. Budapest és a
  nagyvárosok utcái a Posta utcajegyzékéből, a többi településé az OpenStreetMapből (© OpenStreetMap-közreműködők).
- **Címjegyzék** – ékezetfüggetlen keresés, kategóriák, kedvencek, több cím szervezetenként,
  CSV/XLSX/vCard import oszlop-hozzárendeléssel és importprofilokkal, ismétlődésvizsgálat, beillesztett cím felismerése.
- **Feladói profilok** – korlátlan számú, logóval, eltérő visszaküldési címmel, feladónkénti sablonokkal.
- **Tömeges levelezés** – Excel/CSV vagy címjegyzék → kötegek → folytatható csoportos nyomtatás,
  tömeges PDF, feladójegyzék (XLSX/CSV).
- **Küldeménynapló** – szűrés, állapotok (Piszkozat … Visszaérkezett), másolás újként, újranyomtatás,
  nyomkövetés a posta.hu-n, kézbesítési igazolások csatolása és mappából importálása.
- **Küldeményazonosítók** – a Postától kapott azonosítók importja (szöveg, CSV/XLSX, ePostakönyv PDF),
  formátum- és ellenőrzőszám-vizsgálat (belföldi 16 jegyű, UPU S10), felhasznált/szabad nyilvántartás.
  **A program nem generál azonosítót.**
- **EFJ XML-export** (kísérleti, alapból kikapcsolva) – a Posta 8.16-os XSD-je szerint.

### Sablonok, nyomtatók, kalibráció

- **Vizuális sablonszerkesztő** – mm-pontos elemek (0,1 mm), adatmezők, feltételek, háttérkép/PDF
  kivágással, forgatással, méretaránnyal; visszavonás; `.ppsablon` csomagok. A beépített sablonok nem
  íródnak felül, a programfrissítés a saját sablonokat és kalibrációkat nem érinti.
- **Nyomtatási profilok** – tálca, papírtípus, elforgatás, kétoldalas, adagolási útmutató;
  **Xerox VersaLink C7125** előbeállítás a kézikönyv korlátaival. A program nem helyettesít papírméretet:
  ha az illesztő mást fogad el, figyelmeztet.
- **Kalibrációs varázsló** – tesztoldal, mérés, eltolás/méretarány/forgatás 0,1 mm-es finomhangolással;
  nyomtatónként, illesztőnként, tálcánként, papírméretenként, sablononként és adagolási irányonként.

### Egyéb

- Biztonsági mentés (automatikus, kézi, verziózott, másodlagos hely pl. NAS), visszaállítás, teljes
  adatexport és -törlés, irányítószám-adatbázis importja.
- Világos és sötét téma (Fluent), 4K és többmonitoros DPI-támogatás, magyar felület.
- Telepítő (rendszergazdai jog nélkül) és hordozható változat; offline működés, telemetria nincs.

## Letöltés és telepítés

A [Releases](https://github.com/danzig666/PostaPrint/releases/latest) oldalon:

| Fájl | Leírás |
|---|---|
| `PostaPrint-<verzió>-Setup.exe` | Telepítő: `%LOCALAPPDATA%\Programs\PostaPrint`, Start menü és asztali parancsikon, eltávolítás a Windows „Alkalmazások” listájából. |
| `PostaPrint-<verzió>-portable-win-x64.zip` | Hordozható változat: kicsomagolás után azonnal fut, az adatok a program melletti `Adatok` mappába kerülnek. |

Rendszerigény: Windows 10/11 x64. A .NET futtatókörnyezet a csomag része, külön telepíteni nem kell.

> [!NOTE]
> A futtatható fájlok nincsenek kódaláírással ellátva, ezért a Windows SmartScreen figyelmeztethet
> („További információ” → „Futtatás mindenképp”).

A telepítő kapcsolói:

| Kapcsoló | Jelentés |
|---|---|
| `/S` | csendes telepítés |
| `/D=<mappa>` | célmappa (csak üres mappa vagy korábbi PostaPrint-telepítés) |
| `/NODESKTOP`, `/NOSTARTMENU` | parancsikon nélkül (csendes módban) |
| `/uninstall` (`/S`-sel is) | eltávolítás – csak a telepített fájlokat törli; a felhasználói adatok megmaradnak |

## Első lépések

1. **Feladók** – töltse ki a profilt (levelezési cím, e-mail, logó).
2. **Postai nyomtatványok** – a 3000220 és 3000400 nyomtatvány a programba van építve; itt ellenőrizheti
   őket, és szükség esetén frissítheti a posta.hu-ról (a saját letöltött példány elsőbbséget kap).
3. **Nyomtatók és kalibráció** – hozzon létre nyomtatási profilokat és rendelje őket a dokumentumokhoz.
   Amíg ez nincs meg, minden a **szimulált nyomtatóra** (PDF/XPS fájlba) megy.
4. **Kalibrációs varázsló** – minden használt tálcára és papírméretre.
5. **Új küldemény** – és nyomtatás (Ctrl+P).

Részletesen: [Felhasználói kézikönyv](docs/Felhasznaloi-kezikonyv.md).

## Fordítás forrásból

Szükséges: Windows 10/11 x64 és a [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).
Office, Node.js vagy WiX nem kell.

```powershell
git clone https://github.com/danzig666/PostaPrint.git
cd PostaPrint
.\build.ps1
```

A `build.ps1` megkeresi a .NET 10 SDK-t (PATH, `%USERPROFILE%\.dotnet`, Program Files), lefordítja a
megoldást (közben a hivatalos nyomtatványokat a posta.hu-ról a git-ignorált `forms-cache\` mappába tölti
le; internet nélkül figyelmeztetéssel folytatja, ilyenkor a program futás közben tölti le őket), futtatja a
teszteket, majd az `artifacts\` mappába (minden futáskor újra létrehozva) elkészíti
a hordozható ZIP-et és a telepítőt. Paraméterek: `-SkipTests`, `-Configuration Release|Debug`,
`-Runtime win-x64`.

Kézi parancsok:

```powershell
dotnet build PostaPrint.sln -c Release
dotnet test tests\PostaPrint.Tests -c Release
dotnet run --project src\PostaPrint.App -- --data .\demo
```

A program parancssori kapcsolói:

| Kapcsoló | Jelentés |
|---|---|
| `--data <mappa>` | külön adatkönyvtár (hordozható módban) |
| `--page <kulcs>` | induló oldal: `shipment`, `envelope`, `forms`, `bulk`, `addresses`, `senders`, `register`, `templates`, `printers`, `tracking`, `settings` |
| `--tab <fül>` | előnézeti fül az Új küldemény oldalon: `boritek`, `feladoveveny`, `tertiveveny`, `etikett`, `osszes` |
| `--theme light\|dark` | téma |
| `--screenshot <fájl.png>` | önellenőrzés: képernyőkép, majd kilépés |

Kiadás: a `v*` címke (pl. `v1.0.0`, egyeznie kell a `Directory.Build.props` verziójával) feltöltésekor a
GitHub Actions elkészíti és a kiadáshoz csatolja a telepítőt és a ZIP-et.

## Tesztek

118 automatikus xUnit-teszt: mértékegységek, affin transzformációk, forgatás, kalibráció (elforgatott
adagolással), ékezetek, tördelés, hosszú nevek, borítékkorlátok, nem nyomtatható terület, PDF-oldalméretek,
előnézet–nyomtatás egyezés, sablon JSON-oda-vissza, sablon-csomagok, adatbázis-migráció, CSV/XLSX/vCard
import, ismétlődő azonosító, nyomtatási hiba, mentés/visszaállítás, nyomtatási jegy XML, EFJ-szerkezet,
valamint felületi füstteszt minden oldallal és párbeszédablakkal és a teljes nyomtatási folyamat a
szimulált nyomtatón.

Opcionális, környezeti változóval bekapcsolható tesztek:

| Változó | Hatás |
|---|---|
| `POSTAPRINT_FORMS_DIR` | letöltött hivatalos PDF-ek mappája – háttér-tesztek |
| `POSTAPRINT_EFJ_XSD` | a Posta EFJ XSD-je – XML-validálás |
| `POSTAPRINT_TICKET_PRINTER` + `POSTAPRINT_TICKET_REPORT` | valódi nyomtatóillesztő nyomtatási jegyének validálása, **nyomtatás nélkül** |
| `POSTAPRINT_DEMO_DIR` | kitalált bemutató-adatkönyvtár létrehozása |
| `POSTAPRINT_DUMP_DIR` | minden beépített sablon PDF-be írása (kézi vizuális ellenőrzéshez) |

## Felépítés

| Projekt | Tartalom |
|---|---|
| `PostaPrint.Core` | mm-geometria, affin transzformációk, kalibráció, címformázás és -ellenőrzés, küldeménymodell, azonosítók |
| `PostaPrint.Templates` | verziózott JSON-sablonmodell, beépített sablonok, adatmezők, feltételek, sablon-csomagok |
| `PostaPrint.Rendering` | elrendezés (mm-es megjelenítési lista), WPF-rajzoló, PDF-író, Code 128, etikettív |
| `PostaPrint.Printing` | nyomtatási backend-absztrakció, Windows (System.Printing) és szimulált backend, Xerox-előbeállítás |
| `PostaPrint.Data` | SQLite (migrációk), tárolók, biztonsági mentés, hordozható mód |
| `PostaPrint.Integrations` | CSV/XLSX/vCard, címzettimport, azonosító-import, EFJ-export, feladójegyzék |
| `PostaPrint.App` | WPF-alkalmazás (MVVM, Fluent téma, 11 oldal) |
| `PostaPrint.Setup` | telepítő |
| `tests/PostaPrint.Tests` | xUnit-tesztek |

Alapelvek: egyetlen elrendezési lépés (`LayoutEngine`) állítja elő a mm-alapú megjelenítési listát, ezt
rajzolja az előnézet, a PDF és a nyomtatás is; a kalibráció kizárólag a nyomtatási útvonalon érvényes
transzformáció; minden bizonytalan érték (zónák, ablakhely, tálcák, etikettívek) beállítható. A mérések és
döntések forrásai: [docs/forrasok-es-meresek.md](docs/forrasok-es-meresek.md).

## Adatvédelem

- Az adatok helyben vannak: `%APPDATA%\PostaPrint` (hordozható módban a program melletti `Adatok` mappa).
- Nincs telemetria; internetet csak a felhasználó által indított műveletek használnak (nyomtatvány
  letöltése, posta.hu megnyitása).
- Az SQLite-adatbázist a program hálózati megosztásról nem nyitja meg (több gépről egyidejű használata
  adatvesztést okozhat); a NAS a mentések helye lehet.

## Ismert korlátok

- Valódi nyomtatón nem lett kipróbálva; a Xerox nyomtató sorával csak a nyomtatási jegy validálása történt meg.
- Nem generál küldeményazonosítót és nem automatizálja az ePostakönyvet. A beépített nyomtatványok a
  build idején érvényes változatok; a Posta későbbi módosításait a „Frissítés a posta.hu-ról” gombbal lehet átvenni.
- Az utcanév-javaslatok a Posta utcajegyzékét fedő hat nagyvároson kívül az OpenStreetMapből származnak:
  egy-egy közterület hiányozhat vagy eltérő írásmódú lehet, az irányítószám-hozzárendelés közelítő. Bármi
  kézzel is beírható.
- Perspektíva-korrekció és többfelhasználós (kliens–szerver) mód nincs.

Teljes lista: [docs/Nem-ellenorzott-funkciok.md](docs/Nem-ellenorzott-funkciok.md).

## Dokumentáció

- [Felhasználói kézikönyv](docs/Felhasznaloi-kezikonyv.md)
- [Xerox VersaLink C7125 beállítás](docs/Xerox-VersaLink-C7125-beallitas.md)
- [Hardverteszt-ellenőrzőlista](docs/Hardverteszt-ellenorzolista.md)
- [Nem ellenőrzött funkciók és korlátok](docs/Nem-ellenorzott-funkciok.md)
- [Források, mérések és tervezési döntések](docs/forrasok-es-meresek.md)
- [Licencek](docs/Licencek.md) · [Változásnapló](CHANGELOG.md)
- Mintaadat: [samples/minta-cimzettek.csv](samples/minta-cimzettek.csv) (kitalált címzettek az importhoz)

## Közreműködés

Hibajelentést és javaslatot az [Issues](https://github.com/danzig666/PostaPrint/issues) oldalon lehet
beküldeni (sablonnal). Pull request előtt futtassa a `.\build.ps1`-t; a CI minden változtatásnál lefordítja
a megoldást és lefuttatja a teszteket. A valódi nyomtatón végzett mérések eredményei különösen hasznosak.

## Licenc és jogi nyilatkozat

A PostaPrint [MIT licenc](LICENSE) alatt érhető el. A harmadik féltől származó komponensek licencei:
[THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) és [docs/Licencek.md](docs/Licencek.md).

Az országos utcanév-lista ([data/Utcanevek-OSM.tsv.gz](data/Utcanevek-OSM.tsv.gz)) az OpenStreetMap adataiból
készült: © OpenStreetMap-közreműködők, [Open Database License (ODbL) 1.0](https://opendatacommons.org/licenses/odbl/1-0/).
Ez az adatfájl nem tartozik az MIT licenc alá; részletek: [data/Utcanevek-OSM-LICENC.txt](data/Utcanevek-OSM-LICENC.txt).

Ez független, nem hivatalos program; nem áll kapcsolatban a Magyar Posta Zrt.-vel vagy a Xerox
Corporationnel, és azok nem támogatják. A „Magyar Posta”, „ePostakönyv”, „Xerox” és „VersaLink” a
tulajdonosaik védjegyei, a program csak a kompatibilitás leírására használja őket. A hivatalos
nyomtatványok, a „Helyes címzés” útmutató és az EFJ-specifikáció a Magyar Posta Zrt. szellemi tulajdona,
és nem részei ennek a forrástárolónak; a két nyomtatványt a build a Posta nyilvános oldaláról tölti le, és
változatlanul, a kitöltés hátteréül szállítja a programmal. Az MIT licenc ezekre nem vonatkozik. A programot mindenféle garancia nélkül adjuk közre: a nyomatokat és a
postai feltételeket használat előtt ellenőrizni kell.

---

## English summary

**PostaPrint** is a Windows desktop app (.NET 10, WPF) for printing Hungarian postal forms and envelopes:
the registered-mail posting receipt (Magyar Posta form 3000220), the international CN 07 advice of
delivery, and envelopes laid out according to Magyar Posta's addressing guidelines. It includes an
address book with CSV/XLSX/vCard import, bulk mailing, a shipment register, a visual template editor,
printer profiles (with a Xerox VersaLink C7125 preset) and a printer calibration wizard. The preview,
PDF export and printing share one millimetre-based layout. The UI is Hungarian.

It is an independent project, not affiliated with or endorsed by Magyar Posta Zrt. or Xerox. The official
forms (Magyar Posta's property, not covered by the MIT license) are not stored in this repository; the build
downloads them unchanged from posta.hu and ships them with the app as the background for filling. It has not yet been tested on physical
printers. Licensed under [MIT](LICENSE). Download from
[Releases](https://github.com/danzig666/PostaPrint/releases/latest), or build with `.\build.ps1`
(requires the .NET 10 SDK).
