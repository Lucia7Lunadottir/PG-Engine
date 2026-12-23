"""Частота экрана окна «Игра»: PG_SCREEN_RATE для замеров без окна (там экран всегда 60)."""
from pg_editor.scene.game_screens import screen_rate


class Screen:
    def __init__(self, rate):
        self.rate = rate

    def refreshRate(self):
        return self.rate


def test_the_screen_says_its_rate(monkeypatch):
    monkeypatch.delenv("PG_SCREEN_RATE", raising=False)
    assert screen_rate(Screen(144.0), 240) == 144


def test_the_variable_wins(monkeypatch):
    monkeypatch.setenv("PG_SCREEN_RATE", "165")
    assert screen_rate(Screen(60.0), 240) == 165


def test_no_screen_means_the_highest(monkeypatch):
    monkeypatch.delenv("PG_SCREEN_RATE", raising=False)
    assert screen_rate(None, 240) == 240
