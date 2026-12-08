#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
root="$PWD"
src="$root/upstream/game-v0.114.0"
work="$root/.hinamori-probe"
input="${1:?再現ログを指定してください}"
out="${2:-$root/results/replay-$(date +%Y%m%d-%H%M%S)}"
exec 9>"$work.training.lock"
flock -n 9 || { echo "雛森の学習または計測が実行中です"; exit 1; }
test -f "$input"
test -x "$src/.venv/bin/python"
export PATH="$HOME/.dotnet:$PATH"
bash hinamori_probe.sh catalog v0.114.0 9>&-
# Copy Python sources so their repository-relative catalog and DLL paths
# resolve to the same isolated engine, not the vanilla installation.
rsync -a --checksum --exclude __pycache__ "$src/python/" "$work/python/"
mkdir -p "$work/tools"
cp "$src/tools/ability_test.py" "$work/tools/"
export HINAMORI_LOCALE_DIR="$root/Manager/localization/HinamoriMod"
export HINAMORI_PROBE_DATA="$work/userdata"
export HINAMORI_MOD_DIR="$STS2_DIR/mods/HinamoriMod"
base="${BASELIB_DIR:-}"
if [[ -z "$base" ]]; then
  base="$(find "$STS2_DIR/../../workshop/content/2868840" -name BaseLib.dll -printf '%h\n' | head -n 1)"
fi
export HINAMORI_BASELIB_DIR="$(realpath "$base")"
export HINAMORI_MOD_DIR="$(realpath "$HINAMORI_MOD_DIR")"
test -f "$HINAMORI_BASELIB_DIR/BaseLib.dll"
timeout 20m "$src/.venv/bin/python" -I "$root/hinamori_replay.py" "$work" "$input" "$out" 9>&-
