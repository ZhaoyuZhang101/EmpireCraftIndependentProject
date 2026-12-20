#!/usr/bin/env python3
"""Port bookkeeping between the EmpireCraft WorldBox mod and this repository.

Every ported file is copied from a *committed* mod revision, run through a
deterministic text transform (namespace, using lines, engine aliases) and
recorded in Port/manifest.json. The body is kept line-for-line so later mod
changes can be merged in three-way:

  base   = transform(mod file at the recorded commit)
  theirs = transform(mod file at the new commit)
  ours   = the ported file with whatever was edited by hand here

Commands (run from the repository root):
  python Tools/PortTool/port_tool.py add     <mod paths...> [--dest Rules] [--note text] [--force]
  python Tools/PortTool/port_tool.py extract <mod path> <Type[,Outer.Inner...]> [--dest Rules] [--note text]
  python Tools/PortTool/port_tool.py data    <mod paths...> [--dest sub-folder] [--force]
  python Tools/PortTool/port_tool.py remove  <manifest keys...>
  python Tools/PortTool/port_tool.py note    <manifest key> "what was changed by hand"
  python Tools/PortTool/port_tool.py status
  python Tools/PortTool/port_tool.py diff    <manifest key>
  python Tools/PortTool/port_tool.py sync    [<manifest keys...>] [--all]

`extract` lifts single declarations into a file of their own: a type (an enum
that lives inside a large system file, say) or, written Outer.Member, a nested
type, constant or pure function of a class, wrapped in a partial declaration of
that class. A rule that only needs those does not have to wait for the whole
system. Its manifest key is
"<mod path>#<types>". Drop the entry once the owning file is ported whole.

The mod repository is found through --mod or the EMPIRECRAFT_MOD_REPO
environment variable. Nothing is ever written to the mod repository.
"""
import argparse
import datetime
import hashlib
import json
import os
import re
import subprocess
import sys
import tempfile

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
MANIFEST = os.path.join(ROOT, "Port", "manifest.json")
CORE = "Assets/EmpireCraft/Core"
DATA = "Assets/EmpireCraft/Data"
NAMESPACE = "EmpireCraft.Core"

# Engine and loader names the mod uses, mapped onto the host layer in
# Assets/EmpireCraft/Core/Host by a using alias so the body stays untouched.
ALIASES = [
    (r"\bMathf\.", "Mathf", "EmpireCraft.Core.EcMath"),
    (r"\bTime\.", "Time", "EmpireCraft.Core.FrameClock"),
    (r"\bColor\b", "Color", "EmpireCraft.Core.EcColor"),
    (r"\bColorUtility\.", "ColorUtility", "EmpireCraft.Core.EcColorUtility"),
    (r"\bVector2Int\b", "Vector2Int", "EmpireCraft.Core.EcVector2Int"),
    (r"\bVector2\b", "Vector2", "EmpireCraft.Core.EcVector2"),
    (r"\bVector3\b", "Vector3", "EmpireCraft.Core.EcVector3"),
    (r"(?<![.\w])Random\.(value|Range)\b", "Random", "EmpireCraft.Core.EcRandom"),
]
# Fixed text swaps applied to every line (the same on both sides of a sync).
REWRITES = [
    ("ModClass._declare.FolderPath", "GameData.Folder"),
    ("ModClass._declare == null", "GameData.Folder == null"),
    ("NeoModLoader.General.LM.", "LM."),
    ("NeoModLoader.services.LogService.", "LogService."),
    ('PlayerConfig.dict["language"].stringVal', "LM.Language"),
    ("Config.time_scale_asset?.multiplier ?? 1f", "FrameClock.SpeedFactor"),
    ("UnityEngine.Random.", "EcRandom."),
    ("global::FrameProfiler", "FrameProfiler"),
    ("UnityEngine.Mathf.", "Mathf."),
    ("UnityEngine.Time.", "Time."),
]
# Identity rewrite (opt-in per file, `--identity`): the WorldBox polity objects become this
# repository's entities, one identifier for one identifier so the line structure survives.
# The target members live on the entities (Core/Entities) and on GameClock (Core/Host).
def pascal(name):
    return "".join(part[:1].upper() + part[1:] for part in name.split("_") if part)


