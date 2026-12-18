"""
Сборка графов «Логики» в компонент C#. Сам сборщик — на C# (engine/src/PG.LogicGraph, её решение 14.12); здесь —
разговор с ним и запись собранного файла рядом со скриптами проекта.

Редактор держит один процесс движка в режиме «--logic» и шлёт ему строку JSON на граф: узлы и всё, что надо знать о
проекте (описания узлов, свои типы и интерфейсы, методы других графов, компоненты, ассеты). Ответ — строка с кодом C# и
тем, что не так в графе. Процесс запускается при первой сборке и живёт, пока живёт редактор: сохранение графа не ждёт
запуска .NET. Упал — при следующей сборке запускается заново.
"""
import json
import subprocess
import threading
from pathlib import Path

from ..core import asset_kinds, schema
from ..core.logic import files as logic_files, interfaces, ports, types
from ..core.logic.names import name_of
from .process import HOST
from .run_copy import running


class CompilerLink:
    """Один процесс сборщика на редактор (и на прогон тестов)."""

    def __init__(self, host=HOST):
        self.host = host
        self.process = None
        self.lock = threading.Lock()

    def ask(self, request):
        """Отправить запрос, дождаться ответа. Движок не собран или сборщик упал дважды — RuntimeError с понятным текстом."""
        with self.lock:
            for _attempt in range(2):
                try:
                    return self._ask(request)
                except (OSError, ValueError):
                    self.stop()
            raise RuntimeError("сборщик «Логики» не отвечает: пересобери движок (engine/build.sh)")

    def _ask(self, request):
        if self.process is None or self.process.poll() is not None:
            self.process = subprocess.Popen(["dotnet", str(running(self.host)), "--logic"], stdin=subprocess.PIPE,
                                            stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, text=True, encoding="utf-8")
        self.process.stdin.write(json.dumps(request, ensure_ascii=False) + "\n")
        self.process.stdin.flush()
        line = self.process.stdout.readline()
        if not line:
            raise ValueError("пустой ответ")
        answer = json.loads(line)
        if not isinstance(answer, dict) or not ({"code", "convert"} & set(answer)):
            raise ValueError("не тот ответ: движок собран до сборщика на C#")      # старый движок не знает --logic
        return answer

    def stop(self):
        if self.process is not None:
            self.process.kill()
            self.process.wait()
            self.process = None


LINK = CompilerLink()


def request_for(nodes, name, faces, source):
    """Всё, что сборщику надо знать: граф, описания его узлов, свои типы и интерфейсы, методы других графов, компоненты."""
    kinds = {node.get("type") for node in nodes.values()} | {"Variable"}
    return {"name": name, "nodes": nodes, "faces": faces or {}, "source": source,
            "specs": {kind: schema.LOGIC_SPECS[kind] for kind in kinds if kind in schema.LOGIC_SPECS},
            "types": types.known, "foreign": ports.foreign, "interfaces": interfaces.known,
            "components": sorted(schema.COMPONENTS), "assets": asset_kinds.KINDS}


def conversions():
    """Какие пары типов провод переводит сам — их знает сборщик: {(что пришло, что нужно)}."""
    return {tuple(pair) for pair in LINK.ask({"convert": True})["convert"]}


class LogicCompiler:
    """Граф → компонент C#. name — имя файла графа; faces — интерфейсы проекта (interfaces.all_in): имя → методы."""

    def __init__(self, nodes, name, faces=None):
        self.nodes = nodes
        self.file = name
        self.name = name_of(name)
        self.faces = faces
        self.problems = []

    def code(self, source=""):
        """Текст .cs; что не так в графе — в problems (код пишется всё равно)."""
        try:
            answer = LINK.ask(request_for(self.nodes, self.file, self.faces, source))
        except RuntimeError as error:
            self.problems = [str(error)]
            return ""
        self.problems = list(answer["problems"])
        return answer["code"]


def compile_to(project, key, nodes):
    """Собрать граф в C# рядом со скриптами. Возвращает (путь, что не так)."""
    interfaces.compile_all(project)
    types.compile_all(project)
    compiler = LogicCompiler(nodes, Path(key).stem, interfaces.all_in(project))
    ports.remember(compiler.name, nodes)
    path = logic_files.code_path(project, key)
    text = compiler.code(key)
    if twins := logic_files.namesakes(project, key):
        # два графа — один компонент: файл одного затирал бы файл другого (её 12.12: пустой InterfaceLogic в корне
        # стёр полный из Logic/, и Interact стал пустым). Ничего не пишем, пока у них одинаковые имена.
        return path, [*compiler.problems, f"то же имя у {', '.join(twins)}: компонент один, графов два — переименуй один, C# не записан"]
    path.parent.mkdir(parents=True, exist_ok=True)
    if text and (not path.exists() or path.read_text(encoding="utf-8") != text):
        path.write_text(text, encoding="utf-8")
    return path, compiler.problems
