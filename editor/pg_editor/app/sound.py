"""Связывает звук в редакторе: прослушивание, микшер, кнопку «без звука»."""
from pathlib import Path

from PyQt6.QtCore import QObject

from ..core.assets import asset_meta
from ..core import audio_mixer, presets
from ..engine.sound import SoundLink

SUFFIXES = (".wav", ".mp3", ".ogg", ".flac")


class SoundActions(QObject):
    def __init__(self, window):
        super().__init__(window)
        self.window = window
        self.doc = window.doc
        self.link = SoundLink()
        self.view = None
        self.playing = ""
        window.inspector.listen = self.listen
        self.link.at.connect(self._at)
        self.link.looked.connect(lambda answer: self.view and self.view.show_look(answer))
        window.workspace.project_opened.connect(lambda _folder: self._load())
        window.workspace.saving.connect(self._save)
        window.doc.loaded.connect(self._load)
        self._load()

    # --- микшер -------------------------------------------------------------------------
    def _load(self):
        """Сцену открыли заново — группы остаются теми же."""
        self.doc.data["mixer"] = audio_mixer.load(self.window.workspace.project)
        self.saved = audio_mixer.as_list(self.doc.data["mixer"])
        self.window.mixer.refresh()
        for engine in (self.window.engine, self.window.play.session):
            if engine:
                engine.send(type="mixer", groups=self.saved)

    def _save(self):
        groups = audio_mixer.as_list(self.doc.data["mixer"])
        if self.window.workspace.project and groups != self.saved:
            audio_mixer.save(self.window.workspace.project, self.doc.data["mixer"])
            self.saved = groups

    # --- послушать ------------------------------------------------------------------------
    def listen(self, path, start=0.0):
        """Тот же файл ещё раз — остановить."""
        if path == self.playing and start == 0.0:
            return self.link.silence()
        self.playing = path
        self.link.play(path, start)

    def _at(self, seconds):
        if seconds < 0:
            self.playing = ""
        if self.view:
            self.view.show_at(seconds if not self.playing or self.playing == self.view.path else -1.0)

    def show_file(self, path):
        """Щёлкнули по звуку в «Проекте»."""
        if Path(path).suffix.lower() not in SUFFIXES or not Path(path).is_file():
            return
        meta = asset_meta.read(path)
        loop = tuple(float(v) if isinstance(v := meta.get(k), (int, float)) else 0.0 for k in ("loop_start", "loop_end"))
        view = self.window.inspector.show_sound(path, loop)
        if view is None:
            return
        self.view = view
        view.destroyed.connect(lambda: self.view is view and setattr(self, "view", None))
        view.play_wanted.connect(self.play)
        view.stop_wanted.connect(self.link.silence)
        view.look_wanted.connect(self.link.look)
        view.loop_changed.connect(self.set_loop)
        view.ask()

    def play(self, path, start, loop):
        self.playing = path
        self.link.play(path, start, loop)

    def set_loop(self, path, start, end):
        """Метки лежат в паспорте файла: действуют везде, где он играет по кругу."""
        try:
            asset_meta.write(path, loop_start=start, loop_end=end)
        except OSError as error:
            self.window.workspace.error("file.save_failed", error)

    def place(self, path, point):
        """Бросили звук на сцену: объект, который его играет."""
        item = presets.make(self.doc, "sound")
        item["name"] = Path(path).stem
        item["components"]["AudioSource"]["Clip"] = Path(path).resolve().relative_to(Path(self.window.workspace.project).resolve()).as_posix()
        if point is not None:
            item["components"]["Transform"]["Position"] = [point.x(), point.y(), point.z()]
        return presets.add(self.doc, item)

    def stop(self):
        self.link.stop()
