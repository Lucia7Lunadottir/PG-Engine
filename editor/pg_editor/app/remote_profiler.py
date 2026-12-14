"""Команда пульта для окна «Профайлер» (оно на C#: engine/src/PG.Editor/Profiling/ProfilerWindow.cs)."""
from .remote_base import command


class ProfilerCommands:
    @command
    def profiler_reports(self):
        """Profiler reports of the running game that arrived since the last call: {run, reports: [{frames, parts, memory, …}]}. run changes when the game is started again."""
        return self.window.profiler.reports()
