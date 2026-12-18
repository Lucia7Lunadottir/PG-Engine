using PG.Navigation;
using PG.Navigation.Flat;
using PG.Rendering;

namespace PG.EditorHost;

/// <summary>Навигация идущей игры. Карта строится, когда появился первый агент, и обновляется, если сцену перестроили.</summary>
public sealed class PlayNav : IDisposable
{
    private const float Quiet = .4f;

    private readonly Navigator navigator;
    private readonly Navigator2D flat;
    private readonly SceneView view;
    private float wait;
    private bool wanted, built, flatWanted = true;

    public PlayNav(World world, SceneView view, string? folder = null)
    {
        this.view = view;
        world.Navigation2D = flat = new Navigator2D(world);
        if (NavBaking.Baked(view, folder) is { } baked)
        {
            navigator = new Navigator(world);
            world.Navigation = navigator;
            navigator.Use(baked);           // запечённая: строить при запуске не нужно; перестроится, только если в игре что-то поменяется
            built = true;
            return;
        }
        world.Navigation = navigator = new Navigator(world);
        wanted = true;
    }

    /// <summary>Земля, какой она стала в игре.</summary>
    public Func<string, float[]?>? Dug { get; set; }

    /// <summary>Что-то неподвижное появилось или исчезло.</summary>
    public void Changed() => (wanted, flatWanted, wait) = (true, true, Quiet);

    public void Step(float delta)
    {
        wait -= delta;
        // без агентов и без компонента NavMesh считать незачем
        if (wanted && wait <= 0 && (built || navigator.HasAgents || view.Records.With(NavScene.Settings).Count > 0))
        {
            (wanted, built) = (false, true);
            navigator.Build(NavScene.Collect(view, Dug), NavScene.SettingsOf(view.Records));
        }
        navigator.Step(delta);
        if (flatWanted && wait <= 0 && flat.HasAgents)          // 2D: сетка нужна, только когда есть NavAgent2D
        {
            flatWanted = false;
            var (shapes, low, high) = FlatNavScene.Collect(view);
            flat.Build(shapes, low, high);
        }
        flat.Step(delta);
    }

    public void Dispose()
    {
        navigator.Dispose();
        flat.Dispose();
    }
}
