#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
root="$PWD"
src="$root/upstream/game-v0.114.0"
work="$root/.hinamori-probe"
steps="${1:-2048}"
export HINAMORI_ENVS="${HINAMORI_ENVS:-2}"
export HINAMORI_ASCENSION="${HINAMORI_ASCENSION:-0}"
[[ "$HINAMORI_ASCENSION" =~ ^([0-9]|10)$ ]] || exit 2
[[ "$HINAMORI_ENVS" =~ ^([1-9]|1[0-6])$ ]] || exit 2
device="${2:-cpu}"
run_dir="${3:-$root/results/hinamori-training}"
ckpt="${4:-$root/upstream/weights/files_v6/ironclad_ema_v24782.pt}"
[[ "$steps" =~ ^[1-9][0-9]*$ ]] || exit 2
[[ "$device" == cpu || "$device" == cuda ]] || exit 2
mkdir -p "$run_dir"
run_dir="$(realpath "$run_dir")"
exec 9>"$work.training.lock"
flock -n 9 || { echo "Training already running"; exit 1; }
# Keep the lock in this shell; do not pass it to long-lived child processes.
test -x "$src/.venv/bin/python"
export PATH="$HOME/.dotnet:$PATH"
bash hinamori_probe.sh catalog v0.114.0 9>&-
# Copy Python sources so their repository-relative catalog and DLL paths
# resolve to the same isolated engine, not the vanilla installation.
rsync -a --checksum --exclude __pycache__ "$src/python/" "$work/python/"
cp "$root/training_stats.py" "$work/python/sts2rl/hinamori_stats.py"
mkdir -p "$work/tools"
cp "$src/tools/ability_test.py" "$work/tools/"
export HINAMORI_LOCALE_DIR="$root/Manager/localization/HinamoriMod"
export HINAMORI_PROBE_DATA="$work/userdata"
export HINAMORI_MOD_DIR="$STS2_DIR/mods/HinamoriMod"
base="${BASELIB_DIR:-}"
if [[ -z "$base" ]]; then
  base="$(find "$STS2_DIR/../../workshop/content/2868840" -name BaseLib.dll -printf '%h\n' | head -n 1)"
fi
export HINAMORI_BASELIB_DIR="$(realpath "$base")"
export HINAMORI_MOD_DIR="$(realpath "$HINAMORI_MOD_DIR")"
test -f "$HINAMORI_BASELIB_DIR/BaseLib.dll"
"$src/.venv/bin/python" - "$work" "$run_dir" "$ckpt" "$steps" "$device" <<'PY'
import sys, json, os
from pathlib import Path
import torch
work, run, source = map(Path, sys.argv[1:4])
steps, device = int(sys.argv[4]), sys.argv[5]
if device == "cuda" and not torch.cuda.is_available():
    raise SystemExit("CUDA is unavailable")
def replace(path, old, new):
    p = work / "python" / path
    s = p.read_text()
    if s.count(old) != 1:
        raise RuntimeError(f"Unexpected upstream source: {path}: {old}")
    p.write_text(s.replace(old, new))
# Mix the policy with a targeted reward exploration distribution.
replace("sts2rl/actor.py", "                wp_phi, pg_phi = {}, {}", '''                priority = json.loads(os.environ.get("AIDEFECT_TRAIN_PRIORITY", "{}"))
                if priority.get("cards"):
                    target = set(priority["cards"])
                    mix = float(priority["rate"])
                    for k, i in enumerate(ids):
                        tr, o = trajs[i], obs[k]
                        if tr.mode != MODE_RUN or o.decision != DecisionKind.CARD_REWARD or int(o.act) >= priority["chapter"]:
                            continue
                        counts = Counter()
                        for old, action in zip(tr.obs, tr.actions):
                            if old.decision == DecisionKind.CARD_REWARD and int(old.cand_ints[action,0]) == int(ActionKind.PICK_CARD_REWARD):
                                counts[cand_name(old, action, vocab).removeprefix("CARD:").removeprefix("CARD.")] += 1
                        eligible = [j for j in range(o.num_actions) if int(o.cand_ints[j,0]) == int(ActionKind.PICK_CARD_REWARD)
                                    and (key := cand_name(o,j,vocab).removeprefix("CARD:").removeprefix("CARD.")) in target
                                    and (not priority["limit"] or counts[key] < priority["limit"])]
                        if not eligible:
                            continue
                        if priority.get("mode", "intervention") == "intervention":
                            if rng.random() < mix:
                                a = int(rng.choice(eligible))
                                lp = torch.log_softmax(logits[k,:o.num_actions].float(), -1).detach().cpu().numpy()
                                acts[k], logp[k], logp_mu[k] = a, lp[a], lp[a]
                                forced[k] = True
                                det[k] = True
                                tr.choices["INTERVENTION:" + cand_name(o,a,vocab)] += 1
                            else:
                                tr.choices["NATURAL_PRIORITY:" + cand_name(o,int(acts[k]),vocab)] += 1
                            continue
                        lp = torch.log_softmax(logits[k,:o.num_actions].float(), -1).detach().cpu().numpy()
                        pi = np.exp(lp.astype(np.float64)); pi /= pi.sum()
                        q = np.zeros_like(pi); q[eligible] = 1.0 / len(eligible)
                        mu = (1-mix)*pi + mix*q
                        a = int(rng.choice(len(mu), p=mu/mu.sum()))
                        acts[k], logp[k], logp_mu[k] = a, lp[a], np.log(mu[a])
                        forced[k] = True
                        det[k] = False
                        tr.choices["EXPLORE:priority_reward"] += 1
                wp_phi, pg_phi = {}, {}''')
