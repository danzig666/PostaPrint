# Harmadik féltől származó komponensek

Minden felhasznált könyvtár ingyenes, és üzleti felhasználást is megenged.

| Komponens | Verzió | Licenc | Felhasználás |
|---|---|---|---|
| .NET / WPF / Windows Forms | 10 | MIT | futtatókörnyezet, felület |
| CommunityToolkit.Mvvm | 8.4.2 | MIT | MVVM-alapok |
| Microsoft.Data.Sqlite | 11.0.0 | MIT | helyi adatbázis |
| Dapper | 2.1.100 | Apache-2.0 | adatbázis-lekérdezések |
| PDFsharp | **6.2.4** | MIT | PDF írás, hivatalos PDF beágyazása |
| ClosedXML (+ DocumentFormat.OpenXml) | 0.105.1 | MIT | XLSX olvasás/írás |
| System.Security.Cryptography.Pkcs | 11.0.0 | MIT | (biztonsági frissítés) |

**PDFsharp**: a 6.5.0-s NuGet-csomag licence AGPL-3.0-only, és futás közben licencet ellenőriz.
A program ezért a 6.2.4-es (MIT) verzióra van rögzítve; frissítés előtt a licencet ellenőrizni kell.

A Magyar Posta nyomtatványai (3000220, 3000400), a „Helyes címzés” útmutató és az EFJ-specifikáció a
Magyar Posta Zrt. szellemi tulajdona; a program ezeket **nem tartalmazza**. A nyomtatványokat a
felhasználó tölti le a hivatalos oldalról vagy importálja.

A Windows PDF-megjelenítése a beépített `Windows.Data.Pdf` API-val történik (az operációs rendszer része).
