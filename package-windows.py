#!/usr/bin/env python3
"""Собрать на Linux папку PG Engine для Windows: dist/windows/PG Engine/PG Engine.exe (и --zip — архив рядом).

Внутри: исходники из git (HEAD), движок под win-x64 (engine/build-windows.sh, нужен mingw-w64), Python для Windows
с PyQt6 и numpy. .NET 10 SDK на Windows пока ставится отдельно (или положить его в папку dotnet\\ рядом с .exe).
"""
from pathlib import Path
import subprocess
import sys
import tarfile
import io

sys.path.insert(0, str(Path(__file__).resolve().parent / "tools/windows_bundle"))
from bundle import DownloadCache, EmbeddedPython, Launcher, WindowsBundle, WindowsWheels  # noqa: E402

ROOT = Path(__file__).resolve().parent
PYTHON_VERSION = "3.14.11"
PACKAGES = ["PyQt6", "numpy"]
ENGINE_BUILD = "engine/src/PG.EditorHost/bin/Release/net10.0/win-x64"


def sources_from_git(target):
    packed = subprocess.run(["git", "archive", "HEAD"], cwd=ROOT, check=True, capture_output=True).stdout
    with tarfile.open(fileobj=io.BytesIO(packed)) as archive:
        archive.extractall(target, filter="data")


def main(arguments):
    subprocess.run(["sh", "engine/build-windows.sh"], cwd=ROOT, check=True)
    python = EmbeddedPython(PYTHON_VERSION, DownloadCache())
    bundle = WindowsBundle(ROOT / "dist/windows/PG Engine", Launcher("PG Engine", "editor/main.py", ROOT / "Logo.png"),
                           python, WindowsWheels(PACKAGES, python))
    bundle.start()
    sources_from_git(bundle.target)
    bundle.add_tree(ROOT / ENGINE_BUILD, ENGINE_BUILD)
    program = bundle.finish(["editor"])
    print(program)
    if "--zip" in arguments:
        print(bundle.zip())


if __name__ == "__main__":
    main(sys.argv[1:])