# forced + det identifies an external intervention, not a policy decision.
replace("sts2rl/train.py", "for grp in (fresh & macro & ~legacy, fresh & ~macro & ~det):",
    "for grp in (fresh & macro & ~legacy & ~det, fresh & ~macro & ~det):")
replace("sts2rl/train.py", '"ppo_klp": old_logp, "ppo_klw": (~forced).astype(np.float32), "ppo_g": diag_g}',
    '"ppo_klp": old_logp, "ppo_klw": (~forced).astype(np.float32), "ppo_g": diag_g, "intervention": (forced & det).astype(np.float32)}')
replace("sts2rl/train.py", 'if cfg.combat_only_pi:      #', 'ent_w = ent_w * (1 - b["intervention"])\n                    if cfg.combat_only_pi:      #')
replace("sts2rl/train.py", '/ W.sum()', '/ W.sum().clamp(min=1e-8)')
replace("sts2rl/train.py", 't["legacy"] = t["forced"] if not t["mu_ok"] else np.zeros(t["len"], bool)', 't["legacy"] = (t["forced"] if not t["mu_ok"] else np.zeros(t["len"], bool)) & ~np.asarray(t.get("det", np.zeros(t["len"], bool)), dtype=bool)')
char = "HINAMORIMOD-HINAMORI_MOD"
ascension = int(os.environ["HINAMORI_ASCENSION"])
# Full-run only: do not invent a synthetic combat curriculum or card pools.
replace("sts2rl/actor.py",
    "cur = CombatCurriculum(cat, CurriculumConfig.for_character(cfg.character), seed=cfg.seed * 1000 + rank)",
    f"cur = CombatCurriculum(cat, CurriculumConfig(character=cfg.character, ascension={ascension}, pool='__unused__', relic_pools=(), potion_pools=()), seed=cfg.seed * 1000 + rank) if cfg.character == 'HINAMORIMOD-HINAMORI_MOD' and cfg.run_fraction == 1.0 else CombatCurriculum(cat, CurriculumConfig.for_character(cfg.character), seed=cfg.seed * 1000 + rank)")
replace("sts2rl/actor.py", '"ascension": 10, "seed": f"R{rank}_',
    '"ascension": (' + str(ascension) + ' if cfg.character == "HINAMORIMOD-HINAMORI_MOD" else 10), "seed": f"R{rank}_')
replace("sts2rl/actor.py", "req.update(cfg.cut_flags())",
    'if cfg.character == "HINAMORIMOD-HINAMORI_MOD": req["obs_format"] = 28\n            req.update(cfg.cut_flags())')
replace("sts2env/protocol.py", "return FORMAT_BY_CHARACTER.get(character, FORMAT_VERSION)",
    'return 28 if character == "HINAMORIMOD-HINAMORI_MOD" else FORMAT_BY_CHARACTER.get(character, FORMAT_VERSION)')
# Abort rather than train on an engine error masquerading as defeat.
replace("sts2rl/actor.py", "win = _finish(cfg, t, final, out_queue, rank)",
    'if cfg.character == "HINAMORIMOD-HINAMORI_MOD" and final.stuck:\n            from .hinamori_stats import record_stuck\n            record_stuck(cfg, t, final, vocab)\n            raise RuntimeError("Hinamori run stuck; inspect stuck.jsonl and engine logs")\n        win = _finish(cfg, t, final, out_queue, rank)')
