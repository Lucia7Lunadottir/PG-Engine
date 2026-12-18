using PG.UIElements;

namespace PG.Editor.Sprites;

/// <summary>
/// Картинка «Редактора спрайтов», вписанная в квадрат, и рамки вырезанных спрайтов поверх неё. Щёлкнула рамку — спрайт
/// выделен (Picked). Рамки — кнопки с абсолютным местом: картинка в пикселях × масштаб вписывания.
/// </summary>
public sealed class SpriteStage : VisualElement
{
    public const float Side = 560;

    private readonly List<Button> frames = [];

    public event Action<string>? Picked;

    /// <summary>Рамки спрайтов по порядку.</summary>
    public IReadOnlyList<Button> Frames => frames;

    public SpriteStage() => AddToClassList("se-stage");

    public void Show(SpriteEditorState state, string chosen)
    {
        Clear();
        frames.Clear();
        if (state.Picture.Length == 0 || state.Width <= 0 || state.Height <= 0) return;
        float fit = Side / Math.Max(state.Width, state.Height);
        style.width = state.Width * fit;
        style.height = state.Height * fit;
        var picture = new Image { source = state.Picture };
        picture.AddToClassList("se-picture");
        Add(picture);
        foreach (var sprite in state.Sprites) Add(Frame(sprite, fit, sprite.Name == chosen));
    }

    private Button Frame(SpriteSliceShown sprite, float fit, bool chosen)
    {
        var frame = new Button(() => Picked?.Invoke(sprite.Name)) { tooltip = sprite.Name };
        frame.AddToClassList("se-frame");
        if (chosen) frame.AddToClassList("se-chosen");
        frame.style.position = Position.Absolute;
        frame.style.left = sprite.Position.X * fit;
        frame.style.top = sprite.Position.Y * fit;
        frame.style.width = Math.Max(2, sprite.Size.X * fit);
        frame.style.height = Math.Max(2, sprite.Size.Y * fit);
        frames.Add(frame);
        return frame;
    }
}
