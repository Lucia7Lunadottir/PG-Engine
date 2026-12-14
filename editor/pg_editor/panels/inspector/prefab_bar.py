"""Строка префаба в свойствах: чей это экземпляр и кнопки «Применить» и «Вернуть»."""
from PyQt6.QtCore import QTimer
from PyQt6.QtWidgets import QFrame, QLabel, QMessageBox, QPushButton, QVBoxLayout

from ...core import prefabs
from ...kit import call, tr


class PrefabBar(QFrame):
    def __init__(self, doc, item_id):
        super().__init__()
        self.doc = doc
        self.item_id = item_id
        self.buttons = []
        self.setObjectName("card")
        self.title = QLabel()
        self.title.setObjectName("cardTitle")
        column = QVBoxLayout(self)
        column.setContentsMargins(14, 10, 14, 12)
        column.addWidget(self.title)
        for key, action in (("prefab.apply", prefabs.apply), ("prefab.revert", prefabs.revert)):
            button = QPushButton()
            call(button.setText, tr(key))
            # чуть позже: правка может перестроить панель вместе с этой кнопкой
            button.clicked.connect(lambda _=False, a=action: QTimer.singleShot(0, lambda: self._run(a)))
            column.addWidget(button)
            self.buttons.append(button)
        self.refresh()

    def refresh(self):
        instance = prefabs.find(self.doc, self.item_id)
        self.setHidden(instance is None)
        if instance:
            changed = instance.is_modified()
            name = instance.path.rsplit("/", 1)[-1].removesuffix(".pgprefab")
            self.title.setText(f"◆ {name}" + (f"  ({tr('prefab.modified')})" if changed else ""))
            for button in self.buttons:
                button.setEnabled(changed)

    def _run(self, action):
        try:
            action(self.doc, self.item_id)
        except prefabs.PrefabError as error:
            QMessageBox.information(self.window(), "PG Engine", str(tr(str(error))))
