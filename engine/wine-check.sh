#!/bin/bash
# Проверить собранную игру для Windows под Wine — без окна, на этом же Linux: она проходит все сцены, как проверка сборки.
#   engine/wine-check.sh "<папка игры>" [секунд]     Direct3D — через DXVK и vkd3d из Proton (как у игрока на Steam Deck)
# Свой префикс Wine (dist/wine/pfx в папке движка): ни экран, ни настройки Wine не трогаются. Ответ — в последней строке: exit 0.
set -u
game="$1"; seconds="${2:-300}"
export WINEPREFIX="$(cd "$(dirname "$0")/.." && pwd)/dist/wine/pfx" WINEDEBUG=-all PG_SILENT=1
unset DISPLAY WAYLAND_DISPLAY                                  # окна нет и быть не может
[ -d "$WINEPREFIX" ] || WINEDLLOVERRIDES="mshtml,winemenubuilder.exe=" wineboot -i >/dev/null 2>&1
proton=$(ls -d "$HOME"/.local/share/Steam/compatibilitytools.d/*/files/lib/wine 2>/dev/null | head -1)
if [ -n "$proton" ]; then
    cp --remove-destination "$proton"/dxvk/x86_64-windows/{dxgi,d3d11,d3d10core}.dll "$proton"/vkd3d-proton/x86_64-windows/d3d12*.dll "$WINEPREFIX/drive_c/windows/system32/"
    export WINEDLLOVERRIDES="mshtml,winemenubuilder.exe=;dxgi,d3d11,d3d10core,d3d12,d3d12core,d3dcompiler_47=n"
fi
cd "$game" || exit 1
exe=$(ls *.exe | head -1)
timeout -k 5 "$seconds" wine "$exe" --player Data --check 2>&1 | grep -vE "^(info|warn):"
echo "exit ${PIPESTATUS[0]}"
