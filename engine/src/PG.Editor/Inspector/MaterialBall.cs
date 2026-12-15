using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// Шарик материала в новых «Свойствах», как в старых и в «Проекте» (её 11.12: «новые свойства не показывают превью у
/// материалов в MeshRenderer»). Рисует его редактор (команда material_picture, editor/pg_editor/app/remote_pictures.py)
/// с теми значениями, что сейчас в документе: поправила цвет в карточке — шарик тут же другой.
/// file — какой материал показать сейчас (путь .pgmat от папки проекта); пусто — шарика нет.
/// Размер шарика — его style.width и style.height: маленький в строке поля, большой в карточке материала. Без своего размера
/// «Свойства» показали бы картинку как превью текстуры, во всю ширину (её снимок 15.12: шарики по 256 точек в Mesh Renderer).
/// </summary>
public sealed class MaterialBall : Image
{
    /// <summary>Сторона шарика в точках: в строке поля и в карточке материала.</summary>
    public const float Small = 34, Large = 72;

    private readonly Func<string> file;
    private string shown = "";

    public MaterialBall(Func<string> file, bool large = false)
    {
        this.file = file;
        AddToClassList(large ? "pg-material-ball-large" : "pg-material-ball");
        float side = large ? Large : Small;
        style.width = side;
        style.height = side;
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
