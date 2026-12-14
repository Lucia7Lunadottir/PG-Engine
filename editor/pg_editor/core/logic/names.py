"""Имена в собранном C#: компонент из имени файла, переменные и методы из номеров узлов."""
import re


def name_of(text):
    """Имя файла → имя компонента C#: буквы, цифры, _; не с цифры."""
    clean = re.sub(r"\W", "", text) or "Logic"
    return clean if not clean[0].isdigit() else f"Logic{clean}"


def safe(node):
    """Номер узла — в имя переменной C#."""
    return re.sub(r"\W", "_", str(node))


def later_name(node):
    """Метод, в который собирается то, что после Delay (движок зовёт его через CallLater)."""
    return "PgLater_" + re.sub(r"\W", "_", str(node))
