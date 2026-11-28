import os, re, json, subprocess, uuid, shutil
from pathlib import Path
from datetime import datetime, timezone
from collections import Counter

def run_batch(db,root,base,asc,n,device,model):
    if device!="cpu" or model:
        raise ValueError("雛森のランダム計測はCPU・モデルなしのみ対応")
    env=os.environ.copy()
    # WSL --exec does not source interactive .bashrc.
    for candidate in (env.get("DOTNET_ROOT"),str(Path.home()/".dotnet")):
        if candidate and os.access(Path(candidate)/"dotnet",os.X_OK):
            env["DOTNET_ROOT"]=candidate
            env["PATH"]=candidate+os.pathsep+env.get("PATH","")
            break
    if not shutil.which("dotnet",path=env.get("PATH")):
        raise RuntimeError(".NET SDK が見つかりません。DOTNET_ROOT または ~/.dotnet を確認してください。")
    if not env.get("STS2_DIR"):
        env["STS2_DIR"]="/mnt/d/SteamLibrary/steamapps/common/Slay the Spire 2"
    mod=Path(env["STS2_DIR"])/"mods/HinamoriMod"
    base_dir=env.get("BASELIB_DIR")
    if not base_dir:
        matches=sorted((Path(env["STS2_DIR"])/"../../workshop/content/2868840").glob("**/BaseLib.dll"))
        if len(matches)!=1: raise ValueError("BASELIB_DIR を指定してください")
        base_dir=str(matches[0].parent.resolve())
    env.update(BASELIB_DIR=base_dir,HINAMORI_BASELIB_DIR=base_dir,HINAMORI_MOD_DIR=str(mod),HINAMORI_PROBE_DATA=str(root/".hinamori-probe/userdata"))
    env["HINAMORI_LOCALE_DIR"]=str(root/"Manager/localization/HinamoriMod")
    batch=uuid.uuid4().hex
    out=base/batch
    out.mkdir()
    created=datetime.now(timezone.utc).isoformat()
    (out/"settings.json").write_text(json.dumps(dict(character="HINAMORI",asc=asc,runs=n,model="random",created=created),indent=2))
    db.execute("INSERT INTO batches VALUES(?,?,?,?,?,?,?,?,?,?)",(batch,"HINAMORI",asc,n,0,0,"running",str(out),"random",created));db.commit()
    done=wins=0
    try:
        subprocess.run(["bash",str(root/"hinamori_probe.sh"),"--build-only"],env=env,check=True)
        dll=root/".hinamori-probe/engine/Sts2Headless/bin/Release/net9.0/Sts2Headless.dll"
        with (out/"runs_s0.jsonl").open("w",encoding="utf-8") as rows,(out/"console.log").open("w",encoding="utf-8") as log:
            for i in range(n):
                seed="H"+batch[:8].upper()+str(i)
                p=subprocess.run(["dotnet",str(dll),"one","HINAMORIMOD-HINAMORI_MOD",seed,str(i),str(asc)],env=env,cwd=root,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True,encoding="utf-8",errors="replace",timeout=180)
                log.write(p.stdout+"\n");log.flush()
                result=re.search(r"胜=(True|False) 卡住=(True|False) 层数=(\d+) 决策=(\d+) 耗时=(\d+) ms",p.stdout)
                inventory=re.search(r"^hp=(\d+)/(\d+) gold=(\d+) deck=(.*?) relics=(.*)$",p.stdout,re.M)
                if p.returncode or not result or not inventory or result[2]=="True":
                    raise RuntimeError("ラン停止: "+seed+"\n"+p.stdout[-4000:])
                win=result[1]=="True"
                cards=Counter(filter(None,inventory[4].split(",")))
                relics=Counter(filter(None,inventory[5].strip().split(",")))
                used=Counter(re.findall(r"^\[Combat[^\n]*?\] 出 ([^\s]+)",p.stdout,re.M))
                row=dict(character="HINAMORI",seed=seed,asc=asc,win=win,floor=int(result[3]),pos=result[3]+"F",version="random",steps=int(result[4]),ms=int(result[5]),final_cards=dict(cards),final_relics=dict(relics),card_uses=dict(used))
                rows.write(json.dumps(row)+"\n");rows.flush()
                done+=1;wins+=int(win)
                print(f"【{done}/{n}ラン】{'勝利' if win else '敗北'} | 到達階層: {result[3]} | 累計: {wins}勝 {done-wins}敗 | 勝率: {wins/done:.1%}",flush=True)
    finally:
        status="completed" if done==n else "incomplete"
        db.execute("UPDATE batches SET completed=?,wins=?,status=? WHERE id=?",(done,wins,status,batch));db.commit()
        print(f"【計測{ '完了' if done==n else '未完了'}】雛森桃 / A{asc} / {done}/{n}ラン / {wins}勝 {done-wins}敗",flush=True)
    return 0 if done==n else 1
