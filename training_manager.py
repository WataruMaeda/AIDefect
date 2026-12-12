import argparse
import datetime
import uuid
import fcntl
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

def error_label(raw):
    if "超过步数上限" in raw:
        return "行動ステップ上限超過（戦闘長期化・ループの疑い）"
    if "Ancient card was null" in raw:
        return "古びた書物：取得対象の古代カードが設定されていません"
    if "couldn't generate a valid card" in raw:
        return "カード報酬：条件に合うカード候補が不足しています"
    if "No selection screen prompt" in raw:
        return "カード選択画面の情報が不足しています"
    return "未分類のエンジン異常（調査用原文を参照）"

def japanese(line):
    if not line.strip():
        return None
    rules = [
        ("Determining projects", "ゲームエンジンのビルド準備中"),
        ("All projects are up-to-date", "依存関係は最新です"),
        ("Build succeeded", "ビルド成功"),
        ("Build FAILED", "ビルド失敗"),
        ("Warning(s)", "警告件数：" + line.strip().split()[0]),
        ("Error(s)", "エラー件数：" + line.strip().split()[0]),
        ("Time Elapsed", "ビルド所要時間：" + line.split()[-1]),
        ("[MOD] Loading", "MOD読み込み中：" + line.split("/")[-1]),
        ("[MOD] Initializing", "MOD初期化中：" + line.split()[-1]),
        ("[MOD] Redirected", "設定保存先を学習専用フォルダに変更"),
        ("[MOD] Skipped native", "画面表示専用の初期化を省略"),
        ("[MOD] Guarded", "古代人の終了会話の欠落対策を適用"),
        ("[MOD] Supplied", "MODの型情報を登録"),
        ("SentryGodotInitializer", "画面表示用の監視機能を省略"),
        ("CUDA initialization", "GPUドライバーが古いためGPU初期化に警告が発生"),
        ("CUDA is unavailable", "GPUを使用できません"),
        ("Training already running", "別の学習または計測が実行中です"),
        ("从检查点继续", "保存済みモデルから学習を再開"),
        ("未来读数头", "将来予測用の最適化状態を復元"),
        ("分类价值头", "価値推定モデルを準備"),
        ("词表", "学習用の識別子一覧を更新"),
        ("启动", "エンジン起動完了"),
        ("Checkpoint:", "モデル保存完了"),
        ("KeyboardInterrupt", "学習プロセスを中断"),
    ]
    for key, msg in rules:
        if key in line:
            return msg
    if line.startswith(("仕様検証警告：","仕様検証処理に失敗しました")):
        return line
    if line.startswith("モデルを世代別保存："):
        return line
    if line.startswith("雛森 PPO"):
        return line.replace("decisions", "判断ステップ").replace("cpu", "CPU").replace("cuda", "GPU")
    if line.startswith("[CHAR]") or line.startswith("  File ") or line.startswith("Traceback") or line.lstrip().startswith("^"):
        return None
    if "Error" in line or "Exception" in line or "[ERROR]" in line:
        return error_label(line)
    return None

def read_jsonl(path):
    if not path.exists():
        return []
    rows = []
    with path.open(errors="replace") as f:
        for line in f:
            try:
                rows.append(json.loads(line))
            except ValueError:
                pass
    return rows

def checkpoint_ascension(folder):
    path = folder / "latest.pt"
    if not path.exists():
        return None
    python = ROOT / "upstream/game-v0.114.0/.venv/bin/python"
    return int(subprocess.check_output([str(python), "-c", "import torch,sys; print(int(torch.load(sys.argv[1],map_location='cpu',weights_only=False).get('hinamori_ascension',0)))", str(path)], stderr=subprocess.DEVNULL, text=True).strip())

def checkpoint_steps(folder):
    path = folder / "latest.pt"
    if not path.exists():
        return 0
    python = ROOT / "upstream/game-v0.114.0/.venv/bin/python"
    result = subprocess.check_output([str(python), "-c",
        "import torch,sys; print(int(torch.load(sys.argv[1],map_location='cpu',weights_only=False)['total_steps']))",
        str(path)], stderr=subprocess.DEVNULL, text=True)
    return int(result.strip())

