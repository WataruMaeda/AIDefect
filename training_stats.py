"""Completed rollout statistics; separate from optimizer sample counts."""
import json
import time
from collections import Counter
from pathlib import Path

# Observation-only checks: skip ambiguous transitions rather than inventing effects.
FREE_POTIONS = {"ATTACK_POTION","SKILL_POTION","POWER_POTION","COLORLESS_POTION","LIQUID_MEMORIES","TOUCH_OF_INSANITY","OROBIC_ACID","BOTTLED_SONG"}

def validate(cfg,t,final,vocab):
    from sts2env.protocol import ActionKind, TokenKind, Zone, DecisionKind
    def name(i):
        return vocab[int(i)] if 0 <= int(i) < len(vocab) else ""
    def hand(o):
        result={}
        for x,f in zip(o.tok_ints,o.tok_feats):
            if x[0]!=TokenKind.POWER or name(x[1])!="CARDMOD:HINAMORI_CHANT": continue
            j=int(x[3])
            if 0<=j<len(o.tok_ints):
                card=o.tok_ints[j]
                if card[0]==TokenKind.CARD and card[2]==Zone.HAND and not f[3]:
                    result.setdefault(name(card[1]),[]).append(float(f[0]))
        return result
    pending=None
    warnings=[]
    seen=set()
    def warn(o,rule,target,expected,actual,step,potion=""):
        key=(rule,o.floor,target,potion)
        if key in seen: return
        seen.add(key)
        warnings.append(dict(date=time.strftime("%Y-%m-%dT%H:%M:%S%z"),version=t.version,seed=(t.req or {}).get("seed"),floor=o.floor,step=step,rule=rule,message=rule,target=target,expected=expected,actual=actual,potion=potion,run_id=str(t.gid)))
    for step,(o,a) in enumerate(zip(t.obs,t.actions)):
        if o.in_combat:
            for x,f in zip(o.tok_ints,o.tok_feats):
                n=name(x[1])
                if x[0]==TokenKind.POWER and n=="POWER:HINAMORI_EMBER_STATE" and f[0]<0:
                    warn(o,"火種が負数","火種","0以上",float(f[0]),step)
                if x[0]==TokenKind.POWER and n=="CARDMOD:HINAMORI_CHANT" and f[0]<0:
                    # Negative cost may be an intentional sentinel; do not flag it.
                    continue
        k,j,_,key=map(int,o.cand_ints[a,:4])
        obj=name(o.tok_ints[j,1]) if 0<=j<len(o.tok_ints) else name(key)
        if pending:
            potion,before,floor,selected=pending
            if not o.in_combat or o.floor!=floor:
                pending=None
            elif o.decision==DecisionKind.COMBAT:
                after=hand(o)
                for card,costs in after.items():
                    added=len(costs)>len(before.get(card,[]))
                    chosen=(potion=="TOUCH_OF_INSANITY" and card==selected and len(costs)==1)
                    if (added or chosen) and costs and min(costs)>0:
                        warn(o,"ポーション無料化後の詠唱コスト不一致",card,0,min(costs),step,potion)
                pending=None
            elif k==ActionKind.SELECT_CARD:
                pending=(potion,before,floor,obj)
        if k==ActionKind.USE_POTION and obj.removeprefix("POTION.") in FREE_POTIONS:
            pending=(obj.removeprefix("POTION."),hand(o),o.floor,None)
    if warnings:
        with (Path(cfg.run_dir)/"training_warnings.jsonl").open("a",encoding="utf-8") as f:
            for row in warnings: f.write(json.dumps(row,ensure_ascii=False)+"\n")
        print(f"仕様検証警告：{len(warnings)}件（シード：{(t.req or {}).get('seed')}）",flush=True)

def battle_records(observations, final, vocab):
    """Observed initial enemy composition; only confirmed outcomes count."""
    from sts2env.protocol import TokenKind, Zone
    battles=[]
    active=None
    def finish(o):
        nonlocal active
        if active is None: return
        if o.combats_won > active["before_wins"]:
            active["outcome"]="win"
        elif o.done and not o.victory and not o.stuck and o.hp<=0 and o.floor==active["floor"]:
            active["outcome"]="loss"
        else:
            active["outcome"]="unknown"
        active.pop("before_wins")
        battles.append(active)
        active=None
    for o in observations:
        if active is not None and (not o.in_combat or o.floor!=active["floor"] or o.act+1!=active["act"] or o.combats_won>active["before_wins"]):
            finish(o)
        if o.in_combat and active is None:
            enemies=sorted(vocab[int(x[1])] for x in o.tok_ints if x[0]==TokenKind.CREATURE and x[2]==Zone.ENEMY and 0<=int(x[1])<len(vocab))
            if enemies:
                active=dict(id=" + ".join(enemies),act=int(o.act)+1,floor=int(o.floor),before_wins=int(o.combats_won),start_hp=int(o.hp))
    finish(final)
    return battles

