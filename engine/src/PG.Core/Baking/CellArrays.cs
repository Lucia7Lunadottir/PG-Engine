namespace PG.Core.Baking;

/// <summary>
/// Запас массивов для цветных кубиков (<see cref="ColorCells"/>). Камера летит — кубики раскладывают заново каждые полсекунды,
/// по два массива до 4 МБ на слой: без запаса это десятки мегабайт мусора в секунду, и кадр ждёт сборщика (её профайлер 16.12).
/// Размер слоя в полёте не меняется, поэтому массив ищем точно такой же длины.
/// </summary>
internal static class CellArrays
{
    private const int Most = 12;                    // три слоя по два массива — и столько же на раскладку, которая сейчас строится

    private static readonly List<uint[]> Spare = [];

    /// <summary>Чистый массив ровно такой длины: из запаса или новый.</summary>
    public static uint[] Take(int length)
    {
        uint[]? found = null;
        lock (Spare)
        {
            int at = Spare.FindIndex(a => a.Length == length);
            if (at >= 0)
            {
                found = Spare[at];
                Spare.RemoveAt(at);
            }
        }
        if (found is null) return new uint[length];
        Array.Clear(found);
        return found;
    }

    /// <summary>Вернуть массив в запас. Запас полон — уходит самый старый: размеры слоёв могли смениться.</summary>
    public static void Give(uint[] array)
    {
        lock (Spare)
        {
            if (Spare.Count >= Most) Spare.RemoveAt(0);
            Spare.Add(array);
        }
    }
}
