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
rsync -a --exclude bin --exclude obj "$src/engine/" "$work/engine/"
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
PY
cat > "$work/engine/Sts2Headless/ModProbe.cs" <<'CS'
using System.Reflection;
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
        foreach(var path in new[]{Path.Combine(BaseDir,"BaseLib.dll"),Path.Combine(BaseDir,"BaseLibCompatibilityHelper.dll"),Path.Combine(ModDir,"HinamoriMod.dll")})
        {
            if(!File.Exists(path)) continue;
            Console.WriteLine("[MOD] Loading "+path);
            var assembly=AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
            foreach(var type in assembly.GetTypes())
            foreach(var attr in type.GetCustomAttributesData().Where(a=>a.AttributeType.Name=="ModInitializerAttribute"))
            {
                var name=attr.ConstructorArguments.FirstOrDefault().Value as string;
                if(string.IsNullOrEmpty(name)) throw new InvalidOperationException("Unknown initializer: "+type.FullName);
                var method=type.GetMethod(name,BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic,null,Type.EmptyTypes,null)
                    ?? throw new MissingMethodException(type.FullName,name);
                Console.WriteLine("[MOD] Initializing "+type.FullName+"."+name);
                var result=method.Invoke(null,null);
                if(result is Task task) task.GetAwaiter().GetResult();
            }
        }
    }
    public static void ListCharacters()
    {
        foreach(var c in ModelDb.AllCharacters) Console.WriteLine("[CHAR] "+c.Id.Entry+" "+c.GetType().FullName);
    }
}
CS
dotnet build "$work/engine/Sts2Headless" -c Release -p:Sts2GameVersion=v0.114.0
dotnet "$work/engine/Sts2Headless/bin/Release/net9.0/Sts2Headless.dll" probe