def record(cfg,t,final,vocab,offers):
    from sts2env.protocol import ActionKind, TokenKind, Zone
    if final.stuck or not t.obs:
        return
    try:
        validate(cfg,t,final,vocab)
    except Exception as exc:
        with (Path(cfg.run_dir)/"validation_errors.log").open("a",encoding="utf-8") as f:
            import traceback
            traceback.print_exc(file=f)
        print("仕様検証処理に失敗しました（調査用ログを参照）",flush=True)
    def name(i):
        return vocab[i] if 0 <= i < len(vocab) else str(i)
    plays, choices, gained, removed, upgrades, relics = (Counter() for _ in range(6))
    previous_deck = previous_up = previous_relic = None
    for o,a in zip(t.obs,t.actions):
        k,j,_,key = map(int,o.cand_ints[a,:4])
        obj = name(int(o.tok_ints[j,1])) if j >= 0 else name(key)
        if k == ActionKind.PLAY_CARD: plays[obj] += 1
        if k != ActionKind.PLAY_CARD:
            choices[ActionKind(k).name+":"+obj] += 1
        rel = Counter(name(int(x[1])) for x in o.tok_ints if x[0]==TokenKind.RELIC and x[2]==Zone.ALLY)
        if previous_relic is not None: relics.update(rel-previous_relic)
        previous_relic=rel
        if not o.in_combat:
            deck=Counter(); up=Counter()
            for x,f in zip(o.tok_ints,o.tok_feats):
                if x[0]==TokenKind.CARD and x[2]==Zone.DECK:
                    n=name(int(x[1])); deck[n]+=1; up[n]+=int(f[3])
            if deck:
                if previous_deck is not None:
                    gained.update(deck-previous_deck); removed.update(previous_deck-deck)
                    for n in deck.keys() & previous_deck.keys():
                        if deck[n]==previous_deck[n] and up[n]>previous_up[n]: upgrades[n]+=up[n]-previous_up[n]
                previous_deck,previous_up=deck,up
    row=dict(id=t.gid,version=t.version,seed=(t.req or {}).get("seed"),win=bool(final.victory),floor=int(final.floor),steps=len(t.actions),seconds=time.time()-t.t0,cards=offers(t.cards),ancient=offers(t.ancient),plays=dict(plays),choices=dict(choices),gained=dict(gained),removed=dict(removed),upgrades=dict(upgrades),relics=dict(relics))
    try:
        row["battles"]=battle_records(t.obs,final,vocab)
    except Exception:
        import traceback
        with (Path(cfg.run_dir)/"battle_stats_errors.log").open("a",encoding="utf-8") as f:
            traceback.print_exc(file=f)
    with (Path(cfg.run_dir)/"completed_rollouts.jsonl").open("a",encoding="utf-8") as f:
        f.write(json.dumps(row,ensure_ascii=False)+"\n")

