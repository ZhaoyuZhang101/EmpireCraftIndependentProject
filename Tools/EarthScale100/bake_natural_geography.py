"""Bake Earth's physical gazetteer at twice the largest player map's resolution.

See natural_geography.md for sources, conventions, format and reproduction.
"""
import argparse
import csv
import hashlib
import io
import json
import math
import struct
import tempfile
import urllib.request
from collections import defaultdict
from dataclasses import dataclass
from pathlib import Path

import numpy as np
import shapely
from opencc import OpenCC
from scipy.spatial import cKDTree
from shapely.geometry import Polygon, shape


ROOT = Path(__file__).resolve().parents[2]
OUTPUT = ROOT / "Assets/ORBIS/Resources/ORBIS/FlatWorld/EarthNaturalGeography.bytes"
NE = "https://raw.githubusercontent.com/nvkelso/natural-earth-vector/f1890d9f152c896d250a77557a5751a93d494776/geojson/"
WOA = "https://www.ncei.noaa.gov/data/oceans/woa/WOA23/MASKS/basinmask_01.msk?download=1"
SOURCES = {
    "ne_10m_geography_regions_polys.geojson": "b7b26e50ea917d3696aec87f932def2bf5f890f5770e441d59c162c6f4c92a77",
    "ne_10m_geography_marine_polys.geojson": "53f865e8ffa966cdd402145c82c5cd14ee7ce974cd0eb9a3f59f03a4cfd2d66c",
    "ne_50m_admin_0_map_units.geojson": "b8d421aca6e9e08e8cdf09cc26af111cc3e0deba4fe915611d58ade71e8a4db0",
    "ne_10m_lakes.geojson": "2d036f53dedec578001c5c30c2959ee7d4eebc1306900fa4367c49929ec8f2d9",
    "basinmask_01.msk": "3c1d5074aad882888244f63bc594df2bf85a96416259439b7a8fe3c66f42887b",
}
WIDTH, HEIGHT = 8192, 4096
CC = OpenCC("t2s")

# Stable IDs 1..12 form the high four bits of a lookup. Anchors lie inside the named major.
MAJORS = [
    ("Asia", "亚洲", 86, 46), ("Europe", "欧洲", 23, 52),
    ("Africa", "非洲", 21, 5), ("North America", "北美洲", -104, 45),
    ("South America", "南美洲", -58, -12), ("Oceania", "大洋洲", 134, -25),
    ("Antarctica", "南极洲", 35, -82), ("Pacific", "太平洋", -149, 1),
    ("Atlantic", "大西洋", -32, 8), ("Indian", "印度洋", 80, -21),
    ("Arctic", "北冰洋", -145, 85), ("Southern", "南大洋", 55, -63),
]
ID = {key: i for i, (key, *_) in enumerate(MAJORS, 1)}

