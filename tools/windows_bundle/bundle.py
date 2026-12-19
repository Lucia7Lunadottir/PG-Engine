"""Папка Windows-программы на Python, собранная на Linux: свой Python для Windows, библиотеки и запускатель .exe.

Python, библиотеки и .NET — готовые Windows-сборки с python.org, PyPI и сайта Microsoft; скачиваются один раз
в папку рядом с результатом (dist/windows/downloads), в ~/.cache ничего не кладётся.
Запускатель собирает mingw-w64 из launcher.c. Ничего из этого не запускается на Linux — только раскладывается.
"""
import hashlib
from pathlib import Path
import shutil
import subprocess
import sys
import urllib.request
import zipfile

HERE = Path(__file__).resolve().parent


class DownloadCache:
    """Скачанное лежит в своей папке и второй раз не качается."""

    def __init__(self, folder):
        self.folder = folder
        self.folder.mkdir(parents=True, exist_ok=True)

    def file(self, address):
        target = self.folder / address.rsplit("/", 1)[-1]
        if not target.is_file():
            print(f"скачиваю {address}")
            partial = target.with_suffix(target.suffix + ".part")
            urllib.request.urlretrieve(address, partial)
            partial.rename(target)
        return target


class EmbeddedPython:
    """Встраиваемый Python для Windows (python.org, «embeddable package») в папке python\\ программы."""

    def __init__(self, version, cache):
        self.version = version
        self.cache = cache

    @property
    def short_version(self):
        major, minor, *_rest = self.version.split(".")
        return f"{major}{minor}"

    def place(self, folder, script_folders):
        archive = self.cache.file(f"https://www.python.org/ftp/python/{self.version}/python-{self.version}-embed-amd64.zip")
        with zipfile.ZipFile(archive) as packed:
            packed.extractall(folder)
        (folder / "Lib/site-packages").mkdir(parents=True, exist_ok=True)
        self._write_search_paths(folder, script_folders)

    def _write_search_paths(self, folder, script_folders):
        # файл ._pth заменяет sys.path целиком: стандартная библиотека, библиотеки, папки программы; import site — для .pth
        lines = [f"python{self.short_version}.zip", ".", r"Lib\site-packages"]
        lines += [str(Path("..") / script_folder).replace("/", "\\") for script_folder in script_folders]
        lines.append("import site")
        (folder / f"python{self.short_version}._pth").write_text("\n".join(lines) + "\n", encoding="utf-8")


class WindowsWheels:
    """Библиотеки с PyPI в Windows-сборке (wheel под win_amd64), поставленные в Lib\\site-packages."""

    def __init__(self, packages, python):
        self.packages = packages
        self.python = python

    def place(self, site_packages):
        # pip ставит чужую платформу только готовыми wheel и только в --target; без своего кэша в ~/.cache/pip
        command = [sys.executable, "-m", "pip", "install", "--quiet", "--disable-pip-version-check", "--no-compile", "--no-cache-dir",
                   "--target", str(site_packages), "--only-binary=:all:", "--platform", "win_amd64",
                   "--python-version", self.python.short_version, "--implementation", "cp", "--no-warn-conflicts", *self.packages]
        subprocess.run(command, check=True)


class DotnetSdk:
    """.NET SDK для Windows (с сайта Microsoft) в папке dotnet\\ рядом с запускателем: он ставит её первой в PATH."""

    def __init__(self, version, sha512, cache):
        self.version = version
        self.sha512 = sha512
        self.cache = cache

    def place(self, folder):
        archive = self.cache.file(f"https://builds.dotnet.microsoft.com/dotnet/Sdk/{self.version}/dotnet-sdk-{self.version}-win-x64.zip")
        self._check(archive)
        with zipfile.ZipFile(archive) as packed:
            packed.extractall(folder)

    def _check(self, archive):
        digest = hashlib.sha512()
        with open(archive, "rb") as data:
            for block in iter(lambda: data.read(1 << 20), b""):
                digest.update(block)
        if digest.hexdigest() != self.sha512:
            archive.unlink()
            raise RuntimeError(f"{archive.name}: контрольная сумма не совпала, файл удалён — запусти сборку ещё раз")


