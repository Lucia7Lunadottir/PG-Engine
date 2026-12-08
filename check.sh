#!/bin/sh
# Проверить весь проект. Ничего не показывает на экране.
set -e
cd "$(dirname "$(readlink -f "$0")")"
export PYTHONDONTWRITEBYTECODE=1
# файлы тестов раздаются свободным ядрам; самые большие — первыми, чтобы не ждать их в конце
out=$(mktemp -d)
trap 'rm -rf "$out"' EXIT
ls -S editor/tests/test_*.py | xargs -P "${PG_JOBS:-6}" -I{} sh -c '
    log="$1/$(basename "$2").log"
    timeout 900 python3 -m pytest -q -p no:cacheprovider -W ignore --basetemp="$1/t-$(basename "$2" .py)" "$2" > "$log" 2>&1 || { [ $? -eq 5 ] || { cat "$log"; exit 1; }; }
' _ "$out" {}
tail -qn1 "$out"/*.log | awk '{ for (i = 1; i < NF; i++) if ($(i + 1) ~ /^passed/) n += $i } END { print n " passed" }'
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
dotnet test engine/tests/PG.Core.Tests -v quiet --nologo
dotnet test engine/tests/PG.Ui.Tests -v quiet --nologo
dotnet test engine/tests/PG.Game.Tests -v quiet --nologo
dotnet test engine/tests/PG.Devices.Tests -v quiet --nologo
dotnet test engine/tests/PG.Editor.Tests -v quiet --nologo
dotnet test engine/tests/PG.Physics.Tests -v quiet --nologo
dotnet test engine/tests/PG.Audio.Tests -v quiet --nologo
dotnet test engine/tests/PG.Navigation.Tests -v quiet --nologo
dotnet test engine/tests/PG.Particles.Tests -v quiet --nologo
echo "Всё в порядке."
