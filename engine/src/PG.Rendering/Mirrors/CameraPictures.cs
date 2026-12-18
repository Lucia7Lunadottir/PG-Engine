using PG.Core.Meshes;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering.Compositing;

namespace PG.Rendering.Mirrors;

/// <summary>
/// Камеры в картинку (RenderTexture кода игры). Проходы заведены заранее: Stride не любит, когда сборку кадра меняют на ходу.
/// Выключенный проход ничего не стоит. Картинка на каждую RenderTexture своя и живёт, пока жива RenderTexture.
/// </summary>
public sealed class CameraPictures
{
    public const int Most = 4;

    private readonly GraphicsDevice device;
    private readonly CameraPicturePass[] passes;
    private readonly Dictionary<string, Texture> pictures = [];
    private Animation.CameraCone[] cones = [];

    /// <summary>
    /// Что видят камеры в картинку: модели пачками отсекаются по взглядам, и без этого всё, чего не видит главная камера,
    /// в снимке пропало бы. null — ни одна камера не рисует.
    /// </summary>
    public Animation.CameraCone[]? Cones { get; private set; }

    public CameraPictures(GraphicsDevice device, Scene scene, GraphicsCompositor compositor, ForwardRenderer forward,
        Animation.Occlusion occlusion, Shadows.CalmShadows shadows, GizmoLayer gizmos, Materials materials)
    {
        this.device = device;
        passes = [.. Enumerable.Range(0, Most).Select(_ => new CameraPicturePass(device, scene, compositor, forward))];
        var late = new SideFeature();
        foreach (var pass in passes)
        {
            late.Passes.Add(pass);
            occlusion.Strangers.Add(pass.View);
            shadows.Borrowers.Add(pass.View);
            gizmos.Strangers.Add(pass.View);
            materials.Screen.Strangers.Add(pass.View);
        }
        foreach (var feature in compositor.RenderFeatures.OfType<Stride.Rendering.MeshRenderFeature>())
            feature.RenderFeatures.Add(late);
    }

    /// <summary>Картинка камеры по ключу; null — такой RenderTexture нет.</summary>
    public Texture? Picture(string key)
    {
        if (pictures.TryGetValue(key, out var known)) return known;
        if (RuntimeTextures.Camera(key) is not { } camera) return null;
        var picture = Texture.New2D(device, camera.Width, camera.Height, PixelFormat.R16G16B16A16_Float, TextureFlags.ShaderResource | TextureFlags.RenderTarget);
        pictures[key] = picture;
        return picture;
    }

    /// <summary>Перед кадром: раздать проходы включённым камерам. find — объект сцены по id.</summary>
    public void Update(Func<string, Entity?> find)
    {
        int used = 0;
        foreach (var (key, camera) in RuntimeTextures.Cameras)
        {
            if (used == Most) break;
            if (!camera.Enabled || find(camera.Camera) is not { } entity || Picture(key) is not { } picture) continue;
            entity.Transform.UpdateWorldMatrix();
            passes[used].Use(picture, entity.Transform.WorldMatrix, camera.FieldOfView, camera.Near, camera.Far);
            passes[used].Enabled = true;
            if (cones.Length <= used) Array.Resize(ref cones, used + 1);
            float aspect = (float)camera.Width / camera.Height;
            cones[used] = new Animation.CameraCone(passes[used].Camera.ViewMatrix, camera.FieldOfView, aspect, camera.Far);
            used++;
        }
        if (cones.Length > used) Array.Resize(ref cones, used);       // число камер меняется редко: новый массив только тогда
        Cones = used == 0 ? null : cones;
        for (int i = used; i < Most; i++)
            if (passes[i].Enabled) passes[i].Enabled = false;
        Forget();
    }

    /// <summary>RenderTexture выбросили — её картинка не нужна.</summary>
    private void Forget()
    {
        if (pictures.Count == 0) return;
        List<string>? gone = null;
        foreach (var key in pictures.Keys)
            if (RuntimeTextures.Camera(key) is null) (gone ??= []).Add(key);
        foreach (var key in gone ?? [])
        {
            pictures.Remove(key, out var old);
            old!.Dispose();
        }
    }
}