# Only names WorldBox alone uses are rewritten as text. Plain member names (id, data, king,
# capital, cities ...) are renamed by the type of their receiver instead, see semantic_fix;
# `--keep` remains for the odd case text rules still get wrong.
IDENTITY = [
    # A few mod files declare a helper type of their own called Realm; it gives way to the entity.
    (r"(?<![.\w])Realm\b", "ModRealm"),
    # Several systems also have a helper method of that name; calls through the class follow the declaration.
    (r"(?<=\.)Realm(?=\()", "ModRealm"),
    # The chronicle's kind constant of that name, read from other files (NationWiki).
    (r"\bWorldChronicle\.Realm\b", "WorldChronicle.ModRealm"),
    # ... except the one helper ported before the identity rewrite, which kept its name.
    (r"\bCorruptionRules\.ModRealm\(", "CorruptionRules.Realm("),
    # Members of that name in an anonymous type, a node of the road and port graph and a private enum: read back as .Realm.
    (r"new \{ ModRealm =", "new { Realm ="),
    # The leaders in a war's record are kept by key (Core/Entities/Wars.cs); the war's own fields are the realms.
    (r"\bwar\.data\.main_(attacker|defender)\b", lambda found: "war.Main" + found.group(1).capitalize() + "Key"),
    (r"\bglobal::Culture\b", "Culture"),
    (r"(?<=Zone = center\.id, )ModRealm =", "Realm ="),
    (r"(?<=Prefecture, )ModRealm(?= \})", "Realm"),
    (r"\bWorld\.world\.getCurWorldTime\(\)", "GameClock.Now"),
    (r"\bWorld\.world\b", "EmpireWorld.Current"),
    # A member named in an anonymous type (new { Kingdom = kingdom }) is read back as .Kingdom and keeps its name.
    (r"(?<![.\w])(?<!new \{ )Kingdom\b", "Realm"),
    # The mod's person record (Scripts/Data/Person.cs, mod ab1e8d6e 人物表) is not the Person entity, which the
    # mod's Actor becomes on the next line: it keeps a type of its own. Only the type; a member of that name
    # (`public PersonView Person;`, `Person = view`, `ctx.Person`) keeps its name.
    # Written in full (EmpireCraft.Scripts.Data.Person) it has been through the namespace rewrite already.
    (r"\bEmpireCraft\.Core\.Person\b", "EmpireCraft.Core.PersonRecord"),
    # Only where it stands as a type: declaring something (`Person person`, `Person? p`), in generics or arrays
    # (`List<Person>`, `Dictionary<Person, int>`, `Person[]`), made (`new Person`), cast, `typeof`, declared. A bare
    # `Person` anywhere else (`EmpireOf(Person)`, `Person.Id`, `return Person;`) is the member of that name (a PersonView),
    # and `Person(...)` a method of that name (PersonRef.Person, PartyPeople.Person).
    (r"(?<![.\w])Person\b(?=\s+@?(?!(?:is|as|and|or|not|switch|with|when|in)\b)[A-Za-z_]|\s*>|\s*\[\s*\]|\?\s+@?[A-Za-z_]"
     r"|\s*,\s*[A-Za-z_][\w<>]*\s*>)|(?<=new )Person\b|(?<=class )Person\b|(?<=\()Person(?=\)\s*[\w(])|(?<=typeof\()Person(?=\))",
     "PersonRecord"),
    (r"(?<![.\w])(?<!new \{ )Actor\b", "Person"),
    # A behaviour that stood in for a base game one names it (OriginalBeh); here it stands for itself, like the others.
    (r"\btypeof\(KingdomBehCheckKing\)", "GetType()"),
    # The map's size was a static of the world class; here it belongs to the world in play.
    (r"(?<![.\w])MapBox\.width\b", "EmpireWorld.Current.Width"),
    (r"(?<![.\w])MapBox\.height\b", "EmpireWorld.Current.Height"),
    (r"(?<![.\w])MapBox\b", "EmpireWorld"),
    # World laws: the mod's own and the base game's it reads are switches of this game (Core/Host/WorldLaws.cs).
    (r"\bEmpireCraftWorldLawLibrary\.empirecraft_law_(\w+)", lambda found: "WorldLaws." + pascal(found.group(1))),
    (r"(?<![.\w])WorldLawLibrary\.world_law_(\w+)", lambda found: "WorldLaws." + pascal(found.group(1))),
    (r"(?<![.\w])WorldLawAsset\b", "WorldLaw"),
    (r"(?<![.\w])SmoothLoader\.isLoading\(\)", "GameClock.Loading"),
    # Record keys come from the world's counter, not the clock (Core/Host/Stock.cs RecordIds).
    (r"(?<![.\w])(?:OverallHelperFunc\.)?IdGenerator\.NextId\(\)", "RecordIds.Next()"),
    # Regimes by name may be variants a regime file adds (Core/Seams/RegimeVariants.cs); a kind of realm's and a rank's
    # text keys look at the variant's own wording first.
    (r"(?<![.\w])Enum\.TryParse\(([^,()]+),\s*(?:true|false),\s*out RegimeType (\w+)\)", r"RegimeVariants.TryParse(\1, out RegimeType \2)"),
    (r"(?<![.\w])Enum\.TryParse\(([^,()]+),\s*out RegimeType (\w+)\)", r"RegimeVariants.TryParse(\1, out RegimeType \2)"),
    (r"(?<![.\w])Enum\.IsDefined\(typeof\(RegimeType\),\s*(\w+)\)", r"RegimeVariants.IsKnown(\1)"),
    (r"(?<![\w.])(?:\w+\.)*DynastyNaming\.KingdomTypeKey\(", "EmpireCraft.Core.RegimeVariants.KingdomTypeKey("),
    (r"(?<![\w.])(?:\w+\.)*DynastyNaming\.RankKey\(", "EmpireCraft.Core.RegimeVariants.RankKey("),
    # Random GUIDs (faction ids ...) from the same counter, so the same world makes the same ones.
    (r"(?<![.\w])(?:System\.)?Guid\.NewGuid\(\)", "RecordIds.NewGuid()"),
    # Newly surveyed mineral deposits depend on the resource name across process launches.
    (r"\bid\.GetHashCode\(\)(?=\s*\*\s*19349663\b)", "(int)Orbis.Flat.FMath.Seed(id)"),
    # Entity kinds, the kind of a person, name-making data, and the culture helpers the mod kept in a patch class.
    (r"(?<![.\w])MetaType\b", "EntityKind"),
    # Buildings, jobs and game options (Core/Host/Stock.cs).
    (r"(?<![.\w])AssetManager\.buildings\b", "BuildingKinds.Table"),
    (r"(?<![.\w])BuildingAsset\b", "BuildingKind"),
    (r"(?<![.\w])PlotAsset\b", "PlotKind"),
    # The kinds of plot are a table of this game (Core/Entities/Works.cs).
    (r"(?<![.\w])AssetManager\.plots_library\b", "PlotKinds.Library"),
    # Tuning numbers of the world (Core/Host/Stock.cs WorldRules); goods kinds (an empty table for now).
    (r"(?<![.\w])SimGlobals\.m\b", "WorldRules.m"),
    (r"(?<![.\w])AssetManager\.resources\b", "ResourceKinds.Table"),
    (r"(?<![.\w])ResourceAsset\b", "ResourceKind"),
    (r"(?<![.\w])WorldTileData\b", "Cell"),
    (r"\bEmpireWorld\.Current\.alliances\.forceAlliance\(", "EmpireWorld.Current.ForceAlliance("),
    (r"(?<![.\w])ModClass\._declare\?\.FolderPath\b", "GameData.Folder"),
    (r"(?<![.\w])Toolbox\.SquaredDist\(", "EcMath.SquaredDist("),
    (r"(?<![.\w])Toolbox\.DistVec2Float\(", "EcVector2.Distance("),
    # Counting soldiers or grown-ups among a city's units: soldiers and the population are numbers here.
    (r"\b(\w+)\.units\.Count\(\s*(\w+)\s*=>\s*\2 != null && \2\.isAlive\(\) && \2\.isWarrior\(\)\)", r"\1.Warriors()"),
    (r"\b(\w+)\.units\.Count\(\s*(\w+)\s*=>\s*\2 != null && \2\.isAlive\(\) && \2\.isAdult\(\)\)", r"\1.PopulationCount()"),
    # A loop bound over units (i < city.units.Count, then city.units[i]) counts the persons on record it indexes,
    # not the population the bare count stands for elsewhere.
    (r"(?<=< )(\w+)\.units\.Count\b(?!\()", r"\1.People.Count"),
    # Research (TechnologySystem): no buildings here, so a city's own levels go by its people (Core/Seams/CityAnswers.cs);
    # no goods in store, so a material is found where the city's land yields it.
    (r"(int cityLevels = )(city\.buildings\.Where\()", r"\1CityAnswers.CityLevel(city) + \2"),
    (r"\bcity\.getResourcesAmount\(requirement\.id\) >= requirement\.amount\b",
     r"(city.getResourcesAmount(requirement.id) >= requirement.amount || CityAnswers.LandYields(city, requirement.id))"),
    # A realm's wars were a list in the base game; here they are a sequence, copied before wars are ended through it.
    (r"\.getWars\(\)\.ForEach\(", ".getWars().ToList().ForEach("),
    # War targets (EmpireCraftPlotsAddition): realms a realm could turn on, and how far apart two realms lie.
    (r"\b(?:EmpireWorld\.Current|DiplomacyHelpers|World\.world)\.wars\.getNeutralKingdoms\(", "EmpireWorld.Current.NeutralRealms("),
    # The base game could lock its city list mid-update; this world's never is.
    (r"\bEmpireWorld\.Current\.cities\.isLocked\(\)", "false"),
    (r"\bRealm\.distanceBetweenKingdom\(", "Realm.DistanceBetween("),
    # Colours in text are this game's colour type; things laid over the ground are a table of this game (empty).
    # Corps march one step a beat, and the mod beat once a world second, five to a month; this world's clock counts months.
    (r"\bSecondBeats\.Due\(ref _lastSecond, now\)", "SecondBeats.Due(ref _lastSecond, now * 5d)"),
    (r"\bglobal::Time\.", "FrameClock."),
    (r"\bglobal::Mathf\.", "EcMath."),
    # Wilderness: a zone needs a quarter of its tiles as land (16 of the mod's 64); a cell here is one tile.
    (r"\b(private const int MinLand = )16;", r"\g<1>1; // a cell here is one tile (the mod's zone held 64)"),
    # A zone's edge counted open passes in small tiles (2 of the 8 along a zone's side); a cell here is one tile wide.
    (r"\bopen = OpenPairs\(a, dx, dy\) >= MinPass;", "open = OpenPairs(a, dx, dy) >= Math.Min(MinPass, EmpireCraft.Core.Land.ZoneSize);"),
    (r"\bEmpireWorld\.Current\.(?:cities|Cities)\.buildNewCity\(", "WorldActions.BuildNewCity("),
    (r"(?<![.\w])Color32\b", "EcColor32"),
    # The base game's helper that picked the next cell a city takes (Core/Host/Stock.cs CityZoneGrowth).
    (r"\bEmpireWorld\.Current\?\.city_zone_helper\?\.city_growth\b", "CityZoneGrowth.Instance"),
    # The ported systems' own time limits read the simulation's clock (Core/Host/Host.cs SimWatch).
    (r"(?<![.\w:])(?:global::)?(?:System\.Diagnostics\.)?Stopwatch\b", "SimWatch"),
    # The world's people as a plain list (the base game kept a faster copy for iteration).
    (r"\.units\.getSimpleList\(\)", ".units"),
    (r"(?<![.\w])UnityEngine\.Color\b", "EcColor"),
    (r"(?<![.\w])AssetManager\.top_tiles\b", "TerrainLayers.Top"),
    (r"(?<![.\w])LocalizedTextManager\.instance\?\.language\b", "LM.Language"),
    (r"(?<![.\w])new PerfTimer\(", "FrameProfiler.Measure("),
    # World time counts months here, the mod's counted seconds (5 a month, 60 a year): its named constants follow.
    (r"\b(const double SecondsPerYear = )60d;", r"\g<1>12d; // world time counts months here"),
    (r"\b(const double FirstYearSpreadSeconds = )60d;", r"\g<1>12d; // world time counts months here"),
    (r"\b(private const double MonthLength = )5d;", r"\g<1>GameClock.MonthLength;"),
    # ... and its inline ones: a number of years times 60, a span divided by 60, months times 5 (all seconds there).
    (r"(?<=[\w)]) \* 60d\b", " * 12d"),
    (r"(\(now - [\w.]+\)) / 60d\b", r"\1 / 12d"),
    (r"(\.timestamp) / 60d\b", r"\1 / 12d"),
    (r"\b(private const double Year = )60d;", r"\g<1>12d; // world time counts months here"),
    (r"\b(private const double Moment = )1d;", r"\g<1>0.2d; // world time counts months here"),
    (r"\b(private const double UnmetSeconds = )10d;", r"\g<1>2d; // world time counts months here"),
    (r"(now - _at|Math\.Abs\(_circleAt - now\)) < 5d\b", r"\1 < 1d"),
    (r"\b12 \* 5d\b", "12d"),
    (r"\b(\w*Months) \* 5d\b", r"\1 * 1d"),
    (r"\bRange\(0, 12\) \* 5d\b", "Range(0, 12) * 1d"),
    (r"\(6 \+ distance / 40\) \* 5d\b", "(6 + distance / 40) * 1d"),
    (r"\((_kernelNow - known\.at)\) / 5\.0\b", r"(\1) / 1.0"),
    (r"((?:\bconst (?:double|float) |, )SecondsPerMonth = )5(d|f);", r"\g<1>1\2; // world time counts months here"),
    (r"(?<![.\w])(?:EmpireCraft\.Core\.)?EmpireCraftMetaTypeLibrary\.selected_empire\b", "GameView.SelectedEmpire"),
    (r"(?<![.\w])(?:EmpireCraft\.Core\.)?PureMapPatch\.Redraw\b", "GameView.Redraw"),
    (r"(?<![.\w])CitizenJobAsset\b", "JobKind"),
    (r"(?<![.\w])PlayerConfig\.dict\b", "GameOptions.All"),
    (r"(?<![.\w])PlayerOptionData\b", "GameOption"),
    (r"(?<![.\w])ActorAsset\b", "PersonKind"),
    (r"(?<![.\w])OnomasticsData\b", "NameParts"),
    (r"(?<![.\w])CulturePatch\.GetInjectedCultureName\b", "Cultures.FamilyOf"),
    (r"(?<![.\w])CulturePatch\.GetOnomasticDataSafe\b", "Cultures.NameParts"),
    (r"(?<![.\w])CulturePatch\.insertCultureTemplate\b", "Cultures.SetFamily"),
    # World news (Core/Host/News.cs): the base game's world-log message and asset, the mod's list of kinds,
    # and what its screen-feed patch kept about the message being posted.
    (r"(?<![.\w])WorldLogMessage\b", "News"),
    (r"(?<![.\w])WorldLogAsset\b", "NewsKind"),
    (r"(?<![.\w])EmpireCraftWorldLogLibrary\b", "NewsKinds"),
    # Written in full it has been through the namespace rewrite already.
    (r"\bEmpireCraft\.Core\.EmpireCraftWorldLogLibrary\b", "NewsKinds"),
    (r"(?<![.\w])(?:EmpireCraft\.Core\.)?ScreenFeedPatch\.Level\b", "NewsLevel"),
    (r"(?<![.\w])(?:EmpireCraft\.Core\.)?ScreenFeedPatch\.PendingKingdom\b", "WorldNews.PendingRealm"),
    (r"(?<![.\w])(?:EmpireCraft\.Core\.)?ScreenFeedPatch\.Pending\b", "WorldNews.Pending"),
    (r"(?<![.\w])(?:EmpireCraft\.Core\.)?ScreenFeedPatch\.PublicNews\b", "WorldNews.IsPublic"),
    (r"(?<![.\w])ColorAsset\b", "Tint"),
    (r"(?<![.\w])ColorLibrary\b", "Palette"),
    (r"(?<![.\w])UnityEngine\.Vector2\b", "EcVector2"),
    (r"(?<![.\w])UnityEngine\.Mathf\b", "EcMath"),
    (r"(?<![.\w])ActorTrait\b", "PersonTrait"),
    (r"(?<![.\w])ActorTool\.attributeDice\b", "PersonSorts.AttributeDice"),
    (r"(?<![.\w])ListSorters\.sortUnitByAgeOldFirst\b", "PersonSorts.OldestFirst"),
    (r"(?<![.\w])ListSorters\.getUnitSortedByAgeAndTraits\b", "PersonSorts.SeniorOf"),
    (r"(?<![.\w])CulturePatch\.SyncCultureDisplayName\b", "Cultures.SyncName"),
    (r"(?<![.\w])Toolbox\.color_log_good\b", "Tint.Good"),
    (r"(?<![.\w])Toolbox\.color_log_warning\b", "Tint.Warning"),
    (r"(?<![.\w])LocalizedTextManager\.getText\b", "LM.Get"),
    (r"(?<![.\w])LocalizedTextManager\.stringExists\b", "LM.Has"),
    (r"(?<![.\w])AttackType\b", "DeathCause"),
    (r"(?<![.\w])Randy\.randomChance\b", "EcRandom.Chance"),
    (r"(?<![.\w])Randy\.random(Int|Float)\b", "EcRandom.Range"),
    # The base library's random numbers seeded from the clock: drawn from the host's stream instead (EcSystemRandom).
    (r"(?<![.\w])new (System\.)?Random\(\)", "new EmpireCraft.Core.EcSystemRandom()"),
    (r"(?<![.\w])Config\.CITY_ZONE_SIZE\b", "EmpireCraft.Core.Land.ZoneSize"),
    (r"\bToolbox\.SquaredDistTile\b", "Land.SquaredDist"),
    (r"\bToolbox\.DistTile\b", "Land.Dist"),
    # Files that named the engine's random stream themselves get the host's through the alias above.
    (r"^using Random = UnityEngine\.Random;", "// using Random: the host's stream, by the alias above"),
    (r"\bUnityEngine\.Random\b", "EcRandom"),
    # The mod's own layer objects derive from these; see Core/Entities/Records.cs.
    (r"(?<![.\w])MetaObject<", "RecordObject<"),
    (r"(?<![.\w])MetaObjectData\b", "RecordData"),
    (r"(?<![.\w])MetaSystemManager<", "RecordStore<"),
    (r"(?<![.\w])NanoObject\b", "Entity"),
    (r"\bEmpireCraft\.Core\.StackGuard\b", "StackGuard"),
    (r"(?<![.\w])ActorSex\b", "Sex"),
    # The map: a zone and a tile are both one grid cell here (Core/World/Land.cs).
    (r"(?<![.\w])TileZone\b", "Cell"),
    (r"(?<![.\w])WorldTile\b", "Cell"),
    (r"(?<![.\w])ZoneCalculator\b", "ZoneGrid"),
    (r"(?<![.\w])TileTypeBase\b", "TerrainKind"),
    (r"(?<![.\w])TopTileType\b", "TerrainKind"),
    (r"(?<![.\w])TileType\b", "TerrainKind"),
    (r"(?<![.\w])WarWinner\b", "WarOutcome"),
    (r"(?<![.\w])WarTypeLibrary\b", "WarKinds"),
    (r"(?<![.\w])WarTypeAsset\b", "WarKind"),
    (r"(?<![.\w])BehaviourActionKingdom\b", "RealmTask"),
    (r"(?<![.\w])BehaviourActionCity\b", "CityTask"),
    (r"(?<![.\w])BehaviourActionActor\b", "PersonTask"),
    (r"(?<![.\w])Config\.game_loaded\b", "GameClock.Running"),
    (r"(?<![.\w])Config\.paused\b", "GameClock.Paused"),
    (r"\.isRekt\(\)", ".IsGone()"),
    (r"\.isAlive\(\)", ".Alive"),
    (r"\.hasKing\(\)", ".HasRuler()"),
    (r"\.hasCapital\(\)", ".HasCapital()"),
    (r"\.getID\(\)", ".Key"),
    (r"\bDate\.getMonthsSince\b", "GameClock.MonthsSince"),
    (r"\bDate\.getMonthTime\(\)", "GameClock.MonthLength"),
    (r"\bDate\.getMonth\b", "GameClock.MonthOf"),
    (r"\bDate\.getDate\b", "GameClock.DateText"),
    (r"\bpAddDefaultTraits:", "withDefaults:"),
    (r"\bpRebellion:", "rebellion:"),
    (r"(?<![.\w])DiplomacyHelpers\.wars\b", "EmpireWorld.Current.wars"),
    # Relations and opinions between realms (Core/Entities/Alliances.cs).
    (r"(?<![.\w])DiplomacyHelpers\.diplomacy\b", "EmpireWorld.Current.diplomacy"),
    (r"(?<![.\w])KingdomOpinion\b", "RealmOpinion"),
    (r"(?<![.\w])DiplomacyRelation\b", "RealmRelation"),
    (r"(?<![.\w])OpinionAsset\b", "OpinionKind"),
    (r"\bDate\.getYearsSince\b", "GameClock.YearsSince"),
    (r"\bDate\.getYear\b", "GameClock.YearOf"),
    # The mod's world messages pass through ScreenFeedPatch on their way to the chronicle; here they pass through
    # News.Add, WorldNews.Post and the PortedSystems subscriber. All three forward the event;
    # the subscriber may be inlined once the JIT warms up.
    (r"(?<![.\w])nameof\(ScreenFeedPatch\)", "nameof(News), nameof(WorldNews), nameof(PortedSystems)"),
    (r"\bDate\.getCurrentYear\(\)", "GameClock.Year"),
    (r"\bDate\.getCurrentMonth\(\)", "GameClock.Month"),
]
IDENTITY = [(re.compile(pattern), replacement) for pattern, replacement in IDENTITY]
# System.IO.Ports and System.Security.Policy: stray usings in the mod that Unity's .NET profile does not have.
DROPPED_USINGS = ("UnityEngine", "NeoModLoader", "HarmonyLib", "ai", "EpPathFinding", "System.IO.Ports", "System.Security.Policy")


