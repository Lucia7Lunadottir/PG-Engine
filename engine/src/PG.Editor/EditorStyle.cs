using PG.Pages;

namespace PG.Editor;

/// <summary>Чем рисовать окна расширений: мерить текст (шрифты движка) и превращать рисование в то, что поймёт редактор.</summary>
public interface IExtensionPainter
{
    IUiMeasure Measure { get; }

    object Show(UiDraw draw);
}

/// <summary>
/// Вид окон расширений: как «Свойства» редактора. Цвета — переменные CSS; редактор присылает их из своей темы ("theme"),
/// поэтому окна меняются вместе с темой. Своё окно можно украсить USS/CSS-классами, как в Unity.
/// </summary>
public static class EditorStyle
{
    public const string Css = """
        body { --text: #ece4f5; --dim: #b8acc8; --field: #1c1525; --button: #3b2c54; --accent: #8b5cd6; --line: #ffffff24; --back: #241b30;
               color: var(--text); font-size: 13px; background: var(--back) }
        .pg-window { display: flex; flex-direction: column; gap: 6px; padding: 8px; height: 100%; overflow: auto }
        .unity-label { margin: 1px 0 }
        .unity-base-field { gap: 8px; min-height: 26px }
        .unity-base-field__label { color: var(--dim); min-width: 120px }
        .unity-button { background: var(--button); color: var(--text); border-radius: 6px; padding: 6px 12px; transition: all .1s }
        .unity-button:hover { background: var(--accent) }
        .unity-button:disabled { opacity: .45 }
        input, select { background: var(--field); color: var(--text); border: 1px solid var(--line); border-radius: 4px; padding: 4px 8px; flex-grow: 1; min-width: 40px }
        input:focus, select:focus { border-color: var(--accent) }
        input.pg-checkbox { flex-grow: 0; width: 18px; height: 18px; padding: 0 }
        .unity-help-box { background: var(--field); border: 1px solid var(--line); border-radius: 6px; padding: 8px; color: var(--dim) }
        .unity-foldout { display: flex; flex-direction: column }
        .unity-foldout__toggle { background: transparent; color: var(--text); padding: 4px 0; justify-content: flex-start; text-align: left; font-weight: bold }
        .pg-card { border-top: 1px solid var(--line); padding-top: 2px }
        .pg-later { color: var(--dim); font-style: italic }
        .unity-foldout__toggle:hover { background: transparent; color: var(--accent) }
        .unity-foldout__content { padding-left: 14px; display: flex; flex-direction: column; gap: 6px }
        progress { height: 18px; border-radius: 4px; background: var(--field) }
        """;
}
