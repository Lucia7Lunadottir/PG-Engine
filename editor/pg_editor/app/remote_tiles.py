"""Команды пульта для окна «Палитра плиток» (оно на C#: engine/src/PG.Editor/Tiles/TilePaletteWindow.cs)."""
from .remote_base import command


class TilesCommands:
    @command
    def tiles_state(self):
        """What the Tile Palette shows: the tilemap name, a picture per tile (left to right, top to bottom), columns, the chosen tile; hint — why it is empty."""
        return self.window.tile_palette.state()

    @command
    def tiles_pick(self, tile):
        """Paint with this tile: the Tiles tool takes it (and becomes the current tool)."""
        return self.window.tile_palette.pick(tile)

    @command
    def tiles_palette(self):
        """Open the Tile Palette window."""
        self.window.tile_palette.open()
        return True
