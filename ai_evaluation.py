import gzip
import json
from pathlib import Path

def read_evaluations(path, engine):
    vocab_path=Path(path)/"ai_vocab.txt"
    if not vocab_path.exists():
        vocab_path=engine/"engine/catalog/vocab.txt"
    if not vocab_path.exists(): return []
    vocab=vocab_path.read_text(encoding="utf-8").split("\n")
    result=[]
    for file in sorted(Path(path).glob("A*/replays/*.jsonl.gz")):
        try:
            with gzip.open(file,"rt",encoding="utf-8") as stream:
                head=json.loads(next(stream))
                asc=int(file.parent.parent.name[1:])
                for step,line in enumerate(stream,1):
                    row=json.loads(line)
                    if row.get("d")!=3: continue
                    probs=dict(row.get("pr",[]))
                    candidates=row.get("c",[])
                    for i,c in enumerate(candidates):
                        obj=c[1]
                        if c[0]!=7 or not obj or obj[0]!=4: continue
                        vid=obj[1]
                        if not 0<=vid<len(vocab): continue
                        key=vocab[vid]
                        if not key.startswith("CARD."): continue
                        g=row.get("g",[])
                        result.append(dict(id=key,seed=head.get("seed"),asc=asc,step=step,act=g[0] if g else None,floor=g[1] if len(g)>1 else None,score=probs.get(i),selected=i==row.get("a"),first=bool(probs) and i==max(probs,key=probs.get),complete=bool(row.get("ai_full"))))
        except (OSError,ValueError,IndexError,KeyError,TypeError,StopIteration) as exc:
            print(f"AI評価読み込み失敗: {file}: {exc}",file=__import__("sys").stderr)
    return result

if __name__=="__main__":
    import sys,runpy,shutil
    engine=Path(__file__).resolve().parent/"upstream/game-v0.114.0"
    sys.path.insert(0,str(engine/"python"))
    from sts2rl import evaluator
    original=evaluator.describe
    def describe(obs,action,probs):
        row=original(obs,action,probs)
        if row["d"]==3:
            row["pr"]=[[i,float(probs[i])] for i in range(obs.num_actions)]
            row["ai_full"]=True
        return row
    evaluator.describe=describe
    out=Path(sys.argv[sys.argv.index("--out")+1])
    shutil.copyfile(engine/"engine/catalog/vocab.txt",out/"ai_vocab.txt")
    runpy.run_path(str(engine/"tools/ability_test.py"),run_name="__main__")
