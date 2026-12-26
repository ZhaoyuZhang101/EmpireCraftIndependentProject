#!/usr/bin/env python3
"""Port by member instead of by file.

A mod system file rarely compiles as a whole: one method that names something this
repository does not have yet (a war, a map zone) used to keep the whole file out, and
every file that calls into it. Here every unported file goes through the identity
rewrite and the by-type renames, and then Validation/PortSurvey `suspend` wraps exactly
the members that cannot compile yet in `#if EC_PENDING`. What is left compiles and can
come over; each round of new entity members lets more of it out of suspension.

  python Tools/PortTool/members.py [--mod <repo>] [--dirs ...] [--report members.json]   find and check
  python Tools/PortTool/members.py --apply members.json                                   bring the live files over

Files brought over this way are generated: do not edit them by hand, change the rules
(port_tool.py, Port/identity-members.json) or the entity layer and run this again.
Run from the repository root.
"""
import argparse
import datetime
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import closure
import port_tool as tool

# Whole folders of the mod's own logic, and single files of it that live among patches or compat code.
DIRS = closure.DEFAULT_DIRS + ["Scripts/GameClassExtensions", "Scripts/AI", "Scripts/Compatibility/NuclearDoctrineSystem.cs",
        "Scripts/GamePatches/EmpirePeacePatch.cs",
        "Scripts/GamePatches/CityPatch.cs",
        "Scripts/GamePatches/WarPatch.cs",
        "Scripts/GamePatches/ActorPatch.cs",
        "Scripts/GamePatches/CityExpansionPatch.cs"]

# Mod files to leave out of the port: the flag generator (Scripts/GeneralSystems/Flags), whose pure C# was ported by
# hand to Core/Flags (namespace EmpireCraft.Core.Flags) before the mod moved it there.
# RealmRelations colours the mod's diplomacy window and RelationMap its map layer (its enum takes the name of our
# RealmRelation); this game draws its own.
# HistoryScribe has an outside AI service write histories, with the player's own key: not brought over (the rest of the
# scribe's code keeps and files what is written; see ScribeSettings in Host/BaseGameAnswers.cs).
EXCLUDE = {"Scripts/GeneralSystems/Diplomacy/RealmRelations.cs", "Scripts/Layer/RelationMap.cs",
           "Scripts/GeneralSystems/History/HistoryScribe.cs"}
EXCLUDE_DIRS = ("Scripts/GeneralSystems/Flags/",)


# Types that hold both an `Actor Actor` and a `PersonView Person` (mod 2026-12 virtual people): the identity rewrite
# would turn the first into a second `Person`. In these files the member keeps the name Actor (its type still becomes
# Person), as do reads of it elsewhere (`context.Actor`), which the rewrite leaves alone. A use of the name not
# followed by another name, generic bracket or array is the member; `Actor actor`, `List<Actor>` are the type.
ACTOR_MEMBER = {"Scripts/GeneralSystems/EmpireLaw/EmpireLawSystem.cs", "Scripts/GeneralSystems/EmpireLaw/EmpireLawSystem.Justice.cs"}
ACTOR_MEMBER_USE = re.compile(r"(?<![.\w<])Actor\b(?!\s+@?[A-Za-z_]|\s*[>\[])")


REALM_MEMBER = {"Scripts/GeneralSystems/Decisions/DecisionSystem.Schemes.cs", "Scripts/GeneralSystems/Flags/KingdomFlagSystem.cs"}


