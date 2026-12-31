"""Compile production HLSL with the installed Unity headers and Windows D3DCompiler.

This checks native shader syntax and resource limits without launching an Editor.
Play-mode appearance and Unity's shader import still require Editor validation.
"""
import ctypes
from itertools import product
from pathlib import Path
import re
import sys


ROOT = Path(__file__).resolve().parents[2]
HEADERS = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(
    "D:/Program Files/Unity 6000.0.55f1/Editor/Data/CGIncludes"
)
OUTPUT = ROOT / "ValidationOutput/Rendering"
OUTPUT.mkdir(parents=True, exist_ok=True)


def expand(source, directory):
    def include(match):
        name = match.group(1)
        path = (ROOT if name.startswith("Assets/") else directory) / name
        if not path.exists():
            path = HEADERS / name
        return expand(path.read_text(encoding="utf-8-sig"), path.parent)
    return re.sub(r'^\s*#include\s+"([^"]+)"', include, source, flags=re.M)


compiler = ctypes.WinDLL("d3dcompiler_47.dll")
compiler.D3DCompile.argtypes = [
    ctypes.c_void_p, ctypes.c_size_t, ctypes.c_char_p, ctypes.c_void_p,
    ctypes.c_void_p, ctypes.c_char_p, ctypes.c_char_p, ctypes.c_uint,
    ctypes.c_uint, ctypes.POINTER(ctypes.c_void_p), ctypes.POINTER(ctypes.c_void_p),
]
compiler.D3DCompile.restype = ctypes.c_long


def blob_bytes(blob):
    if not blob:
        return b""
    table = ctypes.cast(blob, ctypes.POINTER(ctypes.POINTER(ctypes.c_void_p)))[0]
    pointer = ctypes.WINFUNCTYPE(ctypes.c_void_p, ctypes.c_void_p)(table[3])(blob)
    size = ctypes.WINFUNCTYPE(ctypes.c_size_t, ctypes.c_void_p)(table[4])(blob)
    return ctypes.string_at(pointer, size)


def release(blob):
    if blob:
        table = ctypes.cast(blob, ctypes.POINTER(ctypes.POINTER(ctypes.c_void_p)))[0]
        ctypes.WINFUNCTYPE(ctypes.c_ulong, ctypes.c_void_p)(table[2])(blob)


SHADERS = [
    "Assets/EmpireCraft/UI/Resources/EmpireCraft/Shaders/EmpireRoadOverlay.shader",
    "Assets/ORBIS/Resources/ORBIS/CivilizationDemo/BattleWater.shader",
    "Assets/ORBIS/Resources/ORBIS/CivilizationDemo/TownBattleEmbers.shader",
    "Assets/ORBIS/Resources/ORBIS/CivilizationDemo/TownBattleFooting.shader",
    "Assets/ORBIS/Resources/ORBIS/CivilizationDemo/TownBattleTrails.shader",
    "Assets/ORBIS/Resources/ORBIS/CivilizationDemo/TownBattlefieldGround.shader",
    "Assets/ORBIS/Resources/ORBIS/CivilizationDemo/TownBattleSmoke.shader",
    "Assets/ORBIS/Resources/ORBIS/CivilizationDemo/TownGunpowderSmoke.shader",
    "Assets/ORBIS/Resources/ORBIS/CityStreet.shader",
    "Assets/ORBIS/Resources/ORBIS/CityViewEvolution.shader",
    "Assets/ORBIS/Resources/ORBIS/CityViewShadows.shader",
    "Assets/ORBIS/Resources/ORBIS/CityWatchEffects.shader",
    "Assets/ORBIS/Resources/ORBIS/CityStreetComposite.shader",
    "Assets/ORBIS/Resources/ORBIS/FlatWorld/PhysicalTrees.shader",
    "Assets/ORBIS/Resources/ORBIS/FlatWorld/PhysicalGrass.shader",
    "Assets/ORBIS/Resources/ORBIS/FlatWorld/FlatMap.shader",
    "Assets/ORBIS/Resources/ORBIS/FlatWorld/LocalSurface.shader",
    "Assets/ORBIS/Resources/ORBIS/FlatWorld/WildlifeActors.shader",
    "Assets/ORBIS/Resources/ORBIS/FlatWorld/WildlifeModels.shader",
    "Assets/ORBIS/Resources/ORBIS/FlatWorld/TownMapRoad.shader",
    "Assets/ORBIS/Resources/ORBIS/FlatWorld/TownRailStation.shader",
    "Assets/ORBIS/Resources/ORBIS/FlatWorld/NaturalGeographyInk.shader",
    "Assets/ORBIS/Resources/ORBIS/FlatWorld/ScrollSurface.shader",
    "Assets/ORBIS/Resources/ORBIS/Surface.shader",
    "Assets/ORBIS/Resources/ORBIS/FlatWorld/TreeBanks.shader",
    "Assets/ORBIS/Resources/ORBIS/FlatWorld/FlatSkyBake.shader",
    "Assets/ORBIS/Resources/ORBIS/FlatWorld/HPCloudColumn.shader",
    "Assets/ORBIS/Resources/ORBIS/Clouds.shader",
    "Assets/ORBIS/Resources/ORBIS/AtmosphereComposite.shader",
    "Assets/ORBIS/Editor/WaterCloudProbe.shader",
    "Assets/ORBIS/Editor/WaterCoastProbe.shader",
    "Assets/ORBIS/Editor/WaterOpticsProbe.shader",
    "Assets/ORBIS/Editor/RiverAtlasProbe.shader",
    "Assets/ORBIS/Editor/RiverGeometryProbe.shader",
    "Assets/ORBIS/Editor/RiverOpticsProbe.shader",
    "Assets/ORBIS/Editor/CloudPassageProbe.shader",
    "Assets/ORBIS/Editor/VegetationArtProbe.shader",
    "Assets/ORBIS/Editor/PropShadowProbe.shader",
    "Assets/ORBIS/Editor/TerrainQualityProbe.shader",
    "Assets/ORBIS/Editor/GroundCoverProbe.shader",
    "Assets/ORBIS/Editor/GongbiSamplingProbe.shader",
    "Assets/ORBIS/Editor/VegetationDiversityProbe.shader",
    "Assets/ORBIS/Editor/AmbientLifeProbe.shader",
    "Assets/ORBIS/Resources/ORBIS/CivilizationDemo/TownGroundShadow.shader",
    "Assets/ORBIS/Resources/ORBIS/CivilizationDemo/TownArchitecture.shader",
    "Assets/ORBIS/Resources/ORBIS/CivilizationDemo/TownAcademyInterior.shader",
    "Assets/ORBIS/Resources/ORBIS/CivilizationDemo/TownVolleyGlint.shader",
    "Assets/ORBIS/Resources/ORBIS/CivilizationDemo/RegionalRoof.shader",
    "Assets/ORBIS/Resources/ORBIS/CivilizationDemo/Han/HanPixel.shader",
    "Assets/ORBIS/Resources/ORBIS/CivilizationDemo/Han/HanStudio.shader",
    "Assets/ORBIS/Resources/ORBIS/CivilizationDemo/Han/TownCrowdPicking.shader",
    "Assets/ORBIS/Resources/ORBIS/CivilizationDemo/Han/CombatImpact.shader",
]


