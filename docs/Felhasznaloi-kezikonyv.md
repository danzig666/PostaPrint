# PostaPrint – felhasználói kézikönyv

A PostaPrint magyar postai nyomtatványok (könyvelt küldemény feladóvevénye, CN 07 nemzetközi
tértivevény) kitöltésére és borítékok, címiratok, címzett-etikettek nyomtatására szolgáló Windows-program.
Internet- és felhőszolgáltatás nélkül működik; adatot nem küld külső szerverre.

## 1. Első lépések

1. **Feladók** oldal: válassza ki a „KőszeghyArt Bt.” vagy „T 4 Terv Bt.” profilt, és töltse ki a
   levelezési címet, kapcsolattartót, e-mail-címet. A program nem talál ki adatot: ami üres, nem kerül
   a nyomtatványra. Logót is megadhat (PNG/JPEG/TIFF).
2. **Postai nyomtatványok** oldal: a 3000220 (feladóvevény) és a 3000400 (CN 07) nyomtatvány a programba
   van építve, ezért az előnézet mindenhol a valódi nyomtatványt mutatja a kitöltött adatok alatt (a
   feladóvevénynél az elő- és a hátoldalt is). Itt ellenőrizheti a geometriát, és ha a Posta új változatot
   ad ki, a „Frissítés a posta.hu-ról” gombbal (vagy fájlból importálva) átveheti – a saját példány
   elsőbbséget kap a beépítettel szemben. Ha egyik példány sem érhető el (pl. internet nélkül fordított
   program), az előnézet fölött figyelmeztető sáv jelenik meg „Letöltés most” gombbal.
   Borítékhoz, címirathoz és etikettekhez nincs hivatalos nyomtatvány: ezeknél üres lap látszik a postai zónákkal.
3. **Nyomtatók és kalibráció** oldal: hozzon létre nyomtatási profilokat (a Xerox VersaLink C7125-höz
   előbeállítás van), és rendelje őket a dokumentumokhoz. Amíg ezt nem teszi meg, minden nyomtatás a
   **szimulált nyomtatóra** megy (XPS + PDF fájl az adatkönyvtár `SzimulaltNyomtato` mappájába) –
   véletlenül sem kerül papírra.
4. Végezze el a **kalibrációt** (5. fejezet) minden használt tálcára és papírméretre.

## 2. Új küldemény

A munkafolyamat: **feladó → címzett → küldeménytípus → boríték → előnézet → nyomtatás → mentés**.

- **Címzett**: a keresőmezőbe gépelve (ékezet nélkül is) a címjegyzékből választhat; üres mezőnél a
  legutóbb használt címzettek jelennek meg. „Beillesztés…”: vágólapról bemásolt cím felismerése – a
  javasolt mezőket mentés előtt ellenőrizni kell. „Címjegyzékbe”: a címzett mentése/frissítése
  (ismétlődésvizsgálattal).
- **Irányítószám és település**: irányítószám beírásakor a település magától kitöltődik a Magyar Posta
  beépített irányítószám-jegyzéke alapján; ha több település tartozik hozzá, a település mező listájából
  választhat. Egyetlen irányítószámú település beírásakor az irányítószám töltődik ki. A kézzel beírt
  települést a program nem írja felül, de jelzi, ha nem illik az irányítószámhoz. Ugyanígy működik a
  Címjegyzékben, a Feladóknál, cím beillesztésekor és tömeges importnál. A jegyzék a Beállításokban
  frissíthető (saját XLSX/CSV vagy a beépített változat).
- **Közterület (utcanév)**: a „Közterület neve” mezőbe gépelve legördül a település közterületeinek
  listája, és gépelés közben szűkül (ékezet nélkül is, a név bármely szavára). ↓ / ↑ lépked, Enter vagy
  kattintás választ, Esc bezárja; a mező végi nyíl (vagy üres mezőben a ↓) a teljes listát nyitja. Választáskor
  a jelleg (utca, út, tér …) is kitöltődik, és ha az irányítószám még üres és az utcához egyetlen
  irányítószám tartozik, az is. Ha a teljes megnevezést írja be (pl. „Kossuth Lajos utca”), a mezőből kilépve
  a jelleg a Jellege mezőbe kerül. Budapest, Miskolc, Debrecen, Szeged, Pécs és Győr közterületei a Posta
  utcajegyzékéből származnak (irányítószámmal: Budapesten a kerület irányítószáma szűri a listát), a többi
  településé az OpenStreetMapből (© OpenStreetMap-közreműködők) – egy-egy utca hiányozhat; a lista csak
  segítség, bármi kézzel is beírható.