def generated_header(text, path):
    """The header of a generated file names its source but not the commit, which the manifest records."""
    first, _, rest = text.partition("\n")
    if first.startswith("// Ported from the EmpireCraft mod: "):
        first = "// Generated from the EmpireCraft mod: %s. Do not edit by hand: Tools/PortTool/members.py rewrites it;" % path
    if path == "Scripts/GeneralSystems/Warfare/CorpsSystem.cs":
        # WorldSwitch independently resets the live road and army systems. The
        # first monthly corps update must not clear routes found during pause.
        rest = rest.replace("        RoadNetwork.ResetWorldState();",
                            "        // The host owns road planning independently of the army. WorldSwitch resets both systems.")
        # Local field battles already own the units on these days.
        rest = rest.replace("if (corps == null || corps.parent_id >= 0) return 0f;",
                            "if (corps == null || corps.InContact || corps.parent_id >= 0) return 0f;")
        rest = rest.replace("corps != null && corps.order_id < 0 && corps.parent_id < 0 && !corps.vanguard && !corps.embarked &&",
                            "corps != null && !corps.InContact && corps.order_id < 0 && corps.parent_id < 0 && !corps.vanguard && !corps.embarked &&")
        for method, anchor, guard in (
            ("private static void Recover(", "            if (corps.supply < 0.5f)", "            if (corps.InContact) continue;"),
            ("private static void MarchBeat(", "        if (corps.embarked)", "        if (corps.InContact) return;"),
        ):
            start = rest.index(method)
            at = rest.index(anchor, start)
            if guard not in rest[start:at]:
                rest = rest[:at] + guard + "\n" + rest[at:]
    if path == "Scripts/GeneralSystems/Warfare/FrontSystem.cs":
        anchor = "            Assign(kingdom, list, MonthPressure, MonthLandingSectors);"
        if "list.Exists(c => c.InContact)" not in rest:
            rest = rest.replace(anchor,
                "            if (list.Exists(c => c.InContact)) list = list.FindAll(c => !c.InContact);\n"
                "            if (list.Count == 0) return;\n" + anchor)
        rest = rest.replace('if (corps.sector_city_id < 0 || corps.task is not ("attack" or "defend")',
                            'if (corps.InContact || corps.sector_city_id < 0 || corps.task is not ("attack" or "defend")')
    if path == "Scripts/GeneralSystems/CityPopulationSystem.cs":
        # City.People is a defensive snapshot. Do not copy it for every
        # subscript inside Census; the world maintains an ordered read index.
        start = rest.index("    public static void Census(City city,")
        end = rest.index("        if (keepBackground",start)
        block = rest[start:end].replace("if (city.People != null)",
            "var censusResidents = city.World.Residents.In(city);\n        if (censusResidents.Count != 0)")
        rest = rest[:start] + block.replace("city.People.Count", "censusResidents.Count").replace(
            "city.People[i]", "censusResidents[i]") + rest[end:]
    if path == "Scripts/GeneralSystems/RuralSettlementSystem.cs":
        # All absorption paths (zoning, relocation, metropolitan expansion)
        # must settle live resident and warehouse accounts before deletion.
        start = rest.index("    public static void Absorb(Cell zone)")
        stop = rest.index("            All.Remove(settlement.id);", start)
        hook = ("            if (zone.City?.Alive == true)\n"
                "                OverlandEconomyDirector.AbsorbVillageIntoCity(zone.City.World, zone.City, settlement);\n")
        if hook not in rest[start:stop]:
            rest = rest[:stop] + hook + rest[stop:]
    if path == "Scripts/GeneralSystems/VirtualGenealogySystem.cs":
        # A travelling or recorded person is still a live individual, not
        # background population. Preserve the host guard across regeneration.
        signature = "    public static bool TryVirtualize(Person actor, City city)\n    {"
        guard = "        if (EmpireWorld.Current?.Lives.Protected(actor) == true) return false;"
        if guard not in rest:
            if signature not in rest:
                raise ValueError("VirtualGenealogySystem.TryVirtualize signature changed")
            rest = rest.replace(signature, signature + "\n" + guard, 1)
    if path == "Scripts/GeneralSystems/StateSettlementSystem.cs":
        # Settlement and its treasury reserve must use the same territorial cap as city growth.
        rest = rest.replace("StateSettlementRules.AtZoneLimit(city.zones.Count, ModClass.CITY_MAX_ZONES)",
                            "CityExpansionPatch.AtLimit(city)")
    if path == "Scripts/GeneralSystems/History/BiographySystem.cs":
        # The class has a method named DeathCause; the base game's AttackType, which the rewrite names DeathCause too,
        # is written in full there.
        rest = re.sub(r"(?<![.\w])DeathCause\.(?=[A-Z])", "EmpireCraft.Core.DeathCause.", rest)
    if path in REALM_MEMBER:
        # A field named Realm (the decision's realm, a flag's realm seed): the identity rewrite takes a bare Realm for
        # a mod type of that name (ModRealm). Reads through a value (`context.Realm`, `spec.Realm`) keep the name, so
        # the field does too; a method of that name (`ModRealm(item)`) stays as the rewrite left it.
        rest = re.sub(r"\bModRealm\b(?!\s*\()", "Realm", rest)
    return first + "\n" + rest


