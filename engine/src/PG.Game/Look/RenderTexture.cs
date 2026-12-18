using PG.Core.Meshes;

namespace PG;

/// <summary>
/// Камера в картинку, как RenderTexture в Unity: экран охранника, мини-карта, портрет героя в меню, зеркало-портал.
/// <code>
/// var screen = new RenderTexture(512, 256) { Camera = SecurityCamera };   // public ObjectLink SecurityCamera;
/// Monitor.MeshRenderer.SetTexture(screen);
/// </code>
/// Камера смотрит с места объекта Camera туда, куда он повёрнут (transform.Forward), как обычная камера. Каждая включённая — ещё одна отрисовка сцены
/// за кадр: держи картинку маленькой, а ненужную выключай (<c>Enabled = false</c>). Одновременно рисуют до 4.
/// </summary>
public sealed class RenderTexture : GameTexture
{
    private readonly RuntimeCameraPicture shown;

    public RenderTexture(int width, int height) : base(width, height)
    {
        shown = new RuntimeCameraPicture(width, height);
        Key = RuntimeTextures.Add(shown);
    }

    /// <summary>С места какого объекта смотреть.</summary>
    public ObjectLink Camera
    {
        get => field;
        set
        {
            field = value;
            shown.Camera = value.Id;
        }
    }

    /// <summary>Угол обзора по вертикали, в градусах.</summary>
    public float FieldOfView
    {
        get => shown.FieldOfView;
        set => shown.FieldOfView = Math.Clamp(value, 1, 179);
    }

    /// <summary>Ближе этого не видно, метры.</summary>
    public float Near
    {
        get => shown.Near;
        set => shown.Near = Math.Max(value, .001f);
    }

    /// <summary>Дальше этого не видно, метры.</summary>
    public float Far
    {
        get => shown.Far;
        set => shown.Far = Math.Max(value, shown.Near + .01f);
    }

    /// <summary>Выключенная не рисует и ничего не стоит; на объекте остаётся последний снимок.</summary>
    public bool Enabled
    {
        get => shown.Enabled;
        set => shown.Enabled = value;
    }
}
