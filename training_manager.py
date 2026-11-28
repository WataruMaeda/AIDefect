import argparse
import json
import os
import re
import shutil
import threading
import signal
import subprocess
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parent
RESULTS = ROOT / "results"

def emit(value):
    print(json.dumps(value, ensure_ascii=False), flush=True)

def model_dir(name):
    if not re.fullmatch(r"[A-Za-z0-9_-]{1,64}", name):
        raise ValueError("モデル名は英数字・ハイフン・アンダースコアのみ")
    return RESULTS / name

def read_status(folder):
    try:
        return json.loads((folder / "status.json").read_text())
    except (OSError, ValueError):
        return {}

def supervise(args):
    folder = model_dir(args.name)
    folder.mkdir(parents=True, exist_ok=True)
    stop = folder / "stop.request"
    stop.unlink(missing_ok=True)
    env = dict(os.environ, HINAMORI_ENVS=str(args.envs))
    env["PYTHONUNBUFFERED"] = "1"
    env["PATH"] = str(Path.home()/".dotnet") + ":" + env.get("PATH", "")
    # WSL noninteractive shells do not read bashrc.
    if not env.get("STS2_DIR"):
        env["STS2_DIR"] = args.game
    old_status = read_status(folder)
    old_stamp = old_status.get("time")
    stuck = folder / "stuck.jsonl"
    old_size = stuck.stat().st_size if stuck.exists() else 0
    started = last = time.monotonic()
    reason = ""
    baseline = None
    latest_metrics = {}
    def relay(stream, log):
        nonlocal baseline, latest_metrics
        for line in stream:
            log.write(line)
            log.flush()
            line = line.rstrip()
            match = re.search(r"雛森 PPO: A0 / (\d+) → (\d+)", line)
            if match:
                baseline = int(match[1])
                emit({"state":"target","baseline":baseline,"target":int(match[2])})
            if line.startswith("time="):
                latest_metrics = dict(re.findall(r"(\w+)=([^\s]+)", line))
                emit({"state":"metrics", **{k:latest_metrics[k] for k in ("run_win_rate","run_floor_mean","run_episodes") if k in latest_metrics}})
                emit({"state":"log","message":f"学習更新 Version {latest_metrics.get('version','?')} / 累計 {latest_metrics.get('total_steps','?')} / 勝率 {latest_metrics.get('run_win_rate','?')}"})
            else:
                emit({"state":"log","message":line})
    with (folder / "manager.log").open("a") as log:
        proc = subprocess.Popen(["bash", str(ROOT/"hinamori_train.sh"), str(args.steps), args.device, str(folder)], cwd=ROOT, env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, errors="replace", bufsize=1, start_new_session=True)
        reader = threading.Thread(target=relay, args=(proc.stdout, log), daemon=True)
        reader.start()
        try:
            while proc.poll() is None:
                status = read_status(folder)
                if status.get("time") != old_stamp:
                    old_stamp = status.get("time")
                    last = time.monotonic()
                    emit({"state":"progress", **status, "baseline":baseline})
                if stop.exists():
                    reason = "ユーザーによる中断"
                    break
                if stuck.exists() and stuck.stat().st_size > old_size:
                    reason = "エンジン異常: stuck.jsonl を確認"
                    break
                if time.monotonic()-last > args.timeout:
                    reason = "進捗停止タイムアウト"
                    break
                time.sleep(1)
        finally:
            if proc.poll() is None:
                os.killpg(proc.pid, signal.SIGINT)
                try:
                    proc.wait(timeout=60)
                except subprocess.TimeoutExpired:
                    os.killpg(proc.pid, signal.SIGKILL)
                    proc.wait()
            stop.unlink(missing_ok=True)
        reader.join(timeout=5)
        status = read_status(folder)
        if status.get("time") != old_status.get("time"):
            emit({"state":"progress", **status, "baseline":baseline})
        if not reason and proc.returncode != 0:
            reason = "学習プロセス異常終了（詳細ログ参照）"
        emit({"state":"finished","reason":reason,"exit":proc.returncode,"elapsed":round(time.monotonic()-started),"checkpoint":str(folder/"latest.pt")})
        return 0 if not reason and proc.returncode == 0 else 2

def main():
    p = argparse.ArgumentParser()
    sub = p.add_subparsers(dest="cmd", required=True)
    t = sub.add_parser("train")
    t.add_argument("name")
    t.add_argument("steps", type=int)
    t.add_argument("device", choices=["cpu","cuda"])
    t.add_argument("envs", type=int, choices=range(1,17))
    t.add_argument("game")
    t.add_argument("--timeout", type=int, default=600)
    s = sub.add_parser("stop")
    s.add_argument("name")
    sub.add_parser("models")
    a = p.parse_args()
    if a.cmd == "train":
        if a.steps < 1: p.error("steps must be positive")
        return supervise(a)
    if a.cmd == "stop":
        (model_dir(a.name)/"stop.request").touch()
    if a.cmd == "models":
        emit([{"name":f.parent.name,"path":str(f),"bytes":f.stat().st_size,**read_status(f.parent)} for f in sorted(RESULTS.glob("*/latest.pt"))])
    return 0

if __name__ == "__main__":
    raise SystemExit(main())
