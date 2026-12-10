"""Файлы, без которых заготовка из «Создать» не работает: «Вода» — шейдер Water.pgsl и материал к нему.

Берутся из editor/pg_editor/data/<папка> и кладутся в проект в папку с тем же именем с большой буквы (data/water → Water/).
Уже лежащие файлы не трогаются: если она поправила свой Water.pgsl, вторая вода возьмёт её вариант."""
from pathlib import Path
import shutil

DATA = Path(__file__).resolve().parent.parent / "data"


def ensure(project, folder):
    """Положить недостающие файлы; вернуть список новых (пустой — всё уже было)."""
    if not project or not folder:
        return []
    source, target = DATA / folder, Path(project) / folder.capitalize()
    made = []
    for file in sorted(source.iterdir()):
        if file.is_file() and not (target / file.name).exists():
            target.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(file, target / file.name)
            made.append(target / file.name)
    return made
