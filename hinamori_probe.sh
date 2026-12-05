#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
root="$PWD"
: "${STS2_DIR:?Set STS2_DIR to your installed game directory}"
base="${BASELIB_DIR:-}"
if [[ -z "$base" ]]; then
  base="$(find "$STS2_DIR/../../workshop/content/2868840" -name BaseLib.dll -printf '%h\n' | head -n 1)"
fi
mod="$STS2_DIR/mods/HinamoriMod"
test -f "$base/BaseLib.dll"
test -f "$mod/HinamoriMod.dll"
src="$root/upstream/game-v0.114.0"
work="$root/.hinamori-probe"
mkdir -p "$work"
# Copy source only; never change the normal evaluation engine.
rsync -a --checksum --exclude bin --exclude obj --exclude /catalog/vocab.txt "$src/engine/" "$work/engine/"
if [[ ! -f "$work/engine/catalog/vocab.txt" ]]; then
  cp "$src/engine/catalog/vocab.txt" "$work/engine/catalog/vocab.txt"
fi
export HINAMORI_LOCALE_DIR="$root/Manager/localization/HinamoriMod"
# Reject stale or incomplete localization before starting a training process.
python3.12 - "$HINAMORI_LOCALE_DIR/cards.json" <<'LOCALE_CHECK'
import json, sys
from pathlib import Path
entries = json.loads(Path(sys.argv[1]).read_text(encoding="utf-8-sig"))
key = "HINAMORIMOD-RESOLUTE_ACTION_MOMO.selectionScreenPrompt"
if not isinstance(entries.get(key), str) or not entries[key].strip():
    raise SystemExit("雛森MODのカード選択文言が不足しています。AIDefectを更新してください: " + key)
LOCALE_CHECK
export HINAMORI_PROBE_DATA="$work/userdata"
export HINAMORI_MOD_DIR="$mod"
export HINAMORI_BASELIB_DIR="$base"
python3.12 - "$work/engine/Sts2Headless" <<'PY'
import pathlib,sys
p=pathlib.Path(sys.argv[1])
f=p/"Bootstrap.cs"
s=f.read_text()
anchor="        ModelDb.Init();"
assert s.count(anchor)==1
f.write_text(s.replace(anchor,"        ModProbe.Load();\n"+anchor+"\n        ModProbe.ListCharacters();"))
f=p/"GameShim.cs"
s=f.read_text()
anchor='__result = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(VirtualFs.Map(path)))!;'
assert s.count(anchor)==1
f.write_text(s.replace(anchor,anchor+'''
        var localeDir = Environment.GetEnvironmentVariable("HINAMORI_LOCALE_DIR");
        if (!string.IsNullOrEmpty(localeDir))
        {
            var file = Path.Combine(localeDir, Path.GetFileName(path));
            if (File.Exists(file))
            {
                var entries = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file))!;
                foreach (var entry in entries)
                    if (entry.Key.StartsWith("HINAMORIMOD-", StringComparison.OrdinalIgnoreCase))
                        __result[entry.Key] = entry.Value;
                if (string.Equals(Path.GetFileName(path), "cards.json", StringComparison.OrdinalIgnoreCase))
                {
                    const string prompt = "HINAMORIMOD-RESOLUTE_ACTION_MOMO.selectionScreenPrompt";
                    if (!__result.TryGetValue(prompt, out var value) || string.IsNullOrWhiteSpace(value))
                        throw new InvalidOperationException("Missing Hinamori selection prompt: " + prompt);
                }
            }
        }
'''))
# Validate required game state explicitly instead of suppressing nullable warnings.
def replace_once(file, old, new):
    f=p/file
    s=f.read_text()
    if s.count(old)!=1:
        raise RuntimeError(f"Unexpected upstream source: {file}: {old}")
    f.write_text(s.replace(old,new))

replace_once("Engine/UiFlows.cs",
    "RelicCmd.Obtain(relic, r.player)",
    'RelicCmd.Obtain(relic, r.player ?? throw new InvalidOperationException("Relic award has no recipient"))')
replace_once("Engine/RunSession.cs",
    "MerchantCardEntry c => c.CreationResult.Card,",
    'MerchantCardEntry c => (c.CreationResult ?? throw new InvalidOperationException("Stocked merchant card has no creation result")).Card,')
replace_once("Engine/RunSession.cs",
    "MerchantCardEntry c => c.CreationResult.Card.Id.Entry,",
    'MerchantCardEntry c => (c.CreationResult ?? throw new InvalidOperationException("Stocked merchant card has no creation result")).Card.Id.Entry,')
replace_once("Engine/Obs/Events.cs",
    "var pots = fp.Owner.Potions.ToList();",
    "if (fp.Owner is not { } owner) return (0, 0);\n            var pots = owner.Potions.ToList();")
