"""Compile the project with a standalone Mono or Roslyn C# compiler."""
import argparse
import os
from pathlib import Path
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
PROJECT = ROOT / "ColdWarSAM.csproj"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game-dir", type=Path, default=os.environ.get("NUCLEAR_OPTION_DIR"),
                        help="Nuclear Option installation with BepInEx 5 x64")
    parser.add_argument("--compiler", help="Path to mcs or csc")
    args = parser.parse_args()
    if not args.game_dir:
        parser.error("Pass --game-dir or set NUCLEAR_OPTION_DIR.")
    game = Path(args.game_dir).resolve()
    managed = [p for p in game.glob("*_Data/Managed") if (p / "Assembly-CSharp.dll").is_file()]
    if len(managed) != 1:
        parser.error(f"Expected one *_Data/Managed directory with Assembly-CSharp.dll in {game}.")
    compiler = args.compiler or shutil.which("mcs") or shutil.which("csc")
    if not compiler:
        parser.error("Install a C# compiler or use the dotnet build command in README.md.")

    project = ET.parse(PROJECT)
    output = ROOT / "bin" / "Release" / "S75GroundBattery.dll"
    options = ["-noconfig", "-nostdlib", "-langversion:7.2", "-optimize+", "-target:library", f"-out:{output}"]
    for entry in project.findall("./ItemGroup/Reference"):
        hint = entry.findtext("HintPath").replace("$(GameManagedDir)", str(managed[0]))
        path = Path(hint.replace("$(BepInExCoreDir)", str(game / "BepInEx" / "core")))
        if entry.get("Include") == "netstandard" and not path.exists():
            continue
        if not path.is_file():
            parser.error(f"Missing game or BepInEx reference: {path}")
        options.append(f"-r:{path}")
    for res in project.findall("./ItemGroup/EmbeddedResource"):
        options.append(f"-resource:{res.get('Include')},{res.get('LogicalName')}")
    sources = sorted(ROOT.glob(project.find("./ItemGroup/Compile").get("Include")))
    output.parent.mkdir(parents=True, exist_ok=True)
    subprocess.run([compiler, *options, *map(str, sources)], cwd=ROOT, check=True)
    print(output)


if __name__ == "__main__":
    try:
        main()
    except (OSError, subprocess.CalledProcessError) as error:
        sys.exit(str(error))
