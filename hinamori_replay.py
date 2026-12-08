"""Replay recorded candidate indices, without model inference or training."""
import json
import sys
from pathlib import Path
from collections import Counter

def main():
    engine, source, out = map(Path, sys.argv[1:4])
    sys.path.insert(0, str(engine / "python"))
    from sts2env import VecEnv
    from sts2env.protocol import ActionKind, TokenKind, Zone
    raw = source.read_text(encoding="utf-8-sig").strip()
    try:
        data = json.loads(raw)
    except json.JSONDecodeError:
        data = [json.loads(line) for line in raw.splitlines() if line.strip()]
    if isinstance(data, list):
        if len(data) != 1:
            raise ValueError("再現対象を1件に絞ってください")
        data = data[0]
    data = data.get("reproduction", data)
    req = dict(data["req"])
    actions = data["actions"]
    if req.get("character") != "HINAMORIMOD-HINAMORI_MOD" or req.get("mode") != "run":
        raise ValueError("雛森のラン再現ログを指定してください")
    if not actions or not all(type(a) is int and a >= 0 for a in actions):
        raise ValueError("行動履歴が不正です")
    out.mkdir(parents=True, exist_ok=False)
    summary = dict(seed=req.get("seed"), expected_floor=data.get("floor"), expected_steps=len(actions), completed=0, status="中断")
    counts = Counter()
    def state(o, vocab):
        def name(i):
            return vocab[i] if 0 <= i < len(vocab) else str(i)
        tokens = []
        for i, (x, f) in enumerate(zip(o.tok_ints, o.tok_feats)):
            k, vid, z, owner, extra = map(int, x)
            tokens.append(dict(index=i, kind=TokenKind(k).name if k in TokenKind._value2member_map_ else str(k), id=name(vid), zone=Zone(z).name if z in Zone._value2member_map_ else str(z), owner=owner, extra=extra, features=f.tolist()))
        candidates = []
        for i, x in enumerate(o.cand_ints):
            k, a, b, key, extra = map(int, x)
            candidates.append(dict(index=i, action=ActionKind(k).name if k in ActionKind._value2member_map_ else str(k), a=tokens[a]["id"] if 0 <= a < len(tokens) else None, b=tokens[b]["id"] if 0 <= b < len(tokens) else None, raw=x.tolist(), key=name(key), label=o.labels[i] if i < len(o.labels) else None, features=o.cand_feats[i].tolist()))
        return dict(floor=o.floor, act=o.act, hp=o.hp, max_hp=o.max_hp, decision=o.decision.name, done=o.done, stuck=o.stuck, header=o.header.tolist(), tokens=tokens, candidates=candidates, extra=o.extra)
    try:
        with (out/"engine.log").open("wb") as log, (out/"trace.jsonl").open("w",encoding="utf-8") as trace, VecEnv(1, labels=False, log=log, engine="csharp") as env:
            vocab=env.envs[0].vocab()
            (out/"vocab.json").write_text(json.dumps(vocab,ensure_ascii=False),encoding="utf-8")
            o=env.reset([req])[0]
            for i,a in enumerate(actions,1):
                before=state(o,vocab)
                if o.done or o.stuck or a >= o.num_actions:
                    summary.update(status="再現経路の不一致または早期終了", next_action=a, floor=o.floor)
                    break
                chosen=before["candidates"][a]
                counts[(o.floor,chosen["action"],chosen["a"] or chosen["key"])]+=1
                trace.write(json.dumps(dict(step=i,selected=chosen,before=before),ensure_ascii=False)+"\n")
                trace.flush()
                o=env.step([a])[0]
                summary.update(completed=i,floor=o.floor)
                if i%250==0:
                    print(f"再現中：{i}/{len(actions)} 行動 / {o.floor}階",flush=True)
            else:
                summary["status"]="全行動再生完了"
            summary.update(final=state(o,vocab),same_floor=o.floor==data.get("floor"),terminal_stuck=o.stuck)
    except Exception as exc:
        summary.update(status="再現中に異常発生",error=repr(exc))
        raise
    finally:
        summary["frequent_actions"]=[dict(floor=f,action=a,target=t,count=n) for (f,a,t),n in counts.most_common(100)]
        (out/"summary.json").write_text(json.dumps(summary,ensure_ascii=False,indent=2),encoding="utf-8")
        print(f"再現結果：{summary['status']} / {summary['completed']} 行動 / 保存先：{out}",flush=True)

if __name__=="__main__":
    main()
