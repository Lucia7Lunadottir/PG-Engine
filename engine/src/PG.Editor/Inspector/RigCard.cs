using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>Карточка Rig в новых «Свойствах»: над полями — какой скелет и какие цепочки костей движок нашёл сам (✓) или нет (✗).</summary>
public sealed class RigCard : ICustomCard
{
    public string Component => "Rig";

    public bool Replaces(string field) => false;

    public VisualElement Top(SceneObject target)
    {
        string text;
        try
        {
            text = ExtensionHost.Current.Bridge.Call("rig_summary", new() { ["id"] = target.Id }).GetString() ?? "";
        }
        catch (EditorException e)
        {
            text = e.Message;           // у объекта нет модели — так и сказать
        }
        var hint = new Label(text);
        hint.AddToClassList("pg-hint");
        return hint;
    }
}