# Add mod-specific observations without changing the base feature layout.
replace_once("Engine/Obs/Cards.cs", "int cardTok = NumTokens - 1;", """int cardTok = NumTokens - 1;
        if (HinamoriObservation.CardInfo(c, out var chant, out var tags, out var allChant))
        {
            Begin(); _f[0] = chant; _f[1] = (tags & 1) != 0 ? 1 : 0;
            _f[2] = (tags & 2) != 0 ? 1 : 0; _f[3] = allChant ? 1 : 0;
            Emit(null, TokenKind.Power, Vocab.Id("CARDMOD:HINAMORI_CHANT"), zone, cardTok, 0);
        }""")
replace_once("Engine/Obs/Creatures.cs", "int pwRank = 0;", """if (c.Player is { } player && HinamoriObservation.Ember(player, out var ember))
        {
            Begin(); _f[0] = ember;
            Emit(null, TokenKind.Power, Vocab.Id("POWER:HINAMORI_EMBER_STATE"), Zone.Ally, tok, 0);
        }
        int pwRank = 0;""")
replace_once("Engine/Catalog.cs", "int before = Vocab.Count;", """int before = Vocab.Count;
        Vocab.Add("CARDMOD:HINAMORI_CHANT");
        Vocab.Add("POWER:HINAMORI_EMBER_STATE");""")
# Preserve generated vocabulary across rebuilds; upstream rsync otherwise resets it.
replace_once("RandomDriver.cs", "var c = d.Choices[j];", """var c = d.Choices[j];
            if (Environment.GetEnvironmentVariable("HINAMORI_TRACE_OBS") == "1" && d.Kind == DecisionKind.Combat)
            {
                var obs = Observation.Build(run, d, true);
                HinamoriObservation.Trace(obs, i, c.Label);
            }""")