def git(mod, *args, check=True):
    result = subprocess.run(["git", "-C", mod] + list(args), capture_output=True)
    if check and result.returncode != 0:
        raise SystemExit("git %s failed: %s" % (" ".join(args), result.stderr.decode("utf-8", "replace")))
    return result


def mod_repo(args):
    mod = args.mod or os.environ.get("EMPIRECRAFT_MOD_REPO")
    if not mod or not os.path.exists(os.path.join(mod, ".git")):
        raise SystemExit("Pass --mod <path to the EmpireCraft mod repository> or set EMPIRECRAFT_MOD_REPO.")
    return mod


_moves = None
_moved_at = {}


def moved_paths():
    """New path -> old path of the sources the mod sorted into subfolders in 2026-12."""
    global _moves
    if _moves is None:
        with open(os.path.join(ROOT, "Port", "mod-moves.json"), encoding="utf-8") as f:
            _moves = json.load(f)
    return _moves


def path_at(mod, commit, path):
    """A mod file's path at one commit: the manifest names the new paths, an older commit has the old ones."""
    moves = moved_paths()
    if path not in moves:
        return path
    if commit not in _moved_at:
        listed = git(mod, "ls-tree", "-r", "--name-only", commit, "--", "Scripts").stdout.decode("utf-8")
        _moved_at[commit] = set(listed.splitlines())
    return path if path in _moved_at[commit] else moves[path]


