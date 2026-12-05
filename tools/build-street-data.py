"""Utcanév-adatfájl előállítása az OpenStreetMap magyarországi kivonatából.

Használat (Python 3.12, `pip install osmium shapely`):

    python tools/build-street-data.py hungary-latest.osm.pbf data/Utcanevek-OSM.tsv.gz

Bemenet: a Geofabrik kivonata (https://download.geofabrik.de/europe/hungary-latest.osm.pbf, ODbL 1.0).
Kimenet: gzip-elt, UTF-8, tabulátorral tagolt fájl, soronként

    irányítószám <TAB> település <TAB> közterület neve <TAB> közterület jellege

ahol az irányítószám üres, ha az OSM-ben nincs irányítószám-körzet az adott helyen. A kimenet az OSM
adatbázisból származtatott adatbázis, ezért ODbL 1.0 alatt terjeszthető („© OpenStreetMap-közreműködők”).

A hozzárendelés:
- település: a pont melyik admin_level=8 közigazgatási határon belül van (magyarországi települések);
- irányítószám: a pont melyik boundary=postal_code körzetben van;
- közterületek: elnevezett utak (highway=* + name) három mintapontja (eleje, közepe, vége), valamint a
  címpontok addr:street értéke.
A Magyar Posta utcajegyzékében szereplő hat várost (Budapest, Miskolc, Debrecen, Szeged, Pécs, Győr) a
program a Posta adataiból veszi, ezért ezek itt kimaradnak.
"""
import gzip
import re
import sys
import time

import osmium
import shapely
from shapely import STRtree

# A program StreetTypes.Common listájával összhangban (és néhány ritkább, de valós jelleggel).
TYPES = {
    "utca", "út", "útja", "tér", "tere", "köz", "körút", "sor", "sétány", "fasor", "park", "rakpart",
    "lakótelep", "dűlő", "sugárút", "liget", "lejtő", "lépcső", "határút", "kert", "major", "tanya",
    "telep", "udvar", "átjáró", "hegy", "domb", "part", "kapu", "sikátor", "árok", "zug", "ösvény",
    "dűlőút", "országút", "pincesor", "puszta", "kertsor", "mélyút", "tető", "erdősor", "köz", "körönd",
    "rét", "lakópark", "dülő", "árnyék", "tanyák", "szőlőhegy", "hegyhát", "kör", "akna", "gát", "sziget",
    "völgy", "parkja", "üdülőpart", "ünnepsor", "szer", "térség", "rakpartja",
    "körútja", "sétánya", "fasora", "dűlője", "tanyasor", "kültelek", "zsilip", "major", "orom", "sétaút",
}
SKIP_HIGHWAYS = {"motorway", "motorway_link", "trunk_link", "proposed", "construction", "platform",
                 "bus_stop", "raceway", "abandoned", "razed", "elevator", "corridor", "via_ferrata"}
POSTA_CITIES = {"Budapest", "Miskolc", "Debrecen", "Szeged", "Pécs", "Győr"}


JUNK = re.compile(r",|\d\.?\s*km\b|elágazás|leágazás|számú főút|buszvég|megálló", re.IGNORECASE)


def usable(name: str) -> bool:
    """Címzésre alkalmas közterületnév (nem km-szelvény, megálló, megjegyzés stb.)."""
    return bool(name) and not JUNK.search(name) and len(name) <= 60


def split_type(name: str):
    words = name.split()
    if len(words) >= 2 and words[-1].lower() in TYPES:
        return " ".join(words[:-1]), words[-1].lower()
    return name, ""


