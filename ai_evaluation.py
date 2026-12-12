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
    root=Path(__file__).resolve().parent
    engine=Path(__import__("os").environ.get("AIDEFECT_EVAL_ENGINE",str(root/"upstream/game-v0.114.0")))
    sys.path.insert(0,str(engine/"python"))
    from sts2rl import evaluator
    ancient_ids={k[:-6] for k in json.loads((root/"Manager/localization/Base/ancients.json").read_text(encoding="utf-8")) if k.endswith(".title")}
    original_ancient=evaluator.ancient_offer
    def ancient_offer(obs, action, vocab):
        result=original_ancient(obs,action,vocab)
        if result is None: return None
        names,picked=result
        ids=set()
        for token in obs.tok_ints:
            if int(token[0])!=9: continue
            vid=int(token[1])
            if 0<=vid<len(vocab) and vocab[vid].startswith("EVENTOPT:"):
                owner=vocab[vid][9:].split(".",1)[0]
                if owner in ancient_ids: ids.add(owner)
        if len(ids)!=1: return result
        prefix=next(iter(ids))+"|"
        return tuple(prefix+n for n in names), prefix+picked if picked is not None else None
    evaluator.ancient_offer=ancient_offer
    # 計測専用の追加記録。学習・行動選択には介入しない。
    import inspect, textwrap
    def analysis_inventory(o, vocab, snapshot):
        result = {}
        for key, kind, zone in (("deck_ids", 4, 7), ("relic_ids", 5, 1)):
            ids = [vocab[int(t[1])] for t in o.tok_ints
                   if int(t[0]) == kind and int(t[2]) == zone and 0 <= int(t[1]) < len(vocab)]
            if ids:
                result[key] = ids
        if snapshot:
            try:
                snap = json.loads(snapshot)
                result["pre_route_inventory"] = {k: snap[k] for k in ("deck", "relics", "potions") if k in snap}
            except (ValueError, TypeError, KeyError):
                pass
        return result

    def analysis_action(o, a, vocab, battle, rewards, probs):
        def card(j):
            return vocab[int(o.tok_ints[j, 1])] if 0 <= j < len(o.tok_ints) and int(o.tok_ints[j, 0]) == 4 and 0 <= int(o.tok_ints[j, 1]) < len(vocab) else None
        if o.decision.name == "CARD_REWARD":
            rewards.append({"act": int(o.act), "floor": int(o.floor), "hp": int(o.hp),
                            "options": [{"action": i, "card": card(int(c[1])), "kind": int(c[0]), "probability": float(probs[i]), "selected": i == a}
                                        for i, c in enumerate(o.cand_ints[:o.num_actions])]})
        if battle is None or not o.in_combat:
            return
        stats = battle.setdefault("card_decisions", {})
        hand = {card(j) for j,t in enumerate(o.tok_ints) if int(t[0]) == 4 and int(t[2]) == 3} - {None}
        playable = {card(int(c[1])) for c in o.cand_ints[:o.num_actions] if int(c[0]) == 2} - {None}
        chosen = o.cand_ints[a]
        played = card(int(chosen[1])) if int(chosen[0]) == 2 else None
        for k in hand | playable | ({played} if played else set()):
            st = stats.setdefault(k, {"hand_decisions": 0, "playable_decisions": 0, "selected_plays": 0})
            st["hand_decisions"] += int(k in hand)
            st["playable_decisions"] += int(k in playable)
            st["selected_plays"] += int(k == played)
        battle["decision_count"] = battle.get("decision_count", 0) + 1
        battle["end_turn_actions"] = battle.get("end_turn_actions", 0) + int(int(chosen[0]) == 1)
        battle["last_observed_hp"] = int(o.hp)
        powers = battle.setdefault("observed_power_max", {})
        for j,t in enumerate(o.tok_ints):
            if int(t[0]) != 3 or not 0 <= int(t[1]) < len(vocab):
                continue
            key = vocab[int(t[1])]
            if not any(x in key.upper() for x in ("CHANT", "EMBER", "BURN")) or key.startswith("CARDMOD:"):
                continue
            owner = int(t[3])
            zone = int(o.tok_ints[owner,2]) if 0 <= owner < len(o.tok_ints) else -1
            key = str(zone) + ":" + key
            powers[key] = max(powers.get(key, 0), float(o.tok_feats[j,0]))

    priority = json.loads(__import__("os").environ.get("AIDEFECT_PRIORITY", "{}"))
    targets = set(priority.get("cards", []))
    def priority_action(o, a, vocab, rewards, probs):
        if not targets or o.decision.name != "CARD_REWARD" or int(o.act) >= priority.get("chapter", 3):
            return a
        counts = {}
        for row in rewards:
            for option in row["options"]:
                if option["selected"] and option["card"]:
                    key = option["card"].removeprefix("CARD.")
                    counts[key] = counts.get(key, 0) + 1
        candidates = []
        for i,c in enumerate(o.cand_ints[:o.num_actions]):
            j = int(c[1])
            if int(c[0]) != 7 or not 0 <= j < len(o.tok_ints) or int(o.tok_ints[j,0]) != 4:
                continue
            key = vocab[int(o.tok_ints[j,1])].removeprefix("CARD.")
            if key in targets and (not priority.get("limit") or counts.get(key,0) < priority["limit"]):
                candidates.append(i)
        return a if a in candidates or not candidates else max(candidates,key=lambda i: float(probs[i]))

    source = textwrap.dedent(inspect.getsource(evaluator.play))
    def patch(old, new):
        global source
        if source.count(old) != 1:
            raise RuntimeError("分析記録の適用箇所が一致しません: " + old)
        source = source.replace(old, new, 1)
    patch("ancients: dict[int, dict] = {}", "ancients: dict[int, dict] = {}\n        analysis_rewards = {}")
    patch("offers[i] = {}", "offers[i] = {}\n            analysis_rewards[i] = []")
    patch('"cards": card_counts(offers.pop(i, {}))', '"analysis_schema": 2, "priority": priority, "reward_decisions": analysis_rewards.pop(i, []), "cards": card_counts(offers.pop(i, {}))')
    patch('combats[i].append(o.extra["combat"])', 'combats[i].append(dict(o.extra["combat"], **analysis_inventory(o, vocab, snap_of.get(i))))')
    patch("for k, (i, a) in enumerate(zip(ids, acts)):", "for k, (i, a) in enumerate(zip(ids, acts)):\n                if mode_of[i] == MODE_RUN:\n                    original_action = a\n                    a = priority_action(obs[i], a, vocab, analysis_rewards[i], probs[k])\n                    analysis_action(obs[i], a, vocab, combats[i][-1] if combats[i] else None, analysis_rewards[i], probs[k])\n                    if obs[i].decision.name == \"CARD_REWARD\":\n                        analysis_rewards[i][-1].update(original_action=int(original_action), forced=bool(a != original_action))")
    evaluator.__dict__.update(analysis_inventory=analysis_inventory, analysis_action=analysis_action, priority_action=priority_action, priority=priority)
    exec(compile(source, "<analysis-evaluator>", "exec"), evaluator.__dict__)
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