def blobs(mod, old, new, path):
    """The two versions of a mod file as git diff takes them, wherever the file was at each commit."""
    return ["%s:%s" % (commit, path_at(mod, commit, path)) for commit in (old, new)]


def show(mod, commit, path):
    data = git(mod, "show", "%s:%s" % (commit, path_at(mod, commit, path))).stdout
    if data.startswith(b"\xef\xbb\xbf"):
        data = data[3:]
    return data.decode("utf-8").replace("\r\n", "\n").replace("\r", "\n")


_namespace_cache = {}


_type_cache = {}


def mod_types(mod, commit):
    """Names of the types the mod declares, for telling `Layer.Empire` (a namespace in front of a type) from
    `TemporaryFactions.Count` (a field that happens to be called like a namespace)."""
    if commit not in _type_cache:
        out = git(mod, "grep", "-h", "-o", "-E", r"\b(class|struct|enum|interface|record|delegate\s+[A-Za-z_][A-Za-z0-9_<>,\[\]]*)\s+[A-Za-z_][A-Za-z0-9_]*",
                  commit, "--", "Scripts").stdout.decode("utf-8", "replace")
        _type_cache[commit] = {line.split()[-1] for line in out.splitlines() if line.strip()}
    return _type_cache[commit]


def mod_namespaces(mod, commit):
    mod_types(mod, commit)
    if commit not in _namespace_cache:
        out = git(mod, "grep", "-h", "-E", r"^\s*namespace\s+EmpireCraft\.Scripts", commit, "--", "Scripts").stdout.decode("utf-8", "replace")
        names = {"EmpireCraft.Scripts"}
        for line in out.splitlines():
            m = re.match(r"\s*namespace\s+([\w.]+)", line)
            if m:
                names.add(m.group(1))
        _namespace_cache[commit] = sorted(names, key=len, reverse=True)
    return _namespace_cache[commit]