KINDS = {
    "island": "岛屿", "island group": "群岛", "range/mtn": "山脉", "plateau": "高原", "desert": "沙漠",
    "pen/cape": "半岛", "peninsula": "半岛", "geoarea": "地理区", "coast": "海岸", "plain": "平原",
    "delta": "三角洲", "basin": "盆地", "valley": "河谷", "lowland": "低地", "tundra": "苔原",
    "isthmus": "地峡", "wetlands": "湿地", "gorge": "峡谷", "foothills": "山麓", "depression": "洼地",
    "sea": "海域", "reef": "珊瑚礁", "bay": "海湾", "gulf": "海湾", "strait": "海峡", "channel": "水道",
    "sound": "水道", "fjord": "峡湾", "lagoon": "潟湖", "inlet": "海湾", "river": "河口",
    "lake": "湖泊", "reservoir": "水库", "alkaline lake": "湖泊",
}
# Physical feature names where the source Chinese label is missing, political, or ambiguous.
NAMES = {
    "ANATOLIA": "安纳托利亚半岛", "INDOCHINA PENINSULA": "中南半岛", "SCANDINAVIA": "斯堪的纳维亚半岛",
    "FLORIDA": "佛罗里达半岛", "GREAT PLAINS": "北美大平原", "GANGES PLAIN": "恒河平原",
    "NORTHERN EUROPEAN PLAIN": "北欧平原", "SOMALI PENINSULA": "索马里半岛", "PAMPAS": "潘帕斯草原",
    "GUIANA HIGHLANDS": "圭亚那高原", "AMAZON BASIN": "亚马孙盆地", "Amazon Delta": "亚马孙河三角洲",
    "Amazon River": "亚马孙河口", "TAIWAN": "台湾岛", "GREENLAND": "格陵兰岛", "O‘ahu": "瓦胡岛",
    "Mauritius": "毛里求斯岛", "NEW GUINEA": "新几内亚岛", "NEW GUINEA HIGHLANDS": "新几内亚高地",
    "POLYNESIA": "波利尼西亚", "Mu Us Desert": "毛乌素沙地", "Caspian Sea": "里海",
    "Atherton Tableland": "阿瑟顿高原", "Borohoro Mts.": "婆罗科努山", "Wilsons Promontory": "威尔逊岬",
    "Bali Sea": "巴厘海", "Selat Bali": "巴厘海峡", "Bosporus": "博斯普鲁斯海峡",
    "Bretagne": "布列塔尼半岛", "Karelia": "卡累利阿", "LAPLAND": "拉普兰", "Tagant": "塔甘特高原",
    "PUNJAB": "旁遮普",
    "TOKELAU": "托克劳群岛", "VANUATU": "新赫布里底群岛", "NOUVELLE-CALÉDONIE": "新喀里多尼亚群岛",
    "TUVALU": "图瓦卢群岛", "FIJI": "斐济群岛", "ILHAS DE CABO VERDE": "佛得角群岛",
    "SEYCHELLES": "塞舌尔群岛", "SVALBARD": "斯瓦尔巴群岛", "NEW BRITAIN": "新不列颠岛",
    "PHILIPPINES": "菲律宾群岛", "JAPAN": "日本列岛", "NEW ZEALAND": "新西兰群岛", "Tahiti": "塔希提岛",
    "Cyclades": "基克拉泽斯群岛", "Outer Hebrides": "外赫布里底群岛", "Riau Arch.": "廖内群岛",
    "Myeik Arch.": "丹老群岛", "KYÜSHÜ": "九州岛", "HONSHÜ": "本州岛",
}


def load_sources(cache, offline):
    cache.mkdir(parents=True, exist_ok=True)
    result = {}
    for name, expected in SOURCES.items():
        path = cache / name
        if not path.exists() and not offline:
            with urllib.request.urlopen(WOA if name.endswith(".msk") else NE + name, timeout=120) as response:
                content = response.read()
            if hashlib.sha256(content).hexdigest() != expected:
                raise ValueError(f"Downloaded {name} does not match the source SHA-256")
            path.write_bytes(content)
        raw = path.read_bytes()
        if hashlib.sha256(raw).hexdigest() != expected:
            raise ValueError(f"Cached {name} does not match the source SHA-256")
        if name.endswith(".geojson"):
            rows = []
            for f in json.loads(raw)["features"]:
                geo = shape(f["geometry"])
                if not geo.is_valid:
                    geo = shapely.make_valid(geo)
                rows.append(({k.lower(): v for k, v in f["properties"].items()}, geo))
            result[name] = rows
        else:
            result[name] = raw
    return result


def polygons(geometry):
    if geometry.geom_type == "Polygon" and not geometry.is_empty:
        yield geometry
    elif geometry.geom_type in ("MultiPolygon", "GeometryCollection"):
        for child in geometry.geoms:
            yield from polygons(child)


def paint(grid, geometry, value, retain_tiny=False):
    """Test pixel centres, retaining holes, disconnected parts and dateline splits."""
    h, w = grid.shape
    step = 360 / w
    needs_anchor = retain_tiny and geometry.area < 4 * step * step
    for poly in polygons(geometry):
        left, bottom, right, top = poly.bounds
        x0, x1 = max(0, math.ceil((left + 180) / step - .5)), min(w, math.floor((right + 180) / step - .5) + 1)
        y0, y1 = max(0, math.ceil((bottom + 90) / step - .5)), min(h, math.floor((top + 90) / step - .5) + 1)
        if x1 <= x0 or y1 <= y0:
            continue
        xs = (np.arange(x0, x1) + .5) * step - 180
        shapely.prepare(poly)
        for row in range(y0, y1, 64):
            end = min(row + 64, y1)
            ys = ((np.arange(row, end) + .5) * step - 90)[:, None]
            covered = shapely.intersects_xy(poly, xs, ys)
            grid[row:end, x0:x1][covered] = value
            if needs_anchor and np.any(covered):
                needs_anchor = False
    if needs_anchor:
        # A chart-scale islet or lake can fit between all centres. Preserve its surveyed
        # interior in the containing texel. The runtime's actual land/lake surface gates it.
        point = max(polygons(geometry), key=lambda g: g.area).representative_point()
        x = min(w - 1, int((point.x + 180) / step))
        y = min(h - 1, int((point.y + 90) / step))
        grid[y, x] = value


