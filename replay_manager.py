"""GUI bridge for recorded Hinamori runs."""
import json
import os
import subprocess
import sys
import uuid
from pathlib import Path

ROOT = Path(__file__).resolve().parent
RESULTS = ROOT / "results"

def emit(value):
    print(json.dumps(value, ensure_ascii=False), flush=True)

def records():
    rows = []
    for path in sorted(RESULTS.glob("*/training_errors.jsonl")):
        for line in path.read_text(encoding="utf-8").splitlines():
            try:
                row = json.loads(line)
                rep = row.get("reproduction", {})
                if not isinstance(rep, dict) or not rep.get("actions") or not isinstance(rep.get("req"), dict):
                    continue
                if rep["req"].get("character") != "HINAMORIMOD-HINAMORI_MOD":
                    continue
                rows.append(dict(model=path.parent.name, date=row.get("date"), version=row.get("version"), floor=row.get("floor"), seed=rep["req"].get("seed"), message=row.get("message"), count=len(rep["actions"]), reproduction=rep))
            except (ValueError, TypeError, AttributeError):
                continue
    return sorted(rows, key=lambda r: str(r["date"]), reverse=True)

def main():
    cmd = sys.argv[1]
    if cmd == "list":
        emit([{k:v for k,v in r.items() if k != "reproduction"} for r in records()])
    elif cmd == "run":
        model, date, seed, game = sys.argv[2:6]
        matches = [r for r in records() if (r["model"], str(r["date"]), r["seed"]) == (model,date,seed)]
        if len(matches) != 1:
            raise ValueError("再現対象を一意に特定できません")
        out = RESULTS / ("replay-" + uuid.uuid4().hex)
        source = RESULTS / (out.name + ".input.json")
        source.write_text(json.dumps(matches[0]["reproduction"], ensure_ascii=False), encoding="utf-8")
        env = dict(os.environ, STS2_DIR=game)
        log = RESULTS / (out.name + ".log")
        with log.open("w", encoding="utf-8") as raw:
            with subprocess.Popen(["bash", str(ROOT/"hinamori_replay.sh"), str(source), str(out)], cwd=ROOT, env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, errors="replace") as proc:
                for line in proc.stdout:
                    raw.write(line)
                    raw.flush()
                    if line.startswith(("再現中：", "再現結果：")):
                        emit({"progress":line.strip()})
                code = proc.wait()
        emit({"path":str(out), "log":str(log), "exit_code":code, "summary":json.loads((out/"summary.json").read_text(encoding="utf-8")) if (out/"summary.json").exists() else None})
    elif cmd == "saved":
        emit([str(p.parent) for p in sorted(RESULTS.glob("replay-*/summary.json"), key=lambda p:p.stat().st_mtime, reverse=True)])
    elif cmd in ("summary", "step"):
        folder = Path(sys.argv[2]).resolve()
        if folder.parent != RESULTS.resolve() or not folder.name.startswith("replay-"):
            raise ValueError("保存先が不正です")
        if cmd == "summary":
            emit(json.loads((folder/"summary.json").read_text(encoding="utf-8")))
        else:
            n = int(sys.argv[3])
            with (folder/"trace.jsonl").open(encoding="utf-8") as f:
                for i,line in enumerate(f,1):
                    if i == n:
                        emit(json.loads(line))
                        return
            raise ValueError("指定行動がありません")
    else:
        raise ValueError("未対応の操作")

if __name__ == "__main__":
    try:
        main()
    except Exception as exc:
        emit({"error":"リプレイ処理に失敗しました", "detail":str(exc)})
        sys.exit(1)