# ---- type extraction -------------------------------------------------------

def _matching_brace(text, start):
    """Index just past the brace block opening at or after start, skipping comments and strings."""
    i, depth, n = start, 0, len(text)
    while i < n:
        c = text[i]
        two = text[i:i + 2]
        if two == "//":
            i = text.find("\n", i)
            if i < 0:
                break
            continue
        if two == "/*":
            i = text.find("*/", i) + 2
            continue
        if c == '"' or c == "'":
            verbatim = c == '"' and i > 0 and text[i - 1] == "@"
            i += 1
            while i < n:
                if verbatim and text[i:i + 2] == '""':
                    i += 2
                    continue
                if not verbatim and text[i] == "\\":
                    i += 2
                    continue
                if text[i] == c:
                    break
                i += 1
            i += 1
            continue
        if c == "{":
            depth += 1
        elif c == "}":
            depth -= 1
            if depth == 0:
                return i + 1
        i += 1
    raise SystemExit("Unbalanced braces while extracting a type.")


def _declaration(text, name, lo, hi):
    """(start, header end, block end) of the declaration of `name` inside text[lo:hi]."""
    pattern = re.compile(r"^[ \t]*(?:public|internal)[\w \t]*\b(?:enum|class|struct|interface)[ \t]+%s\b[^\n{]*" % re.escape(name), re.M)
    m = pattern.search(text, lo, hi)
    if not m:
        raise SystemExit("Type %s not found." % name)
    start = m.start()
    # Take the attribute and comment lines that sit directly above the declaration.
    while start > lo:
        previous = text.rfind("\n", lo, start - 1) + 1
        line = text[previous:start].strip()
        if line.startswith("[") or line.startswith("//"):
            start = previous
        else:
            break
    return start, m.end(), _matching_brace(text, m.end())


def _member(text, name, lo, hi):
    """(start, end) of a field, constant, property or method named `name` declared inside text[lo:hi]."""
    pattern = re.compile(r"^[ \t]*(?:public|internal|private|protected)[^\n;{=(]*\b%s\b[ \t]*(?=[(={;,])" % re.escape(name), re.M)
    m = pattern.search(text, lo, hi)
    if not m:
        raise SystemExit("Member %s not found." % name)
    start = m.start()
    while start > lo:
        previous = text.rfind("\n", lo, start - 1) + 1
        line = text[previous:start].strip()
        if line.startswith("[") or line.startswith("//"):
            start = previous
        else:
            break
    i, depth, assigned, n = m.end(), 0, False, hi
    while i < n:
        c = text[i]
        two = text[i:i + 2]
        if two == "//":
            i = text.find("\n", i)
            continue
        if two == "/*":
            i = text.find("*/", i) + 2
            continue
        if c == '"' or c == "'":
            i += 1
            while i < n and text[i] != c:
                i += 2 if text[i] == "\\" else 1
            i += 1
            continue
        if c in "([{":
            depth += 1
        elif c in ")]}":
            depth -= 1
            if c == "}" and depth == 0 and not assigned:
                return start, i + 1
        elif c == "=" and depth == 0:
            assigned = True
        elif c == ";" and depth == 0:
            return start, i + 1
        i += 1
    raise SystemExit("Could not find the end of member %s." % name)


def extract_source(text, types):
    """A stand-alone pseudo source file holding only the named type declarations."""
    namespace = re.search(r"^namespace\s+[\w.]+\s*;?\s*$", text, re.M)
    # The source file's System usings come along (a lifted member may build text, say); the two every file has first.
    usings = ["using System;", "using System.Collections.Generic;"]
    usings += [u for u in dict.fromkeys(m.group(0).strip() for m in re.finditer(r"^using\s+System(?:\.[\w.]+)?\s*;", text, re.M)) if u not in usings]
    parts = usings + ["", namespace.group(0).strip() if namespace else "namespace EmpireCraft.Scripts;", ""]
    for name in types:
        if "." in name:
            outer, inner = name.split(".", 1)
            _, header_end, block_end = _declaration(text, outer, 0, len(text))
            header = text[text.rfind("\n", 0, header_end) + 1:header_end].strip()
            # The lifted members do not need what the class derives from (the mod's entry class is a MonoBehaviour).
            header = re.sub(r"\s*:.*$", "", header)
            if " partial " not in " " + header + " ":
                header = re.sub(r"\b(class|struct)\b", r"partial \1", header, count=1)
            type_pattern = re.compile(r"\b(?:enum|class|struct|interface)[ \t]+%s\b" % re.escape(inner))
            if type_pattern.search(text, header_end, block_end):
                start, _, end = _declaration(text, inner, header_end, block_end)
            else:
                start, end = _member(text, inner, header_end, block_end)
            parts += [header, "{", text[start:end].rstrip(), "}", ""]
        else:
            start, _, end = _declaration(text, name, 0, len(text))
            parts += [text[start:end].rstrip(), ""]
    return "\n".join(parts)


def source_of(mod, commit, key):
    """Mod source text for a manifest key (a path, or path#Type,Type for an extract)."""
    path, _, types = key.partition("#")
    text = show(mod, commit, path)
    return extract_source(text, types.split(",")) if types else text


# ---- transform -------------------------------------------------------------

