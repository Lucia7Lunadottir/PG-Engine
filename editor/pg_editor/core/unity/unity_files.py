"""Файлы проекта Unity по их номерам (guid): Assets, Packages и скачанные пакеты (Library/PackageCache).
И перенос файла в наш проект: туда же, где он лежал у Unity, модели FBX — ещё и в .glb через Blender."""
import itertools
from pathlib import Path
import re
import shutil

from . import unity_lods

GUID = re.compile(r"^guid: (\w+)", re.M)
SKIP = (".asmdef", ".dll", ".so", ".md", ".txt", ".json")      # их номера переводчику не нужны: так список быстрее


class UnityFiles:
    _known = {}

    def __init__(self, assets):
        self.assets = Path(assets)
        self.root = self.assets.parent
        self.files = None

    @classmethod
    def of(cls, assets):
        """Один список на проект Unity: строится раз и помнится."""
        return cls._known.setdefault(Path(assets).resolve(), cls(assets))

    def find(self, guid):
        if self.files is None:
            self.files = dict(self._scan())
        return self.files.get(guid)

    def _scan(self):
        places = (self.assets, self.root / "Packages", self.root / "Library" / "PackageCache")
        for meta in itertools.chain.from_iterable(p.rglob("*.meta") for p in places if p.is_dir()):
            if meta.with_suffix("").suffix.lower() in SKIP:
                continue
            try:
                with open(meta, encoding="utf-8", errors="replace") as f:
                    found = GUID.search(f.read(300))
            except OSError:
                continue
            if found:
                yield found[1], meta.with_suffix("")

    def relative(self, path):
        """Путь внутри нашего проекта: Assets/… -> …, пакеты — в Packages/<имя>/…"""
        path = Path(path)
        try:
            return path.relative_to(self.assets)
        except ValueError:
            pass
        for base in (self.root / "Library" / "PackageCache", self.root / "Packages"):
            try:
                inside = path.relative_to(base)
                return Path("Packages", inside.parts[0].split("@")[0], *inside.parts[1:])
            except ValueError:
                continue
        return Path("Other", path.name)


class Bringer:
    """Копирует нужные сцене файлы в наш проект, каждый один раз. Ответ — путь внутри проекта, как его пишут в сцене."""

    def __init__(self, files, project, convert=None):
        self.files = files
        self.project = Path(project)
        self.convert = convert
        self.done = {}

    def bring_file(self, source):
        """Файл по пути, а не по номеру: таблицы языков ищутся по содержимому."""
        where = self.files.relative(source)
        target = self.project / where
        if not target.exists() or target.stat().st_size != Path(source).stat().st_size:
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(source, target)
        return where.as_posix()

    def bring_tables(self):
        """Её таблицы языков: CSV, у которых первый столбец «key» (LOCALIZATION.md). Только из Assets: в пакетах — те же копии."""
        found = []
        for table in sorted(self.files.assets.rglob("*.csv")):
            try:
                with open(table, encoding="utf-8-sig", errors="replace") as f:
                    head = f.readline()
            except OSError:
                continue
            if head.split(",")[0].strip().strip('"').lower() == "key":
                found.append(self.bring_file(table))
        return found

    def bring(self, guid):
        if guid in self.done:
            return self.done[guid]
        source = self.files.find(guid)
        result = ""
        if source is not None and source.is_file():
            where = self.files.relative(source)
            target = self.project / where
            if not target.exists() or target.stat().st_size != source.stat().st_size:
                target.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(source, target)
            result = where.as_posix()
            if source.suffix.lower() in (".fbx", ".obj", ".blend") and self.convert:
                model = self.convert(target)
                result = model.relative_to(self.project).as_posix() if model else ""
                if model:
                    unity_lods.apply(model, unity_lods.from_fbx_meta(source))      # пороги LOD, как в её Unity
        self.done[guid] = result
        return result
