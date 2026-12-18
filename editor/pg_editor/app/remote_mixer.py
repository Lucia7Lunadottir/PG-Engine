"""Команды пульта для окна «Микшер» (оно на C#: engine/src/PG.Editor/Mixer/MixerWindow.cs)."""
from ..core import audio_mixer
from .remote_base import RemoteError, command, edit


class MixerCommands:
    def _group(self, name):
        if name not in self.doc.data["mixer"]:
            raise RemoteError(f"no mixer group {name}")
        return name

    @command
    def mixer_state(self):
        """Mixer groups in order: volume, mute, solo, the effects that are on with their knobs, the effects menu."""
        return self.window.mixer.state()

    @command
    def mixer_levels(self):
        """How loud each group is right now in the running game: {group: level}."""
        return self.window.mixer.levels

    @edit
    def mixer_new(self, name):
        """Add a mixer group; a taken name gets a number. Returns the name."""
        if not str(name).strip():
            raise RemoteError("a group needs a name")
        return audio_mixer.add(self.doc, str(name).strip())

    @edit
    def mixer_remove(self, name):
        """Remove a mixer group; its children go to its parent."""
        audio_mixer.remove(self.doc, self._group(name))

    @edit
    def mixer_change(self, name, values, merge=""):
        """Change fields of a group (volume, mute, solo, zones, duck_by, effect knobs). merge — one undo for a whole drag."""
        allowed = {key: value for key, value in dict(values).items() if key in audio_mixer.DEFAULTS}
        self.window.mixer.change(self._group(name), allowed, str(merge) or None)

    @edit
    def mixer_effect(self, name, effect, on):
        """Turn an effect of a group on (with usual values) or off."""
        if effect not in audio_mixer.EFFECTS:
            raise RemoteError(f"effects are: {', '.join(audio_mixer.EFFECTS)}")
        self.window.mixer.turn(self._group(name), effect, bool(on))
