#!/usr/bin/env python3
"""Make an incremental patch release from a Windows player build.

For every file in the build folder the manifest records its path, size, SHA-256 and
the URL its content can be downloaded from. Content that already shipped in an earlier
release keeps the earlier URL; only new content is copied to the output folder, named
by its SHA-256, and uploaded. The game (GameUpdater / GamePatch) compares the newest
manifest with its own files and downloads only what differs, from any older version.

Usage (see Tools/Patch/README.md):
  python Tools/Patch/make_patch.py --build D:/Builds/EmpireCraft --version 0.9.0 --notes "..." [--publish]
"""
import argparse
import hashlib
import json
import os
import shutil
import subprocess
import sys
import tempfile
import zipfile

MANIFEST = "patch_manifest.json"
SKIP_FILES = {MANIFEST, "update_url.txt"}
SKIP_DIRS_SUFFIX = ("_DoNotShip", "_ButDontShipItWithYourGame")
SKIP_DIRS = {"_update"}


def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def walk(build):
    for top, dirs, files in os.walk(build):
        dirs[:] = sorted(d for d in dirs
                         if d not in SKIP_DIRS and not d.endswith(SKIP_DIRS_SUFFIX)
                         and not (top == build and d.startswith(".")))
        for name in sorted(files):
            rel = os.path.relpath(os.path.join(top, name), build).replace("\\", "/")
            if rel in SKIP_FILES:
                continue
            yield rel


def git_repo():
    try:
        url = subprocess.check_output(["git", "remote", "get-url", "origin"], text=True).strip()
    except Exception:
        return None
    for prefix in ("https://github.com/", "git@github.com:"):
        if url.startswith(prefix):
            return url[len(prefix):].removesuffix(".git")
    return None


def latest_manifest(repo):
    """The manifest of the newest published release, or None for the first release."""
    tmp = tempfile.mkdtemp()
    try:
        r = subprocess.run(["gh", "release", "download", "--repo", repo, "--pattern", MANIFEST, "--dir", tmp],
                           capture_output=True, text=True)
        path = os.path.join(tmp, MANIFEST)
        if r.returncode != 0 or not os.path.exists(path):
            return None
        with open(path, encoding="utf-8") as f:
            return json.load(f)
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--build", required=True, help="Unity Windows build folder (the one holding the .exe)")
    ap.add_argument("--version", required=True, help="version shown to players, e.g. 0.9.0")
    ap.add_argument("--tag", help="release tag (default v<version>)")
    ap.add_argument("--repo", help="GitHub owner/name (default: origin remote)")
    ap.add_argument("--notes", default="", help="short release notes shown in game")
    ap.add_argument("--prev", help="previous patch_manifest.json (default: download from the latest release)")
    ap.add_argument("--first", action="store_true", help="first release: do not look for a previous manifest")
    ap.add_argument("--base-url", help="URL prefix new content is served from (default: the release's download URL)")
    ap.add_argument("--out", help="output folder (default: <build>/../patch_out/<tag>)")
    ap.add_argument("--zip", action="store_true", help="also write the full game zip for new players")
    ap.add_argument("--publish", action="store_true", help="create the GitHub release with gh and upload")
    a = ap.parse_args()

    build = os.path.abspath(a.build)
    tag = a.tag or "v" + a.version
    repo = a.repo or git_repo()
    if not repo and not a.base_url:
        sys.exit("No --repo and no GitHub origin remote; pass --repo or --base-url.")
    base = (a.base_url or f"https://github.com/{repo}/releases/download/{tag}").rstrip("/")
    out = os.path.abspath(a.out or os.path.join(os.path.dirname(build), "patch_out", tag))

    exes = [n for n in os.listdir(build) if n.lower().endswith(".exe") and n != "UnityCrashHandler64.exe"]
    if len(exes) != 1:
        sys.exit(f"Expected one game .exe in {build}, found {exes}")

    if a.prev:
        with open(a.prev, encoding="utf-8") as f:
            prev = json.load(f)
    elif a.first:
        prev = None
    else:
        prev = latest_manifest(repo)
        if prev is None:
            sys.exit("Could not download the previous patch_manifest.json. "
                     "Pass --first for the very first release, or --prev <file>.")

    known = {f["sha256"]: f["url"] for f in (prev or {}).get("files", [])}
    os.makedirs(out, exist_ok=True)
    files, new_blobs, new_bytes = [], set(), 0
    for rel in walk(build):
        path = os.path.join(build, rel)
        digest = sha256(path)
        size = os.path.getsize(path)
        url = known.get(digest)
        if url is None:
            url = f"{base}/{digest}"
            if digest not in new_blobs:
                shutil.copyfile(path, os.path.join(out, digest))
                new_blobs.add(digest)
                new_bytes += size
        files.append({"path": rel, "size": size, "sha256": digest, "url": url})

    manifest = {
        "build": (prev or {}).get("build", 0) + 1,
        "version": a.version,
        "exe": exes[0],
        "notes": a.notes,
        "files": files,
    }
    text = json.dumps(manifest, ensure_ascii=False, indent=2)
    for target in (os.path.join(out, MANIFEST), os.path.join(build, MANIFEST)):
        with open(target, "w", encoding="utf-8", newline="\n") as f:
            f.write(text)

    assets = [os.path.join(out, MANIFEST)] + [os.path.join(out, d) for d in sorted(new_blobs)]
    if a.zip:
        name = os.path.join(out, f"EmpireCraft-{a.version}-win64.zip")
        with zipfile.ZipFile(name, "w", zipfile.ZIP_DEFLATED) as z:
            for rel in list(walk(build)) + [MANIFEST]:
                z.write(os.path.join(build, rel), rel)
        assets.append(name)

    total = sum(f["size"] for f in files)
    print(f"build {manifest['build']} ({a.version}): {len(files)} files, {total / 2**20:.1f} MB in game; "
          f"{len(new_blobs)} new files, {new_bytes / 2**20:.1f} MB to upload -> {out}")

    if a.publish:
        if not repo:
            sys.exit("--publish needs a GitHub repo.")
        cmd = ["gh", "release", "create", tag, "--repo", repo, "--title", f"{a.version}",
               "--notes", a.notes or a.version] + assets
        subprocess.run(cmd, check=True)
        print(f"published {tag} to {repo}")


if __name__ == "__main__":
    main()