def vector(x, y):
    lon, lat = np.deg2rad(x), np.deg2rad(y)
    return np.column_stack((np.cos(lat) * np.cos(lon), np.cos(lat) * np.sin(lon), np.sin(lat)))


def fill_nearest(grid):
    """Fill only missing coarse parent regions using spherical, seam-safe distances."""
    h, w = grid.shape
    y, x = np.nonzero(grid)
    ty, tx = np.nonzero(grid == 0)
    def positions(ix, iy):
        return vector((ix + .5) * 360 / w - 180, (iy + .5) * 180 / h - 90)
    closest = cKDTree(positions(x, y)).query(positions(tx, ty))[1]
    grid[ty, tx] = grid[y[closest], x[closest]]
    return grid


def upscale(grid):
    y = ((np.arange(HEIGHT) + .5) * grid.shape[0] / HEIGHT).astype(int)
    x = ((np.arange(WIDTH) + .5) * grid.shape[1] / WIDTH).astype(int)
    return grid[np.ix_(y, x)]


def ocean_parents(mask):
    # WOA23 Appendix 1. Its surface codes include marginal seas and Caspian inland water (53).
    codes = {1: "Atlantic", 2: "Pacific", 3: "Indian", 4: "Atlantic", 5: "Atlantic", 6: "Atlantic",
             7: "Indian", 8: "Indian", 9: "Atlantic", 11: "Arctic", 12: "Pacific", 56: "Indian"}
    grid = np.zeros((180, 360), dtype=np.uint8)
    for row in csv.reader(mask.decode("ascii").splitlines()[2:]):
        lat, lon, basin = float(row[0]), float(row[1]), int(row[2])
        if basin == 53:
            continue
        if basin == 10:
            # WOA's Southern Ocean analysis starts at 50 S. Use the five-ocean 60 S convention.
            name = ("Southern" if lat < -60 else "Indian" if 20 <= lon < 146.92
                    else "Atlantic" if -67.27 <= lon < 20 else "Pacific")
        else:
            name = codes[basin]
        grid[math.floor(lat + 90), math.floor(lon + 180)] = ID[name]
    return upscale(fill_nearest(grid))


def offshore_continent(name, lon, lat):
    # Natural Earth groups some oceanic territories under "Seven seas (open ocean)".
    if name in ("S. Geo. and the Is.", "South Georgia"):
        return "South America"
    if "Revillagigedo" in name or name == "I. Clarión":
        return "North America"
    if lon < -68:
        return "South America"
    if lon < -20 and lat > 30:
        return "Europe"  # Azores
    if lat < -45:
        return "Antarctica"
    if lon > 70:
        return "Asia"
    return "Africa"


def peninsulae(units):
    """Mainland coasts clipped at named isthmuses. Offshore islands keep their own identities."""
    parts = {p["name"]: list(polygons(g)) for p, g in units}
    def mainland(unit):
        return max(parts[unit], key=lambda g: g.area)
    # Port Said to Suez by the canal, then round the two gulfs inside the Egypt land boundary.
    suez = [(32.30, 31.35), (32.32, 31.15), (32.30, 30.95), (32.33, 30.85),
            (32.35, 30.76), (32.32, 30.58), (32.35, 30.52), (32.35, 30.44),
            (32.39, 30.38), (32.49, 30.28), (32.52, 30.22), (32.58, 30.10), (32.57, 29.93)]
    sinai = mainland("Egypt").intersection(Polygon(suez + [(33, 28.7), (33.5, 27.6),
                                                              (35.2, 27.6), (35.2, 31.6), (32.30, 31.6)]))
    iberia = shapely.union_all([mainland("Spain"), mainland("Portugal"), mainland("Andorra"),
                               mainland("France").intersection(Polygon([(-1.8, 43.38), (-1, 43.03), (.2, 42.71),
                                   (1.47, 42.65), (2.13, 42.51), (3.17, 42.44), (4, 41), (-2, 41)]))])
    # The Italian peninsula begins at the northern Apennines between the Ligurian and Adriatic coasts.
    italy = mainland("Italy").intersection(Polygon([(9.8, 44.1), (10.3, 44.12), (11.2, 44.1),
                                                    (12.59, 44.07), (20, 43.7), (20, 36.5), (7, 36.5)]))
    return [Feature("西奈半岛", "半岛", 3, sinai, "land"), Feature("伊比利亚半岛", "半岛", 2, iberia, "land"),
            Feature("亚平宁半岛", "半岛", 2, italy, "land")]


