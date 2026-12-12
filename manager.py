"""AIDefect evaluation launcher. No training or custom-character support yet."""
import sys, json, subprocess, hashlib, sqlite3, uuid
from pathlib import Path
from datetime import datetime, timezone
ROOT=Path(__file__).resolve().parent
ENGINE=ROOT/"upstream/game-v0.114.0"
CHARACTERS={"IRONCLAD":"ironclad_ema_v24782.pt","NECROBINDER":"necrobinder_raw_v25875.pt","SILENT":None,"REGENT":None,"DEFECT":None,"HINAMORI":None}
def japanese_log(line):
    import re
    rules=[
        (r"内容先验按特征名对齐[：:]\s*(\d+) 列 → (\d+) 列[，,]\s*对上 (\d+) 列[，,]\s*新特征 (\d+) 列补 0[，,]\s*旧版独有 (\d+) 列丢掉",r"モデル特徴量を調整：\1 → \2列（一致 \3、新規ゼロ初期化 \4、旧版のみ \5）"),
        (r"词表 (\d+) → (\d+) 项[：:].*",r"語彙データ更新：\1 → \2件（新規IDの埋め込みを初期化）"),
        (r"版本 (\d+)[，,]\s*本分片 (\d+) 局待打",r"モデルVer.\1：\2ランを実行予定"),
        (r"进阶 (\d+)[：:]\s*(\d+) 局[，,]\s*通关 (\d+)[，,]\s*用时 (\d+) 秒",r"アセンション\1：\2ラン完了、\3勝、所要時間\4秒"),
        (r"回放保存失败", "リプレイ保存失敗"),
    ]
    for pattern,replacement in rules:
        line=re.sub(pattern,replacement,line)
    from training_manager import japanese
    if line.lstrip().startswith("{") or line.startswith("[CHAR]"):
        return ""
    if line.startswith("Results:"):
        return "結果保存先："+line.split(":",1)[1].strip()+"\n"
    if line.startswith("雛森・既存モデル推論:"):
        return line.replace("既存モデル推論","モデル計測")
    if any(x in line for x in ("モデル特徴量を調整","語彙データ更新","モデルVer.","アセンション","リプレイ保存失敗")):
        return line
    translated=japanese(line)
    if translated:
        return translated+"\n"
    if re.search(r"[ぁ-ゖァ-ヺ]",line):
        return line
    return ""

def import_smoke(db):
    source=ENGINE/"out/aid_smoke"
    files=sorted(source.glob("runs_s*.jsonl"))
    if not files:
        print("以前の smoke 結果が見つかりません: "+str(source))
        return
    rows={}
    for f in files:
        for line in f.read_text(encoding="utf-8").splitlines():
            try: r=json.loads(line)
            except json.JSONDecodeError: continue
            if r.get("character")=="IRONCLAD" and r.get("asc")==10 and isinstance(r.get("win"),bool) and r.get("seed"):
                rows[r["seed"]]=r
    if not rows: return
    import shutil
    out=ROOT/"results/ironclad/imported-smoke"
    if not out.exists():
        shutil.copytree(source,out)
    # Refresh only the normalized result file; retain original replay files.
    for f in out.glob("runs_s*.jsonl"):
        if f.name!="runs_s0.jsonl": f.unlink()
    (out/"runs_s0.jsonl").write_text("".join(json.dumps(r,ensure_ascii=False)+"\n" for r in rows.values()),encoding="utf-8")
    created=datetime.fromtimestamp(min(f.stat().st_mtime for f in files),timezone.utc).isoformat()
    db.execute("INSERT OR REPLACE INTO batches VALUES(?,?,?,?,?,?,?,?,?,?)",("imported-smoke","IRONCLAD",10,5,len(rows),sum(r["win"] for r in rows.values()),"imported",str(out),CHARACTERS["IRONCLAD"],created))
    db.commit()
def show_items(rows):
    for field,title in (("cards","カード報酬"),("ancient","古代人の選択"),("relic","レリック報酬")):
        stats={}
        print("\n【"+title+"】")
        for r in rows:
            for name,v in (r.get(field) or {}).items():
                if name.startswith("_") or not isinstance(v,list) or len(v)!=6: continue
                offered,selected=sum(v[:3]),sum(v[3:])
                s=stats.setdefault(name,[0,0,0,0])
                s[0]+=offered;s[1]+=selected
                if selected:
                    s[2]+=1;s[3]+=int(r.get("win") is True)
        if not stats: print("記録なし")
        for name,(offered,selected,n,wins) in sorted(stats.items(),key=lambda x:(-x[1][1],x[0])):
            if field=="relic":
                print(f"{name} | 出現 {offered} | 明示スキップ {selected}")
            else:
                rate=f"{selected/offered:.1%}" if offered else "-"
                win=f"{wins/n:.1%} ({wins}/{n})" if n else "-"
                print(f"{name} | 提示 {offered} | 選択 {selected} | 選択率 {rate} | 選択ラン勝率 {win}")
    print("注意: レリックの出現数は取得数ではありません。ショップ・初期デッキ等を含む最終所持一覧ではありません。")
