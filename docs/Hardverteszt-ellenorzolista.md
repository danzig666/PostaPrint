# Hardverteszt-ellenőrzőlista (Xerox VersaLink C7125)

A program fejlesztése során **valódi nyomtatón nem történt nyomtatás**; minden nyomtatási teszt a
szimulált nyomtatóval (XPS + PDF) futott. Az alábbi teszteket az első éles használat előtt a valós
eszközön kell elvégezni. Jelölje az eredményt, és írja fel a mért eltéréseket.

| # | Teszt | Lépések | Elvárt eredmény | Eredmény | Mért eltérés |
|---|---|---|---|---|---|
| 1 | Nyomtató felismerése | Nyomtatók oldal → Frissítés | A Xerox megjelenik, a tálcák listázódnak | ☐ | |
| 2 | Egyedi méret elfogadása (feladóvevény) | Próbanyomat a feladóvevény-profillal | A nyomtatási ablak nem jelez méretcserét | ☐ | |
| 3 | Kalibrációs tesztoldal – kézi adagoló, 165 × 119 | Varázsló → tesztoldal | A 100 mm-es szakaszok 100 ± 0,5 mm | ☐ | |
| 4 | Kalibráció mentése és ellenőrző nyomat | Mérés → számítás → ellenőrző nyomat | „A” kereszt ± 0,3 mm | ☐ | |
| 5 | Feladóvevény előnyomott lapra | Új küldemény → Feladóvevény → nyomtatás (csak adatok) | A szövegek a pontozott vonalakon, a jelölések a négyzetekben | ☐ | |
| 6 | Feladóvevény üres papírra (háttérrel) | Beállítás: teljes nyomtatvány | A nyomtatvány mérete 165,13 × 119 mm, vágójelek nélkül | ☐ | |
| 7 | DL boríték, kézi adagoló | Boríték DL → nyomtatás | Cím a jobb alsó tartományban, alsó 15 mm üres; fül iránya helyes | ☐ | |
| 8 | C5 boríték, kézi adagoló | Mint 7 | Mint 7 | ☐ | |
| 9 | C6 boríték, kézi adagoló | Mint 7 | Mint 7 | ☐ | |
| 10 | DL / C5 boríték, borítéktálca (ha van) | Borítéktálca-profil | Mint 7 | ☐ | |
| 11 | C4 boríték | Próba sima A4-re | Figyelmeztetés jelenik meg; borítékra csak saját felelősségre | ☐ | |
| 12 | CN 07, kézi adagoló | Nemzetközi tértivevényes küldemény | A mezők a nyomtatvány rovataiban | ☐ | |
| 13 | Ablakos boríték címirata (A4) | Ablakos boríték → címirat | Hajtás után a cím az ablakban, 5 mm-es margóval | ☐ | |
| 14 | Etikettív (A4, 3 × 8) | Tömeges → Etikettív → teljes ív | Minden cím a saját etikettjén | ☐ | |
| 15 | Papírcsere-szünet | Összes nyomtatása (boríték + feladóvevény) | A második lépés csak a „Papír betéve” után indul | ☐ | |
| 16 | Hiba: kifogyott papír / elakadás | Nyomtatás üres tálcával | A program hibát jelez, az állapot nem lesz „nyomtatva” | ☐ | |
| 17 | Nyomtatási sor | „Nyomtatási sor” gomb | A Windows nyomtatási sora megnyílik | ☐ | |
| 18 | Kalibráció tálcánként | Ugyanaz a méret 1. tálcából | Külön kalibrációt kér/tárol | ☐ | |
| 19 | Elforgatott adagolás | Profil: lap elforgatása 90°/180° | A tartalom helyesen áll; kalibráció átszámítva | ☐ | |
| 20 | Logós boríték, színes | Feladó logóval, színes profil | A logó a feladói sávban | ☐ | |

Megjegyzések:

- Mérés acélvonalzóval, a lapot olvasási helyzetben tartva.
- Az eredmények alapján a profilban javítsa az adagolási útmutatót (tálca, oldal, fül, elforgatás).
- Illesztőprogram-csere vagy firmware-frissítés után a 2–5. tesztet ismételje meg.