def archive_checkpoint(folder):
    source = folder / "latest.pt"
    if not source.is_file():
        return None
    python = ROOT / "upstream/game-v0.114.0/.venv/bin/python"
    info = json.loads(subprocess.check_output([str(python), "-c",
        "import torch,sys,json; b=torch.load(sys.argv[1],map_location='cpu',weights_only=False); print(json.dumps({k:int(b[k]) for k in ('version','total_steps')}))",
        str(source)], stderr=subprocess.DEVNULL, text=True))
    dest = folder / "checkpoints" / ("v%06d-s%d.pt" % (info["version"],info["total_steps"]))
    dest.parent.mkdir(exist_ok=True)
    if not dest.exists():
        # latest.pt is atomically replaced by the learner, so this inode stays immutable.
        os.link(source,dest)
    return {"name":folder.name+"（保存世代）","path":str(dest),"bytes":dest.stat().st_size,**info}

def list_models():
    rows=[]
    for f in sorted(RESULTS.glob("*/latest.pt")):
        rows.append({"name":f.parent.name+"（最新）","path":str(f),"bytes":f.stat().st_size,**read_status(f.parent)})
        for p in sorted((f.parent/"checkpoints").glob("v*-s*.pt"),reverse=True):
            m=re.fullmatch(r"v(\d+)-s(\d+)(?:-.+)?\.pt",p.name)
            if m: rows.append({"name":f.parent.name+"（保存世代）","path":str(p),"bytes":p.stat().st_size,"version":int(m[1]),"total_steps":int(m[2])})
    return rows

def supervise(args):
    priority = json.loads(args.priority)
    if priority:
        import re
        if not isinstance(priority.get("cards"), list) or not priority["cards"] or not all(isinstance(c,str) and re.fullmatch(r"HINAMORIMOD-[A-Z0-9_]+",c) for c in priority["cards"]):
            raise ValueError("優先取得カードが不正です")
        if priority.get("chapter") not in (1,2,3) or priority.get("limit") not in (0,1,2,3) or not 0 < priority.get("rate",0) < 1:
            raise ValueError("探索条件が不正です")
    folder = model_dir(args.name)
    folder.mkdir(parents=True, exist_ok=True)
    with (folder / "supervisor.lock").open("a") as lock:
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            emit({"state":"finished","reason":"同じモデルの学習が実行中です"})
            return 2
        started = time.monotonic()
        tz = datetime.timezone(datetime.timedelta(hours=9))
        session = {"id":uuid.uuid4().hex,"started_at":datetime.datetime.now(tz).isoformat(timespec="seconds"),"requested":args.steps,"device":args.device,"envs":args.envs,"ascension":args.ascension}
        emit({"state":"log","message":"学習開始日時："+session["started_at"]})
        try:
            return recover(args, folder, session)
        except BaseException:
            session.setdefault("reason","管理処理の異常終了")
            raise
        finally:
            session["ended_at"] = datetime.datetime.now(tz).isoformat(timespec="seconds")
            session["elapsed"] = round(time.monotonic()-started,3)
            session.setdefault("reason","終了状態不明")
            with (folder/"training_sessions.jsonl").open("a",encoding="utf-8") as out:
                out.write(json.dumps(session,ensure_ascii=False)+"\n")
            emit({"state":"log","message":"学習終了日時："+session["ended_at"]})
            emit({"state":"log","message":"今回の実行時間："+str(datetime.timedelta(seconds=round(session["elapsed"])))})

