#!/usr/bin/env python3
"""Собрать на Linux папку PG Engine для Windows: dist/windows/PG Engine/PG Engine.exe (и --zip — архив рядом).
--to <папка> — собрать туда (и скачанное туда же, в downloads), а не в dist/windows этой копии.

Внутри: исходники из git (HEAD), движок под win-x64 (engine/build-windows.sh, нужен mingw-w64), Python для Windows
с PyQt6 и numpy, .NET 10 SDK для Windows в папке dotnet\\ (окна редактора, движок, скрипты, сборка игры).
"""
from pathlib import Path
import subprocess
import sys
import io
import tarfile

sys.path.insert(0, str(Path(__file__).resolve().parent / "tools/windows_bundle"))
from bundle import DotnetSdk, DownloadCache, EmbeddedPython, FallbackDlls, Launcher, WindowsBundle, WindowsWheels  # noqa: E402

ROOT = Path(__file__).resolve().parent
PYTHON_VERSION = "3.14.11"
PACKAGES = ["PyQt6", "numpy"]
DOTNET_VERSION = "10.0.405"
DOTNET_SHA512 = ("0f6f74b00a3a610520f722ae54ef00fdd5039df797eae23f42ed705a0d7d156759ca4aedbf888f5039d60d75e9a547e330e03e3f73a567a06c519fb09237c282")
WINE_ICU = "/usr/lib/wine/x86_64-windows/icuuc.dll"      # из пакета wine: прослойка к icu.dll, которой нет в Proton
ENGINE_BUILD = "engine/src/PG.EditorHost/bin/Release/net10.0/win-x64"


def sources_from_git(target):
    packed = subprocess.run(["git", "archive", "HEAD"], cwd=ROOT, check=True, capture_output=True).stdout
    with tarfile.open(fileobj=io.BytesIO(packed)) as archive:
        archive.extractall(target, filter="data")


def output_folder(arguments):
    if "--to" in arguments:
        return Path(arguments[arguments.index("--to") + 1]).resolve()
    return ROOT / "dist/windows"


def main(arguments):
    output = output_folder(arguments)
    subprocess.run(["sh", "engine/build-windows.sh"], cwd=ROOT, check=True)
    cache = DownloadCache(output / "downloads")
    python = EmbeddedPython(PYTHON_VERSION, cache)
    bundle = WindowsBundle(output / "PG Engine", Launcher("PG Engine", "editor/main.py", ROOT / "Logo.png"),
                           python, WindowsWheels(PACKAGES, python), DotnetSdk(DOTNET_VERSION, DOTNET_SHA512, cache),
                           FallbackDlls([WINE_ICU]))
    bundle.start()
    sources_from_git(bundle.target)
    bundle.add_tree(ROOT / ENGINE_BUILD, ENGINE_BUILD)
    program = bundle.finish(["editor"])
    print(program)
    if "--zip" in arguments:
        print(bundle.zip())


if __name__ == "__main__":
    main(sys.argv[1:])
