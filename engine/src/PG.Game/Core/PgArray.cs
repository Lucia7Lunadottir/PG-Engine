namespace PG;

/// <summary>
/// Массивы для узлов «Логики» (и для кода): номер за краем не роняет игру, добавить и убрать — новый массив.
/// Как List в Unity, только массив: в «Свойствах» это список, а в кадре без лишнего мусора, пока его не меняют.
/// </summary>
public static class PgArray
{
    /// <summary>Элемент по номеру; номер за краем — пустое значение (default), а не ошибка.</summary>
    public static T At<T>(T[]? array, float index)
    {
        int n = (int)index;
        return array is not null && n >= 0 && n < array.Length ? array[n] : default!;
    }

    /// <summary>Тот же массив и value в конце.</summary>
    public static T[] With<T>(T[]? array, T value) => [.. array ?? [], value];

    /// <summary>Без первого такого же элемента.</summary>
    public static T[] Without<T>(T[]? array, T value) => array is null ? [] : WithoutAt(array, Array.IndexOf(array, value));

    /// <summary>Без элемента с этим номером; номер за краем — массив как был.</summary>
    public static T[] WithoutAt<T>(T[]? array, float index)
    {
        int n = (int)index;
        if (array is null) return [];
        if (n < 0 || n >= array.Length) return array;
        return [.. array[..n], .. array[(n + 1)..]];
    }

    /// <summary>Объекты с меткой (как FindGameObjectsWithTag).</summary>
    public static ObjectLink[] Tagged(string tag) => World.Current?.Tagged(tag) is { } found ? [.. found] : [];

    /// <summary>Объекты с таким именем.</summary>
    public static ObjectLink[] Named(string name) => World.Current?.Named(name) is { } found ? [.. found] : [];
}
