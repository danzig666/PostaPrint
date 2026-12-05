# Licencek

## A PostaPrint licence

A PostaPrint forráskódja **MIT licenc** alatt érhető el – lásd a tároló gyökerében lévő
[LICENSE](../LICENSE) fájlt.

## Harmadik féltől származó komponensek

Minden felhasznált könyvtár ingyenes, és üzleti felhasználást is megenged. A licencszövegeket a
[THIRD-PARTY-NOTICES.txt](../THIRD-PARTY-NOTICES.txt) tartalmazza (a program mappájában is megtalálható);
újragenerálás: `python tools/gen-third-party-notices.py`.

### Közvetlen függőségek

| Komponens | Verzió | Licenc | Felhasználás |
|---|---|---|---|
| .NET / WPF / Windows Forms | 10 | MIT | futtatókörnyezet, felület (önálló kiadásban a program része) |
| CommunityToolkit.Mvvm | 8.4.2 | MIT | MVVM-alapok |
| Microsoft.Data.Sqlite | 11.0.0 | MIT | helyi adatbázis |
| Dapper | 2.1.100 | Apache-2.0 | adatbázis-lekérdezések |
| PDFsharp | **6.2.4** | MIT | PDF írás, hivatalos PDF beágyazása |
| ClosedXML | 0.105.1 | MIT | XLSX olvasás/írás |
| System.Security.Cryptography.Pkcs | 11.0.0 | MIT | (biztonsági frissítés) |

### Közvetett (tranzitív) függőségek

| Komponens | Verzió | Licenc |
|---|---|---|
| SQLite (natív e_sqlite3) | 3.53.4 | közkincs (public domain) |
| SQLitePCLRaw (core, bundle, provider, config) | 3.0.5 | Apache-2.0 |
| Microsoft.Data.Sqlite.Core | 11.0.0 | MIT |
| DocumentFormat.OpenXml (+ .Framework) | 3.1.1 | MIT |
| ClosedXML.Parser | 2.0.0 | MIT |
| ExcelNumberFormat | 1.1.0 | MIT |
| RBush.Signed | 4.0.0 | MIT |
| SixLabors.Fonts | 1.0.0 | Apache-2.0 |
| Microsoft.Extensions.DependencyInjection.Abstractions | 8.0.2 | MIT |
| Microsoft.Extensions.Logging.Abstractions | 8.0.3 | MIT |
| System.Formats.Asn1 | 11.0.0 | MIT |

**PDFsharp**: a 6.5.0-s NuGet-csomag licence AGPL-3.0-only, és futás közben licencet ellenőriz.
A program ezért a 6.2.4-es (MIT) verzióra van rögzítve; frissítés előtt a licencet ellenőrizni kell.

## A Magyar Posta anyagai

A Magyar Posta nyomtatványai (3000220, 3000400), irányítószám-jegyzéke (Iranyitoszam-Internet_uj.xlsx,
a programmal szállítva a `BeepitettAdatok` mappában), a „Helyes címzés” útmutató és az EFJ-specifikáció a
Magyar Posta Zrt. szellemi tulajdona, és **nem** tartoznak az MIT licenc alá. A forrástároló nem
tartalmazza őket; a két nyomtatványt (3000220, 3000400) a build a Posta nyilvános oldaláról tölti le, és
változatlanul, a kitöltés hátteréül szállítja a programmal (`BeepitettNyomtatvanyok` mappa). A felhasználó
újabb változatot is letölthet vagy importálhat, ez elsőbbséget kap.

## OpenStreetMap-adatok (utcanevek)

A `data/Utcanevek-OSM.tsv.gz` országos közterületnév-lista (a programban `BeepitettAdatok` mappa) az
OpenStreetMap adataiból készült a `tools/build-street-data.py` szkripttel, a Geofabrik magyarországi
kivonatából: **© OpenStreetMap-közreműködők**, licence az
[Open Database License (ODbL) 1.0](https://opendatacommons.org/licenses/odbl/1-0/)
(https://www.openstreetmap.org/copyright). Az adatfájl nem tartozik az MIT licenc alá; módosított változatát
ODbL alatt kell elérhetővé tenni. Budapest, Miskolc, Debrecen, Szeged, Pécs és Győr közterületeit a program a
Magyar Posta utcajegyzékéből (az irányítószám-táblázat munkalapjaiból) veszi.

A Windows PDF-megjelenítése a beépített `Windows.Data.Pdf` API-val történik (az operációs rendszer része).
