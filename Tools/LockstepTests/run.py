from pathlib import Path
import json
import os
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
UNITY = Path(os.environ.get(
    "UNITY_EDITOR",
    r"C:\Program Files\Unity\Hub\Editor\2022.3.62f3\Editor\Unity.exe"
))
EDITOR_DATA = UNITY.parent / "Data"
DOTNET = EDITOR_DATA / "NetCoreRuntime" / "dotnet.exe"
CSC = EDITOR_DATA / "DotNetSdkRoslyn" / "csc.dll"
RUNTIME_ROOT = EDITOR_DATA / "NetCoreRuntime" / "shared" / "Microsoft.NETCore.App"
OUT = ROOT / "Temp" / "LockstepCoreTests"

if not DOTNET.exists() or not CSC.exists():
    raise SystemExit("Unity's .NET runtime or Roslyn compiler was not found. Set UNITY_EDITOR.")

runtime_candidates = sorted(path for path in RUNTIME_ROOT.iterdir() if path.is_dir())
if not runtime_candidates:
    raise SystemExit("No Microsoft.NETCore.App runtime was found in Unity.")
RUNTIME = runtime_candidates[-1]
OUT.mkdir(parents=True, exist_ok=True)

sources = sorted((ROOT / "Assets" / "Scripts" / "Lockstep").rglob("*.cs"))
sources += [ROOT / "Tools" / "LockstepTests" / "Program.cs"]
sources += sorted((ROOT / "Assets" / "ThirdParty" / "FixedPoint" / "src").glob("Fix64*.cs"))
for name in (
    "FixedVector3.cs",
    "PositionComponent.cs",
    "ShapeComponent.cs",
    "ForceComponents.cs",
    "MotorComponent.cs",
    "RopeComponent.cs",
    "EnvironmentTag.cs",
):
    sources.append(ROOT / "Assets" / "Scripts" / "Physics" / name)

output = OUT / "LockstepTests.dll"
compiler_arguments = [
    "-nologo",
    "-target:exe",
    "-langversion:9.0",
    "-deterministic",
    f"-out:{output}",
]
managed_references = [
    path for path in sorted(RUNTIME.glob("System*.dll"))
    if ".Native." not in path.name
]
managed_references += [
    RUNTIME / "mscorlib.dll",
    RUNTIME / "netstandard.dll",
    RUNTIME / "Microsoft.CSharp.dll",
]
compiler_arguments += [f"-reference:{path}" for path in managed_references]
compiler_arguments.append(f"-reference:{ROOT / 'Assets' / 'Entitas' / 'Entitas.dll'}")
compiler_arguments += [str(path) for path in sources]
response_file = OUT / "compile.rsp"
response_file.write_text(
    "\n".join(f'\"{argument}\"' for argument in compiler_arguments),
    encoding="utf-8",
)

print("Compiling lockstep core tests...")
subprocess.run([str(DOTNET), str(CSC), f"@{response_file}"], cwd=ROOT, check=True)

bridge_output = OUT / "LockstepUnityBridgeSmoke.dll"
bridge_arguments = [
    "-nologo",
    "-target:library",
    "-langversion:9.0",
    "-deterministic",
    f"-out:{bridge_output}",
]
bridge_arguments += [f"-reference:{path}" for path in managed_references]
bridge_arguments += [
    f"-reference:{ROOT / 'Assets' / 'Entitas' / 'Entitas.dll'}",
    f"-reference:{EDITOR_DATA / 'Managed' / 'UnityEngine' / 'UnityEngine.CoreModule.dll'}",
]
bridge_arguments += [str(path) for path in sources if path.name != "Program.cs"]
bridge_arguments += [
    str(ROOT / "Assets" / "Scripts" / "Example" / "Lockstep" / "CharacterCommands.cs"),
    str(ROOT / "Assets" / "Scripts" / "Integration" / "UnityLockstepClock.cs"),
    str(ROOT / "Assets" / "Scripts" / "Integration" / "UnityFrameHashRecorderFactory.cs"),
]
bridge_response = OUT / "compile_unity_bridge.rsp"
bridge_response.write_text(
    "\n".join(f'\"{argument}\"' for argument in bridge_arguments),
    encoding="utf-8",
)
print("Compiling Unity bridge and example commands...")
subprocess.run([str(DOTNET), str(CSC), f"@{bridge_response}"], cwd=ROOT, check=True)

from shutil import copy2
for dependency_directory in ("Entitas", "DesperateDevs", "Sherlog"):
    for dependency in (ROOT / "Assets" / dependency_directory).glob("*.dll"):
        copy2(dependency, OUT / dependency.name)

runtime_config = {
    "runtimeOptions": {
        "tfm": "net6.0",
        "framework": {
            "name": "Microsoft.NETCore.App",
            "version": RUNTIME.name,
        },
    }
}
(OUT / "LockstepTests.runtimeconfig.json").write_text(
    json.dumps(runtime_config), encoding="utf-8"
)

print("Running lockstep core tests...")
result = subprocess.run([str(DOTNET), str(output)], cwd=ROOT)
if result.returncode == 0:
    print("Checking standalone offline hash comparison...")
    subprocess.run([
        sys.executable,
        str(ROOT / "Tools" / "LockstepHashCompare" / "compare.py"),
        str(OUT / "HashLogs" / "predicted_test.hash.jsonl"),
        str(OUT / "HashLogs" / "reference_test.hash.jsonl"),
        "--output",
        str(OUT / "HashLogs" / "comparison.json"),
    ], cwd=ROOT, check=True)
sys.exit(result.returncode)