def chinese_plains(units):
    """Select alluvial lowlands within geographic corridors on the shipped NOAA ETOPO overview."""
    raw = (ROOT / "Examples/EarthScale100/global/earth-global.i16").read_bytes()
    if hashlib.sha256(raw).hexdigest() != "7c90d9888e3e102b223f9ed3c3c004c72c29214d0cbfee4a2e18c51774f4bded":
        raise ValueError("The source ETOPO overview differs from the pinned survey")
    terrain = np.frombuffer(raw, dtype="<i2").reshape(2160, 4320)[::-1]
    china = next(g for p, g in units if p["name"] == "China")

    def lowlands(vertices, ceiling):
        envelope = Polygon(vertices)
        west, south, east, north = envelope.bounds
        x0, x1 = math.floor((west + 180) * 12), math.ceil((east + 180) * 12)
        y0, y1 = math.floor((south + 90) * 12), math.ceil((north + 90) * 12)
        xs = (np.arange(x0, x1) + .5) / 12 - 180
        ys = ((np.arange(y0, y1) + .5) / 12 - 90)[:, None]
        mask = (terrain[y0:y1, x0:x1] <= ceiling) & shapely.intersects_xy(envelope, xs, ys)
        strips = []
        for row, selected in enumerate(mask, y0):
            limits = np.flatnonzero(np.diff(np.r_[False, selected, False])).reshape(-1, 2)
            for left, right in limits:
                strips.append(shapely.box((x0 + left) / 12 - 180, row / 12 - 90,
                                          (x0 + right) / 12 - 180, (row + 1) / 12 - 90))
        return shapely.union_all(strips).intersection(china)

    # Yichang to the lower Yangtze, including the Jianghan, Dongting, and Poyang plains.
    middle_lower = lowlands([
        (111.2, 30.8), (111.8, 31.1), (112.8, 31.6), (113.8, 31.5), (114.7, 30.9),
        (115.7, 30.3), (117.0, 30.9), (117.78, 31.65), (118.7, 32.31), (119.7, 32.60),
        (121.95, 32.60), (122.15, 30.83), (120.0, 30.12), (119.15, 30.93),
        (118.37, 31.12), (117.2, 30.05), (116.9, 29.22), (116.61, 28.3), (115.84, 28.04),
        (115.6, 28.9), (115.8, 29.57), (114.63, 29.65), (113.5, 29.77), (113.25, 28.45),
        (112.82, 28.25), (111.76, 28.68), (111.55, 29.30), (111.9, 30.12), (111.2, 30.4)], 80)
    yangtze = lowlands([
        (119.35, 32.24), (119.65, 32.52), (120.37, 32.62), (121.45, 32.56), (122.1, 31.95),
        (122.14, 30.76), (120.06, 30.19), (119.72, 30.52), (119.7, 31.28), (119.45, 31.78)], 55)
    pearl = lowlands([
        (112.41, 23.07), (112.86, 23.33), (113.23, 23.29), (113.86, 23.17), (114.05, 23.11),
        (113.96, 22.81), (113.82, 22.51), (113.61, 22.06), (113.11, 21.87), (112.91, 22.18),
        (112.76, 22.47), (112.85, 22.72)], 45)
    return [Feature("长江中下游平原", "平原", 3, middle_lower, "land"),
            Feature("长江三角洲", "三角洲", 4, yangtze, "land"),
            Feature("珠江三角洲", "三角洲", 4, pearl, "land")]


