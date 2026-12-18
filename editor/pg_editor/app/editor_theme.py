"""Тема редактора: тема персонажа, но фон не темнее, чем у Catppuccin Mocha (её слова 10.12: «проблема слишком тёмного фона»,
«у Catppuccin Mocha всё ок»). Оттенок и акцент персонажа остаются, текст тот же; светлее становится только фон и поверхности.
Общую библиотеку тем (equestria_kit) не трогаем: так меняется только редактор."""
from equestria_kit import palette, qt as kit_qt, themes as kit_themes

BACKGROUNDS = ("crust", "mantle", "base", "surface0", "surface1", "surface2")


def lifted(theme):
    """Каждый фон — не темнее того же фона Catppuccin Mocha: подмешиваем цвет текста той же темы, пока не догонит."""
    result = dict(theme)
    mocha = kit_themes.fallback_colors()
    if not palette.is_dark(theme.get("base", "#000000")):
        return result                   # светлая тема — светлая и так
    for role in BACKGROUNDS:
        if role not in theme or role not in mocha:
            continue
        wanted = palette.luminance(mocha[role])
        color = theme[role]
        step = 0
        while palette.luminance(color) < wanted and step < 40:
            step += 1
            color = palette.mix(theme[role], theme["text"], step * .01)
        result[role] = color
    return result


class EditorThemes(kit_qt.ThemeManager):
    """Как ThemeManager общей библиотеки, только тема проходит через lifted. Тот же порядок шагов, что в его apply."""

    def apply(self, name):
        self.name = kit_themes.registry().resolve(name)
        self.theme = lifted(dict(kit_themes.THEMES[self.name]))
        self.theme.update({derived_color_key: value for derived_color_key, value in kit_qt.derived_colors(self.theme).items() if derived_color_key not in self.theme})
        qss = self.template
        for replacement_key, value in self.replacements.items():
            qss = qss.replace(replacement_key, value)
        palette_ = kit_qt.QPalette()
        for role, key in kit_qt.ThemeApplier.ROLES:
            palette_.setColor(getattr(kit_qt.QPalette.ColorRole, role), kit_qt.QColor(self.theme[key]))
        self.app.setPalette(palette_)
        self.app.setStyleSheet(kit_qt.render_qss(qss, self.theme))
        for fn in list(self.listeners):
            try:
                fn(self.theme)
            except Exception as error:  # noqa: BLE001 — слот Qt: исключение уронит PyQt6
                print(f"theme listener: {error}")
        for widget in self.app.allWidgets():
            template = widget.property(kit_qt._TEMPLATE_PROP)
            if isinstance(template, str):
                widget.setStyleSheet(kit_qt.render_qss(template, self.theme))
            widget.update()
        return self.name
