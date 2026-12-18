using System.Collections.Concurrent;
using System.Numerics;

namespace PG.Core.Meshes;

/// <summary>
/// Точки линий LineRenderer, которые дал код игры (<c>Lines.Set</c> в PG.Game), — общее место для игры и рисования.
/// У каждого объекта свой список; он переиспользуется, поэтому линия, которую меняют каждый кадр, не плодит мусор.
/// </summary>
public static class RuntimeLines
{
    /// <summary>Точки одного объекта. Запись и чтение — под замком: код игры может звать из любого потока.</summary>
    public sealed class Points
    {
        private Vector3[] all = new Vector3[16];

        public int Count { get; private set; }

        /// <summary>Меняется с каждой записью: рисование знает, что пора обновить.</summary>
        public int Version { get; private set; }

        public void Write(ReadOnlySpan<Vector3> points)
        {
            lock (this)
            {
                if (points.Length > all.Length) all = new Vector3[Math.Max(points.Length, all.Length * 2)];
                points.CopyTo(all);
                Count = points.Length;
                Version++;
            }
        }

        /// <summary>Скопировать точки в into (растёт, если мало). Возвращает, сколько их.</summary>
        public int Read(ref Vector3[] into)
        {
            lock (this)
            {
                if (into.Length < Count) into = new Vector3[Math.Max(Count, into.Length * 2)];
                all.AsSpan(0, Count).CopyTo(into);
                return Count;
            }
        }
    }

    private static readonly ConcurrentDictionary<string, Points> lines = new();

    /// <summary>Точки объекта; нет — заводятся пустые.</summary>
    public static Points Of(string owner) => lines.GetOrAdd(owner, static _ => new Points());

    /// <summary>Игра остановилась: точки прошлого запуска не нужны.</summary>
    public static void Clear() => lines.Clear();
}