def main():
    mode, character, *args=sys.argv[1:]
    if character not in CHARACTERS: raise ValueError("Unknown character")
    base=ROOT/"results"/character.lower()
    base.mkdir(parents=True,exist_ok=True)
    with sqlite3.connect(ROOT/"results"/"runs.sqlite3") as db:
        db.execute("CREATE TABLE IF NOT EXISTS batches(id TEXT PRIMARY KEY, character TEXT, asc INTEGER, requested INTEGER, completed INTEGER, wins INTEGER, status TEXT, path TEXT, model TEXT, created TEXT)")
        if mode=="ai_report":
            from ai_evaluation import read_evaluations
            if character=="IRONCLAD": import_smoke(db)
            bid=args[0] if args else ""
            data=[]
            for batch_id,path in db.execute("SELECT id,path FROM batches WHERE character=?",(character,)):
                if bid and bid!=batch_id: continue
                data.extend(dict(row,batch=batch_id) for row in read_evaluations(path,ENGINE))
            print("AI_JSON:"+json.dumps(data,ensure_ascii=True))
            return 0
        if mode=="report":
            if character=="IRONCLAD": import_smoke(db)
            batches=[]
            for bid,created,asc,requested,status,path,model in db.execute("SELECT id,created,asc,requested,status,path,model FROM batches WHERE character=? ORDER BY created DESC",(character,)):
                rows=[]
                for f in sorted(Path(path).glob("runs_s*.jsonl")):
                    for line in f.read_text(encoding="utf-8").splitlines():
                        try: item=json.loads(line)
                        except json.JSONDecodeError: continue
                        rows.append(item)
                settings={}
                try:
                    settings=json.loads((Path(path)/"settings.json").read_text(encoding="utf-8"))
                except (OSError, ValueError):
                    pass
                batches.append(dict(id=bid,created=created,asc=asc,requested=requested,status=status,model=model,model_sha256=settings.get("model_sha256",""),priority=settings.get("priority",{}),rows=rows))
            print("REPORT_JSON:"+json.dumps(batches,ensure_ascii=True))
            return 0
        if mode=="history":
            if character=="IRONCLAD":
                import_smoke(db)
            for row in db.execute("SELECT created,asc,requested,completed,wins,status,path FROM batches WHERE character=? ORDER BY created DESC",(character,)):
                created,asc,requested,completed,wins,status,path=row
                print(f"{created} | A{asc} | {completed}/{requested} ラン | {wins}勝 {completed-wins}敗 | 勝率 {wins/completed:.1%}" if completed else f"{created} | A{asc} | 結果なし")
                print(f"状態: {status} / 保存先: {path}")
                batch_rows=[]
                for f in sorted(Path(path).glob("runs_s*.jsonl")):
                    for line in f.read_text(encoding="utf-8").splitlines():
                        try: item=json.loads(line)
                        except json.JSONDecodeError: continue
                        batch_rows.append(item)
                        print(f"  Seed: {item.get('seed','?')} | {'勝利' if item.get('win') is True else '敗北' if item.get('win') is False else '不明'} | 到達情報: {item.get('pos','不明')}")
                        show_items([item])
                print("\\n--- バッチ集計 ---")
                show_items(batch_rows)
            return 0
        if mode!="run": raise ValueError("Unknown mode")
        asc,n,device,model=args[:4]
        seed_prefix=args[4] if len(args)>4 else ('HINATRANS' if character=='HINAMORI' else 'TEST')
        import re
        if not re.fullmatch(r'[A-Z0-9]{1,12}',seed_prefix): raise ValueError('Invalid seed prefix')
        priority=json.loads(args[5]) if len(args)>5 else {}
        if priority:
            if character!="HINAMORI" or not model: raise ValueError("優先取得は雛森の学習済みAI専用です")
            if not isinstance(priority.get("cards"),list) or not all(isinstance(c,str) and re.fullmatch(r'HINAMORIMOD-[A-Z0-9_]+',c) for c in priority["cards"]): raise ValueError("対象カードが不正です")
            if priority.get("chapter") not in (1,2,3) or priority.get("limit") not in (0,1,2,3): raise ValueError("取得条件が不正です")
        asc,n=int(asc),int(n)
        if not 0<=asc<=10 or not 1<=n<=100000 or device not in ("cpu","cuda"): raise ValueError("Invalid settings")
        if character=="HINAMORI" and not model:
            import fcntl
            from hinamori_random import run_batch
            with (ROOT/".hinamori-probe.training.lock").open("a") as lock:
                try: fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
                except BlockingIOError: raise RuntimeError("雛森の学習または計測が実行中です")
                return run_batch(db,ROOT,base,asc,n,device,model)
        if character=="HINAMORI" and model=="@transfer":
            model=str(ROOT/"upstream/weights/files_v6/ironclad_ema_v24782.pt")
        default=CHARACTERS[character]
        if not model and not default: raise ValueError("No bundled model for this character; specify a trusted checkpoint")
        ckpt=Path(model).expanduser().resolve() if model else ROOT/"upstream/weights/files_v6"/default
        if not ckpt.is_file(): raise FileNotFoundError(ckpt)
        batch=uuid.uuid4().hex
        out=base/batch;out.mkdir()
        created=datetime.now(timezone.utc).isoformat()
        cmd=[str(ENGINE/".venv/bin/python"),"-I",str(ROOT/"ai_evaluation.py"),"--character",character,"--ckpt",str(ckpt),"--asc",f"{asc}-{asc}","--runs",str(n),"--seed-prefix",seed_prefix,"--envs","1","--device",device,"--out",str(out),"--req-extra",json.dumps({"obs_format":28,"loop_cut":True,"stall_turns":20})]
        if character=="HINAMORI":
            cmd=["bash",str(ROOT/"hinamori_inference.sh"),str(n),str(asc),device,str(ckpt),str(out),seed_prefix]
        meta={"character":character,"asc":asc,"runs":n,"model":str(ckpt),"device":device,"game_version":"v0.114.0","command":cmd,"created":created,"seed_prefix":seed_prefix,"priority":priority}
        print(f"計測シード識別子：{seed_prefix}",flush=True)
        with ckpt.open("rb") as f: meta["model_sha256"]=hashlib.file_digest(f,"sha256").hexdigest()
        (out/"settings.json").write_text(json.dumps(meta,indent=2),encoding="utf-8")
        db.execute("INSERT INTO batches VALUES(?,?,?,?,?,?,?,?,?,?)",(batch,character,asc,n,0,0,"running",str(out),str(ckpt),created));db.commit()
        code=1
        import threading
        stop_progress=threading.Event()
        offsets={}
        progress=[0,0,0]
        def report_progress():
            for f in sorted(out.glob("runs_s*.jsonl")):
                with f.open(encoding="utf-8") as stream:
                    stream.seek(offsets.get(f.name,0))
                    while True:
                        line=stream.readline()
                        if not line or not line.endswith("\n"): break
                        offsets[f.name]=stream.tell()
                        try: row=json.loads(line)
                        except json.JSONDecodeError: continue
                        progress[0]+=1
                        win=None if row.get("stuck") else row.get("win")
                        progress[1]+=int(win is True)
                        progress[2]+=int(win is False)
                        done,wins,losses=progress
                        rate=f"{wins/(wins+losses):.1%}" if wins+losses else "-"
                        result="勝利" if win is True else "敗北" if win is False else "不明"
                        print(f"【{done}/{n}ラン】{result} | 到達階層: {row.get('floor','不明')} | 累計: {wins}勝 {losses}敗 | 勝率: {rate}",flush=True)
        def monitor():
            while not stop_progress.wait(0.5):
                report_progress()
        watcher=threading.Thread(target=monitor,daemon=True)
        watcher.start()
        try:
            with (out/"console.log").open("w",encoding="utf-8") as log:
                import os
                env=os.environ.copy()
                env.setdefault("STS2_DIR","/mnt/d/SteamLibrary/steamapps/common/Slay the Spire 2")
                env["PYTHONUNBUFFERED"]="1"
                env["AIDEFECT_PRIORITY"]=json.dumps(priority)
                with subprocess.Popen(cmd,env=env,cwd=ENGINE,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True,encoding="utf-8",errors="replace") as p:
                    for line in p.stdout:
                        print(japanese_log(line),end="",flush=True);log.write(line);log.flush()
                    code=p.wait()
        finally:
            stop_progress.set()
            watcher.join()
            report_progress()
            rows=[]
            for f in out.glob("runs_s*.jsonl"):
                for line in f.read_text(encoding="utf-8").splitlines():
                    try: rows.append(json.loads(line))
                    except json.JSONDecodeError: pass
            completed=len(rows);wins=sum(r.get("win") is True and not r.get("stuck") for r in rows)
            status="completed" if code==0 and completed==n and not any(r.get("stuck") for r in rows) else "incomplete"
            db.execute("UPDATE batches SET completed=?,wins=?,status=? WHERE id=?",(completed,wins,status,batch));db.commit()
            names=dict(zip(CHARACTERS,["アイアンクラッド","ネクロバインダー","サイレント","リージェント","ディフェクト","雛森桃"]))
            losses=sum(r.get("win") is False and not r.get("stuck") for r in rows)
            rate=f"{wins/(wins+losses):.1%}" if wins+losses else "-"
            print(f"【計測{'完了' if status=='completed' else '未完了'}】{names[character]} / A{asc} / {completed}/{n}ラン / {wins}勝 {losses}敗 / 勝率 {rate}",flush=True)
        return 0 if status=="completed" else 1
if __name__=="__main__":
    try: sys.exit(main())
    except Exception as e:
        import traceback
        with (ROOT/"results"/"manager_errors.log").open("a",encoding="utf-8") as log: traceback.print_exc(file=log)
        print("処理に失敗しました。調査用ログ：results/manager_errors.log",file=sys.stderr);sys.exit(1)