def recover(args, folder, session):
    priority = json.loads(args.priority)
    session["priority"] = priority
    if priority:
        emit({"state":"log","message":f"指定カード探索：{len(priority['cards'])}種類 / 探索率 {priority['rate']:.0%} / 第{priority['chapter']}章まで"})
    stop = folder / "stop.request"
    stop.unlink(missing_ok=True)
    env = dict(os.environ, HINAMORI_ENVS=str(args.envs), HINAMORI_ASCENSION=str(args.ascension), AIDEFECT_TRAIN_PRIORITY=json.dumps(priority), PYTHONUNBUFFERED="1")
    env["PATH"] = str(Path.home()/".dotnet") + ":" + env.get("PATH", "")
    env.setdefault("STS2_DIR", args.game)
    started = time.monotonic()
    initial = args.initial
    existing_asc = checkpoint_ascension(folder)
    if existing_asc is not None and existing_asc != args.ascension:
        session["reason"] = f"既存モデルはA{existing_asc}です。A{args.ascension}の学習には別のモデル名を指定してください。"
        emit({"state":"finished","reason":session["reason"]})
        return 2
    emit({"state":"log","message":f"学習難易度：A{args.ascension}"})
    if (folder/"latest.pt").exists():
        initial = ""
        emit({"state":"log","message":"既存モデルを再開します（初期モデル指定は使用しません）"})
    elif initial:
        allowed = {str(Path(row["path"]).resolve()) for row in list_models()}
        initial = str(Path(initial).resolve())
        if initial not in allowed:
            emit({"state":"finished","reason":"初期モデルが保存済み一覧にありません"})
            return 2
        emit({"state":"log","message":"保存済み雛森モデルの重みから新規学習します"})
    session["initial_model"] = initial or "既定または再開"
    baseline = checkpoint_steps(folder)
    target = baseline + args.steps
    current = baseline
    session.update(baseline=baseline,target=target,total_steps=baseline)
    consecutive = failures = 0
    reason = ""
    stuck = folder / "stuck.jsonl"
    errors = folder / "training_errors.jsonl"
    engine = folder / "engine.log"
    emit({"state":"target","baseline":baseline,"target":target})
    try:
        while current < target and not stop.exists():
            before = current
            old_rows = len(read_jsonl(stuck))
            engine_offset = engine.stat().st_size if engine.exists() else 0
            stamp = read_status(folder).get("time")
            last = time.monotonic()
            env["HINAMORI_RETRY_SEED_OFFSET"] = str(failures)
            attempt_reason = ""
            with (folder / "manager.log").open("a") as log:
                proc = subprocess.Popen(["bash",str(ROOT/"hinamori_train.sh"),str(target-current),args.device,str(folder),*([initial] if initial else [])],cwd=ROOT,env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True,errors="replace",bufsize=1,start_new_session=True)
                def relay():
                    for line in proc.stdout:
                        log.write(line)
                        log.flush()
                        line = line.rstrip()
                        if line.startswith("time="):
                            m = dict(re.findall(r"(\w+)=([^\s]+)",line))
                            emit({"state":"metrics",**{k:m[k] for k in ("run_win_rate","run_floor_mean","run_episodes") if k in m}})
                            emit({"state":"log","message":f"学習更新 第{m.get('version','?')}世代 / 累計 {m.get('total_steps','?')} / 勝率 {m.get('run_win_rate','?')}"})
                        else:
                            msg = japanese(line)
                            if msg: emit({"state":"log","message":msg})
                reader = threading.Thread(target=relay,daemon=True)
                reader.start()
                try:
                    while proc.poll() is None:
                        status = read_status(folder)
                        if status.get("time") != stamp:
                            stamp = status.get("time")
                            last = time.monotonic()
                            emit({"state":"progress",**status,"baseline":baseline})
                        if stop.exists():
                            reason = "ユーザーによる中断"
                            break
                        if len(read_jsonl(stuck)) > old_rows:
                            attempt_reason = "エンジン異常"
                            deadline = time.monotonic() + 15
                            while proc.poll() is None and time.monotonic() < deadline and not stop.exists():
                                time.sleep(0.25)
                            break
                        if time.monotonic()-last > args.timeout:
                            attempt_reason = "進捗停止タイムアウト"
                            break
                        time.sleep(1)
                finally:
                    if proc.poll() is None:
                        os.killpg(proc.pid,signal.SIGINT)
                        try: proc.wait(timeout=60)
                        except subprocess.TimeoutExpired:
                            os.killpg(proc.pid,signal.SIGKILL)
                            proc.wait()
                    reader.join()
                code = proc.returncode
            current = checkpoint_steps(folder)
            session.update(total_steps=current)
            status = read_status(folder)
            if status.get("total_steps") == current:
                emit({"state":"progress",**status,"baseline":baseline})
            new_rows = read_jsonl(stuck)[old_rows:]
            if new_rows: attempt_reason = "エンジン異常"
            if stop.exists(): reason = "ユーザーによる中断"
            if not attempt_reason and code != 0 and not reason:
                attempt_reason = "学習プロセス異常終了"
            if attempt_reason:
                failures += 1
                consecutive = 1 if current > before else consecutive+1
                raw = ""
                if engine.exists():
                    with engine.open("rb") as f:
                        f.seek(min(engine_offset,engine.stat().st_size))
                        raw = f.read().decode("utf-8",errors="replace")
                details = []
                for line in raw.splitlines():
                    if line.startswith("[stuck-detail] "):
                        try: details.append(json.loads(line[len("[stuck-detail] "):]))
                        except ValueError: pass
                for row in new_rows or [{}]:
                    seed = row.get("req",{}).get("seed","")
                    detail = next((d for d in reversed(details) if seed and seed in str(d.get("reset",""))),{})
                    original = detail.get("error","")
                    label = error_label(original + "\n" + str(row.get("reason",""))) if new_rows else attempt_reason
                    diagnostics = [d for d in read_jsonl(folder/"stuck_diagnostics.jsonl") if d.get("seed")==seed and d.get("version")==row.get("version")]
                    if diagnostics: row = {**row,"diagnostics":diagnostics[-1]}
                    else:
                        diagnostic_log = folder/"stuck_diagnostics_errors.log"
                        row = {**row,"diagnostic_status":"詳細診断未保存"}
                        if diagnostic_log.exists():
                            row["diagnostic_error_tail"] = diagnostic_log.read_text(errors="replace")[-8000:]
                    if "行動ステップ上限超過" in label:
                        original = original or str(row.get("reason","")) + " / " + str(row.get("detail",""))
                    entry = {"date":datetime.datetime.now().astimezone().isoformat(),"message":label,"version":row.get("version",status.get("version")),"floor":row.get("floor"),"seed":seed,"steps":current,"original":original,"reproduction":row,"reason":label if new_rows else attempt_reason}
                    with errors.open("a",encoding="utf-8") as f:
                        f.write(json.dumps(entry,ensure_ascii=False)+"\n")
                    emit({"state":"log","message":"異常検知："+label})
                if reason: break
                if consecutive >= 3 or failures >= 20:
                    reason = "異常回数の上限に達したため停止"
                    break
                emit({"state":"log","message":f"保存済みモデルから自動復旧します（異常 {failures} 回、累計 {current} ステップ）"})
                continue
            if reason: break
            if current <= before:
                reason = "保存済みステップが増加しなかったため停止"
                break
        if stop.exists() and not reason: reason = "ユーザーによる中断"
    finally:
        stop.unlink(missing_ok=True)
    session.update(reason=reason or "正常完了",errors=failures,total_steps=current)
    emit({"state":"finished","reason":reason,"exit":0 if not reason else 2,"elapsed":round(time.monotonic()-started),"checkpoint":str(folder/"latest.pt"),"errors":failures,"total_steps":current})
    return 0 if not reason and current >= target else 2

