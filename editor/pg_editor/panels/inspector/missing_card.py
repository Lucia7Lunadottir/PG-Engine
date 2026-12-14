"""Компонент, у которого нет скрипта: удалили или ещё не собрали. Карточка называет компонент и его файл;
данные на объекте остаются — вернёшь скрипт и соберёшь, всё на месте. Не нужен — «Убрать компонент» в меню карточки."""
from PyQt6.QtWidgets import QFormLayout, QLabel

from ...core import schema
from ...core.assets import script_files
from ...kit import call, tr
from .component_card import ComponentCard


class MissingCard(ComponentCard):
    def _fields(self, context):
        self.form = QFormLayout()
        self.headers = []
        project = getattr(context, "project", None)
        file = script_files.last_file(project, self.group.title) if project else f"Scripts/{self.group.title}.cs"
        note = QLabel()
        note.setWordWrap(True)
        note.setObjectName("warning")
        call(note.setText, tr("inspector.missing_script", self.group.title, file))
        self.note = note
        self.form.addRow(note)
        return self.form

    def show_values(self, item):
        self.values = item["components"].get(self.group.title, {})
        on = self.group.title not in item.get("off", ())
        self.switch.setChecked(on)


def card_for(group, default):
    """Карточка компонента без описания — эта, остальные — обычные."""
    return MissingCard if not group.fields and group.removable and schema.is_missing(group.title) else default
