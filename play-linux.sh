#!/usr/bin/env bash
# Keep mod files, settings and saves separate from the Steam installation.
set -euo pipefail
project="$(cd -- "$(dirname -- "$0")" && pwd)"
game="${POLYTOPIA_DIR:-$HOME/.steam/steam/steamapps/common/The Battle of Polytopia}"
runtime="$project/.play-linux"
archive="$project/dist/PenguinLogistics.polymod"
if [[ ! -f "$game/Polytopia.x86_64" || ! -f "$game/version.txt" ]]; then
    echo '未找到游戏。请将 POLYTOPIA_DIR 设为 Steam 版游戏的安装目录。' >&2
    exit 1
fi
if [[ "$(tr -d '\r\n' < "$game/version.txt")" != "2.18.3.16970" ]]; then
    echo '本启动脚本仅验证过 2.18.3.16970，请先核对新版本与加载器的兼容性。' >&2
    exit 1
fi
if [[ "${1:-}" == --previous ]]; then
    shift
    archive="$project/dist/0.1.0/PenguinLogistics.polymod"
    [[ -f "$archive" ]] || { echo "找不到旧版 Mod 包 $archive" >&2; exit 1; }
    echo '正在使用 0.1.0 版继续旧对局。'
elif [[ "${1:-}" == --v0.1.1 || "${1:-}" == --v0.2.0 || "${1:-}" == --v0.2.1 || "${1:-}" == --v0.3.0 || "${1:-}" == --v0.4.0 || "${1:-}" == --v0.5.0 || "${1:-}" == --v0.6.0 || "${1:-}" == --v0.7.0 || "${1:-}" == --v0.7.1 || "${1:-}" == --v0.8.0 ]]; then
    version="${1#--v}"
    shift
    archive="$project/dist/$version/PenguinLogistics.polymod"
    [[ -f "$archive" ]] || { echo "找不到旧版 Mod 包 $archive" >&2; exit 1; }
    echo "正在使用 $version 版继续旧对局。"
elif [[ ! -f "$archive" ]]; then
    python3 "$project/build.py"
fi
umask 077
mkdir -p "$runtime"/{downloads,BepInEx/config,BepInEx/plugins,Mods,home/.steam}
cd "$runtime"
exec 9>.launch.lock
flock -n 9 || { echo '本目录的游戏已经在运行。' >&2; exit 1; }

fetch_checked() {
    local file="$1" digest="$2" url="$3"
    if ! echo "$digest  $file" | sha256sum --check --status 2>/dev/null; then
        curl --fail --location --retry 2 --show-error --output "$file.part" "$url"
        echo "$digest  $file.part" | sha256sum --check
        mv "$file.part" "$file"
    fi
}
fetch_checked downloads/be794.zip c6ad2a5e26135a683cb80d277ff0e0087784add040c86f27779031211dcb7f7a \
    'https://builds.bepinex.dev/projects/bepinex_be/794/BepInEx-Unity.IL2CPP-linux-x64-6.0.0-be.794%2B54792c7.zip'
fetch_checked BepInEx/plugins/PolyMod.dll 4c8af78bb467c0e856e84645da52f9b206792a86d483345b0f875062f7435301 \
    'https://github.com/PolyModdingTeam/PolyMod/releases/download/v2.0.0/PolyMod.dll'
if [[ ! -e .installed-794 ]]; then
    unzip -oq downloads/be794.zip
    chmod +x run_bepinex.sh
    touch .installed-794
fi

# Doorstop resolves the path of the executable. Link the data, keep the tiny executable local.
game="$(realpath "$game")"
cp "$game/Polytopia.x86_64" .
for f in Polytopia_Data GameAssembly.so UnityPlayer.so libdecor-0.so.0 libdecor-cairo.so version.txt; do
    [[ ! -e "$game/$f" ]] || ln -sfnT "$game/$f" "$f"
done
cp "$archive" Mods/
if [[ ! -e BepInEx/config/BepInEx.cfg ]]; then
    printf '[Logging]\nUnityLogListening = false\n' > BepInEx/config/BepInEx.cfg
fi
if [[ ! -e PolyMod.json ]]; then
    printf '{"skipLaunchData":true}\n' > PolyMod.json
fi

# Steam still authenticates the installed game. Unity gets a separate preferences directory.
for f in sdk64 steam.pid; do
    [[ ! -e "$HOME/.steam/$f" ]] || ln -sfnT "$HOME/.steam/$f" "home/.steam/$f"
done
export HOME="$runtime/home" XDG_CONFIG_HOME="$runtime/home/.config" XDG_DATA_HOME="$runtime/home/.local/share"
export SteamAppId=874390 SteamGameId=874390 DOTNET_gcConcurrent=0
ulimit -c 0
echo '启动企鹅物流。首次启动需等待 BepInEx 生成游戏接口。'
# A native Linux loader crash can happen before PolyMod has read any game data.
# Never restart an active match or retry a normal quit.
for attempt in 1 2 3 4; do
    status=0
    ./run_bepinex.sh ./Polytopia.x86_64 "$@" 2>&1 | tee launch.log || status=$?
    if (( status != 139 && status != 134 )) || grep -q 'Loaded all mods' launch.log || (( attempt == 4 )); then
        exit "$status"
    fi
    echo "加载器初始化意外退出，正在重试 ($attempt/3)。" >&2
done
