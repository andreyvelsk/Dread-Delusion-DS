#!/usr/bin/env python3
"""Zips a companion package folder into <id>-<version>.ddcompanion.

    python3 companion/tools/pack.py
    python3 companion/tools/pack.py companion/packages/dreaddelusion --out companion/dist

`preview/` and dotfiles are left out: they are development-only. The plugin DLL must be copied
into `game/` before packing (see `companion/docs/development.md`).
"""
import argparse
import json
import pathlib
import zipfile

ROOT = pathlib.Path(__file__).resolve().parents[2]
DEFAULT_PACKAGE = ROOT / "companion/packages/dreaddelusion"
DEFAULT_OUT = ROOT / "companion/dist"


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("package", nargs="?", default=str(DEFAULT_PACKAGE))
    parser.add_argument("--out", default=str(DEFAULT_OUT))
    args = parser.parse_args()
    root = pathlib.Path(args.package)
    manifest = json.loads((root / "companion.json").read_text(encoding="utf-8"))
    out = pathlib.Path(args.out) / f"{manifest['id']}-{manifest['version']}.ddcompanion"
    out.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as archive:
        for file in sorted(root.rglob("*")):
            rel = file.relative_to(root)
            if file.is_file() and rel.parts[0] != "preview" and not any(p.startswith(".") for p in rel.parts):
                archive.write(file, rel.as_posix())
    print(out)


if __name__ == "__main__":
    main()