def merge_models(source, target, adopt):
    import hashlib
    import contextlib
    import sqlite3
    src, dst = model_dir(source), model_dir(target)
    if src == dst or adopt not in ("source", "target"):
        raise ValueError("統合元・統合先・採用モデルを確認してください")
    with contextlib.ExitStack() as stack:
        for folder in sorted((src, dst)):
            if not (folder/"latest.pt").is_file():
                raise ValueError("保存済みモデルがありません")
            lock = stack.enter_context((folder/"supervisor.lock").open("a"))
            fcntl.flock(lock, fcntl.LOCK_EX|fcntl.LOCK_NB)
        lock = stack.enter_context((ROOT/".hinamori-probe.training.lock").open("a"))
        fcntl.flock(lock, fcntl.LOCK_EX|fcntl.LOCK_NB)
        if checkpoint_ascension(src) != checkpoint_ascension(dst):
            raise ValueError("学習難易度が異なるモデルは統合できません")
        backup = RESULTS/".model-backups"/uuid.uuid4().hex
        backup.mkdir(parents=True)
        stage = backup/"merged"
        shutil.copytree(dst, stage, ignore=shutil.ignore_patterns("supervisor.lock","stop.request"))
        def digest(p):
            with p.open("rb") as f: return hashlib.file_digest(f,"sha256").hexdigest()
        def preserve(p, label):
            folder = stage/"checkpoints"
            folder.mkdir(exist_ok=True)
            if p.name == "latest.pt":
                python = ROOT/"upstream/game-v0.114.0/.venv/bin/python"
                v, n = json.loads(subprocess.check_output([str(python),"-c","import torch,sys,json; b=torch.load(sys.argv[1],map_location='cpu',weights_only=False); print(json.dumps([int(b['version']),int(b['total_steps'])]))",str(p)],text=True))
                name = f"v{v:06d}-s{n}.pt"
            else: name = p.name
            out = folder/name
            if out.exists() and digest(out)!=digest(p):
                out = folder/(Path(name).stem+"-"+label+"-"+digest(p)[:12]+".pt")
            if not out.exists(): shutil.copy2(p,out)
            return str(dst/"checkpoints"/out.name)
        mapping = {}
        for folder in (dst,src):
            for p in [folder/"latest.pt",*sorted((folder/"checkpoints").glob("v*-s*.pt"))]:
                mapping[str(p)] = preserve(p,folder.name)
        for p in src.glob("*.jsonl"):
            out=stage/p.name
            existing=read_jsonl(out)
            seen={json.dumps(x,sort_keys=True,ensure_ascii=False) for x in existing}
            with out.open("a",encoding="utf-8") as f:
                for row in read_jsonl(p):
                    key=json.dumps(row,sort_keys=True,ensure_ascii=False)
                    if key in seen: continue
                    seen.add(key)
                    if isinstance(row,dict):
                        row={**row,"merged_from":source}
                        if p.name=="completed_rollouts.jsonl": row["id"]=source+":"+str(row["id"])
                    f.write(json.dumps(row,ensure_ascii=False)+"\n")
        for p in src.glob("*.log"):
            with (stage/p.name).open("ab") as f:
                f.write(("\n--- "+source+" ---\n").encode())
                f.write(p.read_bytes())
        if adopt=="source":
            for name in ("latest.pt","status.json"):
                if (src/name).exists(): shutil.copy2(src/name,stage/name)
                else: (stage/name).unlink(missing_ok=True)
        (stage/"merge_manifest.json").write_text(json.dumps(dict(source=source,target=target,adopt=adopt,paths=mapping),ensure_ascii=False,indent=2))
        dbpath=RESULTS/"runs.sqlite3"
        db=None
        moved=[]
        try:
            if dbpath.exists():
                db=sqlite3.connect(dbpath)
                db.execute("BEGIN IMMEDIATE")
                if db.execute("SELECT 1 FROM batches WHERE status='running' AND (model LIKE ? OR model LIKE ?)",(str(src)+"/%",str(dst)+"/%")).fetchone():
                    raise ValueError("計測中のモデルは統合できません")
                for old,new in mapping.items():
                    db.execute("UPDATE batches SET model=? WHERE model=?",(new,old))
            for folder in (dst,src):
                saved=backup/folder.name
                folder.rename(saved)
                moved.append((folder,saved))
            stage.rename(dst)
            if db: db.commit()
        except BaseException:
            if db: db.rollback()
            if dst.exists() and any(x[0]==dst for x in moved): dst.rename(stage)
            for folder,saved in reversed(moved): saved.rename(folder)
            raise
        finally:
            if db: db.close()
        return {"backup":str(backup),"target":target,"adopt":adopt}