def report(folder):
    rows=[]; seen=set()
    path=folder/"completed_rollouts.jsonl"
    if path.exists():
        for line in path.open(encoding="utf-8"):
            try: row=json.loads(line)
            except ValueError: continue
            if row["id"] not in seen:
                seen.add(row["id"]); rows.append(row)
    cards={}; relics={}; choices=Counter(); battles={}
    for row in rows:
        for b in row.get("battles",[]):
            c=battles.setdefault((b["act"],b["id"]),dict(id=b["id"],act=b["act"],encounters=0,wins=0,losses=0,unknown=0,start_hp_sum=0))
            c["encounters"]+=1
            c[{"win":"wins","loss":"losses","unknown":"unknown"}[b["outcome"]]]+=1
            c["start_hp_sum"]+=b["start_hp"]
    for row in rows:
        for key in ("cards","plays","gained","removed","upgrades"):
            for n,v in row[key].items():
                if n.startswith("_"): continue
                n=n.removeprefix("CARD.")
                c=cards.setdefault(n,dict(id=n,offered=0,picked=0,plays=0,gained=0,removed=0,upgrades=0))
                if key=="cards": c["offered"]+=sum(v[:3]); c["picked"]+=sum(v[3:])
                else: c[key]+=v
        for n,v in row["relics"].items():
            n=n.removeprefix("RELIC.")
            relics.setdefault(n,dict(id=n,gained=0,offered=0,picked=0))["gained"]+=v
        for n,v in row["ancient"].items():
            if n.startswith("_"): continue
            c=relics.setdefault(n,dict(id=n,gained=0,offered=0,picked=0))
            c["offered"]+=sum(v[:3]); c["picked"]+=sum(v[3:])
        choices.update(row["choices"])
    import re
    history=[]
    log=folder/"manager.log"
    if log.exists():
        for line in log.open(errors="replace"):
            if line.startswith("time="):
                m=dict(re.findall(r"(\w+)=([^\s]+)",line))
                if "total_steps" in m: history.append({k:m.get(k,"") for k in ("version","total_steps","run_episodes","run_win_rate","run_floor_mean","sps")})
    return dict(battle_runs=sum("battles" in r for r in rows),battles=list(battles.values()),runs=len(rows),wins=sum(r["win"] for r in rows),steps=sum(r["steps"] for r in rows),seconds=sum(r["seconds"] for r in rows),cards=list(cards.values()),relics=list(relics.values()),choices=[dict(id=k,count=v) for k,v in choices.most_common()],history=history)

def record_stuck(cfg,t,final,vocab):
    """Keep bounded diagnostic snapshots without changing training outcomes."""
    import traceback
    from sts2env.protocol import ActionKind, TokenKind, Zone
    try:
        def name(i):
            i=int(i)
            return vocab[i] if 0<=i<len(vocab) else str(i)
        def snapshot(o):
            tokens=[]
            for x,f in zip(o.tok_ints,o.tok_feats):
                if int(x[0]) not in (int(TokenKind.CREATURE),int(TokenKind.POWER),int(TokenKind.CARD),int(TokenKind.RELIC)): continue
                tokens.append(dict(kind=TokenKind(int(x[0])).name,id=name(x[1]),zone=int(x[2]),zone_name=Zone(int(x[2])).name if int(x[2]) in Zone._value2member_map_ else str(int(x[2])),owner=int(x[3]),features=[float(v) for v in f]))
            return dict(floor=int(o.floor),hp=int(o.hp),header=[int(v) for v in getattr(o,"header",[])],tokens=tokens)
        history=[]
        start=max(0,len(t.actions)-100)
        for i in range(start,min(len(t.obs),len(t.actions))):
            o=t.obs[i]
            k,j,b,key=map(int,o.cand_ints[t.actions[i],:4])
            target=name(o.tok_ints[j,1]) if 0<=j<len(o.tok_ints) else name(key)
            history.append(dict(step=i+1,action=ActionKind(k).name if k in ActionKind._value2member_map_ else str(k),target=target,choice=int(t.actions[i]),candidate=[k,j,b,key],state=snapshot(o)))
        signatures=Counter(json.dumps(x["state"]["tokens"],sort_keys=True) for x in history)
        final_error=None
        try:
            final_state=snapshot(final)
            final_state["tokens_available"]=True
        except Exception as exc:
            final_error=f"{type(exc).__name__}: {exc}"
            final_state=dict(floor=int(getattr(final,"floor",-1)),hp=getattr(final,"hp",None),tokens=None,tokens_available=False)
        row=dict(seed=(t.req or {}).get("seed"),version=int(t.version),floor=int(final.floor),steps=len(t.actions),history=history,final=final_state,final_snapshot_error=final_error,last_observed_state=history[-1]["state"] if history else None,repeated_token_states=max(signatures.values(),default=0))
        with (Path(cfg.run_dir)/"stuck_diagnostics.jsonl").open("a",encoding="utf-8") as f:
            f.write(json.dumps(row,ensure_ascii=False)+"\n")
            f.flush()
            import os
            os.fsync(f.fileno())
    except Exception:
        with (Path(cfg.run_dir)/"stuck_diagnostics_errors.log").open("a",encoding="utf-8") as f:
            traceback.print_exc(file=f)