- **Küldeménytípus**: közönséges, ajánlott, ajánlott tértivevényes, hivatalos irat, nemzetközi
  ajánlott, nemzetközi tértivevényes (CN 07). A Tértivevény mindig Ajánlottal együtt jár.
  Kiegészítők: elsőbbségi, saját kézbe, értéknyilvánítás, elektronikus kézbesítési igazolás.
- **4. rovat**: a feladóvevény „tértivevény/kézbesítési igazolás kézbesítési címzettje” rovata csak
  akkor töltődik ki, ha bejelöli, és ha van e-mail-cím vagy a feladótól eltérő visszaküldési cím
  (a nyomtatvány 4. lábjegyzete szerint).
- **Boríték**: C7, C6, C6/5, DL, C5, C4, C3, B6, B5, B4, Monarch, US #10 vagy egyedi méret.
  Ablakos borítéknál a cím belső A4-es címiratra kerül. Kapcsolható: feladó, címzett, logó, postai jelzések.
- **Küldeményazonosító**: a program **nem generál** azonosítót. Írja be a Postától kapottat, vagy az
  „Importáltból…” gombbal válassza a következő szabad, korábban importált azonosítót (megerősítéssel).
- **Előnézet** fülei: Boríték, Feladóvevény, Tértivevény, Etikett, Összes. Az előnézet ugyanazt a
  geometriát rajzolja, mint a PDF és a nyomtatás. Eszköztár: nagyítás (Ctrl + görgő), Igazítás, 1:1
  (képernyő-kalibrációval valós méret), vonalzó, rács, zónák (nem nyomtatódnak), háttér, nyomtatási
  terület, „Csak nyomtatandó” (pontosan az, ami papírra kerül).
- Az előnézet alatt a program jelzi a hibákat és figyelmeztetéseket (hiányzó irányítószám, túl hosszú
  szöveg, kicsinyített betű, levágott sor, nem nyomtatható terület stb.).

### Nyomtatás (Ctrl+P)

Az „Összes nyomtatása” lépésenként nyomtat (boríték, feladóvevény, CN 07 …). **Minden lépés előtt
megáll**: mutatja a tálcát, a behelyezés módját (grafikus adagolási útmutatóval) és a figyelmeztetéseket.
A papír betétele után indítsa a nyomtatást. A végén a program megkérdezi, ténylegesen rendben
kinyomtatódott-e minden – a „nyomtatási sorba küldve” és a „nyomtatva (megerősítve)” külön állapot.
A „Feladva” állapotot a Küldeménynaplóban állíthatja be.

A program **nem helyettesít** papírméretet: ha a nyomtató nem fogadja el a kért méretet, a
nyomtatási ablakban figyelmeztetés jelenik meg.

### PDF (Ctrl+Shift+P)

Módok: teljes nyomtatvány (háttérrel) vagy csak az adatok. Az oldalméret mindig pontosan a
dokumentum mérete; több dokumentum vegyes oldalmérettel egy fájlba kerül, vagy dokumentumonként külön.
A fájlnév a Beállításokban megadott sablon szerint készül, pl.
`2026-12-04_KoszeghyArt_Mintavaros_Onkormanyzat_Boritek_C5.pdf`. A kalibráció a PDF-ben nem érvényes.

### Gyorsbillentyűk

| Billentyű | Művelet |
|---|---|
| Ctrl+N | Új (küldemény, címzett vagy feladó – az aktuális oldaltól függően) |
| Ctrl+S | Mentés (az aktuális oldalon) |
| Ctrl+P | Nyomtatás |
| Ctrl+Shift+P | PDF-export |
| Ctrl+F | Keresés (címzett az Új küldeménynél, címjegyzék, napló) |
| Ctrl+Z / Ctrl+Y | Visszavonás / mégis (sablonszerkesztő) |
| Ctrl+C / Ctrl+V / Ctrl+D / Del | Elem másolása / beillesztése / kettőzése / törlése (sablonszerkesztő) |
| Nyilak (Shift+nyilak) | Kijelölt elem mozgatása 0,1 mm-rel (1 mm-rel) (sablonszerkesztő) |

