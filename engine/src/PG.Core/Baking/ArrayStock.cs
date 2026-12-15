namespace PG.Core.Baking;

/// <summary>
/// Запас больших массивов, которые заводят снова и снова одной и той же длины: строки света для видеокарты пишутся заново
/// на каждый сдвиг слоя за камерой (примерно каждый метр пути), и без запаса это мегабайты мусора на каждый пересчёт — кадр
/// ждёт сборщика (её 15.12: «оптимизация лучше пока не стала»). Взяли (<see cref="Take"/>) — отработали — вернули (<see cref="Give"/>).
/// Из любого потока.
/// </summary>
public sealed class ArrayStock<T>(int most)
{
    private readonly List<T[]> spare = [];

    /// <summary>Чистый массив ровно такой длины: из запаса или новый.</summary>
    public T[] Take(int length)
    {
        T[]? found = null;
        lock (spare)
        {
            int at = spare.FindIndex(a => a.Length == length);
            if (at >= 0)
            {
                found = spare[at];
                spare.RemoveAt(at);
            }
        }
        if (found is null) return new T[length];
        Array.Clear(found);
        return found;
    }

    /// <summary>Вернуть массив в запас: читать его больше нельзя. Запас полон — уходит самый старый (размеры могли смениться).</summary>
    public void Give(T[] array)
    {
        lock (spare)
        {
            if (spare.Count >= most) spare.RemoveAt(0);
            spare.Add(array);
        }
    }
}