def continent_parents(land, units, sinai):
    coarse = np.zeros((360, 720), dtype=np.uint8)
    for p, geo in units:
        for poly in polygons(geo):
            point = poly.representative_point()
            main = p["continent"]
            if main not in ID:
                main = offshore_continent(p["name"], point.x, point.y)
            if p["name"] == "Russia" and (point.x > 59 or point.x < -160):
                main = "Asia"
            paint(coarse, poly, ID[main])

    island_regions, continents = [], []
    for p, g in land:
        cls, main = p["featurecla"], p["region"]
        if cls == "Continent":
            continents.append((g, ID["Oceania" if p["name"] == "AUSTRALIA" else main]))
        elif cls in ("Island", "Island group", "Isthmus"):
            if main not in ID:
                point = g.representative_point()
                main = offshore_continent(p["name"], point.x, point.y)
            island_regions.append((g, ID[main]))
    # Specific island groups supersede the enclosing archipelago, e.g. western New Guinea.
    parent_shapes = sorted(island_regions, key=lambda row: -row[0].area) + continents + [(sinai, ID["Asia"])]
    for geometry, code in parent_shapes:
        paint(coarse, geometry, code)
    fine = upscale(fill_nearest(coarse))
    for geometry, code in parent_shapes:
        paint(fine, geometry, code, retain_tiny=True)
    return fine


@dataclass
class Feature:
    name: str
    kind: str
    rank: int
    geometry: object
    surface: str
    id: int = 0

    @property
    def anchor(self):
        # For fragmented sources select a point inside the largest piece, including after seam splitting.
        largest = max(polygons(self.geometry), key=lambda g: g.area)
        centre = largest.centroid
        return centre if largest.contains(centre) else largest.representative_point()


def places(land, seas, lakes, extra):
    groups = defaultdict(list)
    for records, layer in ((land, "land"), (seas, "marine"), (lakes, "lake")):
        for p, geo in records:
            cls, english = p["featurecla"].lower(), p["name"]
            if not english or cls in ("continent", "ocean", "dragons-be-here", "generic"):
                continue
            # These footprints trace a state, an administrative region, a historic claim or a set
            # of distant territorial possessions. Their individual physical features remain.
            if english in ("ALASKA", "Normandie", "New Swabia", "KIRIBATI"):
                continue
            # Polygon labels for lake groups include substantial surrounding dry land.
            if cls == "lake" and layer == "land":
                continue
            name = NAMES.get(english) or p["name_zh"]
            if not name:
                continue  # unnamed small lakes stay inside their known continent
            name = CC.convert(name)
            kind = KINDS[cls]
            if english == "PUNJAB":
                kind = "地理区"  # The broad five-river region includes both alluvial plains and arid land.
            elif cls in ("pen/cape", "peninsula") and name.endswith(("角", "岬")):
                kind = "岬角"
            elif name.endswith("半岛"):
                kind = "半岛"
            elif cls == "island group" and name.endswith("岛") and not name.endswith(("群岛", "列岛")):
                kind = "岛屿"
            elif cls in ("channel", "sound", "fjord") and name.endswith("海峡"):
                kind = "海峡"
            elif cls == "lowland" and name.endswith("平原"):
                kind = "平原"
            elif layer == "lake" and name.endswith("水库"):
                kind = "水库"
            if english == "NORTH CHINA PLAIN":
                # The source extends past the Yangtze to Hangzhou Bay. Retain the Huang-Huai-Hai side
                # of the generalized Tongbai–Dabie and Jianghuai drainage divide.
                divide = [(111, 32.45), (113.35, 32.38), (114.2, 31.8), (115.0, 31.55),
                          (116.3, 31.37), (117.0, 31.98), (117.8, 32.27), (118.5, 32.48),
                          (119.1, 32.71), (119.7, 32.97), (120.5, 33.35), (123, 33.25)]
                geo = geo.intersection(Polygon(divide + [(123, 42), (111, 42)]))
            target = layer
            if english in ("Caspian Sea", "Garabogaz Bay"):
                kind, target = "湖泊", "lake"
            groups[target, name, kind, p["wikidataid"] or english].append((geo, int(p["scalerank"]) + 1))
    features = []
    for (layer, name, kind, _), parts in groups.items():
        geometry = parts[0][0] if len(parts) == 1 else shapely.union_all([g for g, r in parts])
        features.append(Feature(name, kind, min(r for g, r in parts), geometry, layer))
    features.extend(extra)
    for ident, feat in enumerate(features, len(MAJORS) + 1):
        feat.id = ident
    if features[-1].id > 4095:
        raise ValueError("Gazetteer exceeds packed region ID limit")
    return features


def write_string(output, text):
    # BinaryReader.ReadString uses a 7-bit encoded UTF-8 byte count.
    raw = text.encode("utf-8")
    size = len(raw)
    while size >= 128:
        output.write(bytes([(size & 127) | 128]))
        size >>= 7
    output.write(bytes([size]) + raw)


