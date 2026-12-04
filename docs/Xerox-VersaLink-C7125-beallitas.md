# Xerox VersaLink C7125 – beállítási útmutató

Forrás: Xerox VersaLink C71XX MFP User Guide
(https://download.support.xerox.com/pub/docs/VLC70XX/userdocs/any-os/en_GB/VersaLink_C71XX_mfp_ug_en-US.pdf).
Az oldalszámok erre a kézikönyvre utalnak. **Az itt leírt beállítások a kézikönyvön alapulnak; valós
nyomtatón nem lettek kipróbálva** – a Hardverteszt-ellenőrzőlistával ellenőrizze őket.

## 1. Illesztőprogram

- A Windows a nyomtatót gyakran a beépített „Microsoft IPP Class Driver”-rel telepíti. Ez működik, de a
  tálcák neve általános (pl. „Bypass As Manual”), és egyedi papírméretet nem mindig fogad el.
- Ajánlott a Xerox saját V4/PCL6 illesztője (Xerox Global Print Driver vagy VersaLink C7100 driver).
  Illesztőcsere után a kalibrációt újra el kell végezni (a kalibráció kulcsa tartalmazza az illesztő nevét).
- A PostaPrint a papírméretet és a tálcát a Windows nyomtatási jegyben (PrintTicket) kéri. Ha az
  illesztő más méretet fogad el, a nyomtatási ablak figyelmeztet; a program nem helyettesít A4-gyel.

### Illesztő-ellenőrzés (csak nyomtatási jegy validálása, nyomtatás nélkül) – 2026-12-04

A fejlesztői gépen telepített „VersaLink C7125 Color MFP” sor (Microsoft IPP Class Driver) PrintTicket-
validálásának eredménye. **Nyomtatási feladat nem lett elküldve**; ez csak azt mutatja, hogy az illesztő
elfogadja-e a kért beállításokat.

| Kérés (kézi adagoló, „Bypass As Manual”) | Elfogadott méret | Megjegyzés |
|---|---|---|
| Feladóvevény 165,13 × 119 mm | 165,1 × 119 mm | egyedi méret (psk:CustomMediaSize) |
| CN 07 153 × 105,8 mm | 153 × 105,8 mm | egyedi méret |
| DL boríték 220 × 110 mm | 110 × 220 mm (ISO DL, fekvő tájolással) | papírtípus: EnvelopeMedia |
| C5 boríték 229 × 162 mm | 162 × 229 mm (ISO C5, fekvő tájolással) | papírtípus: EnvelopeMedia |
| C6 boríték 162 × 114 mm | 162 × 114 mm | egyedi méret (a meghajtóban nincs ISO C6) |

Tanulságok, amelyek a programba be vannak építve:

- Az illesztő egyedi mérete 89–297 mm széles, 98–483 mm magas lehet (a kézikönyv kézi adagolós
  minimuma 105 × 135 mm – a program a kézikönyv szerinti korlátra figyelmeztet).
- A `PageScaling` beállítás ennél az illesztőnél az egyedi méretet alapértékre (89 × 98 mm) állítja vissza,
  ezért a program nem küldi (a nyomat 100%-os méretaránya az XPS-oldal pontos méretéből adódik).
- A tálca és a borítéktípus eszközspecifikus kulcs (`BypassAsManual`, `EnvelopeMedia`); a program a
  meghajtó kínálatából választja ki, és figyelmeztet, ha az illesztő valamit nem fogad el.

## 2. Tálcák és korlátok (programba építve)

| Tálca | Egyedi méret | Boríték | Kapacitás | Forrás |
|---|---|---|---|---|
| Kézi adagoló (Bypass, 5. tálca) | 105 × 135 – 297 × 432 mm | DL, C6, C5, Monarch, No. 10 | 100 lap | 163–166. o. |
| Opcionális borítéktálca (1. tálca helyén) | 98 × 148 – 162 × 241 mm | Monarch, No. 10, DL, C5 | 50 (konzervatív) | 184–186. o. |
| 1–4. tálca | 139,7 × 182 – 297 × 432 mm | nem | 520 | 164–166. o. |

- **C4 boríték egyik tálcánál sem szerepel** a kézikönyvben: a program figyelmeztet.
- Ablakos, fémkapcsos, öntapadó csíkos borítékot a kézikönyv tilt (161., 182. o.). Ablakos borítékhoz
  ezért a címiratot (A4) nyomtassa, ne a borítékot.
- Nyomtatható terület: a vezető éltől 4 mm, a többi éltől 2 mm (266. o.). A program jelzi, ha tartalom
  ebbe a sávba esik.
- Boríték és etikett csak egyoldalasan; etikettív csak teljes, egyszer adagolva (161., 186. o.).

## 3. Előbeállított profilok (Nyomtatók és kalibráció → Xerox előbeállítás)

| Profil | Tálca | Papírtípus | Adagolás (kézikönyv szerint) |
|---|---|---|---|
| Feladóvevény (előnyomtatott) | Kézi adagoló | Plain | nyomtatandó oldallal lefelé (176–179. o.) |
| Boríték (kézi adagoló) | Kézi adagoló | Envelope | címoldal lefelé, fül felfelé, hosszú él előre; meghajtóban fekvő tájolás (183., 239. o.) |
| Boríték (borítéktálca) | Borítéktálca | Envelope | címoldal lefelé, fül zárva, balra (185. o.) |
| CN 07 tértivevény | Kézi adagoló | Plain | nyomtatandó oldallal lefelé |
| A4 sima papír | 1. tálca | Plain | nyomtatandó oldallal felfelé (173. o.) |

A profilban minden érték szerkeszthető (tálca, papírtípus, elforgatás, adagolási útmutató). A boríték
fülének pontos iránya a kézikönyvben csak ábrán szerepel – **ellenőrizendő** az első próbanyomatnál,
és szükség esetén a profilban javítandó (pl. „Lap elforgatása” 180°).

## 4. Egyedi papírméret a nyomtatón

A feladóvevény (165,13 × 119 mm) és a CN 07 (153 × 105,8 mm) egyedi méret. A kézikönyv szerint a
meghajtóban és a kezelőpanelen is ugyanazt a méretet kell megadni (155–157. o.):

1. Kezelőpanel → Eszköz → Papírtálcák → Kézi adagoló → Méret: Egyedi, szélesség/hosszúság mm-ben.
2. A program a nyomtatási jegyben a pontos méretet kéri; ha az illesztő nem fogadja el, a figyelmeztetésben
   megjelenik az elfogadott méret.
3. Végezze el a kalibrációt erre a méretre és tálcára.

## 5. Ajánlott első beállítás

1. Nyomtatók és kalibráció → válassza a Xerox nyomtatót → „Xerox VersaLink C7125 előbeállítás” →
   hozza létre a boríték, feladóvevény, CN 07 és A4 profilt.
2. Dokumentumok nyomtatási profilja: rendelje hozzá a profilokat.
3. Mindegyik profilhoz: „Próbanyomat (tesztoldal)”, majd Kalibrációs varázsló.
4. Nyomtasson egy-egy mintát sima papírra, és fektesse rá az eredeti nyomtatványra / borítékra
   fény felé tartva (átvilágítás), mielőtt éles nyomtatványra nyomtat.
