using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// Шарик материала в новых «Свойствах», как в старых и в «Проекте» (её 11.12: «новые свойства не показывают превью у
/// материалов в MeshRenderer»). Рисует его редактор (команда material_picture, editor/pg_editor/app/remote_pictures.py)
/// с теми значениями, что сейчас в документе: поправила цвет в карточке — шарик тут же другой.
/// file — какой материал показать сейчас (путь .pgmat от папки проекта); пусто — шарика нет.
/// </summary>
public sealed class MaterialBall : Image
{
    private readonly Func<string> file;
    private string shown = "";

    public MaterialBall(Func<string> file, bool large = false)
    {
        this.file = file;
        AddToClassList(large ? "pg-material-ball-large" : "pg-material-ball");
        Refresh();
        Bindings.Watch(this, Refresh);
    }

    private void Refresh()
    {
        var key = file();
        style.display = key.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        if (key.Length == 0) return;
        string picture;
        try
        {
            picture = ExtensionHost.Current.Bridge.Call("material_picture", new() { ["key"] = key }).GetString() ?? "";
        }
        catch (EditorException)
        {
            picture = "";                               // файла нет или испорчен: без шарика, поле рядом скажет само
        }
        if (picture == shown) return;                   // те же значения — та же картинка, не трогаем
        shown = picture;
        source = picture;
        style.display = picture.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
    }
}
