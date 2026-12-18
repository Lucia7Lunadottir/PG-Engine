using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// Превью картинки под её настройками (её 14.12: «у текстур нет превью»), как окно Preview в Unity:
/// сама картинка, вписанная в 256 × 256, и строка «1024 × 512 · 340 KB · alpha · → 256 × 128» (как в игре при MaxSize).
/// </summary>
public sealed class TexturePreview : VisualElement
{
    private const float Side = 256;

    public TexturePreview(string id)
    {
        style.flexDirection = FlexDirection.Column;
        style.alignItems = Align.Center;
        AddToClassList("pg-texture-preview");
        System.Text.Json.JsonElement found;
        try
        {
            found = ExtensionHost.Current.Bridge.Call("texture_info", new() { ["id"] = id });
        }
        catch (EditorException e)
        {
            Add(new HelpBox(e.Message, HelpBoxMessageType.Warning));
            return;
        }
        float width = found.GetProperty("width").GetSingle();
        float height = found.GetProperty("height").GetSingle();
        float fit = Side / Math.Max(1, Math.Max(width, height));
        var picture = new Image { source = id };
        picture.style.width = width * fit;
        picture.style.height = height * fit;
        picture.style.backgroundColor = "#7a7a7a";      // серый под прозрачными местами
        Add(picture);
        about.text = found.GetProperty("line").GetString() ?? "";
        about.AddToClassList("pg-hint");
        Add(about);
        var slice = new Button(() => ExtensionHost.Current.Bridge.Call("sprites_open", new() { ["picture"] = id })) { text = EditorWords.Of("sprites.open") };
        slice.AddToClassList("pg-texture-slice");
        Add(slice);
        Bindings.Watch(this, () => Retell(id));        // поменяли MaxSize — строка «→ 256 × 128» сразу другая
    }

    private readonly Label about = new();

    private void Retell(string id)
    {
        try
        {
            about.text = ExtensionHost.Current.Bridge.Call("texture_info", new() { ["id"] = id }).GetProperty("line").GetString() ?? "";
        }
        catch (EditorException)
        {
        }
    }
}
