"""Команды пульта для окна «Кости спрайта» (окно на C#: engine/src/PG.Editor/Bones/SpriteBonesWindow.cs)."""
from .remote_base import command, edit


class BonesCommands:
    @command
    def bones_open(self, id=None):
        """Open the Sprite Bones window for the sprite with SpriteSkin (entity id, or the selected one)."""
        return self.window.sprite_bones.open(id)

    @command
    def bones_state(self):
        """What the Sprite Bones window shows: the sprite, its picture piece and its Bone2D bones in pixels of the piece."""
        return self.window.sprite_bones.state()

    @command
    def bones_choose(self, id):
        """Choose a bone: the next drawn bone grows from it. Empty id - from the sprite itself."""
        return self.window.sprite_bones.choose(id)

    @edit
    def bones_add(self, start, end):
        """Add a Bone2D from start to end (pixels of the sprite piece, from its top left corner). Returns its id."""
        return self.window.sprite_bones.add(start, end)

    @edit
    def bones_delete(self):
        """Delete the chosen bone with its children."""
        return self.window.sprite_bones.delete()

    @edit
    def bones_rebind(self):
        """Make the current pose of the bones their rest pose. Returns how many bones."""
        return self.window.sprite_bones.rebind()

    @edit
    def bones_reset(self):
        """Put the bones back into their rest pose. Returns how many bones."""
        return self.window.sprite_bones.reset()
