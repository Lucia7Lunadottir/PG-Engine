"""Строки, которые печатает движок. «[Warning] …» и «[Error] …» — в консоль редактора (Debug.LogWarning, Debug.LogError,
ошибки шейдеров кодом). Консоль слушает журнал «pg» (panels/console/panel.py)."""
import logging

log = logging.getLogger("pg")
WARNING, ERROR = "[Warning] ", "[Error] "       # так помечает строки engine/src/PG.Game/Core/Debug.cs
TRACE = "[Logic] "                              # что сработало в «Логике» (LogicTrace.cs): не в консоль, а подсветке
traced = []                                     # кто слушает: функция(граф, [узлы])
STOP = "[LogicStop] "                           # «Логика» дошла до точки остановки (LogicTrace.Stop): граф|узел|вход=значение;…|провод=значение;…
stopped = []                                    # кто слушает: функция(граф, узел, {вход: значение}, {провод: значение})


def to_console(line):
    """Строка игры: всё в консоль; предупреждения и ошибки — своим цветом; отметки «Логики» — подсветке узлов."""
    if line.startswith(STOP):
        graph, node, values, wires = (line[len(STOP):].split("|") + ["", "", "", ""])[:4]
        found, wired = ({k: v for k, _, v in (pair.partition("=") for pair in text.split(";") if "=" in pair)} for text in (values, wires))
        for listener in stopped:
            listener(graph, node, found, wired)
        return
    if line.startswith(TRACE):
        graph, _, nodes = line[len(TRACE):].rpartition("|")
        for listener in traced:
            listener(graph, nodes.split(","))
        return
    if not problem(line):
        log.info(line)


def problem(line):
    """Предупреждение или ошибку — в консоль; True, если строка была такой."""
    if line.startswith(WARNING):
        log.warning(line[len(WARNING):])
    elif line.startswith(ERROR):
        log.error(line[len(ERROR):])
    else:
        return False
    return True


def from_scene_engine(line):
    """Движок «Сцены»: в консоль только предупреждения и ошибки (их нужно видеть), остальное — в терминал."""
    if not problem(line):
        print(line)
