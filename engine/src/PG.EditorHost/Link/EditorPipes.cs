using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace PG.EditorHost;

/// <summary>
/// stdin и stdout разговора с редактором. На Linux — обычная консоль. На Windows редактор (QProcess) создаёт трубы
/// в асинхронном режиме, а Console.In читает их как консоль и падает («операция ввода-вывода ещё идёт»), — поэтому
/// там они открываются как файлы: FileStream сам узнаёт режим трубы. Кодировка — UTF-8, а не кодовая страница консоли.
/// </summary>
public static class EditorPipes
{
    private const int StandardInput = -10;
    private const int StandardOutput = -11;

    public static TextReader Input()
    {
        if (!OperatingSystem.IsWindows())
            return Console.In;
        var stream = new FileStream(Handle(StandardInput), FileAccess.Read, 1);
        return TextReader.Synchronized(new StreamReader(stream, new UTF8Encoding(false)));
    }

    public static TextWriter Output()
    {
        if (!OperatingSystem.IsWindows())
            return Console.Out;
        var stream = new FileStream(Handle(StandardOutput), FileAccess.Write, 1);
        return TextWriter.Synchronized(new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true });
    }

    private static SafeFileHandle Handle(int which) => new(GetStdHandle(which), ownsHandle: false);

    [DllImport("kernel32.dll")]
    private static extern nint GetStdHandle(int which);
}
