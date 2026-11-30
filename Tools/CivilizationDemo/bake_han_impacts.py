"""Bake the pinned han-mmo WebGL and WebAudio effects. Requires Pillow, Playwright and Chromium."""
import argparse
import array
import base64
import hashlib
import io
import json
import os
from pathlib import Path
import struct
import subprocess
import sys

from PIL import Image
from playwright.sync_api import sync_playwright

HERE = Path(__file__).resolve().parent
TARGET = HERE.parents[1] / "Assets/ORBIS/Resources/ORBIS/CivilizationDemo/Han/CombatImpacts.bytes"
SOURCE = HERE / "HanCombatImpacts.source.json"
REVISION = "c861f065207cbd66ce41b8a0e699ee62dc18769b"
MODULES = ("facegen-core", "core", "daobing", "palette", "cloth_fast", "body", "head",
           "character", "classes", "crowd_visibility", "renderer", "combat", "feedback")
KINDS = ("Swing", "Hit", "Heavy", "Block", "Parry", "GuardBreak", "Slam")
SAMPLE_RATE = 48000
EXPECTED_EFFECTS = {
    "Block": dict(glyphs=[["block", "格"]]),
    "Parry": dict(glyphs=[["parry", "彈"]]),
    "GuardBreak": dict(glyphs=[["break", "破"]], sparks=18, radialLines=[12], slashes=0,
                       rings=[[1.1, 0]], dust=0),
    "Slam": dict(glyphs=[["power", "破"]], sparks=13, radialLines=[12, 18], slashes=1,
                 rings=[[.95, 0], [2.1, -.04], [2.9, -.12]], dust=18),
}


def digest(data):
    return hashlib.sha256(data).hexdigest()


def tile(encoded, kind, layer):
    img = Image.open(io.BytesIO(base64.b64decode(encoded))).convert("RGBA")
    if img.size != (128, 128):
        raise ValueError("Unexpected renderer target")
    box = img.getchannel("A").getbbox()
    if box and (box[0] == 0 or box[1] == 0 or box[2] == 128 or box[3] == 128):
        raise ValueError(f"Clipped source geometry in {kind}, layer {layer}: {box}")
    return img, box


