using System.Numerics;

namespace PG.Logic;

/// <summary>Узлы раздела Math «Логики». Каждый узел — в своём файле; класс один на раздел (partial).</summary>
public static partial class MathNodes
{
    /// <summary>Сумма. Числа складываются, векторы — по осям, строки — склеиваются.</summary>
    [LogicNode("Math")] public static float Add(float a, float b) => a + b;

    /// <summary>Сумма векторов: по каждой оси.</summary>
    [LogicNode("Math")] public static Vector3 Add(Vector3 a, Vector3 b) => a + b;

    /// <summary>Строки — одна за другой.</summary>
    [LogicNode("Math")] public static string Add(string a, string b) => a + b;

    /// <summary>Строка и что угодно: «осталось » + 5 → «осталось 5», как оператор + в C#.</summary>
    [LogicNode("Math")] public static string Add(string a, object? b) => a + b;

    /// <summary>Что угодно и строка: 5 + « жизней» → «5 жизней».</summary>
    [LogicNode("Math")] public static string Add(object? a, string b) => a + b;
}
