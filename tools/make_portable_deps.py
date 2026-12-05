import json
import os
import pathlib
import struct
import sys

if len(sys.argv) >= 4:
    root = pathlib.Path(sys.argv[1]).resolve()
    core = pathlib.Path(sys.argv[2]).resolve()
    desktop = pathlib.Path(sys.argv[3]).resolve()
else:
    root = pathlib.Path("dist/portable-test").resolve()
    dotnet_root = pathlib.Path(os.environ.get("DOTNET_ROOT", r"C:\Program Files\dotnet"))
    core = dotnet_root / "shared" / "Microsoft.NETCore.App" / "6.0.1"
    desktop = dotnet_root / "shared" / "Microsoft.WindowsDesktop.App" / "6.0.1"


def is_managed(path: pathlib.Path) -> bool:
    try:
        data = path.read_bytes()
        if len(data) < 0x100 or data[:2] != b"MZ":
            return False
        pe = struct.unpack_from("<I", data, 0x3C)[0]
        if data[pe:pe + 4] != b"PE\0\0":
            return False
        opt = pe + 24
        magic = struct.unpack_from("<H", data, opt)[0]
        dirs = opt + (96 if magic == 0x10B else 112)
        clr_rva, clr_size = struct.unpack_from("<II", data, dirs + 14 * 8)
        return clr_size > 0
    except Exception:
        return False


def collect(base: pathlib.Path):
    managed = {}
    native = {}
    for path in base.rglob("*.dll"):
        rel = path.relative_to(base).as_posix()
        if "/" in rel or rel.endswith(".resources.dll"):
            continue
        if is_managed(path):
            managed[rel] = {}
        else:
            native[rel] = {}
    return managed, native


core_managed, core_native = collect(core)
desk_managed, desk_native = collect(desktop)

# Desktop wins on duplicate names because it is the later framework.
for name in list(core_managed):
    if name in desk_managed:
        core_managed.pop(name)
for name in list(core_native):
    if name in desk_native:
        core_native.pop(name)

app_runtime = {"GameTimeGuard.dll": {}, "GameTimeGuard.Core.dll": {}}
# Include any other managed app DLLs, excluding framework assemblies.
for path in root.glob("*.dll"):
    if path.name.startswith("GameTimeGuard"):
        continue
    if is_managed(path) and path.name not in core_managed and path.name not in desk_managed:
        app_runtime[path.name] = {}

core_lib = {
    "runtime": core_managed,
    "native": core_native,
}
desk_lib = {
    "runtime": desk_managed,
    "native": desk_native,
}
app_lib = {"runtime": app_runtime}

target = {
    ".NETCoreApp,Version=v6.0": {
        "GameTimeGuard/0.1.0": {
            "dependencies": {"GameTimeGuard.Core": "0.1.0",
                             "Microsoft.NETCore.App": "6.0.1",
                             "Microsoft.WindowsDesktop.App": "6.0.1"},
            **app_lib,
        },
        "GameTimeGuard.Core/0.1.0": {"runtime": {"GameTimeGuard.Core.dll": {}}},
        "Microsoft.NETCore.App/6.0.1": core_lib,
        "Microsoft.WindowsDesktop.App/6.0.1": desk_lib,
    },
    ".NETCoreApp,Version=v6.0/win-x64": {
        "GameTimeGuard/0.1.0": {
            "dependencies": {"GameTimeGuard.Core": "0.1.0",
                             "Microsoft.NETCore.App": "6.0.1",
                             "Microsoft.WindowsDesktop.App": "6.0.1"},
            **app_lib,
        },
        "GameTimeGuard.Core/0.1.0": {"runtime": {"GameTimeGuard.Core.dll": {}}},
        "Microsoft.NETCore.App/6.0.1": core_lib,
        "Microsoft.WindowsDesktop.App/6.0.1": desk_lib,
    },
}
libraries = {
    "GameTimeGuard/0.1.0": {"type": "project", "serviceable": False, "sha512": ""},
    "GameTimeGuard.Core/0.1.0": {"type": "project", "serviceable": False, "sha512": ""},
    "Microsoft.NETCore.App/6.0.1": {"type": "package", "serviceable": True, "sha512": "", "path": "microsoft.netcore.app/6.0.1"},
    "Microsoft.WindowsDesktop.App/6.0.1": {"type": "package", "serviceable": True, "sha512": "", "path": "microsoft.windowsdesktop.app/6.0.1"},
}
deps = {
    "runtimeTarget": {"name": ".NETCoreApp,Version=v6.0/win-x64", "signature": ""},
    "compilationOptions": {},
    "targets": target,
    "libraries": libraries,
}
(root / "GameTimeGuard.deps.json").write_text(json.dumps(deps, indent=2), encoding="utf-8")
print("managed core", len(core_managed), "native core", len(core_native))
print("managed desktop", len(desk_managed), "native desktop", len(desk_native))
print("wrote", root / "GameTimeGuard.deps.json")