replace("sts2rl/actor.py", "win = _finish(cfg, t, final, out_queue, rank)", 'win = _finish(cfg, t, final, out_queue, rank)\n        if cfg.character == "HINAMORIMOD-HINAMORI_MOD" and not final.stuck:\n            from .hinamori_stats import record\n            record(cfg, t, final, vocab, offer_counts)')
replace("sts2rl/train.py", '"config": cfg.to_dict(), **(extra or {})}, tmp)', '"config": cfg.to_dict(), "hinamori_ascension": ' + str(ascension) + ', **(extra or {})}, tmp)')
replace("sts2rl/train.py", "    os.replace(tmp, path)\n\n\ndef params_finite", '''    os.replace(tmp, path)
    if cfg.character == "HINAMORIMOD-HINAMORI_MOD" and path.name == "latest.pt" and version > 0 and version % 100 == 0:
        archive = path.parent / "checkpoints"
        archive.mkdir(exist_ok=True)
        dest = archive / f"v{version:06d}-s{total_steps}.pt"
        try:
            os.link(path, dest)
            print(f"モデルを世代別保存：第{version}世代", flush=True)
        except FileExistsError:
            pass


def params_finite''')
latest = run / "latest.pt"
if latest.exists():
    blob = torch.load(latest, map_location="cpu", weights_only=False)
    if blob.get("config", {}).get("character") != char:
        raise SystemExit("Not a Hinamori checkpoint")
    if blob.get("obs_format") != 28:
        raise SystemExit("Unexpected observation format")
    if int(blob.get("hinamori_ascension", 0)) != ascension:
        raise SystemExit("学習難易度が既存モデルと異なります。別のモデル名を指定してください。")
    cfg = dict(blob["config"])
    previous = int(blob["total_steps"])
else:
    blob = torch.load(source, map_location="cpu", weights_only=False)
    if blob.get("config", {}).get("character") not in (char, "IRONCLAD"):
        raise SystemExit("Unsupported initial checkpoint character")
    if blob.get("config", {}).get("character") == char and blob.get("obs_format") != 28:
        raise SystemExit("Unexpected observation format")
    cfg = dict(model=blob["config"]["model"], character=char,
        actors=1, envs_per_actor=2, run_fraction=1.0,
        batch_steps=1024, minibatch=128, epochs=2, lr=3e-5,
        opt_warmup=10, route_summary=True, loop_cut=True, stall_turns=20,
        eval_runs=0, eval_combats=0, exam_every=0, save_every=1,
        solver_share=0.0, solver_export_every_s=[0.0,0.0,0.0],
        deck_over_coef=0.0, upgrade_coef=0.0, rare_coef=0.0,
        relic_coef=0.0, phi_coef=0.0, train_bonus_hp=0,
        engine="csharp", learner_bf16=False, learner_fast=False,
        learner_compile=False, run_replay_frac=0.1)
    previous = 0
    # Keep the pretrained weights and alignment metadata, not the old optimizer or counters.
    initial = {k: blob[k] for k in ("state","content_names","vocab_n","obs_format","catalog_version") if k in blob}
    initial.update(version=0, progress=0.0, total_steps=0, phi_steps=0, config=cfg, obs_format=28, hinamori_ascension=ascension)
    torch.save(initial, latest.with_suffix(".tmp"))
    os.replace(latest.with_suffix(".tmp"), latest)
cfg.update(run_dir=str(run), actor_device=device, learner_device=device,
           envs_per_actor=int(os.environ["HINAMORI_ENVS"]),
           run_segment_steps=0, total_steps=previous+steps, seed=int(cfg.get("seed",0))+1+int(os.environ.get("HINAMORI_RETRY_SEED_OFFSET","0")))
priority = json.loads(os.environ.get("AIDEFECT_TRAIN_PRIORITY", "{}"))
if priority.get("cards") and priority.get("mode", "intervention") == "intervention":
    # Avoid paths that may discard the intervention marker.
    cfg.update(macro_cross_segment=False, run_replay_frac=0.0, combat_anchor_coef=0.0, ppg_every=0, explore_offpolicy=True)
(run/"launch.json").write_text(json.dumps(cfg, indent=2), encoding="utf-8")
print(f"雛森 PPO: A{ascension} / {previous} → {previous+steps} decisions / {device}", flush=True)
PY
"$src/.venv/bin/python" -I "$work/python/train_defect.py" --config "$run_dir/launch.json" 9>&-
echo "Checkpoint: $run_dir/latest.pt"