class FallbackDlls:
    """Системные DLL Windows, которых нет в Proton (icuuc.dll для Qt): кладутся в python\\fallback-dlls и подключаются
    из sitecustomize.py только если в System32 такой нет — на настоящей Windows берётся её своя."""

    STARTUP = '''"""Запасные системные DLL (fallback-dlls): подключаются, только если в Windows их нет (Proton без icuuc.dll)."""
import os
from pathlib import Path

_FOLDER = Path(__file__).resolve().parent / "fallback-dlls"
_SYSTEM = Path(os.environ.get("SystemRoot", r"C:\\Windows")) / "System32"
_ADDED = None           # пока жив этот объект, папка в поиске DLL
if _FOLDER.is_dir() and any(not (_SYSTEM / dll.name).exists() for dll in _FOLDER.glob("*.dll")):
    _ADDED = os.add_dll_directory(str(_FOLDER))
'''

    def __init__(self, files):
        self.files = [Path(file) for file in files]

    def place(self, python_folder):
        folder = python_folder / "fallback-dlls"
        folder.mkdir(parents=True, exist_ok=True)
        for file in self.files:
            shutil.copy2(file, folder / file.name)
        (python_folder / "sitecustomize.py").write_text(self.STARTUP, encoding="utf-8")


class Launcher:
    """Программа-запускатель «<Имя>.exe» со значком: mingw-w64 собирает launcher.c."""

    COMPILER = "x86_64-w64-mingw32-gcc"
    RESOURCES = "x86_64-w64-mingw32-windres"

    def __init__(self, name, script, icon_png):
        self.name = name
        self.script = script
        self.icon_png = icon_png

    def build(self, folder, work):
        work.mkdir(parents=True, exist_ok=True)
        script = self.script.replace("/", "\\\\")
        (work / "launcher_config.h").write_text(f'#define APP_NAME L"{self.name}"\n#define APP_SCRIPT L"{script}"\n', encoding="utf-8")
        objects = []
        if self.icon_png:
            self._make_icon(work / "app.ico")
            (work / "app.rc").write_text('1 ICON "app.ico"\n', encoding="utf-8")
            subprocess.run([self.RESOURCES, "app.rc", "-O", "coff", "-o", "app.res"], cwd=work, check=True)
            objects.append("app.res")
        target = folder / f"{self.name}.exe"
        subprocess.run([self.COMPILER, "-municode", "-mwindows", "-O2", "-static", "-I", str(work), str(HERE / "launcher.c"),
                        *objects, "-o", str(target)], cwd=work, check=True)
        return target

    def _make_icon(self, target):
        from PIL import Image
        Image.open(self.icon_png).convert("RGBA").save(target, sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])


class WindowsBundle:
    """Готовая папка: программа, python\\, «<Имя>.exe». Собирается заново с чистой папки."""

    def __init__(self, target, launcher, python, wheels, dotnet=None, fallback=None):
        self.target = target
        self.launcher = launcher
        self.python = python
        self.wheels = wheels
        self.dotnet = dotnet
        self.fallback = fallback

    def start(self):
        if self.target.exists():
            shutil.rmtree(self.target)
        self.target.mkdir(parents=True)

    def add_tree(self, source, relative):
        shutil.copytree(source, self.target / relative, dirs_exist_ok=True)

    def finish(self, script_folders):
        python_folder = self.target / "python"
        self.python.place(python_folder, script_folders)
        self.wheels.place(python_folder / "Lib/site-packages")
        if self.fallback:
            self.fallback.place(python_folder)
        if self.dotnet:
            self.dotnet.place(self.target / "dotnet")
        return self.launcher.build(self.target, self.target.parent / f".{self.target.name}-launcher")

    def zip(self):
        archive = shutil.make_archive(str(self.target), "zip", self.target.parent, self.target.name)
        return Path(archive)
