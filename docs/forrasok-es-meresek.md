# Források, mérések és tervezési döntések

Ez a dokumentum rögzíti, hogy a beépített sablonok és alapértékek honnan származnak.
Minden itt szereplő szám a megadott forrásból származik; ahol nincs igazolt érték, azt
**ELLENŐRIZENDŐ** jelöli, és a programban szabadon módosítható paraméter.

Letöltés és elemzés dátuma: 2026-12-04.

## 1. Könyvelt küldemény feladóvevénye (3000220)

Forrás: https://www.posta.hu/static/internet/download/3000220__Feladoveveny_2023-v24_kitoltheto.pdf

- PDF 1.6, QuarkXPress 18.6, létrehozva 2024-05-21. A fájlnév „2023-v24”, a tényleges kiadás a PDF
  metaadatai szerint 2024. május.
- 2 oldal, mindkettő A4 fekvő (297 × 210 mm) lap, amelyen a nyomtatvány szaggatott vágóvonalakkal
  és ollójelekkel szerepel.
- Vágóvonalak (1. oldal, előlap): x = 64,42 és 229,55 mm; y = 45,11 és 164,11 mm.
  **Nyomtatvány mérete a PDF szerint: 165,13 × 119,00 mm.** Ez a PDF-geometria, nem a fizikai
  postai nyomtatvány igazolt mérete (ELLENŐRIZENDŐ vonalzóval egy valódi példányon).
- Hátlap (2. oldal) vágóvonalai: x = 64,77 és 229,90 mm (0,35 mm-rel eltolva), y azonos.
  Ezért a sablon oldalanként külön kivágási origót tárol.
- AcroForm-mezők (oldalkoordináta → nyomtatványkoordináta = oldal − (64,42; 45,11)):

| PDF mező | Jelentés (rendereléssel ellenőrizve) | x | y | sz | m | betű | max. hossz |
|---|---|---|---|---|---|---|---|
| Check Box2 | Ajánlott | 23,71 | 20,94 | 4,08 | 4,09 | | |
| Check Box3 | Tértivevény | 43,35 | 20,92 | 4,12 | 4,08 | | |
| Check Box5 | Hivatalos irat | 65,81 | 20,95 | 4,02 | 4,02 | | |
| Text4 | Értesítő (hivatalos irat értesítő típusa) | 80,86 | 20,94 | 10,03 | 4,05 | 12 | |
| Check Box6 | Csomag | 130,15 | 20,92 | 4,06 | 4,06 | | |
| Check Box7 | SK (saját kézbe) | 141,45 | 20,92 | 4,00 | 4,05 | | |
| Check Box8 | PRI (elsőbbségi) | 148,11 | 20,96 | 4,03 | 4,00 | | |
| Check Box9 | Értéknyilvánítás | 143,06 | 26,42 | 4,00 | 4,04 | | |
| Text10 | Feladó neve | 25,65 | 25,69 | 89,55 | 5,30 | 12 | 35 |
| Text11 | Feladó címe, 1. sor | 25,57 | 31,00 | 89,71 | 5,76 | 12 | 35 |
| Text12 | Feladó címe, 2. sor | 18,49 | 36,70 | 96,87 | 5,30 | 12 | 35 |
| Text13 | Tértivevény/kézbesítési igazolás címzettje, címe (e-mail vagy postai cím) | 17,95 | 45,78 | 97,17 | 4,14 | 8 | 50 |
| Text14 | Címzett neve | 26,65 | 50,93 | 88,55 | 5,23 | 11 | 40 |
| Text15 | Címzett címe, 1. sor | 26,73 | 56,40 | 88,48 | 5,22 | 11 | 40 |
| Text16 | Címzett címe, 2. sor | 18,42 | 61,60 | 96,94 | 5,11 | 11 | 40 |

- A pontozott sorok alapvonala a mező alsó éle felett kb. 0,9 mm-rel van; a szöveg alapvonala
  ezért a mezőtéglalap alja − 0,9 mm.
- A PDF rajzai két, egymást átfedő vonalkészletet tartalmaznak; a látható, a mezőkhöz illeszkedő
  keret: 55,88–153,53 mm (oldalkoordinátában), sorhatárok 65,7 / 70,5 / 95,9 / 112,7 mm.
- A „Méret/Tömeg”, „Feladási díj”, „Felvételi idő”, „Küldeményazonosító”, „Felvevő aláírása” rovatokat
  a postai ügyintéző tölti ki: a sablon ezeket alapértelmezésben üresen hagyja.
