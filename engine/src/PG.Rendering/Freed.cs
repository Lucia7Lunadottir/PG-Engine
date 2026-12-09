using System.Diagnostics.CodeAnalysis;
using Stride.Graphics;

namespace PG.Rendering;

/// <summary>
/// Память видеокарты надо возвращать самим: Stride помнит каждый буфер и картинку, поэтому сборщик мусора их не уберёт никогда.
/// Звать можно сразу: если видеокарта ещё рисует из этой памяти, Stride дождётся конца кадра.
/// </summary>
public static class Freed
{
    /// <summary>Вернуть память и поставить на это место новое.</summary>
    public static void Swap<T>([NotNullIfNotNull(nameof(fresh))] ref T? now, T? fresh) where T : class, IDisposable
    {
        if (ReferenceEquals(now, fresh)) return;
        now?.Dispose();
        now = fresh;
    }

    private static readonly CompiledCommandList[] one = new CompiledCommandList[1];

    /// <summary>
    /// В конце кадра: по-настоящему вернуть освобождённое. Stride 4.4.3 под Vulkan делает это только в ExecuteCommandLists, а сам зовёт его,
    /// лишь когда рисует в несколько потоков. Без этого каждое изменение размера вкладки навсегда занимало 20 МБ, пока память не кончалась.
    /// </summary>
    public static void Collect(GraphicsDevice device, CommandList commands)
    {
        one[0] = commands.Close();
        device.ExecuteCommandLists(1, one);
        commands.Reset();
    }
}