def write_rows(output, surface, features, parents=None):
    ids = np.zeros((HEIGHT, WIDTH), dtype=np.uint16)
    # A physical form, e.g. the Polar Plateau, is more specific than a general area such as
    # East Antarctica. Within the same priority, smaller footprints win.
    for feature in sorted((f for f in features if f.surface == surface),
                          key=lambda f: (f.kind != "地理区", -f.geometry.area)):
        paint(ids, feature.geometry, feature.id, retain_tiny=surface == "lake" or feature.kind == "岛屿")
    if parents is not None:
        for start in range(0, HEIGHT, 64):
            rows = slice(start, start + 64)
            ids[rows] |= parents[rows].astype(np.uint16) << 12
    offsets, packed = [0], bytearray()
    for row in ids:
        starts = np.r_[0, np.flatnonzero(row[1:] != row[:-1]) + 1]
        packed.extend(np.column_stack((starts, row[starts])).astype("<u2").tobytes())
        offsets.append(offsets[-1] + len(starts))
    output.write(np.array(offsets, dtype="<i4").tobytes())
    output.write(packed)


def bake(sources):
    land = sources["ne_10m_geography_regions_polys.geojson"]
    seas = sources["ne_10m_geography_marine_polys.geojson"]
    units = sources["ne_50m_admin_0_map_units.geojson"]
    lakes = sources["ne_10m_lakes.geojson"]
    mask = sources["basinmask_01.msk"]
    extra = peninsulae(units)
    features = places(land, seas, lakes, extra + chinese_plains(units))
    output = io.BytesIO()
    output.write(struct.pack("<4sHHH", b"ONG1", WIDTH, HEIGHT, len(MAJORS) + len(features)))
    labels = [(name, "洲" if i < 7 else "洋", x, y, 0) for i, (_, name, x, y) in enumerate(MAJORS)]
    for f in features:
        anchor = f.anchor
        labels.append((f.name, f.kind, anchor.x, anchor.y, f.rank))
    for name, kind, x, y, rank in labels:
        write_string(output, name)
        write_string(output, kind)
        output.write(struct.pack("<ffB", x, y, rank))

    major_land = continent_parents(land, units, extra[0].geometry)
    write_rows(output, "land", features, major_land)
    del major_land
    oceans = ocean_parents(mask)
    local_basins = {
        "Gulf of Suez": "Indian", "Red Sea": "Indian", "Gulf of Aqaba": "Indian",
        "Persian Gulf": "Indian", "Norwegian Sea": "Atlantic", "Baffin Bay": "Arctic",
        "Hudson Bay": "Atlantic", "James Bay": "Atlantic", "Hudson Strait": "Atlantic",
        "North Sea": "Atlantic", "Black Sea": "Atlantic", "Sea of Azov": "Atlantic",
        "Bosporus": "Atlantic", "Dardanelles": "Atlantic", "Sea of Marmara": "Atlantic",
        "Bering Sea": "Pacific", "Chukchi Sea": "Arctic", "Greenland Sea": "Arctic",
    }
    for p, geo in seas:
        key = p["name"]
        if p["featurecla"] == "ocean":
            key = next(basin for basin in ("Pacific", "Atlantic", "Indian", "Southern", "Arctic") if basin.upper() in key.upper())
            paint(oceans, geo, ID[key])
        elif key in local_basins:
            paint(oceans, geo, ID[local_basins[key]])
    # Use 60 S at every longitude, including the continental coast and southern marginal seas.
    oceans[(np.arange(HEIGHT) + .5) * 180 / HEIGHT - 90 < -60] = ID["Southern"]
    write_rows(output, "marine", features, oceans)
    write_rows(output, "lake", features)
    print(f"{len(labels)} labels, {len(features)} local physical regions; {output.tell():,} bytes")
    return output.getvalue()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cache", type=Path, default=Path(tempfile.gettempdir()) / "orbis-natural-earth-f1890d9")
    parser.add_argument("--offline", action="store_true", help="use only the verified local source cache")
    parser.add_argument("--check", action="store_true", help="compare rebuilt bytes with the shipped resource")
    args = parser.parse_args()
    result = bake(load_sources(args.cache, args.offline))
    if args.check:
        if OUTPUT.read_bytes() != result:
            raise SystemExit("Shipped Earth natural geography does not match its sources")
    else:
        OUTPUT.write_bytes(result)
    print(hashlib.sha256(result).hexdigest(), OUTPUT.name)