- Hátlapi lábjegyzetek (rövidítve):
  - 2: Hivatalos irat csak jogszabályban meghatározott eljárásban, és papíron csak az ePostakönyv
    nem működése esetén tölthető.
  - 4: A tértivevény/kézbesítési igazolás címzettje rovat belföldi tértivevényes levélnél, illetve
    hivatalos iratnál tölthető; postai címet csak akkor kell megadni, ha a nyomtatott kézbesítési
    igazolás visszaküldési címe eltér a feladó címétől. **A program ezt a rovatot alapértelmezésben
    nem tölti ki automatikusan**, csak ha a felhasználó a küldeménynél kifejezetten bekapcsolja.

## 2. Nemzetközi tértivevény CN 07 (3000400)

Forrás: https://www.posta.hu/static/internet/download/3000400.pdf

- PDF MediaBox 173 × 125 mm, **TrimBox 153,0 × 105,8 mm** (origó a MediaBoxban: 10,00; 9,58 mm).
- Más források 152 × 107 mm-t adnak meg. A program a PDF TrimBox értékét használja, ELLENŐRIZENDŐ
  jelöléssel, szabadon módosíthatóan.
- Mezők a TrimBoxhoz viszonyítva (a PDF vektoros téglalapjaiból):
  - Küldemény címadatai doboz: 15,0; 21,4; 62,0 × 21,0
  - Levél: 15,0; 45,4 (4 × 4) · Elsőbbségi: 41,0; 45,4 · Csomag: 61,0; 45,4
  - Ajánlott: 15,0; 51,4 · Értéknyilvánítás: 41,0; 51,4
  - Összeg számjegydobozok: 50,5–75,0; 57,2 (3,5 × 3,5) · Postautalvány: 15,0; 63,4
  - Visszaküldési cím doboz: 82,1; 50,2; 55,9 × 34,1 (NÉV, RENDELTETÉSI HELY, UTCA/HÁZSZÁM,
    IRÁNYÍTÓSZÁM sorok kb. 8,5 mm-es osztással), ország sor alatta, előnyomtatva
    „Magyarország – HUNGARY”.
  - Küldeményazonosító sor: kb. 15,0; 16,5 (a felirat raszterképéből becsülve, ELLENŐRIZENDŐ)
  - „kézbesítették / kifizették / kelt / átvevő aláírása” rovatokat a rendeltetési posta tölti ki.

## 3. Régi belföldi tértivevénylap

2021. január 1. óta belföldi levélhez nem használható. Nincs megbízható, aktuális forrás a
geometriájához, ezért **beépített geometria nincs**: csak felhasználói (egyedi) sablonként
hozható létre. A munkafolyamat (új küldemény, tömeges nyomtatás) nem kínálja, és nincs olyan beállítás,
amely bekapcsolná: belföldön a tértivevény a feladóvevényen és a borítékon jelölt különszolgáltatás.

## 4. Helyes címzés (HU_Helyes_cimzes_2024_08.pdf)

A fájl neve 2024_08, a borító szerint **4.0 verzió, Budapest, 2026. május**.

- Feladó: bal felső sarok, a felső éltől számított **40 mm**-es sávban (2.5.1).
- Bérmentesítés: jobb felső sarok, **74 mm** széles (a magasság a szövegben nincs megadva,
  az ábrák szerint a 40 mm-es sáv) (2.5.2).
- Kódolósáv: alsó **15 mm** teljes hosszban, fehér vagy homogén világos (2.5.5). A posta.hu
  weboldala az oldalsó 15 mm szabadon hagyását is kéri; a program ezt is alapértelmezett zónaként kezeli.
- Postai jelzések: az előlap bal alsó részén (vagy jobb alsón, ha a cím balra kerül), a kódolósáv
  felett, a címtől legalább **5 mm** csendes zónával (2.5.3).
- Címtartomány: jobb alsó rész; alatta és tőle jobbra nem lehet szöveg/grafika; körülötte 5 mm
  csendes zóna (2.5.4, 21. ábra). Pontos x/y koordináta nincs megadva: a program alapértelmezett
  elrendezése ezekből a szabályokból számol, és szerkeszthető.
- Betű: Arial vagy Univers, legalább **10 pt**, ajánlott **12 pt**; nem félkövér/dőlt/aláhúzott;
  fekete; balra igazított; szimpla vagy legfeljebb 1,5-es egyenletes sortáv; üres sor nélkül;
  soronként egy címelem, csak a név lehet többsoros (2.9.2).
- Címzési sorrend (belföld): név → település → közterület + házszám (vagy „Pf. 123”) →
  irányítószám külön, utolsó sorban (1.2.2, 2. ábra).
- Postafiók: postafiókszám a címsor, a postafiókot üzemeltető posta irányítószámával; ilyenkor
  utcacímet nem kell írni (2.8 e).
- Rövidítések: „u.”, „krt.”, „hrsz.”, „ép.”, „lph.”, „em.”, „Pf.” megengedett; „út”, „útja”,
  „sétány”, „tér”, „tere” nem rövidíthető (2.8 c–d). Házszám vezető nulla nélkül (2.9.3 e).