def find(args):
    mod = tool.mod_repo(args)
    commit = tool.git(mod, "rev-parse", "HEAD").stdout.decode().strip()
    manifest = tool.load_manifest()
    done = {e["mod"] for e in manifest["files"] if e.get("kind") == "source" and not e.get("generated")}
    listed = tool.git(mod, "ls-tree", "-r", "--name-only", commit, "--", *args.dirs).stdout.decode("utf-8").splitlines()
    # Files the mod sorted into Flags later (KingdomFlagSystem) are not the generator's.
    moved = tool.moved_paths()
    candidates = [p for p in listed if p.endswith(".cs") and p not in done and p not in EXCLUDE
                  and (p in moved or not p.startswith(EXCLUDE_DIRS))]
    work = os.path.abspath(args.work or os.path.join(tempfile.gettempdir(), "ec_port_members"))
    if os.path.isdir(work):
        shutil.rmtree(work)
    os.makedirs(os.path.join(work, "src"))
    namespaces = tool.mod_namespaces(mod, commit)
    sources = {}
    for path in candidates:
        source = tool.show(mod, commit, path)
        sources[path] = hashlib.sha256(source.encode("utf-8")).hexdigest()
        if path in ACTOR_MEMBER:
            source = ACTOR_MEMBER_USE.sub("ActorMember__", source)
        text, _ = tool.transform(source, path, commit, namespaces, True, [])
        text = text.replace("ActorMember__", "Actor")
        if "EmpireCraft.Scripts.GeneralSystems.Flags" in source:
            # The flag generator is the hand port's (see EXCLUDE_DIRS), in a namespace of its own.
            text = text.replace("\nnamespace EmpireCraft.Core\n", "\nusing EmpireCraft.Core.Flags;\n\nnamespace EmpireCraft.Core\n", 1)
        text = generated_header(text, path)
        full = os.path.join(work, "src", *path.split("/"))
        os.makedirs(os.path.dirname(full), exist_ok=True)
        with open(full, "w", encoding="utf-8", newline="\n") as f:
            f.write(text)
    # The core as it would be without the files generated earlier and without declarations
    # lifted out of files that are candidates as a whole now.
    core = os.path.join(work, "core")
    shutil.copytree(os.path.join(tool.ROOT, "Assets", "EmpireCraft", "Core"), core, ignore=shutil.ignore_patterns("*.meta"))
    for entry in manifest["files"]:
        replaced = entry.get("generated") or (entry.get("kind") == "extract" and entry["mod"].partition("#")[0] in sources)
        if replaced:
            path = os.path.join(core, *entry["dest"].split("/")[3:])
            if os.path.exists(path):
                os.remove(path)
    orbis = os.path.join(tool.ROOT, "Assets", "ORBIS", "Runtime", "FlatWorld", "Core")
    print("%d candidates from mod %s" % (len(candidates), commit[:8]))
    # Members written by hand for this game (Assets/EmpireCraft/Core/Seams): the mod's own version is switched off first,
    # so everything else binds to the hand-written one.
    seams = os.path.join(tool.ROOT, "Port", "seams.json")
    if os.path.exists(seams):
        result = subprocess.run(["dotnet", "run", "--project", os.path.join(tool.ROOT, "Validation", "PortSurvey"), "-c", "Release", "--",
                                 "seams", os.path.join(work, "src"), seams], capture_output=True, text=True, encoding="utf-8", errors="replace")
        print("seams: " + result.stdout.strip().splitlines()[-1] if result.stdout.strip() else "seams: no output")
        if result.returncode != 0:
            raise SystemExit(result.stderr[-2000:] or "a member listed in Port/seams.json was not found")
    print("by-type member renames: " + tool.semantic_fix(os.path.join(work, "src"), core))
    # Changes this game makes inside generated files (a whole member is better replaced by a seam).
    patches = os.path.join(tool.ROOT, "Port", "patches")
    for name in sorted(os.listdir(patches)) if os.path.isdir(patches) else []:
        if not name.endswith(".patch"):
            continue
        result = subprocess.run(["git", "apply", "-C1", "--whitespace=nowarn", os.path.join(patches, name)],
                                cwd=os.path.join(work, "src"), capture_output=True, text=True, encoding="utf-8", errors="replace")
        if result.returncode != 0:
            raise SystemExit("Port/patches/%s no longer fits the mod:\n%s" % (name, result.stderr[-2000:]))
        print("patch applied: " + name)
    if args.graph:
        # Only the member graph: what every member lacks and which members it uses, before anything is suspended.
        result = subprocess.run(["dotnet", "run", "--project", os.path.join(tool.ROOT, "Validation", "PortSurvey"), "-c", "Release", "--",
                                 "graph", os.path.join(work, "src"), args.graph, core, orbis], capture_output=True, text=True, encoding="utf-8", errors="replace")
        print(result.stdout.strip())
        if result.returncode != 0:
            raise SystemExit(result.stderr[-4000:])
        print("Graph: " + args.graph + "  (read it with Tools/PortTool/entry_needs.py)")
        return
    raw = os.path.join(work, "suspend.json")
    result = subprocess.run(["dotnet", "run", "--project", os.path.join(tool.ROOT, "Validation", "PortSurvey"), "-c", "Release", "--",
                             "suspend", os.path.join(work, "src"), raw, core, orbis], capture_output=True, text=True, encoding="utf-8", errors="replace")
    print(result.stdout.strip())
    if result.returncode != 0:
        raise SystemExit(result.stderr[-4000:])
    # The proof: everything together under the compiler and language version Unity uses.
    with open(os.path.join(work, "closure.csproj"), "w", encoding="utf-8") as f:
        f.write(closure.PROJECT.format(orbis=orbis, core=core, excluded=""))
    log = os.path.join(work, "build.log")
    subprocess.run(["dotnet", "build", os.path.join(work, "closure.csproj"), "-nologo", "-v:q", "-noconlog",
                    "-flp:logfile=%s;errorsonly;encoding=utf-8" % log], capture_output=True)
    errors = []
    with open(log, encoding="utf-8-sig", errors="replace") as f:
        for line in f:
            if ": error " in line and line.strip() not in errors:
                errors.append(line.strip())
    with open(raw, encoding="utf-8") as f:
        report = json.load(f)
    report.update(commit=commit, work=work, build_errors=len(errors), sha256=sources)
    with open(args.report, "w", encoding="utf-8", newline="\n") as f:
        json.dump(report, f, ensure_ascii=False, indent=1)
    print("check build: %d errors" % len(errors))
    for line in errors[:12]:
        print("  " + line[:260])
    print("Report: " + args.report)


