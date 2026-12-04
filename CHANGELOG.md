# Változásnapló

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
