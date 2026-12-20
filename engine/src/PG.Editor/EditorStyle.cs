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
/// поэтому окна меняются вместе с темой. Своё окно можно украсить USS/CSS-классами.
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
        input, select { min-height: 27px }               /* пустое поле не схлопывается в полоску */
        input.pg-checkbox { flex-grow: 0; width: 16px; height: 16px; min-width: 0; min-height: 0; padding: 0; border-radius: 3px }
        input.pg-checkbox:checked { background: var(--accent); border-color: var(--accent); color: var(--field) }      /* галочка — тёмная на цвете акцента */
        .unity-help-box { background: var(--field); border: 1px solid var(--line); border-radius: 6px; padding: 8px; color: var(--dim) }
        .unity-foldout { display: flex; flex-direction: column }
        .unity-foldout__toggle { background: transparent; color: var(--text); padding: 4px 0; justify-content: flex-start; text-align: left; font-weight: bold }
        .pg-card { border-top: 1px solid var(--line); padding-top: 2px; position: relative }
        .pg-card-head { position: absolute; right: 0; top: 2px; gap: 6px }
        .pg-more { background: transparent; padding: 2px 8px; color: var(--dim) }
        .pg-actions { gap: 6px; flex-wrap: wrap; padding: 4px 0 }
        .pg-action { padding: 4px 10px }
        .pg-add { margin-top: 10px; gap: 6px }
        .pg-add-button { align-self: center; min-width: 220px }
        .pg-listen { padding: 2px 10px; flex-grow: 0 }
        .pg-add-bone { flex-grow: 0; width: 110px }
        .pg-pair { gap: 6px }
        .pg-event { gap: 6px }
        .pg-strip-field { gap: 6px }
        .pg-rect { gap: 6px }
        .pg-ping { flex-grow: 0; background: transparent; padding: 2px 6px; color: var(--dim) }
        .pg-lock { flex-grow: 0; background: transparent; padding: 2px 6px }
        .pg-prefab, .pg-model { gap: 4px; padding: 6px 0 }
        .pg-sound, .pg-section-page, .pg-script-page { gap: 8px }
        .pg-code { font-family: monospace; white-space: pre; background: var(--field); padding: 8px; border-radius: 4px; font-size: 12px }
        .pg-wave { position: relative; height: 110px; background: var(--field); border: 1px solid var(--line); border-radius: 4px; overflow: hidden }
        .pg-wave-bar, .pg-wave-loop, .pg-wave-cursor { position: absolute; pointer-events: none }
        .pg-wave-bar { background: var(--accent); opacity: .8 }
        .pg-wave-loop { top: 0; height: 100%; background: var(--text); opacity: .12; border-left: 2px solid var(--text); border-right: 2px solid var(--text) }
        .pg-wave-cursor { top: 0; width: 2px; height: 100%; background: var(--text); display: none }
        .pg-layer-row { gap: 4px }
        .pg-layer-row .unity-base-field__label { min-width: 0 }
        .pg-tags-label { color: var(--dim) }
        .pg-tags { flex-grow: 1; justify-content: flex-start; background: var(--field); border: 1px solid var(--line) }
        .pg-tag-list { flex-direction: column; gap: 2px; padding: 6px; border: 1px solid var(--line); border-radius: 4px }
        .unity-slider__input { flex-grow: 0; width: 64px; min-height: 0 }
        .unity-slider__input input { min-width: 0 }
        .pg-terrain, .pg-terrain-page, .pg-palette-wrap { gap: 6px }
        .pg-tabs { gap: 4px; flex-wrap: wrap }
        .pg-tab { padding: 5px 10px; background: var(--field) }
        .pg-tab-on { background: var(--accent) }
        .pg-hint { color: var(--dim); white-space: normal }
        .pg-brush { width: 52px; height: 52px; padding: 2px; flex-grow: 0; background: var(--field); border: 2px solid transparent }
        .pg-brush-on { border-color: var(--accent) }
        .pg-brush .unity-image { width: 100%; height: 100%; pointer-events: none }
        .pg-palette { flex-wrap: wrap; gap: 4px }
        .pg-swatch { width: 70px; flex-direction: column; padding: 4px; gap: 2px; flex-grow: 0; background: var(--field); border: 2px solid transparent }
        .pg-swatch-on { border-color: var(--accent) }
        .pg-material-ball { width: 34px; height: 34px; flex-shrink: 0; margin-left: 6px; pointer-events: none }
        .pg-material-ball-large { width: 72px; height: 72px; flex-shrink: 0; align-self: center; margin: 4px 0 8px 0; pointer-events: none }
        .pg-swatch-picture { width: 52px; height: 52px; border-radius: 3px; pointer-events: none }
        .pg-swatch-picture .unity-image { width: 100%; height: 100%; opacity: .85 }
        .pg-swatch .unity-label { font-size: 11px; pointer-events: none }
        .pg-script { flex-grow: 1; justify-content: flex-start; text-align: left; background: var(--field); border: 1px solid var(--line) }
        .pg-anchor-button { width: 56px; height: 56px; padding: 6px; flex-grow: 0 }
        .pg-rect-grid { display: flex; flex-direction: row; flex-wrap: wrap; flex-grow: 1; gap: 4px }
        .pg-rect-number { width: 48% }
        .pg-rect-number .unity-base-field__label { min-width: 52px }
        .pg-anchor-grid { flex-direction: column; gap: 4px; padding: 6px; border: 1px solid var(--line); border-radius: 4px; align-self: flex-start }
        .pg-anchor-row { gap: 4px }
        .pg-anchor-cell { width: 40px; height: 40px; padding: 5px; flex-grow: 0 }
        .pg-anchor-icon { position: relative; width: 100%; height: 100%; border: 1px solid var(--dim); pointer-events: none }
        .pg-anchor-inner { position: absolute; background: var(--accent); pointer-events: none }
        .pg-anchor-custom { opacity: .4 }
        /* список с галочками (PG.Editor/CheckList.cs) */
        .pg-checks { display: flex; flex-direction: column; background: var(--field); border: 1px solid var(--line); border-radius: 4px; padding: 2px }
        .pg-check-row { height: 26px; gap: 6px; padding: 0 6px; border-radius: 3px }
        .pg-check-row:hover { background: var(--line) }
        .pg-check-on, .pg-check-on:hover { background: var(--button) }
        .pg-check-drop { border-top: 2px solid var(--text) }
        .pg-check-off .pg-check-title { color: var(--dim); opacity: .6 }
        .pg-check-title { margin: 0; white-space: nowrap; flex-grow: 1 }
        /* окно «Сборка игры» (PG.Editor/Building) */
        .bd-window { display: flex; flex-direction: column; gap: 10px; height: 100%; padding: 10px 12px; position: relative }
        .bd-form { display: flex; flex-direction: column; gap: 10px; flex-grow: 1; min-height: 0 }
        .bd-about { flex-grow: 1; margin: 0; font-weight: bold; font-size: 15px }
        .bd-columns { gap: 20px; flex-grow: 1; min-height: 0 }
        .bd-left { width: 230px; flex-shrink: 0; display: flex; flex-direction: column; gap: 6px }
        .bd-profiles { flex-grow: 1 }
        .bd-profiles input.pg-checkbox { display: none }
        .bd-profile-buttons { gap: 6px }
        .bd-profile-buttons .unity-button { white-space: nowrap; padding: 6px 8px }
        .bd-right { flex-grow: 1; min-width: 0; display: flex; flex-direction: column; gap: 8px }
        .bd-targets { gap: 8px }
        .bd-target { flex-grow: 1; min-height: 40px; justify-content: center }
        .bd-caption { margin: 6px 0 0 0; color: var(--dim) }
        .bd-graphics { display: flex; flex-direction: column; gap: 6px }
        .bd-arrows { display: flex; flex-direction: column; gap: 4px; margin-left: 6px }
        .bd-status { margin: 0; white-space: pre-wrap; flex-shrink: 0 }
        .bd-shaders { margin: 0; white-space: pre-wrap; color: var(--dim); flex-shrink: 0 }
        .bd-buttons { gap: 8px; flex-shrink: 0 }
        .bd-buttons .unity-button { min-height: 36px }

        /* окно «Языки» (PG.Editor/Texts) */
        .tx-window { display: flex; flex-direction: column; gap: 6px; height: 100%; position: relative }
        .tx-bar { gap: 8px; height: 36px }
        .tx-tables { width: 170px; flex-grow: 0 }
        .tx-search { flex-grow: 1; min-width: 160px }
        .tx-bar .unity-dropdown-field { width: 140px; flex-grow: 0 }
        .tx-asked { width: 220px; flex-grow: 0 }
        .tx-body { position: absolute; left: 8px; right: 8px; top: 52px; bottom: 32px }      /* точная высота: поля справа прокручиваются сами, а не растягивают окно */
        .tx-table { position: relative; overflow: hidden; flex-grow: 1; min-width: 0; min-height: 60px; background: var(--back) }
        .tx-head { background: var(--field) }
        .tx-row-odd { background: var(--field); opacity: .5 }
        .tx-row-on { background: var(--accent) }
        .tx-on-text { color: var(--field) }
        .tx-empty { background: #ff961e37 }
        .tx-twice { background: #f050505a }
        .tx-thumb { background: var(--dim); opacity: .6; border-radius: 3px }
        .tx-editor input { padding: 2px 6px }
        .tx-side { width: 320px; flex-shrink: 0; display: flex; flex-direction: column; gap: 6px; padding: 10px 14px; border-left: 1px solid var(--line) }
        .tx-side-title { font-weight: bold; margin: 0; white-space: normal }
        .tx-side-name { margin: 8px 0 0 0; color: var(--dim) }
        .tx-words input { white-space: normal }
        .tx-status { position: absolute; left: 20px; bottom: 8px; margin: 0; color: var(--dim) }
        .pj-window { height: 100%; position: relative }
        .pj-none { margin: 16px; color: var(--dim); white-space: normal }
        .pj-bar { position: absolute; left: 8px; right: 8px; top: 4px; height: 32px; gap: 8px }
        .pj-small { background: transparent; padding: 2px 8px; flex-grow: 0; flex-shrink: 0 }
        .pj-small:hover { background: var(--line) }
        .pj-path { flex-grow: 1; min-width: 0; gap: 2px }                       /* строка пути: кнопки папок или текст */
        .pj-crumbs { min-width: 0; overflow: hidden; min-height: 22px; gap: 0 }
        .pj-crumb { background: transparent; padding: 2px 6px; flex-shrink: 1; white-space: nowrap }
        .pj-crumb:hover { background: var(--line) }
        .pj-crumb-gap { color: var(--dim); margin: 0 1px }
        .pj-path-bad { border-color: #e06c75 }
        .pj-search { width: 240px; flex-grow: 0; flex-shrink: 1 }
        .pj-sort { width: 130px; flex-grow: 0; flex-shrink: 0 }
        .pj-size { width: 90px; flex-grow: 0; flex-shrink: 0 }
        .pj-ghost { position: absolute; display: flex; flex-direction: row; align-items: flex-end; opacity: .8; pointer-events: none }
        .pj-ghost .unity-image { width: 40px; height: 40px }
        .pj-ghost-count { margin: 0 0 0 2px; padding: 0 5px; background: var(--accent); color: var(--field); border-radius: 8px; font-weight: bold }
        .pj-split { position: absolute; top: 0; bottom: 0; width: 6px; pointer-events: auto }
        .pj-split:hover { background: var(--line) }
        .pj-size input { background: transparent; border: none; padding: 0; min-width: 0 }
        .pj-body { position: absolute; left: 0; right: 0; top: 40px; bottom: 0 }      /* точные края: папки и файлы прокручиваются сами, а не растягивают окно */
        .pj-tree { position: absolute; left: 0; top: 0; bottom: 0; width: 190px; display: flex; flex-direction: column; border-right: 1px solid var(--line); background: var(--back) }
        .pj-tree-row { height: 24px; flex-shrink: 0; gap: 4px; padding-right: 6px; border: 1px solid transparent }
        .pj-tree-row:hover { background: var(--line) }
        .pj-arrow { width: 12px; flex-shrink: 0; margin: 0; color: var(--dim) }
        .pj-tree-icon { width: 16px; height: 16px; flex-shrink: 0 }
        .pj-tree-name { flex-grow: 1; margin: 0; white-space: nowrap; overflow: hidden }
        .pj-files { position: absolute; left: 190px; right: 0; top: 0; bottom: 0; display: flex; flex-direction: column; background: var(--back); padding: 4px }   /* фон нужен: без него щелчок по пустому месту не доходит до списка */
        .pj-tiles .unity-scroll-view__content-container { display: flex; flex-direction: row; flex-wrap: wrap; align-items: flex-start }      /* плитки лежат внутри прокручиваемой части: ряды — у неё */
        .pj-tile { display: flex; flex-direction: column; align-items: center; flex-shrink: 0; padding-top: 6px; border: 1px solid transparent; border-radius: 6px; overflow: hidden }
        .pj-tile:hover, .pj-line:hover { background: var(--line) }
        .pj-tile-picture { flex-shrink: 0; pointer-events: none }
        .pj-tile .pj-name { margin: 4px 2px 0 2px; text-align: center; white-space: normal; overflow: hidden; pointer-events: none }
        .pj-line { height: 24px; flex-shrink: 0; gap: 6px; padding: 0 6px; border: 1px solid transparent }
        .pj-line-picture { width: 18px; height: 18px; flex-shrink: 0; pointer-events: none }
        .pj-line .pj-name { margin: 0; white-space: nowrap; pointer-events: none }
        .pj-line-where { flex-grow: 1; margin: 0; color: var(--dim); white-space: nowrap; overflow: hidden; pointer-events: none }
        .pj-on, .pj-on:hover { background: var(--accent) }
        .pj-on p { color: var(--field) }
        .pj-drop { border-color: var(--accent); background: var(--line) }
        .pj-rename { width: 100%; flex-grow: 0 }
        .pj-line .pj-rename { width: 240px }
        .pj-band { position: absolute; border: 1px solid var(--accent); background: var(--line); pointer-events: none }
        .tp-window { height: 100%; display: flex; flex-direction: column; gap: 6px; padding: 12px }
        .tp-title { margin: 0; font-weight: bold; font-size: 15px }
        .tp-hint { margin: 0; color: var(--dim); white-space: normal }
        .tp-scroll { flex-grow: 1; min-height: 0 }
        .tp-grid { display: flex; flex-direction: column; gap: 4px; align-self: flex-start }
        .tp-row { display: flex; gap: 4px }
        .tp-cell { width: 56px; height: 56px; padding: 3px; margin: 0; flex-shrink: 0; background: var(--field); border: 2px solid var(--line); border-radius: 4px }
        .tp-cell img { width: 100%; height: 100%; image-rendering: pixelated; pointer-events: none }
        .tp-on, .tp-on:hover { border-color: var(--accent); background: var(--accent) }
        .se-window { height: 100%; display: flex; flex-direction: row; gap: 12px; padding: 12px }
        .se-left { flex-grow: 1; min-width: 0 }
        .se-stage { position: relative; flex-shrink: 0; background: #7a7a7a }
        .se-picture { position: absolute; left: 0; top: 0; width: 100%; height: 100%; image-rendering: pixelated; pointer-events: none }
        .se-frame { padding: 0; margin: 0; background: transparent; border: 1px solid #8bd5ca; border-radius: 0 }
        .se-frame:hover { background: #8bd5ca40 }
        .se-chosen, .se-chosen:hover { border: 2px solid var(--accent); background: #8b5cd640 }
        .se-side { width: 280px; flex-shrink: 0; display: flex; flex-direction: column; gap: 6px }
        .se-title { margin: 0; font-weight: bold; font-size: 15px; white-space: nowrap; overflow: hidden }
        .se-hint { margin: 0; color: var(--dim); white-space: normal }
        .se-action { justify-content: center }
        .bn-stage { position: relative; flex-shrink: 0; background: #7a7a7a }
        .bn-picture { position: absolute; image-rendering: pixelated; pointer-events: none }
        .bn-bone { position: absolute; background: #eed49fd0; border: 1px solid #00000080; border-radius: 3px; pointer-events: none }
        .bn-joint { position: absolute; width: 12px; height: 12px; border-radius: 6px; background: #f5a97f; border: 1px solid #00000080; pointer-events: none }
        .bn-chosen { background: var(--accent) }
        .bn-actions { display: flex; flex-direction: column; gap: 6px }
        .bn-list { display: flex; flex-direction: column; gap: 2px }
        .bn-row { justify-content: flex-start }
        .bn-chosen-row { border: 2px solid var(--accent) }
        .se-chosen-part { display: flex; flex-direction: column; gap: 6px; border-top: 1px solid var(--line); padding-top: 8px }
        .ly-window { height: 100%; position: relative }
        .ly-list { position: absolute; top: 14px; bottom: 14px; width: 22%; display: flex; flex-direction: column; gap: 8px }      /* точные края: списки прокручиваются сами */
        .ly-first { left: 16px }
        .ly-second { left: 27% }
        .ly-matrix { position: absolute; top: 14px; bottom: 14px; left: 52%; right: 16px; display: flex; flex-direction: column; gap: 8px }
        .ly-title { margin: 0; font-weight: bold; font-size: 15px }
        .ly-hint { margin: 0; color: var(--dim); white-space: normal }
        .ly-bad { margin: 0; color: #f0a050; white-space: normal }
        .ly-rows { flex-grow: 1; min-height: 0; overflow: auto; display: flex; flex-direction: column; gap: 2px; background: var(--field); border: 1px solid var(--line); border-radius: 4px; padding: 4px }
        .ly-row { background: transparent; justify-content: flex-start; text-align: left; padding: 5px 8px; margin: 0; flex-shrink: 0 }
        .ly-row:hover { background: var(--line) }
        .ly-fixed, .ly-fixed:hover { color: var(--dim); background: transparent }
        .ly-on, .ly-on:hover { background: var(--accent); color: var(--field) }
        .ly-buttons { gap: 8px }
        .ly-buttons .unity-button { flex-grow: 1; justify-content: center }
        .ly-table-scroll { flex-grow: 1; min-height: 0 }
        .ly-table { display: flex; flex-direction: column; align-self: flex-start; border-top: 1px solid var(--line); border-left: 1px solid var(--line) }
        .ly-table-row { align-items: stretch }
        .ly-cell { width: 74px; height: 34px; flex-shrink: 0; margin: 0; display: flex; align-items: center; justify-content: center; border-right: 1px solid var(--line); border-bottom: 1px solid var(--line); overflow: hidden; white-space: nowrap }
        .ly-head, .ly-side, .ly-corner { background: var(--field) }
        .ly-side, .ly-corner { width: 96px; justify-content: flex-start; padding-left: 8px }
        .in-window { height: 100%; position: relative }
        .in-column { position: absolute; top: 12px; bottom: 12px; display: flex; flex-direction: column; gap: 8px }      /* точные края: колонки прокручиваются сами, а не растягивают окно */
        .in-maps { left: 14px; width: 20% }
        .in-actions { left: 23%; width: 37% }
        .in-props { left: 62%; right: 14px }
        .in-title { flex-grow: 1; min-width: 0; margin: 0; font-weight: bold; font-size: 15px; white-space: nowrap; overflow: hidden }
        .in-small { background: transparent; padding: 2px 8px; flex-grow: 0; flex-shrink: 0 }
        .in-small:hover { background: var(--line) }
        .in-map-list { display: flex; flex-direction: column; gap: 2px; flex-grow: 1; background: var(--field); border: 1px solid var(--line); border-radius: 4px; padding: 4px }
        .in-map { background: transparent; justify-content: flex-start; text-align: left; padding: 5px 8px }
        .in-map:hover { background: var(--line) }
        .in-on, .in-on:hover { background: var(--accent) }
        .in-on, .in-on p { color: var(--field) }
        .in-form-title { margin: 0; font-weight: bold }
        .in-hint { margin: 0; color: var(--dim); white-space: normal }
        .in-bad { margin: 0; color: #f0a050; white-space: normal }
        .in-tree { flex-grow: 1; min-height: 0; position: relative; background: var(--field); border: 1px solid var(--line); border-radius: 4px }
        .in-tree-scroll { position: absolute; left: 0; right: 0; top: 0; bottom: 0; display: flex; flex-direction: column; padding: 4px 0 }
        .in-tree-row { height: 28px; flex-shrink: 0; padding-right: 6px }
        .in-tree-row:hover { background: var(--line) }
        .in-tree-text { flex-grow: 1; margin: 0; white-space: nowrap; overflow: hidden }
        .in-action .in-tree-text { font-weight: bold }
        .in-props-scroll { flex-grow: 1; min-height: 0; display: flex; flex-direction: column }
        .in-form { display: flex; flex-direction: column; gap: 8px; padding-right: 8px }
        .in-section { display: flex; flex-direction: column; gap: 6px; border-top: 1px solid var(--line); padding-top: 6px }
        .in-section-title { flex-grow: 1; margin: 0; font-weight: bold }
        .in-row { gap: 12px; min-height: 30px }
        .in-caption { width: 135px; flex-shrink: 0; margin: 0; white-space: normal }
        .in-row .unity-dropdown-field, .in-row .unity-float-field, .in-row .unity-integer-field, .in-row .unity-text-field { flex-grow: 1; min-width: 60px }
        .in-stack { display: flex; flex-direction: column; gap: 6px }
        .in-params { display: flex; flex-direction: column; gap: 8px }
        .in-card { display: flex; flex-direction: column; gap: 6px; background: var(--field); border: 1px solid var(--line); border-radius: 6px; padding: 6px 8px }
        .in-card-title { flex-grow: 1; margin: 0 }
        .in-path { flex-grow: 1; min-width: 60px; gap: 6px; align-items: center }
        .in-path-button { flex-grow: 1; min-width: 60px; justify-content: flex-start; text-align: left; white-space: nowrap; overflow: hidden }
        .in-path-text { flex-grow: 1; min-width: 60px }
        .in-picker-back { position: absolute; left: 0; right: 0; top: 0; bottom: 0; background: #00000070; pointer-events: auto; overflow: hidden }
        .in-picker { position: absolute; left: 20%; right: 20%; top: 24px; bottom: 24px; display: flex; flex-direction: column; gap: 8px; padding: 12px; background: var(--back); border: 1px solid var(--line); border-radius: 8px; pointer-events: auto; overflow: hidden }
        .in-listen { justify-content: center }
        .in-listening, .in-listening:hover { background: var(--accent) }
        .in-picker-list { flex-grow: 1; min-height: 0; display: flex; flex-direction: column; background: var(--field); border: 1px solid var(--line); border-radius: 4px }
        .in-pick-row { height: 26px; flex-shrink: 0; padding-right: 10px; gap: 12px }
        .in-pick-row:hover { background: var(--line) }
        .in-pick-row p { margin: 0 }
        .in-pick-fold p { font-weight: bold }
        .in-pick-off { opacity: .4 }
        .in-pick-name { white-space: nowrap }
        .in-pick-path { flex-grow: 1; text-align: right; color: var(--dim); white-space: nowrap }

        /* окно «Микшер» (PG.Editor/Mixer) */
        .mx-window { display: flex; flex-direction: column; height: 100%; position: relative }
        .mx-scroll { flex-grow: 1; min-height: 0 }
        .mx-line { gap: 10px; padding: 8px 10px }
        .mx-row { display: flex; flex-direction: row; flex-wrap: wrap; gap: 10px; align-items: flex-start }
        .mx-tail { display: flex; flex-direction: column; gap: 6px; width: 150px; flex-shrink: 0 }
        .mx-strip { display: flex; flex-direction: column; gap: 8px; width: 190px; padding: 8px 10px 10px 10px; background: var(--field); border: 1px solid var(--line); border-radius: 6px }
        .mx-head { gap: 6px }
        .mx-title { flex-grow: 1; margin: 0; font-weight: bold }
        .mx-head .unity-button { padding: 2px 8px }
        .mx-middle { gap: 8px; height: 110px }
        .mx-meter { position: relative; width: 10px; background: var(--back); overflow: hidden }
        .mx-level { position: absolute; left: 0; bottom: 0; width: 100%; height: 0; background: linear-gradient(to top, #3fae5a, #c9c23a 75%, #d8443c 95%) }
        .mx-fader { position: relative; width: 22px; overflow: hidden; pointer-events: auto }       /* фона нет, а мышь ловить надо */
        .mx-knob { position: relative; height: 20px; overflow: hidden; pointer-events: auto }
        .mx-track { background: var(--back); border-radius: 2px }
        .mx-filled { background: var(--accent); border-radius: 2px }
        .mx-thumb { background: var(--text); border-radius: 3px }
        .mx-side { display: flex; flex-direction: column; gap: 6px; flex-grow: 1; align-items: flex-start }
        .mx-side .unity-button { padding: 3px 9px }
        .mx-side .unity-label { margin: 0; color: var(--dim) }
        .mx-effect { gap: 6px }
        .mx-effect-title { flex-grow: 1; margin: 0 }
        .mx-effect .unity-button { padding: 0 7px }

        /* окно «Профайлер» (PG.Editor/Profiling) */
        .pf-window { display: flex; flex-direction: column; gap: 8px; height: 100% }
        .pf-top { gap: 8px; flex-shrink: 0 }
        .pf-head { flex-grow: 1; margin: 0; white-space: pre-wrap }
        .pf-graph { position: relative; overflow: hidden; flex-grow: 1; min-height: 90px; background: var(--field); border-radius: 4px }
        .pf-bar { background: var(--accent); opacity: .7 }
        .pf-chosen { background: var(--text); opacity: .18 }
        .pf-line { background: var(--dim); opacity: .6 }
        .pf-table { flex-grow: 2; min-height: 60px; display: flex; flex-direction: column; background: var(--back) }
        .pf-row { min-height: 22px; gap: 8px; padding: 0 8px 0 6px }
        .pf-row:hover { background: var(--line) }
        .pf-header, .pf-header:hover { background: var(--field); flex-shrink: 0 }
        .pf-header .unity-label { color: var(--dim) }
        .pf-name { flex-grow: 1; margin: 0; white-space: nowrap; overflow: hidden }
        .pf-number { width: 110px; min-width: 110px; margin: 0; text-align: right }
        .pf-slow { color: #f38ba8 }
        .pf-warm { color: #f9e2af }
        .pf-memory { margin: 0; white-space: pre-wrap; color: var(--dim); flex-shrink: 0 }

        /* окно «Анимация» (PG.Editor/Animation) */
        .an-window { display: flex; flex-direction: column; height: 100%; position: relative }
        .an-bar { gap: 6px; padding: 4px 8px; height: 40px }
        .an-chooser { width: 240px; flex-grow: 0 }
        .an-icon { padding: 4px 6px }
        .an-icon .unity-image { width: 18px; height: 18px }
        .an-on { background: var(--accent); color: var(--field) }      /* на цвете акцента светлый текст не читается */
        .an-number { gap: 4px }
        .an-loop { gap: 4px }
        .an-loop input { flex-grow: 0 }
        .an-number input { width: 70px; flex-grow: 0 }
        .an-event-name { width: 150px; flex-grow: 0 }
        .an-body { position: absolute; left: 0; right: 0; top: 48px; bottom: 8px }      /* точная высота: дерево слева прокручивается само, а не растягивает окно */
        .an-left { width: 300px; flex-shrink: 0; min-height: 0; overflow: hidden; display: flex; flex-direction: column; padding: 6px }
        .an-split { width: 5px; flex-shrink: 0; background: var(--line) }
        .an-split:hover { background: var(--accent) }
        .an-tree { flex-grow: 1; min-height: 0; display: flex; flex-direction: column; background: var(--back) }
        .an-tree-row { min-height: 22px; gap: 4px }
        .an-tree-row:hover { background: var(--line) }
        .an-tree-on, .an-tree-on:hover { background: var(--accent) }
        .an-tree-on .an-tree-name { color: var(--field) }
        .an-tree-group .an-tree-name { font-weight: bold }
        .an-tree-arrow { width: 12px; min-width: 12px; text-align: center; color: var(--dim); margin: 0 }
        .an-tree-name { margin: 0; white-space: nowrap }
        .an-value { max-height: 64px; flex-shrink: 0; padding-top: 6px }
        .an-value .unity-base-field__label { min-width: 0 }
        .an-lane { position: relative; overflow: hidden; flex-grow: 1; min-width: 0; min-height: 74px; background: var(--back) }
        .an-curves { position: relative; overflow: hidden; flex-grow: 1; min-width: 0; min-height: 140px; background: var(--back) }
        .an-accent { background: var(--accent) }
        .an-grid { background: var(--line) }
        .an-key { background: var(--dim) }
        .an-row-on { background: var(--field) }
        .an-row-line { background: var(--field) }
        .an-right { text-align: right }
        .an-dot { border-radius: 50%; border: 1px solid var(--field) }
        .an-dot-on { background: var(--text) }
        .an-arm { background: var(--dim) }
        .an-arm-end { background: var(--dim) }
        .an-frame { background: var(--accent); opacity: .25; border: 1px solid var(--text) }
        .an-channel { border-radius: 4px }
        .an-channel-off { background: var(--line) }
        .an-on-color { color: var(--field) }

        /* окно «Консоль» (PG.Editor/Console) */
        .cs-window { display: flex; flex-direction: column; height: 100%; position: relative }
        .cs-bar { gap: 6px; padding: 5px 8px }
        .cs-search { flex-grow: 1 }
        .cs-filter { gap: 4px; padding: 4px 8px; opacity: .45 }
        .cs-filter .unity-image { width: 16px; height: 16px }
        .cs-on { opacity: 1; border: 1px solid var(--accent) }
        .cs-list { flex-grow: 1; display: flex; flex-direction: column; background: var(--back); min-height: 0 }
        .cs-row { min-height: 22px; gap: 6px; padding: 1px 8px }
        .cs-even { background: var(--field) }
        .cs-row:hover { background: var(--line) }
        .cs-chosen, .cs-chosen:hover { background: var(--accent) }
        .cs-chosen .cs-text { color: var(--field) }      /* на цвете акцента светлый текст не читается */
        .cs-icon { width: 16px; height: 16px; min-width: 16px }
        .cs-text { white-space: nowrap; overflow: hidden; margin: 0; flex-grow: 1 }
        .cs-more { color: var(--dim); padding: 4px 8px; margin: 0 }
        .cs-details { height: 64px; flex-shrink: 0; border-top: 1px solid var(--line); background: var(--field); padding: 6px 8px }
        .cs-details-text { margin: 0; white-space: pre-wrap }
        /* окно «Иерархия» (PG.Editor/Hierarchy): строки по 24 точки, отступ на уровень — 16 */
        .hr-window { display: flex; flex-direction: column; height: 100%; position: relative }
        .hr-bar { gap: 6px; padding: 6px 8px }
        .hr-search { flex-grow: 1 }
        .hr-add-button { padding: 4px 10px }
        .hr-prefab-header { gap: 6px; padding: 4px 8px; background: var(--accent); align-items: center }     /* режим префаба: «‹ Имя» */
        .hr-prefab-back { padding: 2px 10px; font-weight: bold }
        .hr-prefab-title { font-weight: bold }
        .hr-list { flex-grow: 1; position: relative; display: flex; flex-direction: column; background: var(--back) }   /* фон нужен: без него щелчок по пустому месту не доходит до списка */
        .hr-row { height: 24px; min-height: 24px; gap: 4px; padding-right: 6px }
        .hr-row:hover { background: var(--line) }
        .hr-selected, .hr-selected:hover { background: var(--accent) }
        .hr-selected .hr-name, .hr-selected .hr-arrow { color: var(--field) }
        .hr-pointed { background: var(--button) }
        .hr-drop-into { border: 1px solid var(--text) }
        .hr-off { opacity: .45 }
        .hr-arrow { width: 12px; min-width: 12px; text-align: center; color: var(--dim); margin: 0 }
        .hr-icon { width: 16px; height: 16px; min-width: 16px }
        .hr-name { white-space: nowrap; overflow: hidden; margin: 0; flex-grow: 1 }
        .hr-folder { font-weight: bold }
        .hr-prefab { color: #5c9ded }
        .hr-bone { color: var(--dim) }
        .hr-rename { flex-grow: 1 }
        .hr-drop-line { position: absolute; right: 4px; height: 2px; background: var(--text); pointer-events: none }
        /* меню по правой кнопке (PG.Editor/PopupMenu.cs) */
        .pg-menu-back { position: absolute; left: 0; top: 0; width: 100%; height: 100%; pointer-events: auto }       /* прозрачная, но щелчки ловит: мимо меню — закрыть */
        .pg-menu { position: absolute; display: flex; flex-direction: column; background: var(--field); border: 1px solid var(--line); border-radius: 6px; padding: 4px; min-width: 200px }
        .pg-menu-item { background: transparent; border-radius: 4px; padding: 5px 10px; justify-content: flex-start; text-align: left }
        .pg-menu-line { height: 1px; background: var(--line); margin: 4px 2px }
        .tl-window { display: flex; flex-direction: column; height: 100%; position: relative }
        .tl-bar { gap: 8px; padding: 4px 8px }
        .tl-body { flex-grow: 1; min-height: 0 }
        .tl-form { width: 300px; flex-shrink: 0; padding: 6px 8px; border-left: 1px solid var(--line); display: flex; flex-direction: column; gap: 4px }
        .tl-title { font-weight: bold; min-width: 120px }
        .tl-clock { max-width: 90px }
        /* лента окна Timeline (PG.Editor/Timeline/StripPainter.cs): всё стоит точно по месту, мышь ловит сама лента */
        .tl-strip { position: relative; overflow: hidden; flex-grow: 1; min-height: 140px; background: var(--back) }
        .tl-shape { position: absolute; pointer-events: none }
        .gr-window { display: flex; flex-direction: column; height: 100%; position: relative }
        .gr-bar { display: flex; flex-direction: row; align-items: center; gap: 14px; padding: 10px 12px }
        .gr-add { flex-shrink: 0; white-space: nowrap }
        .gr-file { font-weight: bold; flex-shrink: 0; white-space: nowrap }
        .gr-path { display: flex; flex-direction: row; align-items: center; gap: 8px; flex-shrink: 0 }
        .gr-layers { display: flex; flex-direction: row; align-items: center; gap: 4px; flex-shrink: 0 }
        .gr-layer, .gr-layer-add, .gr-path > * { white-space: nowrap; flex-shrink: 0 }
        .gr-layer-open { font-weight: bold; border-bottom: 2px solid var(--accent) }
        .gr-hint { color: var(--dim); flex-grow: 1; flex-shrink: 1; min-width: 0 }
        .gr-previews { flex-grow: 0; flex-shrink: 0 }
        .gr-field { position: relative; overflow: hidden; flex-grow: 1; min-height: 120px; background: var(--field); pointer-events: auto }
        .gr-holder { overflow: visible }
        .if-bar { gap: 8px; padding: 10px 12px 0 12px; height: 36px; flex-shrink: 0 }
        .if-what { width: 280px; flex-grow: 0 }
        .if-screen { width: 230px; flex-grow: 0 }
        .cv-window { display: flex; flex-direction: column; height: 100%; position: relative }
        .cv-bar { gap: 6px; padding: 4px 12px 10px 12px; flex-shrink: 0 }
        .cv-gap { flex-grow: 1 }
        .cv-start { align-self: center; flex-shrink: 0 }
        .cv-field { position: relative; overflow: hidden; flex-grow: 1; min-height: 120px; background: var(--field); pointer-events: auto }
        .cv-sheet { position: absolute; left: 0; top: 0; overflow: visible }
        .cv-marks { position: absolute; left: 0; top: 0; right: 0; bottom: 0 }
        .cv-frame { position: absolute; border: 1px solid var(--dim) }
        .cv-plain { position: absolute; border: 1px solid var(--line) }
        .cv-chosen { position: absolute; border: 2px solid var(--accent) }
        .cv-handle { position: absolute; background: var(--accent) }
        .cv-guide { position: absolute; background: #ed8796 }
        .cv-drop { position: absolute; background: var(--accent) }
        .pd-window { height: 100%; position: relative }
        .pd-body { position: absolute; left: 0; right: 0; top: 92px; bottom: 0; display: flex; flex-direction: row; align-items: stretch }      /* точные края: список прокручивается сам */
        .pd-tree { width: 220px; flex-grow: 0; flex-shrink: 0; min-height: 0 }      /* список не делит ширину со страницей: он узкий, страница — всё остальное */
        .pd-body .cv-field { min-width: 0 }
        .pd-ask { flex-direction: row; align-items: center; gap: 8px; flex-grow: 1 }
        .pd-ask .unity-text-field { flex-grow: 1 }
        .cv-band { position: absolute; background: #8b5cd630; border: 1px solid var(--accent) }
        .gr-body { display: flex; flex-direction: row; align-items: stretch; flex-grow: 1; min-height: 0 }      /* поле и панель справа (Blackboard) */
        .gr-body .gr-field { min-width: 0 }
        .gr-board { width: 272px; flex-shrink: 0; position: relative }
        .gr-board-inside { position: absolute; left: 0; right: 0; top: 0; bottom: 0; padding: 4px 10px }      /* точные края: панель прокручивается сама, а не растягивает окно */
        .lg-header { display: flex; flex-direction: column; gap: 4px; padding: 8px 12px 0 12px; flex-shrink: 0 }
        .lg-bar { gap: 8px }
        .lg-build { background: var(--accent); color: var(--field) }      /* на цвете акцента светлый текст не читается */
        .lg-status { flex-grow: 1; margin: 0; color: var(--dim); white-space: nowrap; overflow: hidden }
        .lg-how { margin: 0; color: var(--dim); white-space: normal }
        .lg-ask { display: flex; flex-direction: column; gap: 4px }
        .lg-question { margin: 0; color: var(--dim); white-space: normal }
        .lg-panel { display: flex; flex-direction: column; gap: 6px; padding: 8px 0 12px 0 }
        .lg-title { margin: 0; font-weight: bold; font-size: 15px }
        .lg-hint { margin: 0; color: var(--dim); white-space: normal }
        .lg-rows { display: flex; flex-direction: column; flex-shrink: 0; gap: 2px; min-height: 30px; max-height: 124px; overflow: auto; background: var(--field); border: 1px solid var(--line); border-radius: 4px; padding: 4px }
        .lg-row { background: transparent; justify-content: flex-start; text-align: left; padding: 5px 8px; margin: 0; flex-shrink: 0 }
        .lg-row:hover { background: var(--line) }
        .lg-on, .lg-on:hover { background: var(--accent); color: var(--field) }
        .lg-buttons { gap: 6px; flex-wrap: wrap }
        .lg-buttons .unity-button { flex-grow: 1; justify-content: center; padding: 6px 4px; white-space: nowrap }
        .lg-buttons .unity-button:hover { color: var(--field) }
        .lg-members { display: flex; flex-direction: column; gap: 4px }
        .lg-member { gap: 4px; min-height: 30px }
        .lg-member .unity-text-field { flex-grow: 1; min-width: 50px }
        .lg-member .unity-dropdown-field { width: 84px; flex-grow: 0; flex-shrink: 0 }
        .lg-member .in-small { padding: 2px 4px }
        .gr-node { background: var(--back); border: 2px solid var(--line); border-radius: 10px }
        .gr-node.gr-selected, .gr-reroute.gr-selected, .gr-frame.gr-selected { border-color: var(--accent) }
        .gr-title { color: var(--accent); font-weight: bold; white-space: nowrap; overflow: hidden; line-height: 34px }
        .gr-port { white-space: nowrap; overflow: hidden; line-height: 26px }
        .gr-right { text-align: right }
        .gr-centre { text-align: center }
        .gr-dot { border-radius: 6px; border: 1.5px solid var(--field) }
        .gr-note { color: #eed49f; white-space: nowrap; overflow: hidden; line-height: 26px }
        .gr-note.gr-done { color: #a6da95 }
        .gr-value { color: #eed49f; white-space: nowrap }
        .gr-problem { border: 4px solid #ed8796; border-radius: 13px }
        .gr-glow { border: 6px solid #eed49f; border-radius: 12px }
        .gr-break { background: #ed8796; border-radius: 7px }
        .gr-frame { border: 2px solid var(--line); border-radius: 8px }
        .gr-frame-title { font-weight: bold; font-size: 16px; white-space: nowrap; overflow: hidden; line-height: 30px }
        .gr-reroute { background: var(--button); border: 2px solid var(--text); border-radius: 8px }
        .gr-wire { border-radius: 1px }
        .gr-wire-selected { background: var(--accent) }
        .gr-band { background: #8b5cd630; border: 1px solid var(--accent) }
        .sm-window { display: flex; flex-direction: column; height: 100%; position: relative }
        .sm-bar { gap: 10px; padding: 6px 10px; height: 44px }
        .sm-chooser { width: 260px; flex-grow: 0 }
        .sm-body { position: absolute; left: 0; right: 0; top: 48px; bottom: 0; display: flex; flex-direction: row; align-items: stretch }      /* точная высота: колонки прокручиваются сами, а не растягивают окно */
        .sm-lists { width: 250px; flex-shrink: 0; min-height: 0; overflow: hidden; display: flex; flex-direction: column; gap: 8px; padding: 6px 8px }
        .sm-page { display: flex; flex-direction: column; gap: 6px; flex-grow: 1; min-height: 0; align-items: stretch }
        .sm-tools { gap: 6px }
        .sm-tools .unity-label { margin: 0; color: var(--dim) }
        .sm-weight { width: 56px; flex-grow: 0 }
        .sm-weight input, .sm-value input { min-width: 30px }
        .sm-rows { display: flex; flex-direction: column; gap: 2px }
        .sm-scroll { flex-grow: 1; min-height: 0 }
        .sm-layer { background: transparent; border-radius: 4px; padding: 5px 10px; justify-content: flex-start; text-align: left }
        .sm-layer-on, .sm-layer-on:hover { background: var(--button) }
        .sm-parameter { gap: 6px; min-height: 30px }
        .sm-parameter .unity-text-field { flex-grow: 1; min-width: 60px }
        .sm-value { width: 64px; flex-grow: 0 }
        .sm-middle { display: flex; flex-direction: column; flex-grow: 1; min-width: 0; min-height: 0 }
        .sm-path { gap: 2px; padding: 0 6px; height: 30px; flex-shrink: 0 }
        .sm-step { background: transparent; padding: 3px 6px }
        .sm-side { width: 330px; flex-shrink: 0; min-height: 0; padding: 8px 10px }
        .sm-form { display: flex; flex-direction: column; gap: 8px; padding-bottom: 10px }
        .sm-title { margin: 6px 0 0 0; font-weight: bold; white-space: normal }
        .sm-condition, .sm-motion { gap: 6px }
        .sm-condition .unity-dropdown-field, .sm-condition .unity-float-field, .sm-motion .unity-float-field { flex-grow: 1; min-width: 44px }
        .sm-motion .unity-label { margin: 0; color: var(--dim) }
        .sm-card { display: flex; flex-direction: column; gap: 6px; padding: 8px; background: var(--field); border: 1px solid var(--line); border-radius: 6px }
        .sm-card-title { flex-grow: 1; margin: 0; font-weight: bold }
        .sm-dots { position: relative; height: 200px; flex-shrink: 0; overflow: hidden; background: var(--field); border-radius: 4px; pointer-events: auto }
        .sm-axis { background: var(--line) }
        .sm-dot { background: #4aa3ff; border-radius: 6px }
        .sm-dot-held { background: var(--accent) }
        .sm-dot-name { color: var(--text) }
        .sm-box { border-radius: 6px }
        .sm-edge { background: #120d18 }
        .sm-edge.sm-selected { background: var(--accent) }
        .sm-state { background: #4a3d5e }
        .sm-group { background: #4a3d5e }
        .sm-first { background: #c9822f }
        .sm-entry { background: #4f9e4a }
        .sm-any { background: #45a89a }
        .sm-exit { background: #b04a4a }
        .sm-up { background: #6b6b80 }
        .sm-name { color: #ffffff; text-align: center; white-space: nowrap; overflow: hidden; line-height: 42px }
        .sm-playing { background: #4aa3ff; border-radius: 2px }
        .sm-arrow { background: var(--dim); border-radius: 1px }
        .sm-arrow-selected { background: var(--accent) }
        .sm-arrow-live { background: #4aa3ff }
        .sm-mask-back { flex-direction: row; justify-content: center; align-items: stretch; padding: 24px; background: #00000080 }      /* окошко — посередине окна */
        .sm-mask { width: 420px; display: flex; flex-direction: column; gap: 8px; padding: 12px; background: var(--back); border: 1px solid var(--line); border-radius: 8px }
        .sm-mask-tree { flex-grow: 1; min-height: 0; background: var(--field); border: 1px solid var(--line); border-radius: 4px; padding: 4px }
        .sm-mask-buttons { gap: 8px; justify-content: flex-end }
        .gr-search { position: absolute; display: flex; flex-direction: column; gap: 6px; width: 360px; height: 420px; padding: 8px; background: var(--back); border: 1px solid var(--line); border-radius: 8px }
        .gr-search-list { flex-grow: 1; min-height: 0 }
        .gr-best { background: var(--button) }
        .tl-text { white-space: nowrap; overflow: hidden; font-size: 12px; margin: 0 }
        .tl-name { color: var(--text) }
        .tl-dim { color: var(--dim) }
        .tl-center { text-align: center }
        .tl-ruler, .tl-header-back { background: var(--field) }
        .tl-tick { background: var(--dim); opacity: .6 }
        .tl-after { background: var(--field); opacity: .55 }
        .tl-playhead { background: var(--text) }
        .tl-playhead-top { border-radius: 0 0 6px 6px }
        .tl-button { background: var(--button); border-radius: 4px }
        .tl-sign { background: var(--text) }
        .tl-off { background: #ed8796 }
        .tl-header { background: var(--button); border-radius: 5px; opacity: .6 }
        .tl-header-on { opacity: 1 }
        .tl-header-chosen { border: 1px solid var(--accent) }
        .tl-kind { border-radius: 2px }
        .tl-bound { background: var(--field); border: 1px solid var(--line); border-radius: 4px }
        .tl-eye { border: 1.5px solid var(--dim); border-radius: 8px }
        .tl-eye-off { border-color: #ed8796 }
        .tl-dot { border-radius: 2px }
        .tl-lock { background: var(--dim); opacity: .45 }
        .tl-lock-on { background: var(--accent) }
        .tl-lock-bow { border-radius: 4px 4px 0 0 }
        .tl-lock-body { border-radius: 2px }
        .tl-lane-on { background: var(--line); opacity: .5 }
        .tl-lane-line { background: var(--field) }
        .tl-clip { background: var(--dim); opacity: .38; border-radius: 3px }
        .tl-clip-on { background: var(--dim); opacity: .7 }
        .tl-muted { opacity: .5 }
        .tl-clip-frame { border: 1px solid var(--field); border-radius: 3px }
        .tl-clip-frame-on { border: 2px solid var(--text); border-radius: 3px }
        .tl-fade { background: var(--field); opacity: .6 }
        .tl-curve { background: var(--text) }
        .tl-key-frame { background: var(--text) }
        .pg-strip { height: 56px; position: relative; background: var(--field); border: 1px solid var(--line); border-radius: 4px; overflow: hidden }
        .pg-ramp-bar, .pg-key, .pg-key-chosen, .pg-stop, .pg-stop-chosen { pointer-events: none }   /* мышь ловит сама полоска: точки во время перетаскивания перерисовываются */
        .pg-ramp-bar { position: absolute; bottom: 0; background: var(--accent); opacity: .35 }
        .pg-key, .pg-key-chosen { position: absolute; width: 10px; height: 10px; margin-left: -5px; margin-top: -5px; border-radius: 5px; background: var(--text) }
        .pg-key-chosen { background: var(--accent); border: 2px solid var(--text) }
        .pg-stop, .pg-stop-chosen { position: absolute; width: 10px; height: 14px; margin-left: -5px; margin-top: -14px; border: 1px solid var(--back); border-radius: 2px }
        .pg-stop-chosen { border: 2px solid var(--text) }
        .pg-event-row { gap: 4px; padding: 6px; border: 1px solid var(--line); border-radius: 4px; margin-bottom: 4px }
        .pg-event-add { align-self: flex-start; padding: 4px 10px }
        select { padding-right: 24px; text-align: left }
        .pg-add-list { display: flex; flex-direction: column; max-height: 320px; overflow: auto }
        .pg-group { color: var(--dim); font-weight: bold; margin-top: 6px }
        .pg-pick { background: transparent; justify-content: flex-start; text-align: left; padding: 3px 10px }
        .pg-later { color: var(--dim); font-style: italic }
        .unity-foldout__toggle:hover { background: transparent; color: var(--accent) }
        .unity-foldout__content { padding-left: 14px; display: flex; flex-direction: column; gap: 6px }
        progress { height: 18px; border-radius: 4px; background: var(--field) }
        """;
}
