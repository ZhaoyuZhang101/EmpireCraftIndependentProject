"""Run offline checks of the shipping wardrobe, including the generated head assets.

python Tools/CivilizationDemo/verify_resident_layers.py
Uses only the standard library. The Unity player probe checks the assembled outfit.
"""
from collections import Counter
from math import isfinite
from pathlib import Path
from struct import unpack
import re

from bake_resident_fits import generate

ROOT = Path(__file__).resolve().parents[2]
ART = ROOT / 'Assets/ORBIS/Resources/ORBIS/CivilizationDemo/Han'
CODE = ROOT / 'Assets/ORBIS/Runtime/FlatWorld/CivilizationDemo'


def check(ok, description):
    if not ok:
        raise ValueError(description)


def wardrobe():
    source = (CODE / 'TownArchitecture.Cultures.cs').read_text(encoding='utf-8')
    names = re.search(r'enum CultureStyle\s*\{([^}]+)\}', source).group(1)
    styles = [s.strip() for s in names.split(',') if s.strip()]
    # A missing locale quietly falls back to Neutral in StyleOf(). Check the
    # data directories as well as the enum so a newly added family is noticed.
    locales = ROOT / 'Assets/EmpireCraft/Data/Locales/Cultures'
    families = {p.name[len('Culture_'):] for p in locales.glob('Culture_*') if p.is_dir()}
    check(families, 'No culture data directories found')
    missing = sorted(families.difference(styles))
    check(not missing, f'Cultures without a dedicated wardrobe row: {missing}')
    table = (ART / 'HanWardrobe.cginc').read_text(encoding='utf-8')
    data = re.findall(r'^\s*HAN_CUTS\(([^)]+)\),?\s*//\s*(\w+)', table, flags=re.M)
    check([key for _, key in data] == styles, 'Cut order differs from CultureStyle')
    check(len(styles) <= 32 and f'hanWardrobe[{len(styles)}]' in table,
          'Check style mask and size of shader table')
    for row, key in data:
        values = [int(field.strip(), 16) for field in row.split(',')]
        check(len(values) == 8 and len(set(values[:6])) == 6, f'{key}: expected six distinct eras')
        check(all(0 <= code < 65536 for code in values[:6]), f'{key}: cut exceeds four nibbles')
        check(all(0 <= colour < 4096 for colour in values[6:]), f'{key}: invalid RGB444')
    check((ART / 'HanBodyFit.cginc').read_text(encoding='utf-8') == generate(), 'Stale sleeve fit curves')
    print(f'{len(families)} registered families, {len(styles)} styles in runtime order, '
          f'{len(styles)*6} era entries, fit curves synchronized')


def headwear():
    # The shader uses a single integer station for both the C# hat and
    # its re-blocked variants. One missing row would shift every later cap.
    source = (ART / 'HanHeadwear.cginc').read_text(encoding='utf-8')
    table = re.search(r'hanHatBlock\s*\[(\d+)\]\s*=\s*\{(.*?)\}', source, re.S)
    check(table, 'Missing headwear profiles')
    data = re.sub(r'//[^\n]*', '', table[2])
    rows = [tuple(map(float, line.split(','))) for line in re.findall(r'float4\(([^)]*)\)', data)]
    check(len(rows) == int(table[1]) == 7 * 18, 'Incomplete headwear station table')
    profiles = set()
    for i in range(0, len(rows), 18):
        block = rows[i:i+18]
        for j, row in enumerate(block):
            where = f'Hat {1+i//18}, station {j}'
            check(len(row) == 4 and all(map(isfinite, row)), where + ' has invalid coordinates')
            check(row[0] > 0 and row[2] > 0, where + ' has a collapsed radius')
            if j:
                check(row[:3] != block[j-1][:3], where + ' repeats the previous ring')
        profiles.add(tuple(r[:3] for r in block))
    check(len(profiles) == 7, 'Two hat cuts share an identical silhouette')

    # The body and ink clip per fragment. Picking and both shadow passes
    # compute visibility on the same posed vertices, before interpolation.
    for file, colour, depth in [('HanPixel.shader', 2, 2), ('HanStudio.shader', 2, 0),
                                ('TownCrowdPicking.shader', 0, 1)]:
        shader = (ART / file).read_text(encoding='utf-8')
        shader = re.sub(r'\s+', '', re.sub(r'//[^\n]*|/\*.*?\*/', '', shader, flags=re.S))
        check('HanTownPose.cginc"' in shader, file + ' lost the shared pose include')
        if colour:
            check(shader.count('hanRegimentalCloth(') == 1,
                  file + ' no longer shares the uniform dye with the other camera')
        check(shader.count('applyPose(v,currentPose())') >= int(bool(colour)) + depth,
              file + ' skips the fitted head in a vertex pass')
        check(shader.count('clip(visiblePart(i.part.w,i.look.w))') >= colour,
              file + ' no longer clips hidden hair in body or ink')
        check(shader.count('visiblePart(v.part.w,UNITY_ACCESS_INSTANCED_PROP(HanPeople,_HanLook).w)') >= depth,
              file + ' no longer masks hidden hats in a depth or picking pass')
    print(f'{len(profiles)} hat profiles, {len(rows)} stations, shared pose and visibility in all three shaders')