def transform(text, key, commit, namespaces, identity=False, keep=()):
    """Deterministic rewrite of one mod source file. Returns (text, change list)."""
    changes = []
    lines = text.split("\n")
    while lines and lines[-1] == "":
        lines.pop()
    out = []
    file_scoped = False
    dropped = set()
    rewritten = set()
    qualified = re.compile("|".join(re.escape(n) + r"\." for n in namespaces))
    # `Layer.Empire`, `Regimes.Regime`: a namespace segment used as a relative qualifier.
    segments = sorted({s for n in namespaces for s in n.split(".")[2:] if re.match(r"^[A-Za-z]\w*$", s)} - {"System"})
    relative = re.compile(r"(?<![.\w])(?:%s)\.(?=([A-Z]\w*))" % "|".join(segments or ["__none__"]))
    # Only in front of a type of the mod or a nested namespace; a member that shares a namespace's name keeps its dot.
    known = _type_cache.get(commit)
    known = None if known is None else known | set(segments)
    for line in lines:
        m = re.match(r"^using\s+(static\s+)?([\w.]+)\s*;\s*$", line)
        if m:
            name = m.group(2)
            if name.startswith("EmpireCraft.Scripts") and not m.group(1):
                continue
            if any(name == d or name.startswith(d + ".") for d in DROPPED_USINGS):
                dropped.add(name.split(".")[0])
                continue
        if re.match(r"^namespace\s+[\w.]+\s*;\s*$", line):
            out.append("namespace " + NAMESPACE)
            out.append("{")
            file_scoped = True
            continue
        if re.match(r"^namespace\s+[\w.]+\s*$", line):
            out.append("namespace " + NAMESPACE)
            continue
        if re.match(r"^namespace\s+[\w.]+\s*\{", line):
            out.append(re.sub(r"^namespace\s+[\w.]+", "namespace " + NAMESPACE, line))
            continue
        line = qualified.sub(NAMESPACE + ".", line)
        # The campaign has civilian pioneer towns that keep their mother realm.
        # Exempt these only from the monthly one-city split while that realm owns them.
        if key in ("Scripts/GeneralSystems/Polities/Western/CityStateService.cs", "Scripts/GeneralSystems/Polities/Tribal/TribalFissionService.cs"):
            line = line.replace("!candidate.GetOrCreate().placed_by_hand",
                                "!candidate.IsMotherCountrySettlement && !candidate.GetOrCreate().placed_by_hand")
        # Price an autonomous tribe's final seat as a concession, never a
        # cession followed by a one-city split. Player drafts stay untouched.
        if key == "Scripts/GeneralSystems/Polities/Tribal/TribalFissionService.cs":
            line = line.replace("static class TribalFissionService", "static partial class TribalFissionService")
        if key == "Scripts/GeneralSystems/WarGoals/PeaceTable.cs":
            line = line.replace("if (Balance(war, deal, lockMain: true))",
                                "bool tribal = TribalAccord.IsLastSeatOffer(war, deal);\n"
                                "            if (tribal && TribalAccord.TrySettle(war, Basis(war))) return;\n"
                                "            if (!tribal && Balance(war, deal, lockMain: true))")
        if key == "Scripts/GeneralSystems/Polities/Tribal/TribalWarSystem.cs":
            amount = "global::System.Math.Max(0, (int)(loser.GetMoney() * TributeShare))"
            if "private const float TributeShare =" in line:
                line += "\n    internal static int ConcessionGold(Realm loser) => " + amount + ";"
            else:
                line = re.sub(r"int tribute = (?:global::)?(?:System\.)?Math\.Max\(0, \(int\)\(loser\.GetMoney\(\) \* TributeShare\)\)",
                              "int tribute = ConcessionGold(loser)", line)
        for old, new in REWRITES:
            if old in line:
                line = line.replace(old, new)
                rewritten.add("%s -> %s" % (old, new))
        if identity and not line.startswith("using "):
            # `GeneralSystems.EmpireLaw.LawType`: one qualifier per pass, so go round until nothing more comes off.
            for _ in range(4):
                stripped = relative.sub(lambda found: "" if known is None or found.group(1) in known else found.group(0), line)
                if stripped == line:
                    break
                line = stripped
            for index, kept in enumerate(keep):
                line = line.replace(kept, "\x00%d\x00" % index)
            for pattern, replacement in IDENTITY:
                line = pattern.sub(replacement, line)
            for index, kept in enumerate(keep):
                line = line.replace("\x00%d\x00" % index, kept)
        out.append(line)
    if not any(line.startswith("namespace ") for line in out):
        # A file in the global namespace: open the core namespace after its using lines.
        last_using = max([i for i, line in enumerate(out) if line.startswith("using ")] or [-1])
        out[last_using + 1:last_using + 1] = ["namespace " + NAMESPACE, "{"]
        out.append("}")
        changes.append("global namespace wrapped into " + NAMESPACE)
    elif file_scoped:
        out.append("}")
        changes.append("file-scoped namespace opened as a block (body not re-indented)")
    changes.append("namespace " + NAMESPACE)
    if identity:
        changes.append("identity rewrite (Kingdom -> Realm, Actor -> Person, members and clock)")
    body = "\n".join(out)
    aliases = []
    for pattern, alias, target in ALIASES:
        if re.search(pattern, body):
            aliases.append("using %s = %s;" % (alias, target))
            changes.append("%s -> %s (using alias)" % (alias, target))
    for name in sorted(dropped):
        changes.append("dropped using " + name)
    changes += sorted(rewritten)
    header = ["// Ported from the EmpireCraft mod: %s @ %s. Body kept line-for-line for three-way sync;" % (key, commit[:8]),
              "// see Port/manifest.json and Tools/PortTool."]
    return "\n".join(header + aliases + out) + "\n", changes


MEMBERS = os.path.join(ROOT, "Port", "identity-members.json")


def semantic_fix(sources, core):
    """Rename members by the type of their receiver (Port/identity-members.json), in place, in every file below `sources`.

    The second half of the identity rewrite: a plain member name such as `id` or `data` cannot be
    renamed by text, since mod classes use the same names. Validation/PortSurvey binds each access
    against `core` and renames only those asked of an entity that do not resolve.
    """
    orbis = os.path.join(ROOT, "Assets", "ORBIS", "Runtime", "FlatWorld", "Core")
    result = subprocess.run(["dotnet", "run", "--project", os.path.join(ROOT, "Validation", "PortSurvey"), "-c", "Release", "--",
                             "fix", sources, MEMBERS, core, orbis], capture_output=True, text=True, encoding="utf-8", errors="replace")
    if result.returncode != 0:
        raise SystemExit(result.stdout[-2000:] + result.stderr[-4000:])
    passes = [line.split(": ")[1].split()[0] for line in result.stdout.splitlines() if line.startswith("pass ")]
    return result.stdout.strip().splitlines()[-1] + " (per pass: " + ", ".join(passes) + ")"


# ---- manifest --------------------------------------------------------------

def load_manifest():
    with open(MANIFEST, encoding="utf-8") as f:
        return json.load(f)