def main(pbf: str, out: str) -> None:
    t0 = time.time()
    wkb = osmium.geom.WKBFactory()
    settlements, postal, country = [], [], []
    way_points = []      # (name, [(lon, lat), ...])
    addr_points = []     # (street, lon, lat)

    fp = (osmium.FileProcessor(pbf)
          .with_locations()
          .with_areas(osmium.filter.TagFilter(("boundary", "administrative"), ("boundary", "postal_code"))))
    for obj in fp:
        tags = obj.tags
        if obj.is_area():
            if obj.from_way():
                street = tags.get("addr:street")
                if street:
                    try:
                        g = shapely.from_wkb(wkb.create_multipolygon(obj)).representative_point()
                        addr_points.append((street, g.x, g.y))
                    except Exception:
                        pass
                continue
            b = tags.get("boundary")
            try:
                geom = shapely.from_wkb(wkb.create_multipolygon(obj))
            except Exception:
                continue
            if b == "administrative" and tags.get("admin_level") == "8" and tags.get("name"):
                settlements.append((tags["name"], geom))
            elif b == "administrative" and tags.get("admin_level") == "2" and tags.get("ISO3166-1") == "HU":
                country.append(geom)
            elif b == "postal_code":
                code = tags.get("postal_code", "")
                if len(code) == 4 and code.isdigit():
                    postal.append((code, geom))
        elif obj.is_node():
            street = tags.get("addr:street")
            if street:
                addr_points.append((street, obj.location.lon, obj.location.lat))
        elif obj.is_way():
            hw = tags.get("highway")
            name = tags.get("name")
            if hw and name and hw not in SKIP_HIGHWAYS:
                nodes = obj.nodes
                pts = []
                for n in (nodes[0], nodes[len(nodes) // 2], nodes[-1]):
                    if n.location.valid():
                        pts.append((n.location.lon, n.location.lat))
                if pts:
                    way_points.append((name, pts))
            # Zárt utak (épületek) címe az area-ágon jön; nyitott vonalak címe is lehet:
            elif tags.get("addr:street") and not obj.is_closed():
                n = obj.nodes[0]
                if n.location.valid():
                    addr_points.append((tags["addr:street"], n.location.lon, n.location.lat))

    print(f"beolvasva {time.time() - t0:.0f} s: {len(settlements)} település-határ, {len(postal)} irányítószám-körzet, "
          f"{len(way_points)} elnevezett út, {len(addr_points)} címpont", file=sys.stderr)
    if not country:
        sys.exit("Nem található Magyarország országhatára (admin_level=2, ISO3166-1=HU).")
    hu_geom = shapely.union_all(country)
    shapely.prepare(hu_geom)

    # Csak a magyarországi települések és körzetek (a kivonat a szomszédos országok sávját is tartalmazza).
    settlements = [(n, g) for n, g in settlements if hu_geom.contains(g.representative_point())]
    postal = [(c, g) for c, g in postal if hu_geom.contains(g.representative_point())]
    print(f"Magyarországon: {len(settlements)} település, {len(postal)} irányítószám-körzet", file=sys.stderr)

    s_tree = STRtree([g for _, g in settlements])
    p_tree = STRtree([g for _, g in postal])

    def locate(lonlats):
        pts = shapely.points(lonlats)
        s_hit = {}
        for pi, gi in zip(*s_tree.query(pts, predicate="within")):
            s_hit.setdefault(int(pi), int(gi))
        p_hit = {}
        for pi, gi in zip(*p_tree.query(pts, predicate="within")):
            p_hit.setdefault(int(pi), int(gi))
        return s_hit, p_hit

    rows = set()

    # Elnevezett utak: a település a középső pontból; a pontok közül azok számítanak, amelyek ugyanabban a
    # településben vannak (az út végpontja a szomszéd településbe is átnyúlhat).
    flat, owner = [], []
    for i, (_, pts) in enumerate(way_points):
        for j, p in enumerate(pts):
            flat.append(p)
            owner.append((i, j, len(pts)))
    s_hit, p_hit = locate(flat)
    mid_city = {}
    for k, (i, j, n) in enumerate(owner):
        if j == n // 2:
            if k in s_hit:
                mid_city[i] = settlements[s_hit[k]][0]
    for k, (i, j, n) in enumerate(owner):
        city = mid_city.get(i)
        if city is None or k not in s_hit or settlements[s_hit[k]][0] != city:
            continue
        name, typ = split_type(way_points[i][0].strip())
        if not typ or not usable(name):
            continue  # híd, kerékpárút, autópálya-név stb.: nem címezhető közterület
        code = postal[p_hit[k]][0] if k in p_hit else ""
        rows.add((code, city, name, typ))

    # Címpontok: amit a címeknél használnak, az biztosan címezhető közterület.
    s_hit, p_hit = locate([(x, y) for _, x, y in addr_points])
    for k, (street, _, _) in enumerate(addr_points):
        if k not in s_hit:
            continue
        city = settlements[s_hit[k]][0]
        if not usable(street.strip()):
            continue
        name, typ = split_type(street.strip())
        code = postal[p_hit[k]][0] if k in p_hit else ""
        rows.add((code, city, name, typ))

    rows = {r for r in rows if r[1] not in POSTA_CITIES and r[2]}
    # Ha ugyanaz az utca irányítószámmal is megvan, a kód nélküli változat felesleges.
    with_code = {(c, n, t) for code, c, n, t in rows if code}
    rows = sorted(r for r in rows if r[0] or (r[1], r[2], r[3]) not in with_code)

    with gzip.GzipFile(out, "wb", mtime=0) as f:
        f.write("# Forrás: © OpenStreetMap-közreműködők, ODbL 1.0 – https://www.openstreetmap.org/copyright\n".encode())
        for r in rows:
            f.write(("\t".join(r) + "\n").encode("utf-8"))
    cities = {r[1] for r in rows}
    print(f"kész {time.time() - t0:.0f} s: {len(rows)} sor, {len(cities)} település -> {out}", file=sys.stderr)


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
