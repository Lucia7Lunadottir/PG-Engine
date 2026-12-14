using PG.Core;
using PG.Navigation;
using PG.Rendering;
using PG.Rendering.Assets;

namespace PG.EditorHost;

/// <summary>
/// Кнопка «Запечь» у NavMesh: построить карту проходимых мест и записать в файл. Игра берёт готовую, а не строит при запуске.
/// Отвечает редактору как запекание света: {type: "bake_nav", id, file} или {…, error}.
/// </summary>
public sealed class NavBaking(SceneView view, AssetLibrary assets, Messages messages)
{
    public const string Field = "Baked";
    private CancellationTokenSource? baking;

    public void Bake(ComponentReader request)
    {
        baking?.Cancel();
        var (id, file) = (request.Text("id", ""), request.Text("file", ""));
        if (assets.Folder is not { } folder || file.Length == 0) return;
        var (geometry, settings) = (NavScene.Collect(view), NavScene.SettingsOf(view.Records));
        var stop = (baking = new CancellationTokenSource()).Token;
        Task.Run(() =>
        {
            try
            {
                var map = NavMap.Build(geometry, settings, Jobs.Threads, stop) ?? throw new InvalidOperationException("ходить негде: нет неподвижного пола с Collider");
                map.Save(Path.Combine(folder, file));
                messages.Send(new { type = "bake_nav", id, file });
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                messages.Send(new { type = "bake_nav", id, error = e.Message });
            }
        }, stop);
    }

    /// <summary>Запечённая карта сцены; null — не запекали или файла нет.</summary>
    public static NavMap? Baked(SceneView view, string? folder)
    {
        if (folder is null || view.Records.First(NavScene.Settings) is not { } c || c.Text(Field, "") is not { Length: > 0 } file)
            return null;
        try
        {
            return NavMap.Load(Path.Combine(folder, file));
        }
        catch (Exception e) when (e is IOException or EndOfStreamException or ArgumentException)
        {
            Console.Error.WriteLine($"navigation: {file}: {e.Message}");
            return null;
        }
    }
}
