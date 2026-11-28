#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
V=v0.113.1
G="${STS2_DIR:-/mnt/c/Program Files (x86)/Steam/steamapps/common/Slay the Spire 2}"
for cmd in git rsync gh dotnet python3.12; do command -v "$cmd" >/dev/null || { echo "Missing: $cmd" >&2; exit 1; }; done
test -d "$G/data_sts2_windows_x86_64"
test -f "$G/SlayTheSpire2.pck"
if [ ! -d upstream/.git ]; then git clone https://github.com/hmty-CHEN/AlphaDefect-Public.git upstream; fi
git -C upstream checkout --detach f77831b6ea77b8ece32daf1912154ae081da875c
cd upstream
D="$HOME/.local/share/sls2/game/$V"
mkdir -p "$D"
rsync -a "$G/data_sts2_windows_x86_64/" "$D/"
python3.12 -I tools/extract_pck.py "$G/SlayTheSpire2.pck" "$D/res" localization/eng/ localization/zhs/ localization/completion.json
dotnet build engine/Sts2Headless -c Release -p:Sts2GameVersion="$V"
dotnet engine/Sts2Headless/bin/Release/net9.0/Sts2Headless.dll selfcheck
python3.12 -m venv .venv
.venv/bin/pip install numpy torch
gh release download weights-v6 -R hmty-CHEN/AlphaDefect-Public -D weights/files_v6 --skip-existing
(cd weights/files_v6 && sha256sum -c ../SHA256SUMS_v6.txt)
