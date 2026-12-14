using Stride.Graphics;

namespace PG.EditorHost;

/// <summary>Снимок окна собранной игры для проверок: переменная PG_SHOT — куда. Сырые точки, в имени файла — размер и формат.</summary>
public static class WindowShot
{
    private const int At = 150;         // на каком кадре: к этому времени всё загружено
    private static int shown;

    public static void Take(CommandList commands, Texture picture)
    {
        if (++shown != At || Environment.GetEnvironmentVariable("PG_SHOT") is not { Length: > 0 } file)
            return;
        using var copy = picture.ToStaging();
        commands.Copy(picture, copy);
        File.WriteAllBytes($"{file}.{picture.Width}x{picture.Height}.{picture.Format}", copy.GetData<byte>(commands));
        commands.ResourceBarrierTransition(picture, BarrierLayout.RenderTarget);
    }
}