- Külföld: név → utcacím → irányítószám és település egy sorban → ország magyarul (angolul is
  ajánlott). A szöveg (1.2.3 d) nagybetűs települést és országot ír elő, a 10. ábra nem – a program
  a szöveges előírást követi (ebben a verzióban mindig nagybetűs; felületi kapcsoló nincs, a sablonban
  saját mezővel eltérő formátum is kialakítható).
- Nagy (C5-nél nagyobb, max. 324 × 229 × 24 mm) küldemények: legalább 10 pt, balra zárt,
  5 mm csendes zóna a cím körül, feladó betűmérete kisebb, mint a címzetté (1.2.4).
- Gépi feldolgozhatóság: hossz 125–324 mm, magasság 85–229 mm (p. 15). A C7 (81 × 114) és a
  C3/B4 ezen kívül esik: a program figyelmeztet.
- Ablakos boríték: ajánlott ablak 45 × 90 mm, minimum 35 × 90 mm, az ablak a címtartományban;
  körülötte 5 mm (2.6). Az ablak x/y helyzete nincs megadva → borítékonként beállítható.
- Saját előállítású vonalkódos azonosító és nyomtatvány: külön műszaki specifikáció szerint,
  bevizsgálás („Megfelelt” jegyzőkönyv) után, Postával kötött szerződés alapján (3.1; EFJ 48. o.).
  **Ezért a program alapértelmezésben nem nyomtat vonalkódot**, csak a beállításokban
  a jóváhagyás tényének rögzítése után.

## 5. Tértivevény (https://www.posta.hu/level/kulonszolgatatasok/tertiveveny)

- 2021-01-01 óta a papír tértivevénylap belföldi levélhez nem használható; a feladás EFJ-vel vagy
  a könyvelt küldemény feladóvevényével / papíralapú feladójegyzékkel történik.
- A **sárga tértivevényjelzőt** továbbra is alkalmazni kell a borítékon (méret, specifikáció: nem
  található → a program csak a helyét jelöli, saját nyomtatása tiltott alapértelmezésben).
- Kézbesítési igazolás: tételenkénti, digitálisan aláírt PDF beágyazott XML-lel; visszaküldési
  csatorna az EFJ `tv_mod` mezőjében (1 papír, 2 FTP, 3 e-mail, 4 Hivatali kapu/Cégkapu,
  5 posta.hu/ePostakönyv). Papíron csak e-mail vagy papír választható.
- Visszaküldési cím: belföldi postai cím; telefon, adószám, kettős címzés nem szerepelhet.

## 6. ePostakönyv / EFJ

- Súgó: https://www.posta.hu/sugo_web_efj ; specifikáció: Elektronikus_Feladojegyzek_I_Level_
  kuldemenyek (v8.15, hatályos 2026-05-01; v8.16 hatályos 2027-01-01), XSD level_ver8.14/8.16.
- **Nincs nyilvánosan dokumentált API.** Beküldés: e-mail, sFTP/FTPS, USB, Hivatali kapu/Cégkapu,
  vagy az alkalmazás. A program ezért csak fájlalapú importot/exportot és a weboldal megnyitását kínálja.
- A specifikáció a Posta tulajdona; használatához a Posta előzetes hozzájárulása, első használat
  előtt mintafájl jóváhagyása szükséges (bevizsgalo@posta.hu). Az EFJ XML-export ezért a
  programban **kísérleti, alapértelmezésben letiltott** funkció.
- Az alkalmazás tömeges címfeltöltése .xls/.xlsx/.csv/.xml fájlt fogad, de a pontos oszlopsorrend
  csak a bejelentkezett felületen letölthető mintában található → nem építettük be, a felhasználó
  importprofilként állíthatja be.
- Kódok: `A_111_LEV` levél, `A_15_HIV` hivatalos irat; `K_AJN` ajánlott, `K_TEV` tértivevény,
  `K_SKZ` saját kézbe.

## 7. Küldeményazonosítók

- **Belföldi (RL, KR, RU, KA, RB): 16 karakter** – 2 betű + 4 jegyű (felvevő posta / tartomány)
  irányítószám + 9 jegyű sorszám + 1 ellenőrző számjegy. Ellenőrző számjegy: a 9 jegyű sorszám
  súlyai 3,1,3,1,3,1,3,1,3, összeg **mod 10** (maga a maradék). Példák: 010001234 → 3,
  000000021 → 5, 003170348 → 8.
- **Nemzetközi (RR, UA, L?): 13 karakter, UPU S10**: 2 betű + 8 jegy + ellenőrző + „HU”;
  súlyok 8,6,4,2,3,5,9,7; 11 − maradék; 10 → 0, 11 → 5. Példa: 47312482 → 9.