### Borítéknyomtatás

A „Borítéknyomtatás” menüpont az Új küldemény egyszerűsített változata: közönséges levélként indul, és
csak a borítékot (ablakos borítéknál a címiratot) nyomtatja, feladóvevény nélkül. Gyors címzéshez.

### Üres hivatalos nyomtatvány

A „Postai nyomtatványok” oldalon az „Üres nyomtatvány PDF…” gomb a letöltött hivatalos nyomtatványt
(elő- és hátoldal) pontos méretben, kitöltés nélkül menti PDF-be.

## 3. Címjegyzék

Keresés ékezetfüggetlenül, kategóriák (önkormányzatok, polgármesteri hivatalok, kormányhivatalok,
állami főépítészek, hatóságok, tervezőirodák, megrendelők, magánszemélyek, egyéb), kedvencek,
legutóbb használtak. Egy címzetthez több cím tartozhat (pl. központ és postafiók).
Import: CSV (UTF-8 vagy Windows-1250, `;`/`,`/tab elválasztó), XLSX, vCard; oszlop-hozzárendeléssel,
előnézettel, hibás és ismétlődő sorok kizárásával, menthető importprofillal. Export: XLSX/CSV.
„Ismétlődések keresése”: azonos nevű és című bejegyzések összevonása.

## 4. Tömeges levelezés

1. **Előkészítés**: Excel/CSV betöltése (importvarázsló) vagy címjegyzék-kategória. Sorok kizárhatók.
   Közös beállítások: feladó, típus, boríték, projekt, iktatószám; a fájl oszlopai soronként felülírhatják
   (típus, boríték, iktatószám, azonosító). „Küldemények létrehozása”: egy kötegbe kerülnek.
2. **Kötegek**: csoportos nyomtatás dokumentumtípusonként (papírcsere-szünetekkel). Megszakítás után a
   „Csak a még nem nyomtatottak” bejelölésével folytatható. PDF-export (egy fájl vagy küldeményenként),
   feladójegyzék (XLSX/CSV), etikettív.
3. **Etikettív**: A4 ív sor/oszlop számmal, etikettmérettel, közökkel, margókkal; kezdőpozícióval a
   részben felhasznált ívhez. **Figyelem**: részben felhasznált ív újbóli behúzása a nyomtatóban
   leválást okozhat; a Xerox kézikönyve csak teljes ívet enged (161., 186. o.).

## 5. Kalibráció

A nyomtatók mechanikai eltérése (eltolás, méretarány, kis elforgatás) tálcánként és papírméretenként
különbözhet. **Nyomtatók és kalibráció → Kalibrációs varázsló**:

1. Válassza a nyomtatási profilt (nyomtató + tálca + adagolás) és a dokumentumot/papírméretet.
2. Nyomtassa ki a tesztoldalt (kalibráció nélkül): sarokjelek, „A” és „B” célkereszt, mm-skála,
   100 mm-es szakaszok, adagolási nyíl.
3. Mérje meg vonalzóval (a lapot olvasási helyzetben tartva): az „A” kereszt távolságát a bal és a
   felső éltől, a vízszintes és a függőleges szakasz hosszát, és a vízszintes szakasz ferdeségét.
4. „Korrekció számítása”, majd szükség szerint finomítás 0,1 mm-es lépésekben.
5. Ellenőrző nyomat a korrekcióval, majd mentés.

A kalibráció kulcsa: nyomtató + illesztőprogram + tálca + papírméret + sablon + adagolási irány
(„általános” kalibráció: minden sablonra az adott papírméreten). A program a mért értékeket elforgatott
adagolásnál a fizikai lapra számítja át. **A pontosságot csak a valós nyomaton végzett mérés igazolja.**

Képernyő 1:1 nézet: Beállítások → Megjelenés → mérje meg a 100 mm-es sávot a monitoron.

## 6. Sablonszerkesztő

