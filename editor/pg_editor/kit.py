"""Единственное место, где редактор знает про equestria-qt-kit (темы и переводы)."""
from pathlib import Path
import sys

APP_ID = "pg-engine"
ROOT = Path(__file__).resolve().parent
_checkout = ROOT.parents[2] / "equestria-packages/opt/equestria-os/equestria-qt-kit"
if (_checkout / "equestria_kit/live_i18n.py").is_file():
    sys.path.insert(0, str(_checkout))

from equestria_kit import live_i18n, qt, themes  # noqa: E402,F401

catalog = live_i18n.Catalog(APP_ID, __file__)
tr = catalog.tr
call = live_i18n.call