def apply(args):
    with open(args.apply, encoding="utf-8") as f:
        report = json.load(f)
    if report.get("build_errors"):
        raise SystemExit("The check build of this report had errors; nothing is brought over.")
    manifest = tool.load_manifest()
    work = report["work"]
    today = datetime.date.today().isoformat()
    # Files that keep no live code any more (wholly replaced by a seam, say) go first: removing one rewrites the
    # manifest on disk, and the records below are made on a fresh copy of it.
    gone = [path for path, info in sorted(report["per_file"].items()) if not info["live"]]
    known = {e["mod"] for e in manifest["files"] if e.get("generated")}
    for path in gone:
        if path in known:
            tool.cmd_remove(argparse.Namespace(paths=[path]))
    manifest = tool.load_manifest()
    by_mod = {e["mod"]: e for e in manifest["files"]}
    taken = {e["dest"]: e["mod"] for e in manifest["files"]}
    count = lines = 0
    for path, info in sorted(report["per_file"].items()):
        entry = by_mod.get(path)
        if not info["live"]:
            continue
        folder, name = closure.destination(path)
        dest = entry["dest"] if entry else "/".join((tool.CORE, folder, name))
        if taken.get(dest, path) != path:
            raise SystemExit("destination already taken: %s (for %s)" % (dest, path))
        with open(os.path.join(work, "src", *path.split("/")), encoding="utf-8") as f:
            text = f.read()
        tool.write(dest, text if text.endswith("\n") else text + "\n")
        record = {"mod": path, "commit": report["commit"], "ported": today, "dest": dest, "lines": info["lines"],
                  "sha256": report["sha256"][path], "kind": "source", "identity": True, "generated": True,
                  "suspended_lines": info["suspended_lines"], "suspended_members": info["suspended_members"],
                  "changes": ["generated by Tools/PortTool/members.py: identity rewrite, by-type renames, members that cannot compile yet inside #if EC_PENDING"]}
        manifest["files"] = [e for e in manifest["files"] if e["mod"] != path]
        manifest["files"].append(record)
        taken[dest] = path
        count += 1
        lines += info["lines"] - info["suspended_lines"]
    # A declaration lifted out of a file earlier gives way to the file itself.
    for entry in list(manifest["files"]):
        if entry.get("kind") == "extract" and report["per_file"].get(entry["mod"].partition("#")[0], {}).get("live"):
            for name in (entry["dest"], entry["dest"] + ".meta"):
                full = os.path.join(tool.ROOT, name)
                if os.path.exists(full):
                    os.remove(full)
            manifest["files"].remove(entry)
            print("dropped the lifted declaration " + entry["mod"])
    tool.save_manifest(manifest)
    print("%d generated files in the core, %d live lines" % (count, lines))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--mod")
    parser.add_argument("--dirs", nargs="+", default=DIRS)
    parser.add_argument("--report", default="members.json")
    parser.add_argument("--work")
    parser.add_argument("--apply")
    parser.add_argument("--graph", help="stop after the renames and write the member graph here (minutes instead of the full run)")
    args = parser.parse_args()
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    if args.apply:
        apply(args)
    else:
        find(args)


if __name__ == "__main__":
    main()