f=p/"Program.cs"
s=f.read_text()
anchor="PlayOne(c, 10, pos.ElementAtOrDefault(2)"
assert s.count(anchor)==1
f.write_text(s.replace(anchor,'PlayOne(c, int.Parse(pos.ElementAtOrDefault(4) ?? "10"), pos.ElementAtOrDefault(2)'))
PY
cat > "$work/engine/Sts2Headless/HinamoriObservation.cs" <<'CS'
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Entities.Players;
using System.Reflection;
namespace Sts2Headless;
static class HinamoriObservation
{
    const string Prefix = "HinamoriMod.HinamoriModCode.";
    static Type? Find(string name) => AppDomain.CurrentDomain.GetAssemblies()
        .Select(a => a.GetType(Prefix + name, false)).FirstOrDefault(t => t != null);
    static readonly Type CardBase = Find("Cards.HinamoriModCard") ?? throw new InvalidOperationException("Missing Hinamori card API");
    static readonly PropertyInfo Cost = CardBase.GetProperty("EffectiveChantCost") ?? throw new MissingMemberException("EffectiveChantCost");
    static readonly PropertyInfo Tags = CardBase.GetProperty("HinamoriTags") ?? throw new MissingMemberException("HinamoriTags");
    static readonly MethodInfo EmberGetter = Find("Commands.EmberState")?.GetMethod("GetAmount", new[]{typeof(Player)}) ?? throw new MissingMethodException("EmberState.GetAmount");
    public static void Trace(Observation obs, int step, string action)
    {
        if (obs.NumTokens == 0 || obs.TF.Count % obs.NumTokens != 0)
            throw new InvalidOperationException("Invalid observation shape");
        int stride = obs.TF.Count / obs.NumTokens;
        var rows = new List<object>();
        for (int i = 0; i < obs.NumTokens; i++)
        {
            int off = i * Observation.TokInts;
            int id = obs.TI[off + 1];
            string key = Vocab.AllKeys[id];
            if (!key.Contains("HINAMORI", StringComparison.Ordinal)) continue;
            int owner = obs.TI[off + 3];
            string? ownerKey = owner >= 0 && owner < obs.NumTokens
                ? Vocab.AllKeys[obs.TI[owner * Observation.TokInts + 1]] : null;
            rows.Add(new { key, owner, ownerKey, zone = obs.TI[off + 2],
                features = obs.TF.GetRange(i * stride, Math.Min(4, stride)) });
        }
        Console.WriteLine("[HINA_OBS] " + System.Text.Json.JsonSerializer.Serialize(new { step, action, rows }));
    }
    public static bool CardInfo(CardModel card, out int cost, out int tags, out bool all)
    {
        cost = -1; tags = 0; all = false;
        if (!CardBase.IsInstanceOfType(card)) return false;
        cost = Convert.ToInt32(Cost.GetValue(card));
        tags = Convert.ToInt32(Tags.GetValue(card));
        all = card.GetType().FullName == Prefix + "Cards.BlackCoffinMomo";
        return true;
    }
    public static bool Ember(Player player, out float amount)
    {
        amount = 0;
        if (!player.Character.Id.Entry.StartsWith("HINAMORIMOD-", StringComparison.Ordinal)) return false;
        amount = Convert.ToSingle(EmberGetter.Invoke(null, new object[]{player}));
        return true;
    }
}
CS
cat > "$work/engine/Sts2Headless/ModProbe.cs" <<'CS'
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using System.Runtime.Loader;
using MegaCrit.Sts2.Core.Models;
namespace Sts2Headless;
static class ModProbe
{
    static readonly string BaseDir = Environment.GetEnvironmentVariable("HINAMORI_BASELIB_DIR")!;
    static readonly string ModDir = Environment.GetEnvironmentVariable("HINAMORI_MOD_DIR")!;
    public static void Load()
    {
        AssemblyLoadContext.Default.Resolving += (ctx,name) =>
        {
            foreach(var dir in new[]{BaseDir,ModDir})
            {
                var path=Path.Combine(dir,name.Name+".dll");
                if(File.Exists(path)) return ctx.LoadFromAssemblyPath(path);
            }
            return null;
        };
        var loaded=new List<Assembly>();
        foreach(var path in new[]{Path.Combine(BaseDir,"BaseLib.dll"),Path.Combine(BaseDir,"BaseLibCompatibilityHelper.dll"),Path.Combine(ModDir,"HinamoriMod.dll")})
        {
            if(!File.Exists(path)) continue;
            Console.WriteLine("[MOD] Loading "+path);
            var assembly=AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
            loaded.Add(assembly);
            foreach(var type in assembly.GetTypes())
            foreach(var attr in type.GetCustomAttributesData().Where(a=>a.AttributeType.Name=="ModInitializerAttribute"))
            {
                var name=attr.ConstructorArguments.FirstOrDefault().Value as string;
                if(string.IsNullOrEmpty(name)) throw new InvalidOperationException("Unknown initializer: "+type.FullName);
                var method=type.GetMethod(name,BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic,null,Type.EmptyTypes,null)
                    ?? throw new MissingMethodException(type.FullName,name);
                Console.WriteLine("[MOD] Initializing "+type.FullName+"."+name);
                if(type.FullName=="BaseLib.BaseLibMain")
                {
                    var harmony=new Harmony("aid.headless.baselib");
                    var config=assembly.GetType("BaseLib.Config.ModConfig",true)!;
                    var ctor=config.GetConstructor(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,new[]{typeof(string)},null)
                        ?? throw new MissingMethodException(config.FullName,".ctor(string)");
                    harmony.Patch(ctor,transpiler:new HarmonyMethod(typeof(ModProbe),nameof(RedirectConfigPath)));
                    harmony.Patch(method,transpiler:new HarmonyMethod(typeof(ModProbe),nameof(StripLogger)));
                }
                var result=method.Invoke(null,null);
                if(result is Task task) task.GetAwaiter().GetResult();
            }
        }
        var architect = typeof(MegaCrit.Sts2.Core.Models.Events.TheArchitect);
        var dialogue = AccessTools.PropertyGetter(architect, "Dialogue")
            ?? throw new MissingMemberException(architect.FullName, "Dialogue");
        var win = AccessTools.Method(architect, "WinRun", Type.EmptyTypes)
            ?? throw new MissingMethodException(architect.FullName, "WinRun");
        var moveNext = AccessTools.AsyncMoveNext(win)
            ?? throw new MissingMethodException("TheArchitect.WinRun.MoveNext");
        new Harmony("aid.headless.architect").Patch(moveNext, transpiler: new HarmonyMethod(typeof(ModProbe), nameof(GuardArchitectDialogue)));
        var getter=AccessTools.PropertyGetter(typeof(MegaCrit.Sts2.Core.Helpers.ReflectionHelper),"ModTypes") ?? throw new MissingMethodException("ReflectionHelper.ModTypes");
        if(getter.ReturnType!=typeof(Type[])) throw new InvalidOperationException("Unexpected ModTypes return type");
        ModTypes=loaded.SelectMany(a=>a.GetTypes()).Distinct().ToArray();
        new Harmony("aid.headless.modtypes").Patch(getter,prefix:new HarmonyMethod(typeof(ModProbe),nameof(SupplyModTypes)));
        Console.WriteLine("[MOD] Supplied "+ModTypes.Length+" mod types to game reflection");
    }
    public static MegaCrit.Sts2.Core.Entities.Ancients.ArchitectAttackers EndingAttackers(MegaCrit.Sts2.Core.Entities.Ancients.AncientDialogue? dialogue)
        => dialogue?.EndAttackers ?? MegaCrit.Sts2.Core.Entities.Ancients.ArchitectAttackers.None;
    public static IEnumerable<CodeInstruction> GuardArchitectDialogue(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        int count = 0;
        foreach (var instruction in code)
        {
            if (instruction.operand is MethodInfo method &&
                method.DeclaringType == typeof(MegaCrit.Sts2.Core.Entities.Ancients.AncientDialogue) &&
                method.Name == "get_EndAttackers" && method.GetParameters().Length == 0)
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = typeof(ModProbe).GetMethod(nameof(EndingAttackers))!;
                count++;
            }
        }
        if (count != 2) throw new InvalidOperationException("Expected two Architect ending animation reads, found " + count);
        Console.WriteLine("[MOD] Guarded missing Architect ending dialogue");
        return code;
    }
    static Type[] ModTypes=Array.Empty<Type>();
    public static bool SupplyModTypes(ref Type[] __result) { __result=ModTypes; return false; }
    public static IEnumerable<CodeInstruction> StripLogger(IEnumerable<CodeInstruction> instructions)
    {
        var code=instructions.ToList();
        int removed=0;
        for(int i=0;i+1<code.Count;i++)
        {
            if(code[i].opcode==OpCodes.Newobj && code[i].operand is ConstructorInfo ctor &&
               ctor.DeclaringType?.FullName=="BaseLib.Patches.Utils.LogListener" &&
               ctor.GetParameters().Length==0 &&
               code[i+1].operand is MethodInfo call && call.Name=="AddLogger" &&
               call.DeclaringType?.FullName=="Godot.OS" && call.IsStatic && call.GetParameters().Length==1 &&
               call.ReturnType==typeof(void))
            {
                code[i].opcode=OpCodes.Nop;code[i].operand=null;
                code[i+1].opcode=OpCodes.Nop;code[i+1].operand=null;
                removed++;
            }
        }
        int scripts=0;
        foreach(var instruction in code)
        {
            if(instruction.opcode==OpCodes.Call && instruction.operand is MethodInfo method &&
               method.DeclaringType?.FullName=="Godot.Bridge.ScriptManagerBridge" &&
               method.Name=="LookupScriptsInAssembly" && method.IsStatic &&
               method.ReturnType==typeof(void) && method.GetParameters().Length==1 &&
               method.GetParameters()[0].ParameterType==typeof(Assembly))
            {
                instruction.opcode=OpCodes.Pop;
                instruction.operand=null;
                scripts++;
            }
        }
        if(scripts!=1) throw new InvalidOperationException("Expected one Godot script registration, found "+scripts);
        Console.WriteLine("[MOD] Skipped native Godot script registration");
        if(removed!=1) throw new InvalidOperationException("Expected exactly one BaseLib logger initialization, found "+removed);
        Console.WriteLine("[MOD] Skipped native Godot logger initialization");
        return code;
    }
    public static string ProbeDataDir()
    {
        var path=Environment.GetEnvironmentVariable("HINAMORI_PROBE_DATA") ?? throw new InvalidOperationException("Missing probe data directory");
        Directory.CreateDirectory(path);
        return path;
    }
    public static IEnumerable<CodeInstruction> RedirectConfigPath(IEnumerable<CodeInstruction> instructions)
    {
        var code=instructions.ToList();
        int count=0;
        foreach(var instruction in code)
        {
            if(instruction.opcode==OpCodes.Call && instruction.operand is MethodInfo method &&
               method.DeclaringType?.FullName=="Godot.OS" && method.Name=="GetUserDataDir" &&
               method.IsStatic && method.ReturnType==typeof(string) && method.GetParameters().Length==0)
            {
                instruction.operand=typeof(ModProbe).GetMethod(nameof(ProbeDataDir))!;
                count++;
            }
        }
        if(count!=1) throw new InvalidOperationException("Expected one config path call, found "+count);
        Console.WriteLine("[MOD] Redirected config path to isolated probe directory");
        return code;
    }
    public static void ListCharacters()
    {
        foreach(var c in ModelDb.AllCharacters) Console.WriteLine("[CHAR] "+c.Id.Entry+" "+c.GetType().FullName);
    }
}
CS
dotnet build "$work/engine/Sts2Headless" -c Release -p:Sts2GameVersion=v0.114.0
if [[ "${1:-}" == "--build-only" ]]; then exit 0; fi
dotnet "$work/engine/Sts2Headless/bin/Release/net9.0/Sts2Headless.dll" "${@:-probe}"
