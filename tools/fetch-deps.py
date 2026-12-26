#!/usr/bin/env python3
"""Downloads the plugin build dependencies listed in companion/deps.lock.json and verifies sha256.

    python3 companion/tools/fetch-deps.py

Result in companion/.deps/:
  bepinex/     BepInEx 6 IL2CPP be.794 (core/*.dll, dotnet/*.dll)
  unity-libs/  base Unity 2022.3.60 libraries (used for interop generation)
Each archive is downloaded from the URL in the lock file and verified against its sha256.
"""
import hashlib
import json
import pathlib
import shutil
import sys
import urllib.request
import zipfile

REPO = pathlib.Path(__file__).resolve().parents[1]
LOCK = REPO / "deps.lock.json"
DEPS = REPO / ".deps"
CACHE = DEPS / "cache"


def sha256(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1 << 20), b""):
            digest.update(chunk)
    return digest.hexdigest()


def download(entry):
    CACHE.mkdir(parents=True, exist_ok=True)
    target = CACHE / entry["file"]
    if target.is_file() and sha256(target) == entry["sha256"]:
        return target
    print(f"Downloading {entry['url']}")
    tmp = target.with_suffix(target.suffix + ".part")
    request = urllib.request.Request(entry["url"], headers={"User-Agent": "curl/8.0"})
    with urllib.request.urlopen(request, timeout=120) as response, tmp.open("wb") as out:
        shutil.copyfileobj(response, out)
    actual = sha256(tmp)
    if actual != entry["sha256"]:
        tmp.unlink()
        raise SystemExit(f"sha256 mismatch for {entry['file']}: {actual} != {entry['sha256']}")
    tmp.replace(target)
    return target


def extract(name, entry):
    destination = DEPS / entry["extractTo"]
    marker = destination / ".sha256"
    if marker.is_file() and marker.read_text(encoding="utf-8").strip() == entry["sha256"]:
        print(f"{name} already extracted: {destination.relative_to(REPO)}")
        return
    archive = download(entry)
    if destination.exists():
        shutil.rmtree(destination)
    destination.mkdir(parents=True)
    with zipfile.ZipFile(archive) as zf:
        zf.extractall(destination)
    marker.write_text(entry["sha256"] + "\n", encoding="utf-8")
    print(f"{name} extracted: {destination.relative_to(REPO)}")


def main():
    lock = json.loads(LOCK.read_text(encoding="utf-8"))
    for name, entry in lock.items():
        extract(name, entry)
    return 0


if __name__ == "__main__":
    sys.exit(main())
