"""Команды пульта для окна «Языки» (оно на C#: engine/src/PG.Editor/Texts/TextsWindow.cs)."""
from .remote_base import RemoteError, command, edit


class TextsCommands:
    @property
    def _texts(self):
        return self.window.texts

    def _named(self, name):
        if not str(name).strip():
            raise RemoteError("a name is needed")
        return str(name).strip()

    @command
    def texts_state(self):
        """What the Languages window shows: the tables, the open one with its languages and rows, repeated keys, the chosen row, the preview language."""
        return self._texts.state()

    @command
    def texts_open(self, file):
        """Open a translation table by its file path."""
        if file not in self.doc.data["texts"]:
            raise RemoteError(f"no table {file}")
        self._texts.open(file)

    @command
    def texts_pick(self, row):
        """Choose a row of the open table (−1 — none): its key is shown on all languages at the side."""
        self._texts.pick(int(row) if int(row) >= 0 else None)

    @command
    def texts_preview(self, language):
        """The language the editor shows the game in (empty — the player's language)."""
        self._texts.preview_changed.emit(str(language or ""))

    @edit
    def texts_put(self, row, column, value, merge=""):
        """Write a cell of the open table: column 0 is the key, then the languages. merge — one undo for typing in one field."""
        return self._texts.put(int(row), int(column), str(value), str(merge) or None)

    @edit
    def texts_new_table(self, name):
        """Create a translation table (a CSV in Localization) and open it."""
        self._texts.new_table.emit(self._named(name))

    @edit
    def texts_new_key(self, name):
        """Add a key to the open table; an existing key is just shown."""
        self._texts.create_key(self._named(name))

    @edit
    def texts_new_language(self, name):
        """Add a language column to the open table."""
        self._texts.add_language(self._named(name))

    @edit
    def texts_remove(self, rows):
        """Remove rows (keys) of the open table by their numbers."""
        self._texts.remove([int(row) for row in rows])

    @edit
    def texts_remove_language(self, name):
        """Remove a language column of the open table."""
        if name not in self._texts.table["languages"]:
            raise RemoteError(f"no language {name}")
        self._texts.remove_language(name)