def bake(args):
    repo = args.checkout.resolve()
    upstream = repo / "game/apps/web/src/han3d"
    revision = subprocess.check_output(["git", "-C", str(repo), "rev-parse", "HEAD"], text=True).strip()
    if revision != REVISION:
        raise ValueError(f"Expected han-mmo {REVISION}, found {revision}")
    if subprocess.check_output(["git", "-C", str(repo), "status", "--porcelain", "--", str(upstream)], text=True).strip():
        raise ValueError("The source modules contain uncommitted changes")
    images, reversed_air, audio, records, origins = [], [], [], [], {}
    # Hash and execute canonical Git blobs so checkout line-ending conversion cannot alter provenance.
    source_dir = upstream.relative_to(repo).as_posix()
    scripts = {name: subprocess.check_output(["git", "-C", str(repo), "show", f"{revision}:{source_dir}/{name}.js"])
               for name in MODULES}
    with sync_playwright() as playwright:
        options = dict(headless=True, args=["--use-gl=angle", "--use-angle=swiftshader", "--enable-unsafe-swiftshader"])
        if args.chromium:
            options["executable_path"] = str(args.chromium)
        browser = playwright.chromium.launch(**options)
        for kind in KINDS:
            page = browser.new_page()
            page.set_content("<html lang='zh-Hant'><body></body></html>")
            for code in scripts.values():
                page.add_script_tag(content=code.decode("utf-8-sig"))
            page.add_script_tag(path=str(HERE / "capture_han_impacts.js"))
            result = page.evaluate("kind => captureHanImpact(kind)", kind)
            page.close()
            effects = result["effects"]
            for key, expected in EXPECTED_EFFECTS.get(kind, dict(glyphs=[])).items():
                if effects[key] != expected:
                    raise ValueError(f"Unexpected source {kind} {key}: {effects[key]}")
            samples = base64.b64decode(result["wave"])
            pcm = array.array("h", samples)
            if sys.byteorder != "little":
                pcm.byteswap()
            peak = max(abs(n) for n in pcm)
            if peak < 250 or sum(n*n for n in pcm) < 10000000:
                raise ValueError(f"Empty WebAudio {kind}, peak {peak}")
            if kind == "Slam":
                tail = pcm[round(.26*SAMPLE_RATE):round(.35*SAMPLE_RATE)]
                silent_start = round(.38*SAMPLE_RATE)
                if len(pcm) <= silent_start or max(map(abs, tail), default=0) < 12 or any(pcm[silent_start:]):
                    raise ValueError("Slam did not capture the low thud past .26 s and its full decay to silence")
            if samples not in audio:
                audio.append(samples)
            first = len(images)
            layers = [[], []]
            occupied = [0, 0]
            floor_width = floor_frames = 0
            for frame, pair in enumerate(result["frames"]):
                for layer, encoded in enumerate(pair):
                    img, box = tile(encoded, kind, layer)
                    occupied[layer] += bool(box)
                    if box and layer == 1:
                        floor_width = max(floor_width, box[2] - box[0])
                        floor_frames = frame + 1
                    if box and frame == len(result["frames"]) - 1 and kind in ("GuardBreak", "Slam"):
                        raise ValueError(f"Last frame still contains a source effect in {kind}, layer {layer}")
                    layers[layer].append(img)
            if occupied[0] < 2 or (kind != "Swing") != (occupied[1] > 0):
                raise ValueError(f"Missing source effect {kind}, active frames {occupied}")
            extent = result["floorExtent"]
            if kind == "Slam" and floor_width * extent / 128 < 5.7:
                raise ValueError("Largest 2.9 m slam ring did not reach its full diameter")
            left = [tile(encoded, kind, "left-facing air")[0] for encoded in result["reverseAir"]]
            if bool(left) != bool(effects["glyphs"]):
                raise ValueError(f"Missing directional glyph frames for {kind}")
            # Once only the status glyph remains, both directions can display its ordinary air cell.
            while left and left[-1].tobytes() == layers[0][len(left)-1].tobytes():
                left.pop()
            if effects["glyphs"] and not left:
                raise ValueError(f"Missing directional contact geometry for {kind}")
            reversed_air.append(left)
            images.extend(layers[0])
            images.extend(layers[1][:floor_frames])
            records.append((first, len(result["frames"]), audio.index(samples), floor_frames, extent))
            origins[kind] = dict(clip=result["attack"], sound=result["sounds"], frames=records[-1][1],
                                 visibleAirGround=occupied, floorExtent=extent, leftFacingAirFrames=len(left),
                                 sourceEffects=effects, pcmSamples=len(pcm), pcmSha256=digest(samples))
        browser.close()
    shield_sounds = {origins[kind]["pcmSha256"] for kind in ("Block", "Parry", "GuardBreak")}
    if len(shield_sounds) != 1 or len(audio) != 5:
        raise ValueError("Expected one shared source shield clang and five distinct samples")
    for i, left in enumerate(reversed_air):
        records[i] += (len(images) if left else 0, len(left))
        images.extend(left)
    columns = 16
    rows = (len(images) + columns - 1) // columns
    atlas = Image.new("RGBA", (columns * 128, rows * 128))
    for i, image in enumerate(images):
        atlas.paste(image, (i % columns * 128, i // columns * 128))
    png = io.BytesIO()
    atlas.save(png, "PNG", compress_level=9)
    pixels = png.getvalue()
    out = bytearray(struct.pack("<4sBBBBffff", b"HFX2", columns, rows, len(records), len(audio), 20, 4, 1.1, 12))
    for r in records:
        out.extend(struct.pack("<HBBBfHB", *r))
    out.extend(struct.pack("<I", len(pixels)))
    out.extend(pixels)
    for sample in audio:
        out.extend(struct.pack("<II", SAMPLE_RATE, len(sample) // 2))
        out.extend(sample)
    report = dict(repository="https://github.com/monpai-lover/han-mmo", ref="refs/heads/codex/main-integration", commit=revision,
                  sourceDirectory="game/apps/web/src/han3d", sourceSha256={n + ".js": digest(b) for n,b in scripts.items()},
                  seeds=["ORBIS-Han-hit-v1", "ORBIS-Han-sample-v1"], events=origins, bakedSha256=digest(out),
                  policy="Original combat resolution, feedback.ingest, render, advance, PixelRenderer.readTarget and OfflineAudioContext. Ground rings and camera-facing contact marks occupy separate atlas cells. Campaign owns hit points.")
    manifest = (json.dumps(report, indent=2, ensure_ascii=False) + "\n").encode()
    if args.check:
        if TARGET.read_bytes() != out or SOURCE.read_bytes() != manifest:
            raise ValueError("Baked atlas, PCM or source manifest differs")
    else:
        TARGET.write_bytes(out)
        SOURCE.write_bytes(manifest)
    print(f"{len(images)} atlas cells, {len(audio)} audio clips, {len(out)} bytes, SHA-256 {digest(out)}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("checkout", type=Path)
    edge = Path(os.environ.get("ProgramFiles(x86)", "")) / "Microsoft/Edge/Application/msedge.exe"
    parser.add_argument("--chromium", type=Path, default=edge if edge.is_file() else None)
    parser.add_argument("--check", action="store_true")
    bake(parser.parse_args())
