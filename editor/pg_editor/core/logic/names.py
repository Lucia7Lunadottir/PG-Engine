"""Имя компонента C# из имени файла графа — то же, что даёт сборщик на C# (engine/src/PG.LogicGraph/Names.cs)."""
import re


def name_of(text):
    """Имя файла → имя компонента C#: буквы, цифры, _; не с цифры («3d» → «Logic3d»)."""
    clean = re.sub(r"\W", "", text) or "Logic"
    return clean if not clean[0].isdigit() else f"Logic{clean}"
