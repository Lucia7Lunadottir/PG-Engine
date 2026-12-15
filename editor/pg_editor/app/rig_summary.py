"""Сводка о скелете модели словами: сколько костей найдено и чего не хватает для переноса анимаций."""
from ..core.anim import rigs
from ..core.anim.rigs import NEEDS
from ..kit import tr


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
