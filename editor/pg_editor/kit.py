"""Единственное место, где редактор знает про equestria-qt-kit (темы и переводы)."""
from importlib.util import find_spec
from pathlib import Path
import sys

APP_ID = "pg-engine"
ROOT = Path(__file__).resolve().parent
_checkout = ROOT.parents[2] / "equestria-packages/opt/equestria-os/equestria-qt-kit"
if (_checkout / "equestria_kit/live_i18n.py").is_file():
    sys.path.insert(0, str(_checkout))
elif find_spec("equestria_kit") is None:            # не Equestria OS: своя копия
    sys.path.insert(0, str(ROOT.parent / "vendor"))

from equestria_kit import live_i18n, qt, themes  # noqa: E402,F401

catalog = live_i18n.Catalog(APP_ID, __file__)
tr = catalog.tr
call = live_i18n.call