def save_manifest(manifest):
    manifest["files"].sort(key=lambda e: e["mod"])
    with open(MANIFEST, "w", encoding="utf-8", newline="\n") as f:
        json.dump(manifest, f, ensure_ascii=False, indent=2)
        f.write("\n")


def find(manifest, key):
    key = key.replace("\\", "/")
    for entry in manifest["files"]:
        if entry["mod"] == key:
            return entry
    return None


def write(dest, text):
    full = os.path.join(ROOT, dest)
    os.makedirs(os.path.dirname(full), exist_ok=True)
    with open(full, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def read(dest):
    with open(os.path.join(ROOT, dest), encoding="utf-8") as f:
        return f.read().replace("\r\n", "\n")


def head(mod):
    return git(mod, "rev-parse", "HEAD").stdout.decode().strip()


def record_source(manifest, mod, commit, key, dest, kind, note, force, identity=None, keep=None):
    entry = find(manifest, key)
    if entry and not force:
        print("skip (already ported, use --force to regenerate): " + key)
        return
    if entry:
        dest = entry["dest"]
    if identity is None:
        identity = bool(entry and entry.get("identity"))
    if keep is None:
        keep = entry.get("keep", []) if entry else []
    source = source_of(mod, commit, key)
    text, changes = transform(source, key, commit, mod_namespaces(mod, commit), identity, keep)
    write(dest, text)
    record = {"mod": key, "commit": commit, "ported": datetime.date.today().isoformat(), "dest": dest,
              "lines": source.count("\n"), "sha256": hashlib.sha256(source.encode("utf-8")).hexdigest(),
              "kind": kind, "changes": changes}
    if identity:
        record["identity"] = True
    if keep:
        record["keep"] = list(keep)
    if note:
        record["notes"] = [note]
    elif entry and entry.get("notes"):
        record["notes"] = entry["notes"]
    if entry:
        manifest["files"].remove(entry)
    manifest["files"].append(record)
    print("ported %s -> %s (%d lines)" % (key, dest, record["lines"]))


def cmd_add(args):
    mod = mod_repo(args)
    commit = git(mod, "rev-parse", args.commit).stdout.decode().strip()
    manifest = load_manifest()
    for path in args.paths:
        path = path.replace("\\", "/")
        dest = "/".join((CORE, args.dest or "Rules", os.path.basename(path)))
        record_source(manifest, mod, commit, path, dest, "source", args.note, args.force, args.identity or None, args.keep)
    save_manifest(manifest)


def cmd_extract(args):
    mod = mod_repo(args)
    commit = git(mod, "rev-parse", args.commit).stdout.decode().strip()
    manifest = load_manifest()
    key = args.path.replace("\\", "/") + "#" + args.types
    dest = "/".join((CORE, args.dest or "Rules", args.types.split(",")[0] + ".cs"))
    record_source(manifest, mod, commit, key, dest, "extract", args.note, args.force, args.identity or None, args.keep)
    save_manifest(manifest)


def normalised(raw):
    if raw.startswith(b"\xef\xbb\xbf"):
        raw = raw[3:]
    return raw.replace(b"\r\n", b"\n")


# A data file the game's own tools (the regime editor) have changed since it was copied from the mod: its bytes no longer
# match the mod's at the commit it was copied from. Line endings and a leading BOM do not count (git on Windows writes CRLF).
def data_edited(mod, entry):
    full = os.path.join(ROOT, entry["dest"])
    if not os.path.exists(full):
        return False
    with open(full, "rb") as f:
        ours = normalised(f.read())
    base = normalised(git(mod, "show", "%s:%s" % (entry["commit"], entry["mod"])).stdout)
    return ours != base


def cmd_data(args):
    mod = mod_repo(args)
    commit = git(mod, "rev-parse", args.commit).stdout.decode().strip()
    manifest = load_manifest()
    for path in args.paths:
        path = path.replace("\\", "/")
        entry = find(manifest, path)
        if entry and not args.force:
            print("skip (already ported, use --force to regenerate): " + path)
            continue
        if entry and data_edited(mod, entry) and not args.overwrite_edited:
            print("skip (edited in the game since it was copied; --overwrite-edited replaces it): " + path)
            continue
        # Keep the mod's own folder layout below Data/ unless told otherwise.
        sub = args.dest if args.dest is not None else os.path.dirname(path)
        dest = entry["dest"] if entry else "/".join(p for p in (DATA, sub, os.path.basename(path)) if p)
        raw = git(mod, "show", "%s:%s" % (commit, path)).stdout
        full = os.path.join(ROOT, dest)
        os.makedirs(os.path.dirname(full), exist_ok=True)
        with open(full, "wb") as f:
            f.write(raw)
        if entry:
            manifest["files"].remove(entry)
        manifest["files"].append({"mod": path, "commit": commit, "ported": datetime.date.today().isoformat(), "dest": dest,
                                  "lines": raw.count(b"\n"), "sha256": hashlib.sha256(raw).hexdigest(), "kind": "data",
                                  "changes": ["copied unchanged"]})
        print("copied %s -> %s" % (path, dest))
    save_manifest(manifest)


def cmd_remove(args):
    manifest = load_manifest()
    for key in args.paths:
        entry = find(manifest, key)
        if not entry:
            print("not in the manifest: " + key)
            continue
        for name in (entry["dest"], entry["dest"] + ".meta"):
            full = os.path.join(ROOT, name)
            if os.path.exists(full):
                os.remove(full)
        manifest["files"].remove(entry)
        print("removed " + entry["dest"])
    save_manifest(manifest)


def cmd_note(args):
    manifest = load_manifest()
    entry = find(manifest, args.path)
    if not entry:
        raise SystemExit("Not in the manifest: " + args.path)
    notes = entry.setdefault("notes", [])
    if args.text not in notes:
        notes.append(args.text)
    save_manifest(manifest)


def changed_since(mod, entry, now):
    path = entry["mod"].partition("#")[0]
    if git(mod, "diff", "--quiet", *blobs(mod, entry["commit"], now, path), check=False).returncode == 0:
        return False
    if entry.get("kind") != "extract":
        return True
    return source_of(mod, entry["commit"], entry["mod"]) != source_of(mod, now, entry["mod"])


def cmd_status(args):
    mod = mod_repo(args)
    manifest = load_manifest()
    now = head(mod)
    behind = lines = suspended = 0
    for entry in manifest["files"]:
        if entry.get("kind") != "data":
            lines += entry["lines"]
            suspended += entry.get("suspended_lines", 0)
        path = entry["mod"].partition("#")[0]
        changed = changed_since(mod, entry, now)
        dirty = git(mod, "status", "--porcelain", "--", path).stdout.strip() != b""
        if changed:
            behind += 1
            stat = git(mod, "diff", "--shortstat", *blobs(mod, entry["commit"], now, path)).stdout.decode().strip()
            print("BEHIND %s  %s" % (entry["mod"], stat))
        elif dirty:
            print("note   %s  has uncommitted edits in the mod working tree" % entry["mod"])
    sources = sum(1 for e in manifest["files"] if e.get("kind") != "data")
    print("%d entries (%d source files, %d source lines of which %d live and %d suspended, %d data files), %d behind mod HEAD %s" %
          (len(manifest["files"]), sources, lines, lines - suspended, suspended, len(manifest["files"]) - sources, behind, now[:8]))


def cmd_diff(args):
    mod = mod_repo(args)
    entry = find(load_manifest(), args.path)
    if not entry:
        raise SystemExit("Not in the manifest: " + args.path)
    sys.stdout.buffer.write(git(mod, "diff", *blobs(mod, entry["commit"], head(mod), entry["mod"].partition("#")[0])).stdout)


def cmd_sync(args):
    mod = mod_repo(args)
    manifest = load_manifest()
    now = head(mod)
    targets = manifest["files"] if args.all else [find(manifest, p) for p in args.paths]
    conflicts = 0
    regenerate = []
    for entry in targets:
        if entry is None:
            raise SystemExit("Not in the manifest; add it first.")
        if entry["commit"] == now:
            continue
        if not changed_since(mod, entry, now):
            entry["commit"] = now
            continue
        if entry.get("generated"):
            # Written whole by members.py from the rules; never merged by hand.
            regenerate.append(entry["mod"])
            continue
        if entry.get("kind") == "data":
            raw = git(mod, "show", "%s:%s" % (now, entry["mod"])).stdout
            if data_edited(mod, entry):
                # Edited in the game (the regime editor): keep the edits and bring the mod's change in three ways.
                base = normalised(git(mod, "show", "%s:%s" % (entry["commit"], entry["mod"])).stdout)
                with open(os.path.join(ROOT, entry["dest"]), "rb") as f:
                    ours = normalised(f.read())
                with tempfile.TemporaryDirectory() as tmp:
                    names = {}
                    for label, data in (("ours", ours), ("base", base), ("theirs", normalised(raw))):
                        names[label] = os.path.join(tmp, label)
                        with open(names[label], "wb") as f:
                            f.write(data)
                    result = subprocess.run(["git", "merge-file", "-p", "-L", "game", "-L", "mod@" + entry["commit"][:8],
                                             "-L", "mod@" + now[:8], names["ours"], names["base"], names["theirs"]], capture_output=True)
                if result.returncode < 0 or result.returncode > 127:
                    raise SystemExit("merge-file failed for " + entry["mod"])
                with open(os.path.join(ROOT, entry["dest"]), "wb") as f:
                    f.write(result.stdout)
                if result.returncode:
                    conflicts += 1
                    print("CONFLICT data %s (%d hunks, edited in the game) -> resolve in %s" % (entry["mod"], result.returncode, entry["dest"]))
                else:
                    print("merged data %s (kept the game's edits)" % entry["mod"])
            else:
                with open(os.path.join(ROOT, entry["dest"]), "wb") as f:
                    f.write(raw)
                print("updated data " + entry["mod"])
            entry.update(commit=now, lines=raw.count(b"\n"), sha256=hashlib.sha256(raw).hexdigest())
            continue
        rewrite = (bool(entry.get("identity")), entry.get("keep", []))
        base, _ = transform(source_of(mod, entry["commit"], entry["mod"]), entry["mod"], entry["commit"], mod_namespaces(mod, entry["commit"]), *rewrite)
        source = source_of(mod, now, entry["mod"])
        theirs, _ = transform(source, entry["mod"], now, mod_namespaces(mod, now), *rewrite)
        # The header names the commit. A file whose commit was moved on without a change still carries the old one;
        # give it the base's header so that line never conflicts.
        ours = read(entry["dest"])
        if ours.startswith("// Ported from the EmpireCraft mod: ") and base.startswith("// Ported from the EmpireCraft mod: "):
            ours = base.split("\n", 1)[0] + "\n" + ours.split("\n", 1)[1]
        with tempfile.TemporaryDirectory() as tmp:
            names = {}
            for label, text in (("ours", ours), ("base", base), ("theirs", theirs)):
                names[label] = os.path.join(tmp, label + ".cs")
                with open(names[label], "w", encoding="utf-8", newline="\n") as f:
                    f.write(text)
            result = subprocess.run(["git", "merge-file", "-p", "-L", "ported", "-L", "mod@" + entry["commit"][:8],
                                     "-L", "mod@" + now[:8], names["ours"], names["base"], names["theirs"]], capture_output=True)
        if result.returncode < 0 or result.returncode > 127:
            raise SystemExit("merge-file failed for " + entry["mod"])
        write(entry["dest"], result.stdout.decode("utf-8"))
        if result.returncode:
            conflicts += 1
            print("CONFLICT %s (%d hunks) -> resolve in %s" % (entry["mod"], result.returncode, entry["dest"]))
        else:
            print("merged " + entry["mod"])
        entry.update(commit=now, lines=source.count("\n"), sha256=hashlib.sha256(source.encode("utf-8")).hexdigest(),
                     ported=datetime.date.today().isoformat())
    save_manifest(manifest)
    if regenerate:
        print("%d generated file(s) changed in the mod; run Tools/PortTool/members.py to bring them up to date." % len(regenerate))
    if conflicts:
        raise SystemExit("%d file(s) need manual resolution." % conflicts)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--mod", help="path to the EmpireCraft mod repository")
    sub = parser.add_subparsers(dest="command", required=True)
    for name in ("add", "data"):
        p = sub.add_parser(name)
        p.add_argument("paths", nargs="+")
        p.add_argument("--dest", help="sub-folder below Core/ (add) or Data/ (data)")
        p.add_argument("--commit", default="HEAD", help="mod revision to copy from (default HEAD)")
        p.add_argument("--note")
        p.add_argument("--force", action="store_true")
        p.add_argument("--overwrite-edited", action="store_true", help="data: with --force, also replace files edited in the game")
        p.add_argument("--identity", action="store_true", help="rewrite WorldBox polity objects to this repository's entities")
        p.add_argument("--keep", nargs="*", help="with --identity: text such as title.capital to leave alone")
    p = sub.add_parser("extract")
    p.add_argument("path")
    p.add_argument("types", help="comma separated: Type or Outer.Inner")
    p.add_argument("--dest")
    p.add_argument("--commit", default="HEAD")
    p.add_argument("--note")
    p.add_argument("--force", action="store_true")
    p.add_argument("--identity", action="store_true")
    p.add_argument("--keep", nargs="*")
    p = sub.add_parser("remove")
    p.add_argument("paths", nargs="+")
    sub.add_parser("status")
    p = sub.add_parser("note")
    p.add_argument("path")
    p.add_argument("text")
    p = sub.add_parser("diff")
    p.add_argument("path")
    p = sub.add_parser("sync")
    p.add_argument("paths", nargs="*")
    p.add_argument("--all", action="store_true")
    args = parser.parse_args()
    {"add": cmd_add, "extract": cmd_extract, "data": cmd_data, "remove": cmd_remove,
     "status": cmd_status, "note": cmd_note, "diff": cmd_diff, "sync": cmd_sync}[args.command](args)


if __name__ == "__main__":
    main()
