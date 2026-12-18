"""Вычисления на видеокарте: файлы *.pgcompute. Движок переводит их сам (engine/src/PG.Core/Graphs/ComputeCode.cs);
редактору нужно только создать файл с заготовкой."""
from pathlib import Path

from ..free_name import free_path

SUFFIX = ".pgcompute"

STARTER = """// Вычисление на видеокарте. Справка — docs/SHADERS.md, раздел «Вычисление на видеокарте».
// Код игры: new ComputeShader(Файл), SetBuffer, SetFloat, Dispatch(сколько раз).

Properties
{
    Buffer Points;          // массив float4: читать и писать
    Float Speed = 1;
}

Options
{
    Group = 64;             // потоков в группе
}

Kernel
{
    float4 place = Points[Id.x];      // point — занятое слово шейдеров, так назвать нельзя
    place.y += Speed * DeltaTime;
    Points[Id.x] = place;
}
"""


def new(folder, name="Compute"):
    """Новый файл с заготовкой; None — не удалось."""
    path = free_path(Path(folder), name, SUFFIX)
    try:
        path.write_text(STARTER, encoding="utf-8")
    except OSError:
        return None
    return path