def verify_surface_light_properties():
    # A runtime SetVector can mask an undeclared ShaderLab property until a fresh
    # or pooled material is queried. These are the values CopySurfaceLighting reads.
    vectors = "_FlatSun _OrbisNightParams _OrbisMoon _OrbisMoonColor _OrbisNightSkyColor _OrbisAirglowColor"
    scalars = "_FlatDayNight _FlatNightAdaptation _FlatCloudShadows _SkyReady _SkyClock _FlatAtmosphere"
    required = {name: "Vector" for name in vectors.split()}
    required.update({name: "Float" for name in scalars.split()})
    required["_SkyTex"] = "2D"
    shaders = (
        "FlatWorld/FlatMap", "FlatWorld/LocalSurface", "FlatWorld/ScrollSurface",
        "FlatWorld/PhysicalTrees", "FlatWorld/PhysicalGrass", "FlatWorld/TownMapRoad", "FlatWorld/WildlifeModels",
        "FlatWorld/WildlifeActors", "CivilizationDemo/TownArchitecture",
        "CivilizationDemo/Han/HanPixel", "CivilizationDemo/RegionalRoof", "CivilizationDemo/TownGroundShadow",
        "CivilizationDemo/BattleWater",
    )
    for name in shaders:
        path = ROOT / "Assets/ORBIS/Resources/ORBIS" / (name + ".shader")
        block = path.read_text(encoding="utf-8-sig").split("SubShader", 1)[0]
        declarations = dict(re.findall(r'\b(_\w+)\s*\(\s*"[^"]*"\s*,\s*(\w+)', block))
        for prop, kind in required.items():
            if declarations.get(prop) != kind:
                raise ValueError(f"{name} needs ShaderLab {kind} property {prop}")
    print(f"PASS shared surface lighting declarations on {len(shaders)} shaders")


