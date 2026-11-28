#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/upstream"
.venv/bin/python -I tools/ability_test.py --character IRONCLAD --ckpt weights/files_v6/ironclad_ema_v24782.pt --asc 10-10 --runs 5 --seeds-file seeds/R1.json --envs 1 --device cpu --out out/aid_smoke --req-extra '{"obs_format":28,"loop_cut":true,"stall_turns":20}'
