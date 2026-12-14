"""Карточка Rig: поля и сводка — какой скелет у модели и какие цепочки костей движок нашёл сам (✓) или нет (✗)."""
from PyQt6.QtWidgets import QLabel

from ...core.anim import rigs
from ...core.anim.rigs import NEEDS
from ...kit import tr
from .component_card import ComponentCard


class RigSummary(QLabel):
    """Сводка скелета модели в её настройках; обновится, когда движок расскажет."""
    def __init__(self, model, chosen="Auto"):
        super().__init__()
        self.model = model
        self.chosen = chosen
        self.setObjectName("hint")
        self.setWordWrap(True)
        rigs.known.learned.connect(self._learned)
        self._show()

    def _learned(self, model):
        if model == self.model:
            self._show()

    def _show(self):
        if rigs.of(self.model) or self.model:
            self.setText("\n".join(summary(rigs.of(self.model), self.chosen)))


class RigCard(ComponentCard):
    def __init__(self, group, context, folded):
        super().__init__(group, context, folded)
        self.context = context
        self.summary = QLabel()
        self.summary.setObjectName("hint")
        self.summary.setWordWrap(True)
        self.body.layout().insertWidget(0, self.summary)
        rigs.known.learned.connect(self._learned)

    def _model(self):
        ids = getattr(self.context, "ids", [])
        scene = self.context.doc.data["scene"]
        return rigs.model_of(scene, ids[-1]) if ids and ids[-1] in scene else None

    def show_values(self, item):
        super().show_values(item)
        self._show()

    def _learned(self, model):
        if model == self._model():
            self._show()

    def _show(self):
        model = self._model()
        self.summary.setText("\n".join(summary(rigs.of(model), self.values.get("Type", "Auto"))) if model else "")


def summary(rig, chosen="Auto"):
    """Строки сводки: тип и каждая нужная (и найденная) цепочка — ✓ с костями или ✗."""
    if not rig:
        return [str(tr("rig.unknown"))]
    kind = rig["kind"] if chosen in ("", "Auto") else chosen
    head = str(tr("rig.kind_auto" if chosen in ("", "Auto") else "rig.kind_chosen", tr(f"rig.{kind}"), tr(f"rig.{rig['kind']}")))
    chains = rig.get("chains", {})
    names = list(NEEDS.get(kind, ())) + [c for c in chains if c not in NEEDS.get(kind, ())]
    rows = [f"✓ {c} — {', '.join(chains[c])}" if c in chains else f"✗ {c} — {tr('rig.missing')}" for c in names]
    return [head, *rows]
