"""Команда пульта для окна «Профайлер» (оно на C#: engine/src/PG.Editor/Profiling/ProfilerWindow.cs)."""
from .remote_base import command


class ProfilerCommands:
    @command
    def profiler_reports(self):
        """Profiler reports of the running game that arrived since the last call: {run, reports: [{frames, parts, memory, …}]}. run changes when the game is started again."""
        return self.window.profiler.reports()

    @command
    def profiler_recent(self, count=5):
        """Last profiler reports of the running game, without taking them from the Profiler window: {run, reports}. Opens the Profiler tab first (the engine measures only while it is visible)."""
        dock = self.window.docks["profiler"]
        if not self.window.profiler.seen:
            dock.show()
            dock.raise_()
        return {"run": self.window.profiler.run, "reports": self.window.profiler.recent[-int(count):]}

    @command
    def scene_frames(self):
        """Scene view timing: milliseconds from asking the engine for a frame to getting it, over the last 240 frames — {frames, median_ms, worst_ms, fps}. The Scene asks only when something changed (camera moved, an edit), so this is its fps while the camera moves."""
        return self.window.viewport.timing.report()

    @command
    def game_frames(self):
        """Game view over the last 3 s: frames per second received from the engine and actually painted by the window (the FPS in its corner counts received)."""
        return {**self.window.game_view.truth.report(), "corner_fps": self.window.game_view.fps}

    @command
    def show_tab(self, name):
        """Show and raise a dock tab of the editor window by its id (profiler, console, project, animation, mixer, texts…); game or scene — the middle tab."""
        if name in ("game", "scene"):
            self.window.tabs.setCurrentWidget(self.window.game_view if name == "game" else self.window.scene_page)
            return sorted(self.window.docks)
        dock = self.window.docks[name]
        dock.show()
        dock.raise_()
        return sorted(self.window.docks)
