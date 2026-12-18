using System.Numerics;

namespace PG.Components;

/// <summary>
/// Reflection Probe: коробка комнаты или улицы. Пока камера в ней, движок снимает окружение из её середины, и всё гладкое
/// вокруг отражает то, чего нет на экране (стены за спиной, потолок). Работает, когда у Post Processing включены Reflections.
/// </summary>
[AddComponentMenu("render")]
public struct ReflectionProbe
{
    /// <summary>Коробка, в метрах: камера внутри — снимок берётся отсюда.</summary>
    [Default(10f, 5f, 10f)]
    public Vector3 Size;
}
