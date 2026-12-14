using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace PG.EditorHost;

/// <summary>
/// Несколько графических бэкендов в одной игре, как список Graphics APIs (её слова 10.12: «не одна сборка, а несколько бекендов
/// под лучший результат»). У Stride под каждый API свои пять сборок (Games, Graphics, Input, Video, VirtualReality): сборка игры
/// кладёт их в graphics/&lt;API&gt;/, порядок — в graphics/order.txt. До первой строки программы выбирается первый API из порядка,
/// который на этой машине ещё не падал; не создалось устройство — игра запоминает это и перезапускается со следующим.
/// У редактора папки graphics нет: всё как раньше.
/// </summary>
public static class GraphicsChoice
{
    private static string? folder;

    /// <summary>Каким API идёт игра: Vulkan, Direct3D11, Direct3D12; null — папки graphics нет (редактор, сборка на один API).</summary>
    public static string? Api { get; private set; }

    private static string Root => Path.Combine(AppContext.BaseDirectory, "graphics");

    /// <summary>Здесь помнится, какой API на этой машине не завёлся.</summary>
    private static string Failed => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "pg-engine", "graphics-failed", Hash() + ".txt");

    [ModuleInitializer]
    internal static void Choose()
    {
        if (!Directory.Exists(Root)) return;
        var order = File.Exists(Path.Combine(Root, "order.txt")) ? File.ReadAllLines(Path.Combine(Root, "order.txt")).Select(l => l.Trim()).Where(l => l.Length > 0).ToList() : [];
        var bad = File.Exists(Failed) ? File.ReadAllLines(Failed).ToHashSet() : [];
        var wanted = Environment.GetEnvironmentVariable("PG_GRAPHICS");
        Api = new[] { wanted }.Concat(order).FirstOrDefault(a => !string.IsNullOrEmpty(a) && !bad.Contains(a!) && Directory.Exists(Path.Combine(Root, a!)))
            ?? order.FirstOrDefault(a => Directory.Exists(Path.Combine(Root, a)));
        if (Api is null) return;
        folder = Path.Combine(Root, Api);
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            Path.Combine(folder, name.Name + ".dll") is var file && File.Exists(file) ? context.LoadFromAssemblyPath(file) : null;
        AssemblyLoadContext.Default.ResolvingUnmanagedDll += (_, name) =>         // свои библиотеки C у API (если есть)
            Directory.EnumerateFiles(folder, Path.GetFileNameWithoutExtension(name) + "*").FirstOrDefault() is { } file
                ? System.Runtime.InteropServices.NativeLibrary.Load(file) : IntPtr.Zero;
    }

    /// <summary>
    /// Устройство не создалось или игра упала до первого кадра: запомнить, что этот API здесь не работает, и запустить игру заново — она возьмёт следующий.
    /// Ждёт её и отдаёт её код выхода (окно «Сборка» ждёт именно эту копию); null — пробовать больше нечего.
    /// </summary>
    public static int? TryNext(Exception why)
    {
        if (Api is null) return null;
        Console.Error.WriteLine($"graphics {Api}: {why.Message}");
        Directory.CreateDirectory(Path.GetDirectoryName(Failed)!);
        File.AppendAllLines(Failed, [Api]);
        var order = File.ReadAllLines(Path.Combine(Root, "order.txt"));
        var bad = File.ReadAllLines(Failed).ToHashSet();
        if (order.All(a => bad.Contains(a.Trim())))
        {
            File.Delete(Failed);            // не завёлся ни один: дело не в API — в следующий раз всё сначала
            return null;
        }
        var self = Process.GetCurrentProcess().MainModule?.FileName;
        if (self is null) return null;
        var start = new ProcessStartInfo(self) { UseShellExecute = false };
        foreach (var arg in Environment.GetCommandLineArgs().Skip(1)) start.ArgumentList.Add(arg);
        if (Path.GetFileNameWithoutExtension(self) == "dotnet")
            start.ArgumentList.Insert(0, Environment.GetCommandLineArgs()[0]);
        using var next = Process.Start(start);
        if (next is null) return null;
        next.WaitForExit();
        return next.ExitCode;
    }

    /// <summary>Отпечаток этой сборки: у разных игр свои записи о неудачах, а пересобрали игру — прежние неудачи забыты.</summary>
    private static string Hash() => Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(
        $"{AppContext.BaseDirectory} {File.GetLastWriteTimeUtc(typeof(GraphicsChoice).Assembly.Location).Ticks}")))[..12];
}
