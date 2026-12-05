# Nem ellenőrzött funkciók, korlátok és egyszerűsítések

Ez a dokumentum őszintén felsorolja, mi **nem** lett valós környezetben kipróbálva, és hol egyszerűsít
a program az eredeti specifikációhoz képest.

## Valós eszközön nem tesztelt

- **Fizikai nyomtatás**: a fejlesztés során egyetlen lap sem lett nyomtatóra küldve. A Windows
  nyomtatási útvonal a szimulált nyomtatón (XPS/PDF) futott; a Xerox nyomtató sorával (Microsoft IPP
  Class Driver, nem a Xerox saját illesztője) csak a nyomtatási jegy validálása történt meg (méret, tálca, papírtípus – lásd a Xerox-útmutatót).
  A tényleges papírra kerülés és a pontosság ellenőrizetlen. Lásd: Hardverteszt-ellenőrzőlista.
- **Hátoldal**: teljes nyomtatványnál (üres papírra) a feladóvevény hátoldala is nyomtatódik –
  kétoldalas profilnál a lap másik oldalára, egyébként külön lapként. Kétoldalas nyomtatás egyedi
  méretű lapon a Xeroxon nem lett kipróbálva.
- **Xerox adagolási útmutató**: a kézikönyv alapján készült; a boríték fülének iránya a kézikönyvben
  csak ábrán szerepel.
- **Kalibráció pontossága**: a számítás (eltolás, méretarány, forgatás, elforgatott adagolás
  átszámítása) egységtesztekkel ellenőrzött, a fizikai pontosság nem.
- **Letöltés a posta.hu-ról**: az URL-ek a 2026. decemberi állapotot tükrözik; a fejlesztés során a
  fájlok letöltése és geometriája ellenőrizve lett, de a Posta bármikor módosíthatja őket.
- **Telepítő**: a csendes telepítés, újratelepítés, idegen mappa elutasítása és az eltávolítás
  (csak a telepített fájlok törlése) ideiglenes mappán ki lett próbálva; az interaktív varázsló és a
  parancsikonok létrehozása tiszta Windows-on nem.

## Egyszerűsítések

- **Perspektíva-korrekció** (fotózott nyomtatvány): nincs. Háttérképhez forgatás (90°-onként),
  kis szögű ferdeségkorrekció, kivágás és méretarány (két pont távolsága alapján) áll rendelkezésre.
  Beolvasáshoz síkágyas szkennert használjon.
- **Referenciapontok** a háttér illesztéséhez: két pont távolsága alapján méretarány; teljes
  többpontos illesztés nincs.
- **Többfelhasználós használat**: nincs (SQLite, helyi lemez). Hálózati megosztásról a program
  nem nyitja meg az adatbázist.
- **ePostakönyv**: csak a weboldal megnyitása, fájlimport és -export; automatizálás nincs
  (nincs nyilvános API).
- **EFJ XML-export**: kísérleti; a Posta 8.16-os XSD-jével validálva (a fejlesztés során), de
  beküldés előtt a Posta jóváhagyása szükséges. Csak belföldi nyilvántartott tételeket kezel.
- **Vonalkód**: Code 128 – csak a Posta engedélyével kapcsolható be; a Posta által előírt
  vonalkód-specifikációt (méret, csendes zóna, nyomtatási minőség) a program nem tudja garantálni.
- **Sárga tértivevényjelző**: a program csak a helyét jelöli a borítékon (postai jelzések zóna);
  a jelző specifikációja nem ismert, saját nyomtatása nem támogatott.
- **Régi belföldi tértivevénylap**: nincs beépített sablon (2021 óta nem használható).
- **Irányítószám-adatbázis**: a Magyar Posta jegyzéke a build idején érvényes változat; a település
  kitöltése az irányítószám szintjén történik. Nagyvárosokban az utca alapján járó irányítószám-javaslat
  (utcajegyzékből) nincs megvalósítva.
- **Címfelismerés (beillesztés)**: heurisztikus; a javaslatot mindig ellenőrizni kell.
- **PDF-szövegkinyerés** (azonosítók ePostakönyv-PDF-ből): csak egyszerű kódolású szöveg;
  képként tárolt PDF-ből nem olvas.
- **Képernyő 1:1 nézet**: a Windows méretezési beállításától függ; a Beállításokban kalibrálható.

## Bizonytalan értékek (beállíthatók)

- Borítékzónák pontos x/y helyzete (a Helyes címzés csak szabályokat ad): sablonban szerkeszthető.
- Ablakos boríték ablakának helye: sablonban szerkeszthető.
- Etikettív-méretek: szerkeszthetők és menthetők.
- Nyomtatók nem nyomtatható szegélye: a Xerox-értékek a kézikönyvből; más nyomtatóhoz a képességek
  lekérdezéséből vagy kézzel.
- Utcanév-javaslatok a hat nagyvároson kívül: OpenStreetMap-adatok (a `tools/build-street-data.py`
  készíti); hiányzó vagy eltérő írásmódú közterület, közelítő irányítószám-hozzárendelés előfordulhat. A
  frissítéshez a szkriptet új kivonattal kell újrafuttatni.
