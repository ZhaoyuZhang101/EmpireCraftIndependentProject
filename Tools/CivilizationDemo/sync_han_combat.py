"""Pack the original headless HanRT combat dependency graph from its pinned git objects.

Unity runs these scripts with the netstandard2.1 assemblies from NuGet packages
Jint 3.1.6 and Esprima 3.0.5. Their original DLLs and BSD notices are in
Assets/ThirdParty/HanCombatRuntime. No Node installation is needed to play.
"""
import argparse
from pathlib import Path
import subprocess

REV = 'c861f065207cbd66ce41b8a0e699ee62dc18769b'
MODULES = ('core', 'cloth_fast', 'body', 'daobing', 'character', 'classes', 'controller', 'combat')
DEST = (Path(__file__).resolve().parents[2] /
        'Assets/ORBIS/Resources/ORBIS/CivilizationDemo/Han/CombatModule.txt')

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('checkout', type=Path)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    parts = [f'// Generated from monpai-lover/han-mmo @ {REV} with sync_han_combat.py.\nvar window = globalThis;\n'.encode()]
    for name in MODULES:
        path = f'game/apps/web/src/han3d/{name}.js'
        data = subprocess.check_output(['git', '-C', str(args.checkout), 'show', f'{REV}:{path}'])
        parts.extend([f'\n// {path}\n'.encode(), data.replace(b'\r\n', b'\n'), b'\n'])
    packed = b''.join(parts).rstrip(b'\n') + b'\n'
    if args.check:
        if packed != DEST.read_bytes().replace(b'\r\n', b'\n'):
            raise SystemExit('HanRT combat bundle differs from the pinned source')
    else:
        DEST.write_bytes(packed)
    print(f'{len(MODULES)} original modules at {REV}, {len(packed):,} bytes')

if __name__ == '__main__':
    main()