- A program **soha nem generál** azonosítót; importáláskor ellenőrzi a formátumot és figyelmeztet.
- Nyomkövetés: https://www.posta.hu/nyomkovetes/nyitooldal?searchvalue=<azonosító> (a mezőt
  kitölti, a keresést a felhasználónak kell elindítania).

## 8. Xerox VersaLink C7125 (VersaLink C71XX MFP User Guide)

Forrás: https://download.support.xerox.com/pub/docs/VLC70XX/userdocs/any-os/en_GB/VersaLink_C71XX_mfp_ug_en-US.pdf

- Kézi adagoló (Bypass, „Tray 5”): egyedi méret **105 × 135 – 297 × 432 mm** (166. o.);
  100 lap 80 g/m²; boríték 75–90 g/m² (163. o.).
- Kézi adagoló borítékok: DL, C6, C5, 6×9, 9×12, Monarch, No. 9, No. 10 (165. o.). **C4 nem szerepel.**
- Boríték a kézi adagolóban: fülével felfelé (címoldal lefelé), hosszú éllel előre; a meghajtóban
  fekvő tájolás; nyitott fülnél „Kép elforgatása 180°” (183., 239. o.). A fül élének iránya csak
  ábrából következtethető → ELLENŐRIZENDŐ.
- Ablakos, fémkapcsos, öntapadó csíkos borítékot a kézikönyv tiltja (161., 182. o.). Borítékra csak egyoldalas nyomtatás.
- Egyéb papír a kézi adagolóban egyoldalas nyomtatáshoz: **nyomtatandó oldallal lefelé**;
  hosszú él adagolásnál a lap teteje hátrafelé, rövid élnél jobbra (176–179. o.).
- Opcionális borítéktálca (az 1. tálca helyére): Monarch, No. 10, DL, C5; egyedi 148 × 98 –
  241 × 162 mm; kapacitás 50 (185. o.; a 265. o. 60-at ír – a konzervatív 50-et használjuk);
  boríték címoldallal lefelé, fül zárva, balra (185. o.).
- 1–4. tálca: boríték nem; egyedi méret 139,7 × 182 – 297 × 432 mm (166. o.).
- Nyomtatható terület: vezető éltől 4 mm, oldalaktól és a hátsó éltől 2 mm (266. o.).
- Kétoldalas: max. 169 g/m², boríték és etikett csak egyoldalas.
- Etikett: lézeres, teljes ív, csak egyszer adagolható, hiányos/felpöndörödött ívet tilos (161., 186. o.).
- Egyedi méretet a meghajtóban és a kezelőpanelen is azonos méretre kell beállítani (155–157. o.).

## 9. Technológiai döntések

- .NET 10 LTS, WPF (Fluent téma, világos/sötét), MVVM (CommunityToolkit.Mvvm, MIT).
- SQLite: Microsoft.Data.Sqlite (MIT) + Dapper (Apache-2.0); saját sémamigráció.
- PDF írás és hivatalos PDF vektoros beágyazása: PDFsharp **6.2.4 (MIT)**. Figyelem: a PDFsharp 6.5.0 NuGet-csomag licence AGPL-3.0-only, és futás közben licencet ellenőriz – ezért a verzió rögzítve van; frissítés előtt a licencet ellenőrizni kell.
- PDF raszterizálás előnézethez és nyomtatáshoz: a Windows beépített `Windows.Data.Pdf` API-ja
  (nincs külső függőség).
- XLSX: ClosedXML (MIT). CSV és vCard: saját olvasó.
- Telepítő: saját, felhasználói szintű telepítő (`PostaPrint-<verzió>-Setup.exe`, nincs rendszergazdai jog,
  nincs harmadik féltől származó licencfeltétel). A WiX v6+ „Open Source Maintenance Fee” EULA-ja
  miatt nem használjuk.
- A hivatalos postai PDF-ek (a Magyar Posta szellemi tulajdona) nincsenek a forrástárolóban: a build
  (`DownloadOfficialForms` MSBuild-cél) a hivatalos URL-ről tölti le őket, és a program mellé teszi
  (`BeepitettNyomtatvanyok`). A felhasználó által letöltött vagy importált példány elsőbbséget kap.
- Szövegtördelés: egyetlen elrendezési lépés (`LayoutEngine`) a betűtípusfájl metrikáiból számolt
  szélességekkel; az előnézet, a PDF és a nyomtatás ugyanazt a mm-alapú megjelenítési listát rajzolja.
- A kalibráció kizárólag a nyomtatási backendben alkalmazott transzformáció, kulcsa:
  nyomtató + illesztő + tálca + papírméret + sablon + adagolási irány. A sablon nem tárolja.
