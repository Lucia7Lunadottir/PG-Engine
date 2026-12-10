"""Материалы на диске: *.pgmat. Правятся через документ, поэтому работает Ctrl+Z; пишутся вместе со сценой."""
import json
from pathlib import Path

from . import data_files, model_import
from .. import schema
from ..document import write_file

SUFFIX = ".pgmat"


class MaterialFiles:
    def __init__(self):
        self.project = None

    def open_project(self, folder):
        self.project = Path(folder).resolve()

    def key(self, path):
        return Path(path).resolve().relative_to(self.project).as_posix()

    def create(self, path):
        write_file(path, schema.defaults(schema.MATERIAL))

    def open(self, doc, path):
        """Показать материал документу. Возвращает его имя. ValueError, если файл испорчен."""
        key = self.key(path)
        if key not in doc.data["materials"]:
            raw = json.loads(Path(path).read_text(encoding="utf-8"))
            if not isinstance(raw, dict):
                raise ValueError("bad material")
            doc.data["materials"][key] = schema.fill(raw, schema.MATERIAL)
        return key

    def open_model(self, doc, path):
        """Показать документу настройки модели. Возвращает её имя."""
        key = self.key(path)
        if key not in doc.data["models"]:
            doc.data["models"][key] = model_import.read_settings(path)
        return key

    def open_data(self, doc, path):
        """Показать документу файл данных. Возвращает его имя."""
        key = self.key(path)
        if key not in doc.data["data"]:
            doc.data["data"][key] = data_files.load(path)
        return key

    def save(self, doc):
        if self.project:
            for key, item in doc.data["data"].items():
                data_files.save(self.project / key, item)
            for key, values in doc.data["materials"].items():
                write_file(self.project / key, values)
            for key, values in doc.data["models"].items():
                model_import.write_settings(self.project / key, values)
