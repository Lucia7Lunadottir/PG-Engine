using System.Runtime.InteropServices;
using Stride.Core.Threading;

namespace PG.EditorHost;

/// <summary>
/// Игра для Windows под Wine и Proton (Steam Deck). Stride раздаёт работу ядрам и ждёт их пустым циклом (Dispatcher.ForBatched).
/// Рабочему ядру понадобилась уборка мусора — .NET должен остановить все потоки, но пустой цикл под Wine остановить не может:
/// уборка ждёт главный поток, он — рабочее ядро. Игра висла через секунды или при смене сцены (её 11.12); на Linux и на Windows
/// такого нет. Поэтому под Wine Stride работает в один поток. Проверка: engine/wine-check.sh.
/// </summary>
public static class Wine
{
    public static bool Running { get; } = OperatingSystem.IsWindows() && NativeLibrary.TryLoad("ntdll.dll", out var system) && NativeLibrary.TryGetExport(system, "wine_get_version", out _);

    /// <summary>До первого кадра.</summary>
    public static void Adapt()
    {
        if (Running) Dispatcher.MaxDegreeOfParallelism = 1;
    }
}
