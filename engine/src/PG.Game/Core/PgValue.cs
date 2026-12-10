namespace PG;

/// <summary>
/// Значения для узлов «Логики» (и для кода): сравнить что угодно без мусора в кадре, взять из словаря без ошибки.
/// Свои типы «Логики» — перечисления и структуры — сравниваются так же, как числа.
/// </summary>
public static class PgValue
{
    /// <summary>Равны ли: числа, текст, объекты, перечисления, структуры (поле за полем).</summary>
    public static bool Same<T>(T a, T b) => EqualityComparer<T>.Default.Equals(a, b);

    /// <summary>Значение по ключу; нет ключа или словаря — пустое значение (default), а не ошибка.</summary>
    public static T Get<T>(Dictionary<string, T>? map, string key) =>
        map is not null && key is not null && map.TryGetValue(key, out var value) ? value : default!;

    /// <summary>Все ключи массивом (новый массив: звать, когда нужно, а не каждый кадр).</summary>
    public static string[] Keys<T>(Dictionary<string, T>? map) => map is null ? [] : [.. map.Keys];
}
