"""Read complete Bench / Drive / TraceDrive folders without dropping slow frames.

    python Validation/Rendering/summarize_near_surface.py BenchA DriveA DriveB --check

Supply independent runs of one build per invocation. Different hardware, maps,
sites and populations form separate groups. TraceDrive includes profiler costs,
so it is always reported separately. --check enforces the Phase 5 timing gates
for one group with at least 2,000 actual Drive frames and all eight Bench windows.
"""

import argparse
import csv
import math
import re
import sys
from collections import defaultdict
from pathlib import Path


def require(ok, message):
    if not ok:
        raise ValueError(message)


def read_ms(path, expected=None):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        rows = list(csv.DictReader(stream))
    require(rows and (expected is None or len(rows) == expected), f"{path}: {len(rows)} frames")
    require(all(int(row["frame"]) == i for i, row in enumerate(rows)), f"{path}: frame order")
    ms = [float(row["ms"]) for row in rows]
    require(all(math.isfinite(t) and t > 0 for t in ms), f"{path}: invalid elapsed time")
    return ms


def stats(label, ms):
    ordered = sorted(ms)
    n = len(ms)
    # Match StreetRound's integer rank and strict 16.67 ms comparison.
    fps = 1000 * n / sum(ms)
    p95, p99 = ordered[n * 95 // 100], ordered[n * 99 // 100]
    slow = sum(t > 16.67 for t in ms)
    print(f"{label}: n={n} fps={fps:.2f} P95={p95:.3f} P99={p99:.3f} "
          f"max={ordered[-1]:.3f}ms >16.67={slow} elapsed={sum(ms) / 1000:.4f}s")
    return fps, p95, slow


def report_peak_phases(path, begin=0, end=None):
    # NextFrameAsync can resume after Update and before rendering. A single
    # measured interval then includes the previous image and the next tick.
    # Never add a nested street tick to the full post-render duration.
    with path.open(encoding="utf-8-sig", newline="") as stream:
        rows = list(csv.DictReader(stream))[begin:end]
    row = max(rows, key=lambda sample: float(sample["ms"]))
    if "CameraPasses" not in row:
        return
    n, ticks = int(row["CameraPasses"]), int(row["streetTicks"])
    prefix = f"    peak frame {row['frame']} ({float(row['ms']):.3f} ms)"
    # Each row below is a distinct level. Roads belong to town, and
    # street phases belong to CityTickMs, so do not add levels together.
    def components(scope, names):
        parts = sorted(((float(row[key]), key[:-2]) for key in names if key in row), reverse=True)
        shown = [f"{name}={ms:.3f}" for ms, name in parts[:4] if ms >= .5]
        if shown:
            print(f"      {scope} (ms) " + " ".join(shown))

    components("town", ("TownPrepMs", "SheetsMs", "FocusMs", "CityTickMs", "PresentMs", "LabelsMs",
                        "DistrictJoinsMs", "RoadsMs", "PartiesMs", "ArmiesMs", "TownHudMs"))
    components("preparation", ("TownSetupMs", "SurveysMs", "BackgroundMs", "HabitatMs", "VisibilityMs",
                               "FocusTownMs", "EvolutionMs", "HouseholdsMs", "GatheringMs", "TownViewsMs"))
    components("hud", ("BattleHudMs", "EndPinsMs", "StreetControlsMs", "CityInfoMs"))
    components("street", ("PavingMs", "SceneJobsMs", "BuildingsMs", "WallsMs",
                          "adjacentMs", "plantsMs", "walkMs", "rideMs"))
    components("paving", ("StageOutfitsMs", "EntranceMs", "MakePavingMs", "BridgeCastersMs",
                          "UploadPavingMs", "ReserveWalkMs"))
    components("scene", ("BeginPeopleMs", "StreetLifeMs"))
    components("walls", ("WallSpansMs", "WallJoinsMs", "CanalMs", "PortalsMs", "WallSceneMs", "HeritageMs"))
    components("after drawing", ("WallReserveMs",))
    components("walk", ("SurveyWalkMs", "WalkSelectMs", "WalkInstallMs", "WalkStepMs"))
    components("ride", ("FieldHandsMs", "TransitStepMs"))
    if int(row.get("WalkGraphs", 0)):
        print(f"      walk graphs={row['WalkGraphs']} nodes={row['WalkNodes']} rows={row['SurveyedRows']} "
              f"slices={row['PreparedSlices']} pairs={row['PreparedPairs']} searches={row['FirstSearches']}")
    if int(row.get("FrameCollections", 0)):
        print(f"      GC collections={row['FrameCollections']}")
    if float(row.get("RoadsMs", 0)) >= .5:
        components("roads", ("CorridorMs", "FarmMouthMs", "ApproachMs", "FitParcelsMs", "FitRiverMs",
                             "BuildRoadMs", "CollectorMs", "PublishMs", "FreightMs"))
        components("approach", ("MeetTrunksMs", "SeamFitMs", "FrontageMs"))
        if float(row.get("SlowLinkMs", 0)) >= .5:
            print(f"      slowest link #{row['SlowLinkA']} to #{row['SlowLinkB']} "
                  f"{float(row['SlowLinkMs']):.3f} ms over {row['RevisedLinks']} revised links")
    if n != 1 or ticks != 1:
        print(f"{prefix} camera passes={n} street ticks={ticks}, no unique timing split")
        return
    cull, rendered, after, start, stop = (float(row[key]) for key in
        ("PreCullOffsetMs", "PostRenderOffsetMs", "PostRenderToSampleMs",
         "StreetStartOffsetMs", "StreetEndOffsetMs"))
    intervals = sorted([(cull, rendered, "camera"), (start, stop, "street")])
    (a, b, first), (c, d, second) = intervals
    finish = rendered + after
    if not 0 <= a <= b <= c <= d <= finish + 0.0002:
        print(f"{prefix} overlapping callbacks, no disjoint timing split")
        return
    print(f"{prefix} before={a:.3f} {first}={b-a:.3f} between={c-b:.3f} "
          f"{second}={d-c:.3f} tail={max(finish-d, 0):.3f} ms")


def read_run(folder, phases=False):
    report = (folder / "report.txt").read_text(encoding="utf-8-sig")
    lines = report.splitlines()
    require(lines and lines[-1].strip() == "PASS", f"{folder}: incomplete or failed play probe")
    mode = lines[0].removeprefix("Play probe ").strip()
    require(mode in ("Bench", "DayBench", "Drive", "TraceDrive"), f"{folder}: unsupported {mode}")
    hardware = next(line for line in lines if line.startswith("BENCH "))
    world = next(line for line in lines if line.startswith("world="))
    static = mode in ("Bench", "DayBench")
    if static:
        matches = re.findall(r"^PERF site=(\d+) (.+?) pop=(\d+) era=(\d+) ppm=([\d.]+)", report, re.M)
        sites = sorted(set(row[:4] for row in matches))
        require(len(matches) == 8, f"{folder}: need eight static windows")
    else:
        starts = re.findall(r"^START (\d+) (.+?) E(\d+) day=", report, re.M)
        population = dict(re.findall(r"^DRIVE (\d+) (\d+) wheel-in ", report, re.M))
        sites = sorted((key, name, population[key], era) for key, name, era in starts)
    require(len(sites) == len({s[0] for s in sites}) == 2, f"{folder}: need two distinct cities")
    print(f"\n{folder}  {mode}")
    frames, checks = [], []
    for key, name, pop, era in sites:
        prefix = f"  #{key} {name} E{era} pop={pop}"
        if static:
            for ppm, token in ((2.35, 24), (5, 50), (13, 130), (38, 380)):
                require(any(r[0] == key and float(r[4]) == ppm for r in matches),
                        f"{folder}: missing #{key} {ppm} px/m")
                path = folder / f"bench-{key}-{token}.csv"
                ms = read_ms(path, 96)
                fps, _, _ = stats(f"{prefix} {ppm}px/m", ms)
                if phases:
                    report_peak_phases(path)
                checks.append((fps >= 95, f"#{key} {ppm}px/m below 95 FPS"))
                frames.extend(ms)
        else:
            path = folder / f"drive-{key}.csv"
            ms = read_ms(path, 500)
            frames.extend(ms)
            for leg, begin, end in (("wheel-in", 0, 152), ("pan", 152, 348), ("wheel-out", 348, 500)):
                segment = ms[begin:end]
                stats(f"{prefix} {leg}", segment)
                if phases:
                    report_peak_phases(path, begin, end)
                if leg != "pan":
                    checks.append((max(segment) <= 28, f"#{key} {leg} exceeds 28 ms"))
        for phase in ("cold-entry", "cold-exit", "warm-entry", "warm-exit", "map-reset"):
            path = folder / f"transition-{key}-{phase}.csv"
            if not path.exists():
                if phase != "map-reset":
                    checks.append((False, f"#{key} missing {phase} trace"))
                continue
            sample = read_ms(path)
            stats(f"    {phase}", sample)
            if phases:
                report_peak_phases(path)
            if phase == "warm-entry":
                checks.append((sum(sample) <= 500, f"#{key} warm entry exceeds 0.5 s"))
            if phase.endswith("-exit"):
                checks.append((max(sample) <= 28, f"#{key} {phase} exceeds 28 ms"))
    stats(f"  {mode} total", frames)
    return (lines[1], hardware, world, tuple(sites)), (mode, frames, checks, folder)


def summarize(identity, runs):
    print("\n" + " | ".join(identity[:3]), "\n ", identity[3])
    measured = [run for run in runs if run[0] in ("Bench", "Drive")]
    if not measured:
        print("Diagnostic samples only")
        return False
    issues = [f"{folder.name} {why}" for _, _, checks, folder in measured for ok, why in checks if not ok]
    if not any(mode == "Bench" for mode, *_ in measured):
        issues.append("missing Bench")
    drives = [times for mode, times, *_ in measured if mode == "Drive"]
    require(len({tuple(t) for t in drives}) == len(drives), "duplicate Drive samples")
    ms = [t for run in drives for t in run]
    if len(ms) < 2000:
        issues.append("fewer than 2000 Drive frames")
    if ms:
        fps, p95, slow = stats("  pooled Drive", ms)
        if fps < 90:
            issues.append("Drive below 90 FPS")
        if p95 > 14:
            issues.append("Drive P95 exceeds 14 ms")
        if slow * 2000 > 98 * len(ms):
            issues.append("slow-frame rate exceeds 98/2000")
    if "1600x900" not in identity[1] or "RTX 5070" not in identity[0]:
        issues.append("different reference resolution or GPU")
    print("TIMING GATES " + ("PASS" if not issues else "NOT MET\n  " + "\n  ".join(issues)))
    return not issues


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folders", nargs="+", type=Path)
    parser.add_argument("--check", action="store_true", help="exit 1 unless one comparable group passes")
    parser.add_argument("--phases", action="store_true", help="show camera timing and nested town, street and road costs for peak frames")
    args = parser.parse_args()
    require(len({f.resolve() for f in args.folders}) == len(args.folders), "duplicate result folder")
    groups = defaultdict(list)
    for folder in args.folders:
        identity, run = read_run(folder, args.phases)
        groups[identity].append(run)
    results = [summarize(key, runs) for key, runs in groups.items()]
    return int(args.check and results != [True])


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, ValueError, KeyError, StopIteration) as exc:
        sys.exit(f"Invalid near-surface results: {exc}")
