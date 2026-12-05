# Változásnapló

## 1.0.3 – 2026-12-05

- Utcanév-javaslatok: a közterület mezőbe gépelve legördülő, gépelés közben szűkülő lista kínálja a
  település (és irányítószám) közterületeit (↓, Enter, egérkattintás; a mező végi nyíl a teljes listát nyitja).
  Választáskor a közterület jellege, és ha egyértelmű, a még üres irányítószám is kitöltődik. Működik az Új
  küldemény, a Címjegyzék és a Feladók címmezőiben.
- Budapest, Miskolc, Debrecen, Szeged, Pécs és Győr közterületei a Magyar Posta utcajegyzékéből
  (irányítószámmal), a többi 3149 településé az OpenStreetMapből előállított, a programmal szállított
  listából (kb. 109 ezer közterület; © OpenStreetMap-közreműködők, ODbL 1.0).
- Nagy Windows-méretezésnél vagy kis felbontáson az ablakok nem lógnak le a képernyőről: a főablak, ha nem
  fér el, teljes méretre nyílik; a többi ablak a monitor munkaterületére kerül, a címsor mindig látszik.
  Kis ablakméretnél az Új küldemény előnézeti fülei és a Nyomtatók oldal gombjai új sorba törnek.

## 1.0.2 – 2026-12-04

- Irányítószám beírásakor a település automatikusan kitöltődik (több település esetén legördülő listából
  választható); egyetlen irányítószámú település beírásakor az irányítószám töltődik ki. Működik az Új
  küldemény, a Címjegyzék, a Feladók, a cím-beillesztés és a tömeges import során is; a felhasználó által
  beírt települést a program nem írja felül.
- A Magyar Posta irányítószám-jegyzéke (Iranyitoszam-Internet_uj.xlsx) a programba épül; első indításkor a
  háttérben betöltődik. Az import a nagyvárosok (Budapest, Miskolc, Debrecen, Szeged, Pécs, Győr)
  utcajegyzék-lapjait is feldolgozza, így ezek irányítószámai is ismertek.

## 1.0.1 – 2026-12-04

- A hivatalos nyomtatványok (3000220, 3000400) a programba épülnek: a build a posta.hu-ról tölti le őket
  (a forrástároló nem tartalmazza őket). Az előnézet így mindenhol a valódi nyomtatványt mutatja a
  kitöltött adatok alatt (feladóvevény elő- és hátoldala, CN 07). Saját letöltött példány elsőbbséget kap.
- Ha egy nyomtatvány mégsem érhető el, első indításkor a program felajánlja a letöltését.
- Ha egy nyomtatvány hiányzik, az előnézet fölött figyelmeztető sáv jelenik meg „Letöltés most” gombbal;
  a sablonszerkesztő is jelzi.
- Új parancssori kapcsoló: `--tab` (előnézeti fül).

## 1.0.0 – 2026-12-04

Első kiadás.

- Új küldemény: feladó → címzett → típus → boríték → élő előnézet → nyomtatás lépésenként
  (papírcsere-szünetekkel) → mentés; PDF-export (teljes / csak adatok, vegyes oldalméret).
- Dokumentumok: könyvelt küldemény feladóvevénye (3000220, a hivatalos PDF-ből mért mezőhelyekkel),
  CN 07, 12 borítékméret + egyedi, ablakos boríték A4 címirattal, címzett-etikettek, etikettív.
- Helyes címzés 4.0 szerinti borítékzónák (feladó 40 mm, bérmentesítés 74 mm, kódolósáv 15 mm,
  oldalsáv 15 mm, címtartomány 5 mm csendes zónával, legalább 10 pt Arial).
- Feladói profilok (két előre létrehozott, üres adatokkal), címjegyzék (kategóriák, kedvencek, több cím,
  ékezetfüggetlen keresés, import CSV/XLSX/vCard, export, ismétlődésvizsgálat, beillesztett cím felismerése).
- Tömeges levelezés kötegekkel, folytatható csoportos nyomtatás, feladójegyzék, etikettív kezdőpozícióval.
- Küldeménynapló állapotokkal, másolással, újranyomtatással, kézbesítési igazolásokkal.
- Küldeményazonosítók importja és nyilvántartása (belföldi és UPU S10 ellenőrző számjeggyel); a program
  nem generál azonosítót.
- Sablonszerkesztő (WYSIWYG, 0,1 mm, háttérkép/PDF, feltételek, visszavonás, `.ppsablon` csomagok).
- Nyomtatási profilok, Xerox VersaLink C7125 előbeállítás, grafikus adagolási útmutató, kalibrációs
  varázsló (tálcánként, papírméretenként, sablononként, adagolási irányonként).
- Biztonsági mentés (automatikus, kézi, NAS), visszaállítás, adatexport és -törlés, hordozható mód.
- Kísérleti EFJ XML-export (a Posta 8.16-os XSD-je szerint), alapértelmezésben kikapcsolva.
- Világos és sötét téma, 4K/többmonitoros DPI-támogatás, magyar felület.
- Nyílt forráskód MIT licenccel; harmadik fél-közlemények (THIRD-PARTY-NOTICES.txt) a programmal együtt;
  GitHub Actions: fordítás és tesztek minden változtatásnál, kiadás címkére (telepítő + hordozható ZIP).
