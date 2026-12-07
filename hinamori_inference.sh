#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
root="$PWD"
src="$root/upstream/game-v0.114.0"
work="$root/.hinamori-probe"
runs="${1:-5}"
asc="${2:-0}"
device="${3:-cpu}"
ckpt="${4:-$root/upstream/weights/files_v6/ironclad_ema_v24782.pt}"
exec 9>"$work.training.lock"
flock -n 9 || { echo "雛森の学習または計測が実行中です"; exit 1; }
test -f "$ckpt"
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
out="${5:-$root/results/hinamori-transfer-$(date +%Y%m%d-%H%M%S)}"
echo "Results: $out"
AIDEFECT_EVAL_ENGINE="$work" "$src/.venv/bin/python" -I "$root/ai_evaluation.py" \
  --character HINAMORIMOD-HINAMORI_MOD --ckpt "$ckpt" \
  --asc "$asc-$asc" --runs "$runs" --envs 1 --device "$device" \
  --seed-prefix "${6:-HINATRANS}" --out "$out" \
  --req-extra '{"obs_format":28,"loop_cut":true,"stall_turns":20}' 9>&-
"$src/.venv/bin/python" - "$out" "$runs" <<'PY'
import json, sys
from pathlib import Path
rows = [json.loads(line) for f in Path(sys.argv[1]).glob("runs_s*.jsonl") for line in f.read_text().splitlines() if line.strip()]
print(f"雛森・既存モデル推論: {len(rows)}/{sys.argv[2]} ラン, {sum(bool(r.get('win')) for r in rows)} 勝")
for r in rows:
    print({k:r[k] for k in ("seed","win","floor","pos","stuck","error","steps") if k in r})
if len(rows) != int(sys.argv[2]):
    raise SystemExit("Incomplete evaluation")
PY