def main():
    p = argparse.ArgumentParser()
    sub = p.add_subparsers(dest="cmd", required=True)
    t = sub.add_parser("train")
    t.add_argument("name")
    t.add_argument("steps", type=int)
    t.add_argument("device", choices=["cpu","cuda"])
    t.add_argument("envs", type=int, choices=range(1,17))
    t.add_argument("game")
    t.add_argument("--initial", default="")
    t.add_argument("--priority", default="{}")
    t.add_argument("--ascension", type=int, choices=range(11), default=0)
    t.add_argument("--timeout", type=int, default=600)
    s = sub.add_parser("stop")
    s.add_argument("name")
    sub.add_parser("models")
    archive = sub.add_parser("archive")
    archive.add_argument("name")
    w = sub.add_parser("warnings")
    w.add_argument("name")
    e = sub.add_parser("errors")
    e.add_argument("name")
    d = sub.add_parser("details")
    d.add_argument("name")
    export = sub.add_parser("report")
    export.add_argument("name")
    merge = sub.add_parser("merge")
    merge.add_argument("source")
    merge.add_argument("target")
    merge.add_argument("adopt", choices=["source","target"])
    a = p.parse_args()
    if a.cmd == "merge":
        try: emit(merge_models(a.source,a.target,a.adopt))
        except Exception as exc:
            emit({"error":str(exc)})
            return 2
        return 0
    if a.cmd == "train":
        if a.steps < 1: p.error("steps must be positive")
        return supervise(a)
    if a.cmd == "stop":
        (model_dir(a.name)/"stop.request").touch()
    if a.cmd == "report":
        from training_stats import report
        folder = model_dir(a.name)
        if not folder.is_dir(): raise ValueError("モデルが存在しません")
        with (folder/"supervisor.lock").open("a") as lock:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
            sessions = read_jsonl(folder/"training_sessions.jsonl")
            emit({"format":"AIDefect-training-report-v1","model":a.name,"exported_at":datetime.datetime.now(datetime.timezone.utc).isoformat(),"summary":report(folder),"status":read_status(folder),"sessions":sessions,"runs":read_jsonl(folder/"completed_rollouts.jsonl"),"errors":read_jsonl(folder/"training_errors.jsonl"),"warnings":read_jsonl(folder/"training_warnings.jsonl"),"notes":"正常終了した収集ランの記録。PPO採用サンプルとは異なる。旧記録の欠損はゼロとみなさない。介入条件は実行履歴、行動記録を参照。"})
    if a.cmd == "details":
        from training_stats import report
        folder = model_dir(a.name)
        sessions=read_jsonl(folder/"training_sessions.jsonl")
        emit({**report(folder),"status":read_status(folder),"errors":len(read_jsonl(folder/"stuck.jsonl")),"sessions":sessions,"elapsed_total":sum(x.get("elapsed",0) for x in sessions)})
    if a.cmd == "warnings":
        emit(read_jsonl(model_dir(a.name)/"training_warnings.jsonl"))
    if a.cmd == "errors":
        rows = read_jsonl(model_dir(a.name)/"training_errors.jsonl")
        for row in rows:
            if row.get("message","").startswith("未分類"):
                row["message"] = error_label(str(row.get("original","")) + "\n" + str(row.get("reproduction",{}).get("reason","")))
            if "行動ステップ上限超過" in row.get("message",""):
                row["reason"] = row["message"]
                if not row.get("original"):
                    rep = row.get("reproduction",{})
                    row["original"] = str(rep.get("reason","")) + " / " + str(rep.get("detail",""))
        emit(rows)
    if a.cmd == "archive":
        folder=model_dir(a.name)
        with (folder/"supervisor.lock").open("a") as lock:
            fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
            emit(archive_checkpoint(folder))
    if a.cmd == "models":
        emit(list_models())
    return 0

if __name__ == "__main__":
    raise SystemExit(main())
