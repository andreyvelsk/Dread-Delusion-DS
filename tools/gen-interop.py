#!/usr/bin/env python3
"""Generates the game interop assemblies in companion/.deps/interop from the installed game files.

    python3 companion/tools/gen-interop.py <game folder>
    DDC_GAME_DIR=<game folder> python3 companion/tools/gen-interop.py

The game folder must contain GameAssembly.dll and global-metadata.dat (Dread Delusion, IL2CPP).
Run after every game update. fetch-deps.py is invoked before generation.
"""
import os
import pathlib
import subprocess
import sys

REPO = pathlib.Path(__file__).resolve().parents[1]
TOOLS = REPO / "tools"
DEPS = REPO / ".deps"
GENERATOR_PROJECT = TOOLS / "interop-gen" / "interop-gen.csproj"
GENERATOR_DLL = TOOLS / "interop-gen" / "bin" / "Release" / "net10.0" / "interop-gen.dll"


def run(command):
    print("$ " + " ".join(str(part) for part in command), flush=True)
    subprocess.run(command, check=True)


def main():
    game_dir = pathlib.Path(sys.argv[1] if len(sys.argv) > 1 else os.environ.get("DDC_GAME_DIR", ""))
    assembly = game_dir / "GameAssembly.dll"
    metadata = game_dir / "global-metadata.dat"
    if not assembly.is_file() or not metadata.is_file():
        print(f"ERROR: {game_dir} does not contain GameAssembly.dll and global-metadata.dat. "
              "Pass the game folder as an argument or via DDC_GAME_DIR.", file=sys.stderr)
        return 1

    run([sys.executable, str(TOOLS / "fetch-deps.py")])
    run(["dotnet", "build", str(GENERATOR_PROJECT), "-c", "Release"])
    run(["dotnet", str(GENERATOR_DLL), str(assembly), str(metadata),
         str(DEPS / "interop"), str(DEPS / "unity-libs")])
    print(f"Interop ready: {DEPS / 'interop'}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
