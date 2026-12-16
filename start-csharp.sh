#!/bin/sh
# Редактор на C# (проба, без Python и Qt): docs/plan/CSHARP_SHELL.md.
# Без аргумента — последний открытый проект из лаунчера; можно указать папку проекта: ./start-csharp.sh "/путь/к/проекту".
# Движок не собран — сначала собирается (engine/build.sh).
here="$(dirname "$(readlink -f "$0")")"
host="$here/engine/src/PG.EditorHost/bin/Release/net10.0/linux-x64/PG.EditorHost.dll"
[ -f "$host" ] || sh "$here/engine/build.sh" || exit 1
project="$1"
if [ -z "$project" ]; then
    store="${XDG_DATA_HOME:-$HOME/.local/share}/pg-engine/projects.json"
    project=$(python3 -c "import json,sys; p=json.load(open(sys.argv[1])); p=[x for x in p if x.get('path')]; print(max(p, key=lambda x: x.get('opened', 0))['path'] if p else '')" "$store" 2>/dev/null)
fi
[ -n "$project" ] || { echo "Укажи папку проекта: ./start-csharp.sh \"/путь/к/проекту\""; exit 1; }
exec dotnet "$host" --shell "$project"
