#!/bin/sh
# Запустить редактор. Движок собирается сам, если его исходники изменились.
here="$(dirname "$(readlink -f "$0")")"
host="$here/engine/src/PG.EditorHost/bin/Release/net10.0/linux-x64/PG.EditorHost.dll"
if [ ! -f "$host" ] || [ -n "$(find "$here/engine/src" \( -name bin -o -name obj \) -prune -o -type f -newer "$host" -print -quit)" ]; then
    echo "Собираю движок…"
    "$here/engine/build.sh" || echo "Движок не собрался: редактор покажет упрощённую сцену."
    [ -f "$host" ] && touch "$host"
fi
exec python3 "$here/editor/main.py" "$@"