def head_topology(samples, faces, context):
    edges = Counter()
    parts = Counter()
    used = set()
    for v in samples:
        parts[v[-1]] += 1
        check(abs(sum(n*n for n in v[3:6]) / (8192**2) - 1) < .002, context + 'normal')
        check(abs(v[0]) < 16000 and abs(v[1]) < 19500 and abs(v[2]) < 19000, context + 'extent')
    check(set(parts) == {0, 1, 2}, context + 'skin, cornea or brow missing')
    for a, b, c in faces:
        p, q, r = samples[a], samples[b], samples[c]
        check(p[-1] == q[-1] == r[-1], context + 'triangle crosses material boundary')
        u = [q[i]-p[i] for i in range(3)]
        v = [r[i]-p[i] for i in range(3)]
        check(any(u[i]*v[i-1] != u[i-1]*v[i] for i in range(3)), context + 'collapsed triangle')
        edges.update(((a, b), (b, c), (c, a)))
        used.update((a, b, c))
    check(len(used) == len(samples) and max(edges.values()) == 1, context + 'orphan or flipped seam')
    eyelids = set()
    surface = set()
    for a, b in edges:
        if (b, a) in edges:
            continue
        p, q = samples[a], samples[b]
        check(p[0] != 0 or q[0] != 0, context + 'split midline')
        # The underside of the head tucks into the separately rigged neck.
        if p[-1] == 2 or max(p[1], q[1]) < -7200:
            continue
        edge = (p[:3], q[:3])
        (eyelids if p[-1] == 0 else surface).add(edge if p[-1] == 0 else edge[::-1])
    check(eyelids == surface and len(eyelids) >= 8, context + 'eye rim seam')
    check(sum(p[0] < 0 for p, q in surface)*2 == len(surface), context + 'unpaired lid loops')


def heads(path, magic, levels):
    with (ART / path).open('rb') as binary:
        check(binary.read(4) == magic, 'Unexpected head format')
        for name, fits in levels:
            count, triangles = unpack('<HH', binary.read(4))
            indices = unpack(f'<{triangles*3}H', binary.read(6*triangles))
            check(max(indices) < count, name + ' head index range')
            faces = list(zip(*[iter(indices)]*3))
            unique = set()
            for fit in range(fits):
                samples = [unpack('<10h', binary.read(20)) for i in range(count)]
                head_topology(samples, faces, f'{name} fit {fit}: ')
                unique.add(tuple(v[:3] for v in samples))
            check(len(unique) == fits, name + ' duplicate shape')
            print(f'{name} heads: {fits} fits, {count} vertices, {triangles} triangles each')
        check(binary.read(1) == b'', 'Trailing head data')


if __name__ == '__main__':
    wardrobe()
    headwear()
    heads('ResidentHeads.bytes', b'RHD1', [('near',6), ('street',2)])
    heads('ResidentPortraits.bytes', b'RHP1', [('portrait',6)])