- Beépített sablonok: borítékok (Helyes címzés 4.0 szerinti zónákkal), feladóvevény, CN 07, A4 címirat
  ablakos borítékhoz, etikettek. Ezek nem írhatók felül: a „Szerkeszthető másolat” saját sablont készít,
  amelyet a „Használat a beépített helyett” gombbal (vagy feladónként) állíthat be alapértelmezésnek.
  A programfrissítés a saját sablonokat és a kalibrációkat nem írja felül.
- Elemek: statikus szöveg, adatmező, többsoros mező, jelölőnégyzet, X/pipa jel, vonal, téglalap, kép,
  logó, küldeményazonosító, vonalkód (csak engedéllyel). Tulajdonságok mm-ben (0,1 mm),
  forgatás, betű, szín, igazítás, sortáv, max. sor/karakter, tördelés, kicsinyítés, feltétel
  (pl. `service.returnReceipt && !recipient.domestic`), látható/nyomtatandó, zárolás, rétegsorrend.
- Mozgatás egérrel (illesztés 0,1/0,5/1/5 mm-re; Alt: illesztés nélkül), nyilakkal 0,1 mm
  (Shift: 1 mm). Többes kijelölés Ctrl+kattintással. Másolás/beillesztés/kettőzés, visszavonás.
- Háttér: PNG/JPEG/TIFF/PDF; kivágás, forgatás (0/90/180/270°), ferdeség-korrekció (kis szög),
  méretarány (két pont távolsága alapján), valós méret, átlátszatlanság.
  Perspektíva-torzítás javítása nincs (lásd: Nem ellenőrzött funkciók).
- Sablon-csomag (`.ppsablon`): JSON + háttérfájlok + metaadatok (verzió, forrás URL, hivatalos
  nyomtatványverzió, utolsó ellenőrzés dátuma).

## 7. Küldeménynapló

Szűrés szöveg, állapot, típus, feladó, projekt és dátum szerint. Állapotok: Piszkozat, Nyomtatásra
előkészítve, Nyomtatási sorba küldve, Nyomtatva (megerősítve), Feladva, Kézbesítve, Sikertelen
kézbesítés, Visszaérkezett. Megnyitás, másolás újként (azonosító nélkül), újranyomtatás, nyomkövetés
(posta.hu), kézbesítési igazolás csatolása, nyomtatási napló, feladójegyzék.

## 8. Azonosítók és ePostakönyv

- Azonosítók importálása szövegből vagy fájlból (TXT, CSV, XLSX, ePostakönyv PDF). A program
  ellenőrzi a formátumot (belföldi 16 karakter, nemzetközi UPU S10) és az ellenőrző számjegyet, és
  nyilvántartja a felhasznált/szabad azonosítókat.
- ePostakönyv: a weboldal megnyitása (a program nem automatizálja és nem használ nem dokumentált
  interfészt). Kézbesítési igazolások (PDF) importálása mappából: a fájlnévben vagy a PDF szövegében
  talált azonosító alapján a küldeményhez rendeli és „Kézbesítve” állapotba teszi.
- EFJ XML-export: **kísérleti**, a Beállításokban kapcsolható be. A Posta specifikációja (8.16 XSD)
  szerint készül, de használatához a Posta hozzájárulása és mintafájl-jóváhagyás szükséges.

## 9. Adatok és mentés

- Adatok helye: `%APPDATA%\PostaPrint` (hordozható módban a program melletti `Adatok` mappa).
  Az adatbázis mindig helyi lemezen van: **hálózati megosztáson (SMB/NAS) a program nem nyitja meg**,
  mert több gépről egyszerre használt SQLite adatvesztést okozhat. Többfelhasználós használathoz
  kliens–szerver megoldás kellene (nem része ennek a verziónak).
- Biztonsági mentés: automatikus (alapértelmezés: naponta, indításkor), kézi, verziózott (megőrzött
  darabszám), másodlagos hely (pl. NAS). Visszaállítás előtt a jelenlegi állapotról is mentés készül.
- Minden adat exportálható (XLSX), és egy lépésben törölhető (előtte automatikus mentés).
- Napló: `Naplo` mappa (hibák, nyomtatási események). Telemetria nincs.
