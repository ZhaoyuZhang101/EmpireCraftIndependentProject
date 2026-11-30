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
KINDS = ("Swing", "Hit", "Heavy", "Block", "Parry")


def digest(data):
    return hashlib.sha256(data).hexdigest()


def bake(args):
    repo = args.checkout.resolve()
    upstream = repo / "game/apps/web/src/han3d"
    revision = subprocess.check_output(["git", "-C", str(repo), "rev-parse", "HEAD"], text=True).strip()
    if revision != REVISION:
        raise ValueError(f"Expected han-mmo {REVISION}, found {revision}")
    if subprocess.check_output(["git", "-C", str(repo), "status", "--porcelain", "--", str(upstream)], text=True).strip():
        raise ValueError("The source modules contain uncommitted changes")
    images, audio, records, origins = [], [], [], {}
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
            samples = base64.b64decode(result["wave"])
            pcm = array.array("h", samples)
            if sys.byteorder != "little":
                pcm.byteswap()
            peak = max(abs(n) for n in pcm)
            if peak < 250 or sum(n*n for n in pcm) < 10000000:
                raise ValueError(f"Empty WebAudio {kind}, peak {peak}")
            if samples not in audio:
                audio.append(samples)
            first = len(images)
            occupied = [0, 0]
            for pair in result["frames"]:
                for layer, encoded in enumerate(pair):
                    img = Image.open(io.BytesIO(base64.b64decode(encoded))).convert("RGBA")
                    if img.size != (128, 128):
                        raise ValueError("Unexpected renderer target")
                    box = img.getchannel("A").getbbox()
                    if box and (box[0] == 0 or box[1] == 0 or box[2] == 128 or box[3] == 128):
                        raise ValueError(f"Clipped source geometry in {kind}, layer {layer}: {box}")
                    occupied[layer] += bool(box)
                    images.append(img)
            if occupied[0] < 2 or (kind != "Swing") != (occupied[1] > 0):
                raise ValueError(f"Missing source effect {kind}, active frames {occupied}")
            records.append((first, len(result["frames"]), audio.index(samples)))
            origins[kind] = dict(clip=result["attack"], sound=result["sounds"], frames=records[-1][1],
                                 visibleAirGround=occupied, pcmSha256=digest(samples))
        browser.close()
    columns = 16
    rows = (len(images) + columns - 1) // columns
    atlas = Image.new("RGBA", (columns * 128, rows * 128))
    for i, image in enumerate(images):
        atlas.paste(image, (i % columns * 128, i // columns * 128))
    png = io.BytesIO()
    atlas.save(png, "PNG", compress_level=9)
    pixels = png.getvalue()
    out = bytearray(struct.pack("<4sBBBBffff", b"HFX1", columns, rows, len(records), len(audio), 20, 4, 1.1, 12))
    for r in records:
        out.extend(struct.pack("<HBB", *r))
    out.extend(struct.pack("<I", len(pixels)))
    out.extend(pixels)
    for sample in audio:
        out.extend(struct.pack("<II", 48000, len(sample) // 2))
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
    print(f"{len(images)} source frames, {len(audio)} audio clips, {len(out)} bytes, SHA-256 {digest(out)}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("checkout", type=Path)
    edge = Path(os.environ.get("ProgramFiles(x86)", "")) / "Microsoft/Edge/Application/msedge.exe"
    parser.add_argument("--chromium", type=Path, default=edge if edge.is_file() else None)
    parser.add_argument("--check", action="store_true")
    bake(parser.parse_args())
