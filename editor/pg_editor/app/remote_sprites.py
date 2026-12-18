"""Команды пульта для «Редактора спрайтов» (окно на C#: engine/src/PG.Editor/Sprites/SpriteEditorWindow.cs)."""
from .remote_base import command, edit


class SpritesCommands:
    @command
    def sprites_open(self, picture):
        """Open the Sprite Editor for a picture (path from the project folder)."""
        return self.window.sprite_editor.open(picture)

    @command
    def sprites_state(self):
        """What the Sprite Editor shows: the picture, its size in pixels, the sprites cut from it, the pivot names."""
        return self.window.sprite_editor.state()

    @edit
    def sprites_slice_grid(self, columns, rows):
        """Cut the picture into a columns × rows grid (replaces the sprites it had)."""
        return self.window.sprite_editor.slice_grid(columns, rows)

    @edit
    def sprites_slice_cell_size(self, width, height):
        """Cut the picture into cells of this size in pixels."""
        return self.window.sprite_editor.slice_cell_size(width, height)

    @edit
    def sprites_slice_by_transparency(self):
        """Every shape on a transparent background becomes its own sprite."""
        return self.window.sprite_editor.slice_by_transparency()

    @edit
    def sprites_rename(self, name, new_name):
        """Rename a sprite; sprites in the scene that show it follow. False — the name is empty or taken."""
        return self.window.sprite_editor.rename(name, new_name)

    @edit
    def sprites_pivot(self, name, pivot):
        """Set a sprite's pivot by name: Center, Bottom, Top, Left, Right, BottomLeft, BottomRight, TopLeft, TopRight."""
        return self.window.sprite_editor.set_pivot(name, pivot)

    @edit
    def sprites_clear(self):
        """Remove every sprite cut from the picture."""
        return self.window.sprite_editor.clear()

    @edit
    def sprites_create(self, name):
        """Put the sprite into the scene: a new object with a SpriteRenderer showing it. Returns its id."""
        return self.window.sprite_editor.create(name)