def verify_instancing_retention():
    # Unity's Strip Unused checks serialized materials at build time.
    # enableInstancing on a material created in C# cannot rescue a stripped
    # player variant. Native compiler success alone misses that failure.
    folder = ROOT / "Assets/ORBIS/Resources/ORBIS"
    pinned = set()
    for material in folder.rglob("*.mat"):
        source = material.read_text(encoding="utf-8-sig")
        if re.search(r"^\s*m_EnableInstancingVariants:\s*1\s*$", source, re.M):
            pinned.update(re.findall(r"\bm_Shader:\s*\{[^}]*guid:\s*([0-9a-f]{32})", source))
    missing = []
    count = 0
    for shader in sorted(folder.rglob("*.shader")):
        if not re.search(r"^\s*#pragma\s+multi_compile_instancing\b", shader.read_text(encoding="utf-8-sig"), re.M):
            continue
        count += 1
        meta = shader.with_suffix(".shader.meta").read_text(encoding="utf-8-sig")
        guid = re.search(r"^guid:\s*([0-9a-f]{32})", meta, re.M)
        if not guid or guid.group(1) not in pinned:
            missing.append(shader.relative_to(folder).as_posix())
    if missing:
        raise ValueError("Missing instanced Resources materials for " + ", ".join(missing))
    print(f"PASS {count} instanced shaders referenced by serialized Resources materials")


def main():
    verify_surface_light_properties()
    verify_instancing_retention()
    passed = 0
    for relative in SHADERS:
        path = ROOT / relative
        shader_text = path.read_text(encoding="utf-8-sig")
        shared = "\n".join(re.findall(r"CGINCLUDE(.*?)ENDCG", shader_text, re.S))
        passes = re.findall(r"CGPROGRAM(.*?)ENDCG", shader_text, re.S)
        for index, source in enumerate(passes):
            is_han = path.name == "HanPixel.shader"
            if not is_han and "ShadowCaster" in shader_text and "SHADOW_CASTER" in source:
                # Shadow variants are generated by Unity's pass importer.
                continue
            expanded = expand(shared + "\n" + source, path.parent)
            poses = ("", "TOWN_HAN_POSE") if "#pragma multi_compile_local _ TOWN_HAN_POSE" in source else ("",)
            street = ("",)
            for variants in ("CITY_CANOPY CITY_HEIGHT", "CITY_PAVING", "HAN_STREET"):
                if f"#pragma multi_compile_local __ {variants}" in source:
                    street += tuple(variants.split())
            instances = (False, True) if "#pragma multi_compile_instancing" in source else (False,)
            pcf = (False, True) if "#pragma multi_compile_local __ CITY_SOFT_SHADOW" in source else (False,)
            for gamma, stage, pose, instanced, local, soft in product((False, True), ("vertex", "fragment"), poses, instances, street, pcf):
                entry = re.search(rf"#pragma\s+{stage}\s+(\w+)", source).group(1)
                profile = b"vs_5_0" if stage == "vertex" else b"ps_5_0"
                defines = (
                    "#define SHADER_API_D3D11 1\n#define SHADER_TARGET 50\n"
                    "#define UNITY_COMPILER_HLSL 1\n#define UNITY_VERSION 600000\n"
                )
                if "#pragma multi_compile_shadowcaster" in source:
                    defines += "#define UNITY_PASS_SHADOWCASTER 1\n#define SHADOWS_DEPTH 1\n"
                elif not is_han or "#pragma multi_compile_fwdbase" in source:
                    defines += "#define UNITY_PASS_FORWARDBASE 1\n"
                    if is_han:
                        defines += "#define SHADOWS_SCREEN 1\n"
                if gamma:
                    defines += "#define UNITY_COLORSPACE_GAMMA 1\n"
                if pose:
                    defines += f"#define {pose} 1\n"
                if local:
                    defines += f"#define {local} 1\n"
                if soft:
                    defines += "#define CITY_SOFT_SHADOW 1\n"
                if instanced:
                    defines += "#define INSTANCING_ON 1\n"
                data = (defines + expanded).encode("utf-8")
                shader, errors = ctypes.c_void_p(), ctypes.c_void_p()
                try:
                    result = compiler.D3DCompile(
                        data, len(data), relative.encode(), None, None,
                        entry.encode(), profile, 0x1000, 0,
                        ctypes.byref(shader), ctypes.byref(errors),
                    )
                    # FXC may emit bytecode with an uninitialised clothing
                    # colour. Treat that diagnostic as a failed fitting.
                    diagnostics = blob_bytes(errors).decode("utf-8", errors="replace")
                    if result < 0 or re.search(
                        r"warning X4000:.*\((?:hanUniform|hanResidentColour|fitHanGarment|hanPortrait|hanHatDye|hanTextiles|hanDyes)\)",
                        diagnostics,
                    ):
                        (OUTPUT / "failed.hlsl").write_bytes(data)
                        raise RuntimeError(f"{relative} pass {index}, {stage}, gamma={gamma}, pose={pose}, instanced={instanced}, local={local}, soft={soft}\n{diagnostics}")
                    passed += 1
                finally:
                    release(shader)
                    release(errors)
            print(f"PASS {relative} pass {index}, vertex and pixel in Gamma and Linear")
    print(f"PASS {passed} native D3D11 shader variants")


if __name__ == "__main__":
    main()
