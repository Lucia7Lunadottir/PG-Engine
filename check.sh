#!/bin/sh
# Проверить весь проект. Ничего не показывает на экране.
set -e
cd "$(dirname "$(readlink -f "$0")")"
export PYTHONDONTWRITEBYTECODE=1
# файлы тестов раздаются свободным ядрам; самые большие — первыми, чтобы не ждать их в конце
# временное — на диск: /tmp у многих в оперативной памяти, а тесты занимают гигабайты
mkdir -p "$HOME/.cache/pg-engine-tests"
out=$(mktemp -d -p "$HOME/.cache/pg-engine-tests")
trap 'rm -rf "$out"' EXIT
mkdir "$out/tmp"
export TMPDIR="$out/tmp"
ls -S editor/tests/test_*.py | xargs -P "${PG_JOBS:-6}" -I{} sh -c '
    log="$1/$(basename "$2").log"
    made="$1/t-$(basename "$2" .py)"
    # тесты пишут гигабайты: если места почти нет, лучше остановиться, чем уронить систему
    [ "$(df -Pk "$1" | awk "NR == 2 { print \$4 }")" -gt 8000000 ] || { echo "мало места на диске: $2 не запущен"; exit 1; }
    timeout 900 python3 -m pytest -q -p no:cacheprovider -W ignore --basetemp="$made" "$2" > "$log" 2>&1; code=$?
    rm -rf "$made"
    [ $code -eq 0 ] || [ $code -eq 5 ] || { cat "$log"; exit 1; }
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
dotnet test engine/tests/PG.Import.Tests -v quiet --nologo
dotnet test engine/tests/PG.Navigation.Tests -v quiet --nologo
dotnet test engine/tests/PG.Particles.Tests -v quiet --nologo
dotnet test engine/tests/PG.LogicGraph.Tests -v quiet --nologo
echo "Всё в порядке."
