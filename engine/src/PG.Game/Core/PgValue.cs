using System.Globalization;
using System.Numerics;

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

    // --- перевод между типами: провод «Логики» сам переводит число в текст и т.п. (её 12.12: «конвертации нет вообще») ---

    /// <summary>Число текстом: до digits знаков после запятой, лишние нули не пишутся (1,5 — не 1,500).</summary>
    public static string Text(float value, float digits = 3) =>
        value.ToString("0." + new string('#', Math.Clamp((int)digits, 0, 9)), CultureInfo.CurrentCulture);

    public static string Text(bool value) => value ? "true" : "false";

    public static string Text(Vector3 value, float digits = 3) => $"({Text(value.X, digits)}; {Text(value.Y, digits)}; {Text(value.Z, digits)})";

    /// <summary>Объект текстом — его имя; нет объекта — пусто.</summary>
    public static string Text(ObjectLink value) => value.Exists ? value.Name : "";

    public static string Text(Color value) => value.ToHex();

    public static string Text(string? value) => value ?? "";

    /// <summary>Что угодно текстом (узел ToText): числа — с digits знаками.</summary>
    public static string Text(object? value, float digits) => value switch
    {
        float f => Text(f, digits),
        int n => Text(n, digits),
        Vector3 v => Text(v, digits),
        bool b => Text(b),
        ObjectLink o => Text(o),
        Color c => Text(c),
        null => "",
        _ => value.ToString() ?? "",
    };

    /// <summary>Текст числом: «1,5» и «1.5» — оба 1,5; не число — 0, а не ошибка.</summary>
    public static float Number(string? text) =>
        float.TryParse((text ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float n) ? n : 0;

    /// <summary>Текст галочкой: «true», «да», «yes», «1», «on» — правда; остальное — нет.</summary>
    public static bool Truth(string? text) => (text ?? "").Trim().ToLowerInvariant() is "true" or "да" or "yes" or "1" or "on";
}
