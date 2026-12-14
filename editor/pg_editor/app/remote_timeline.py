"""Команды пульта для окна Timeline (оно на C#: engine/src/PG.Editor/Timeline/TimelineWindow.cs): какой файл открыт,
показать момент в сцене, ручки конца Tween. Сами дела делает app/timeline.py."""
import json

from .remote_base import command


class TimelineCommands:
    @command
    def timeline_shown(self):
        """Which timeline file the Timeline window shows now (opened from Project or the selected Director's): {path}; empty — none."""
        path = self.window.links.timelines.path
        return {"path": str(path) if path else ""}

    @command
    def timeline_tween_end(self, track, item, on):
        """Let the Scene handles (W, E, R) edit the end point of a Tween clip of the open timeline; on=false — handles move objects again."""
        self.window.links.timelines.tween_end(int(track), int(item), bool(on))

    @command
    def timeline_preview(self, timeline, time, playing=False):
        """Show this moment of a timeline (its file as JSON text) in the Scene and Game views, like dragging the playhead.
        playing — the timeline is being played, not scrubbed: sounds are heard."""
        self.window.links.timelines.preview(json.loads(timeline), float(time), bool(playing))
