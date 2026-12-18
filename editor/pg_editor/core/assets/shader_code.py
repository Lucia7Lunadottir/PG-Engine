"""Шейдеры кодом: файлы *.pgsl. Движок переводит их сам (engine/src/PG.Core/Graphs/ShaderCode.cs);
редактору нужно только знать, какие поля такой шейдер отдаёт материалу (блок Properties) и какие настройки поверхности (Options)."""
from dataclasses import replace
from pathlib import Path
import re

from .. import schema

SUFFIX = ".pgsl"
IMAGES = ["png", "jpg", "jpeg", "bmp", "tga"]
OUTPUTS = ("Color", "Normal", "Metallic", "Roughness", "Emission", "Alpha")

STARTER = """// Шейдер кодом. Справка — docs/SHADERS.md, раздел «Шейдер кодом».
// Поля из Properties видны в материале: один шейдер — много материалов.

Properties
{
    Color Tint = #ffffff;
    Float Speed = 0.2;
    Texture Main;
}

Options
{
    Style = Lit;            // Lit, Toon, Skin, Cloth, Hair, Eye, Unlit
    Blend = Opaque;         // Opaque или Transparent
}

Surface
{
    float2 uv = UV + float2(Time * Speed, 0);
    Color = Main.Sample(uv).rgb * Tint;
    Roughness = 0.6;
}
"""


def _uncommented(text):
    return re.sub(r"//[^\n]*|/\*.*?\*/", "", text, flags=re.S)


def block(text, name):
    """Текст внутри «name { … }» верхнего уровня; None — блока нет."""
    clean = _uncommented(text)
    found = re.search(rf"(?<![\w.]){name}\s*\{{", clean)
    if not found:
        return None
    depth = 0
    start = found.end() - 1
    for index in range(start, len(clean)):
        depth += {"{": 1, "}": -1}.get(clean[index], 0)
        if depth == 0:
            return clean[start + 1:index]
    return None


def properties(text):
    """Поля материала из Properties: Float → число, Color → цвет, Texture и Normal → картинка."""
    fields = {}
    for line in (block(text, "Properties") or "").replace("\n", ";").split(";"):
        match = re.fullmatch(r"\s*(Float|Color|Texture|Normal)\s+([A-Za-z_]\w*)\s*(?:=\s*(.+?))?\s*", line)
        if not match or match.group(2) in fields:
            continue
        kind = match.group(1)
        name = match.group(2)
        value = (match.group(3) or "").strip().strip('"')
        if kind == "Float":
            try:
                number = float(value.rstrip("f") or 0)
            except ValueError:
                number = 0.0
            fields[name] = schema.Field(name, "float", number)
        elif kind == "Color":
            fields[name] = schema.Field(name, "color", value if re.fullmatch(r"#[0-9a-fA-F]{6}", value) else "#ffffff")
        else:
            fields[name] = schema.Field(name, "file", value, options=IMAGES)
    return tuple(fields.values())


def options(text):
    """Options { Style = Toon; } → {"Style": "Toon"}."""
    result = {}
    for match in re.finditer(r"([A-Za-z_]\w*)\s*=\s*([^;\n]+)", block(text, "Options") or ""):
        value = match.group(2).strip().strip('"')
        try:
            result[match.group(1)] = float(value)
        except ValueError:
            result[match.group(1)] = value
    return result


def surface(text):
    """Настройки поверхности, как у графа: значения из Options; то, что задаёт код, — заперто."""
    given = options(text)
    code = block(text, "Surface") or ""
    made = {name for name in OUTPUTS if re.search(rf"(?<![\w.]){name}\s*[-+*/]?=(?!=)", code)}
    return tuple(replace(field, default=given.get(field.name, field.default), locked=field.name in made) for field in schema.GRAPHS["shader"]["Surface"].fields)


def learn(project, key):
    """Прочитать файл и запомнить его поля, чтобы материал их показал. Файл правят в другой программе — читать каждый раз."""
    try:
        text = (Path(project) / key).read_text(encoding="utf-8")
    except (OSError, UnicodeDecodeError):
        return
    schema.SHADERS[key], schema.SURFACES[key] = properties(text), surface(text)


def new(folder, name="Shader"):
    """Новый файл с заготовкой; None — не удалось."""
    path = Path(folder) / f"{name}{SUFFIX}"
    number = 1
    while path.exists():
        number += 1
        path = Path(folder) / f"{name}{number}{SUFFIX}"
    try:
        path.write_text(STARTER, encoding="utf-8")
    except OSError:
        return None
    return path
