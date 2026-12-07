"""Основа команд пульта: как команду объявить и чем она отказывает."""

COMMANDS = {}


class RemoteError(ValueError):
    """Понятная агенту причина отказа."""


def command(method):
    COMMANDS[method.__name__] = method
    return method


def edit(method):
    """Команда, которая меняет сцену."""
    method.edits = True
    return command(method)
