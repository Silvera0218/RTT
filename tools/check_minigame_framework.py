#!/usr/bin/env python3
"""Check MiniGameKit assembly boundaries without invoking Unity.

Framework and template assemblies use fresh ProjectReferences. Unchanged Unity/package
dependencies use explicitly reported cached DLLs. This is a source C#
check, not Unity import, player compilation, Play Mode, or platform acceptance.
"""
import argparse
import json
import re
import subprocess
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def visible(path, root):
    return not any(p.startswith(".") or p.endswith("~") for p in path.relative_to(root).parts)


def package_roots(client, reference):
    """Use one source per package: embedded, local cache, then reference cache."""
    manifest = read_json(client / "Packages/manifest.json")["dependencies"]
    candidates = {}
    for base in (client / "Packages", client / "Library/PackageCache", reference / "Library/PackageCache"):
        if not base.exists():
            continue
        grouped = {}
        for folder in sorted(base.iterdir()):
            package = folder / "package.json"
            if folder.is_dir() and package.exists():
                name = read_json(package).get("name", folder.name.split("@")[0])
                grouped.setdefault(name, []).append(folder)
        for name, folders in grouped.items():
            if name in candidates:
                continue
            if len(folders) > 1:
                exact = [f for f in folders if read_json(f / "package.json").get("version") == manifest.get(name)]
                if len(exact) != 1:
                    raise ValueError(f"Ambiguous cached versions for {name}: {folders}")
                folders = exact
            candidates[name] = folders[0]
    requested = list(manifest)
    selected = {}
    while requested:
        name = requested.pop()
        if name in selected or name not in candidates:
            continue
        folder = candidates[name]
        selected[name] = folder
        requested.extend(read_json(folder / "package.json").get("dependencies", {}))
    return list(selected.values())


def discover(client, packages):
    assemblies, guids, boundaries = {}, {}, {}
    for root in [client / "Assets", *packages]:
        for path in sorted(root.rglob("*.asmdef")):
            if not visible(path, root):
                continue
            data = read_json(path)
            name = data["name"]
            if name in assemblies:
                raise ValueError(f"Duplicate assembly {name}: {path}; {assemblies[name][0]}")
            assemblies[name] = (path, data)
            boundaries[path.parent] = name
            meta = Path(str(path) + ".meta")
            if meta.exists():
                match = re.search(r"^guid:\s*(\S+)", meta.read_text(encoding="utf-8-sig"), re.M)
                if match:
                    guid = match.group(1)
                    if guid in guids and guids[guid] != name:
                        raise ValueError(f"Duplicate assembly GUID {guid}: {guids[guid]}; {name}")
                    guids[guid] = name
        for path in sorted(root.rglob("*.asmref")):
            if visible(path, root):
                boundaries[path.parent] = read_json(path)["reference"]
    return assemblies, guids, boundaries


def resolve(reference, guids):
    if reference.startswith("GUID:"):
        guid = reference[5:]
        if guid not in guids:
            raise ValueError(f"Unresolved assembly GUID: {guid}")
        return guids[guid]
    return reference


def check_structure(client, assemblies, guids, boundaries, dlls, mode, defines):
    seen = {}
    for path in (client / "Assets").rglob("*.meta"):
        if not visible(path, client / "Assets"):
            continue
        match = re.search(r"^guid:\s*(\S+)", path.read_text(encoding="utf-8-sig"), re.M)
        if match:
            guid = match.group(1)
            if guid in seen:
                raise ValueError(f"Duplicate asset GUID {guid}: {seen[guid]}; {path}")
            seen[guid] = str(path)
    graph, external_issues = {}, []
    for name, (asmdef, data) in assemblies.items():
        if not enabled(data, mode, defines):
            continue
        refs = []
        for ref in data.get("references", []):
            try:
                refs.append(resolve(ref, guids))
            except ValueError as error:
                if (client / "Assets") in asmdef.parents or (client / "Packages") in asmdef.parents:
                    raise
                external_issues.append(f"{asmdef}: {error}")
        for ref in refs:
            if ref not in assemblies and ref not in dlls and (client / "Assets") in asmdef.parents:
                raise ValueError(f"{name}: declared assembly reference is missing: {ref}")
        graph[name] = [ref for ref in refs if ref in assemblies]
    for folder, ref in boundaries.items():
        if resolve(ref, guids) not in assemblies:
            raise ValueError(f"{folder}: asmref points to missing assembly {ref}")
    visited, active = set(), []
    def visit(name):
        if name in active:
            raise ValueError("Assembly cycle: " + " -> ".join(active + [name]))
        if name in visited:
            return
        active.append(name)
        for ref in graph[name]:
            if ref in graph:
                visit(ref)
        active.pop()
        visited.add(name)
    for name in graph:
        visit(name)
    return ([str(p) for p in (client / "Assets").rglob("*.cs")
             if visible(p, client / "Assets") and not Path(str(p) + ".meta").exists()], external_issues)


def source_files(name, boundaries, guids):
    files = set()
    for folder, ref in boundaries.items():
        if resolve(ref, guids) != name:
            continue
        for path in folder.rglob("*.cs"):
            if not visible(path, folder):
                continue
            nearest = path.parent
            while nearest not in boundaries:
                nearest = nearest.parent
            if resolve(boundaries[nearest], guids) == name:
                files.add(path)
    return sorted(files)


def enabled(data, mode, defines):
    platform = "Editor" if mode == "editor" else "WebGL"
    if data.get("includePlatforms") and platform not in data["includePlatforms"]:
        return False
    if platform in data.get("excludePlatforms", []):
        return False
    for constraint in data.get("defineConstraints", []):
        terms = [term.strip() for term in constraint.split("||")]
        if not any((term[1:] not in defines) if term.startswith("!") else term in defines for term in terms):
            return False
    return True


def element(parent, tag, text=None, **attributes):
    node = ET.SubElement(parent, tag, attributes)
    if text is not None:
        node.text = str(text)
    return node


def write_xml(node, path):
    path.parent.mkdir(parents=True, exist_ok=True)
    ET.indent(node, space="  ")
    ET.ElementTree(node).write(path, encoding="utf-8", xml_declaration=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--client", type=Path, default=ROOT / "client")
    parser.add_argument("--reference-client", type=Path,
                        help="Optional explicit cache fallback; defaults to the selected client")
    parser.add_argument("--unity-managed", type=Path, required=True)
    parser.add_argument("--mode", choices=("editor", "webgl"), default="editor")
    parser.add_argument("--output-dir", type=Path)
    parser.add_argument("--generate-only", action="store_true")
    parser.add_argument("--dotnet", default="dotnet")
    args = parser.parse_args()
    client = args.client.resolve()
    reference = (args.reference_client or client).resolve()
    managed = args.unity_managed.resolve()
    if not (managed / "UnityEngine/UnityEngine.CoreModule.dll").is_file():
        raise ValueError(f"Invalid Unity managed directory: {managed}")
    output = (args.output_dir or client / "Temp/FrameworkCheck" / args.mode).resolve()
    if output == client or output in client.parents:
        raise ValueError("Output must not be an ancestor of client")
    output.mkdir(parents=True, exist_ok=True)
    packages = package_roots(client, reference)
    assemblies, guids, boundaries = discover(client, packages)
    dependencies = {p.stem: p for p in (reference / "Library/ScriptAssemblies").glob("*.dll")}
    dependencies.update({p.stem: p for p in (client / "Library/ScriptAssemblies").glob("*.dll")})
    dependencies.update({p.stem: p for p in (managed / "UnityEngine").glob("*.dll")})
    dependencies.update({p.stem: p for p in managed.glob("UnityEditor.*.dll")})
    version = re.search(r"m_EditorVersion:\s*(\d+)\.(\d+)",
                        (client / "ProjectSettings/ProjectVersion.txt").read_text(encoding="utf-8-sig"))
    if not version:
        raise ValueError("Cannot determine Unity version symbols")
    major, minor = map(int, version.groups())
    defines = {f"UNITY_{major}", f"UNITY_{major}_{minor}"}
    defines.update(f"UNITY_5_{m}_OR_NEWER" for m in range(7))
    for year in range(2017, major + 1):
        defines.update(f"UNITY_{year}_{m}_OR_NEWER" for m in range((minor if year == major else 4) + 1))
    defines.update({"UNITY_EDITOR", "UNITY_EDITOR_WIN", "UNITY_STANDALONE", "UNITY_STANDALONE_WIN"} if args.mode == "editor" else {"UNITY_WEBGL", "ROTATION_WECHAT"})
    pending_meta, external_issues = check_structure(client, assemblies, guids, boundaries, dependencies, args.mode, defines)
    chosen = {}
    for name, (path, data) in assemblies.items():
        owned = name.startswith("MiniGameKit.") or name in (
            "YooAsset.MiniGame", "HierarchyRename.Editor", "AiPsd.PrefabTool.Runtime", "AiPsd.PrefabTool.Editor", "spine-unity", "spine-unity-editor")
        is_test = "Tests" in name or "TestAssemblies" in data.get("optionalUnityReferences", [])
        if owned and not is_test and enabled(data, args.mode, defines):
            if data.get("versionDefines"):
                raise ValueError(f"{name}: versionDefines need explicit evaluation")
            chosen[name] = (data, source_files(name, boundaries, guids))
    required = {"MiniGameKit.Core.Contracts", "MiniGameKit.Core", "MiniGameKit.UI", "MiniGameKit.Application"}
    missing = required - chosen.keys()
    if missing:
        raise ValueError(f"Missing required framework assemblies: {sorted(missing)}")
    if "MiniGameKit.Template" in assemblies and args.mode == "editor":
        files = []
        for path in (client / "Assets").rglob("*.cs"):
            if not visible(path, client / "Assets") or "Editor" not in path.relative_to(client / "Assets").parts:
                continue
            nearest = path.parent
            while nearest != client and nearest not in boundaries:
                nearest = nearest.parent
            if nearest not in boundaries:
                files.append(path)
        if files:
            refs = [name for name, (_, data) in assemblies.items()
                    if data.get("autoReferenced", True) and "Tests" not in name
                    and "TestAssemblies" not in data.get("optionalUnityReferences", []) and enabled(data, args.mode, defines)]
            chosen["Assembly-CSharp-Editor"] = ({"references": refs}, sorted(files))
    plugins = {}
    for root in [reference / "Assets", client / "Assets", *packages]:
        for path in root.rglob("*.dll"):
            if path.name == "HuaweiCloud.ESDK.OBS.dll" and args.mode == "editor":
                plugins[path.name] = path
            # Cached Wx.dll was produced by the Editor and names this assembly in
            # its public signatures, including when consumers use WebGL symbols.
            # This validates conditional consumer source, not the player SDK binary.
            if path.name == "wx-runtime-editor.dll":
                plugins[path.name] = path
            if path.name == "wx-editor.dll" and args.mode == "editor":
                plugins[path.name] = path
    engine = list((managed / "UnityEngine").glob("*.dll"))
    if args.mode == "editor":
        engine += list(managed.glob("UnityEditor.*.dll"))
    projects, cached = [], {}
    for name, (data, files) in chosen.items():
        project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
        props = element(project, "PropertyGroup")
        for key, value in {"TargetFramework": "netstandard2.1", "AssemblyName": name, "LangVersion": "9.0",
                           "EnableDefaultCompileItems": "false", "GenerateAssemblyInfo": "false",
                           "DisableTransitiveProjectReferences": "true", "AllowUnsafeBlocks": str(data.get("allowUnsafeCode", False)).lower(),
                           "DefineConstants": ";".join(sorted(defines)), "NuGetAudit": "false"}.items():
            element(props, key, value)
        items = element(project, "ItemGroup")
        for path in files:
            element(items, "Compile", Include=str(path))
        dlls = set() if data.get("noEngineReferences", False) else set(engine)
        for ref in data.get("references", []):
            dependency = resolve(ref, guids)
            if dependency in chosen:
                element(items, "ProjectReference", Include=str(output / dependency / (dependency + ".csproj")))
            else:
                if dependency in assemblies and not enabled(assemblies[dependency][1], args.mode, defines):
                    raise ValueError(f"{name}: reference {dependency} is unavailable in {args.mode}")
                if dependency not in dependencies:
                    raise ValueError(f"{name}: no cached DLL for unchanged dependency {dependency}")
                dlls.add(dependencies[dependency])
                cached[dependency] = str(dependencies[dependency])
        if data.get("overrideReferences", False):
            for plugin in data.get("precompiledReferences", []):
                if plugin not in plugins:
                    raise ValueError(f"{name}: missing precompiled plugin {plugin}")
                dlls.add(plugins[plugin])
        else:
            dlls.update(plugins.values())
        for dll in sorted(dlls):
            node = element(items, "Reference", Include=dll.stem)
            element(node, "HintPath", dll)
            element(node, "Private", "false")
        path = output / name / (name + ".csproj")
        write_xml(project, path)
        projects.append(path)
    aggregate = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
    props = element(aggregate, "PropertyGroup")
    for key, value in {"TargetFramework": "netstandard2.1", "EnableDefaultCompileItems": "false", "NuGetAudit": "false"}.items():
        element(props, key, value)
    items = element(aggregate, "ItemGroup")
    for project in projects:
        element(items, "ProjectReference", Include=str(project))
    aggregate_path = output / "FrameworkSync.CompileCheck.csproj"
    write_xml(aggregate, aggregate_path)
    report = {"client": str(client), "mode": args.mode, "fresh_assemblies": {name: len(files) for name, (_, files) in chosen.items()},
              "cached_dependencies": cached, "package_roots": [str(p) for p in packages],
              "pending_unity_generated_meta": pending_meta, "external_package_metadata_issues": external_issues,
              "platform_limitations": (["WebGL consumer symbols checked against cached Editor-built Wx.dll and wx-runtime-editor.dll API contracts; player SDK compilation not validated."] if args.mode == "webgl" else []),
              "structure": "project assets passed; external package limitations reported separately", "unity_invoked": False}
    print(f"Structure passed; {len(chosen)} fresh source assemblies; {len(cached)} cached unchanged dependencies.", flush=True)
    print(f"Pending Unity-generated script .meta: {len(pending_meta)}. Output: {output}", flush=True)
    if external_issues:
        print(f"External package metadata limitations: {len(external_issues)}; see report.json.", flush=True)
    if args.mode == "webgl":
        print(report["platform_limitations"][0], flush=True)
    result_code = 0
    if not args.generate_only:
        command = [args.dotnet, "build", str(aggregate_path), "--nologo", "--verbosity", "minimal"]
        completed = subprocess.run(command, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, encoding="utf-8", errors="replace")
        (output / "build.log").write_text(completed.stdout, encoding="utf-8")
        errors = list(dict.fromkeys(line for line in completed.stdout.splitlines() if ": error " in line))
        if errors:
            print("\n".join(errors[:40]))
            if len(errors) > 40:
                print(f"Additional errors omitted from console: {len(errors) - 40}; see build.log.")
        else:
            print("\n".join(completed.stdout.splitlines()[-8:]))
        report["compile_command"] = command
        result_code = completed.returncode
        report["compile_exit_code"] = result_code
    (output / "report.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print("Unity was not started. Cached dependency DLLs are not fresh-source validation.")
    return result_code


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    sys.stderr.reconfigure(encoding="utf-8", errors="replace")
    try:
        sys.exit(main())
    except (OSError, ValueError, json.JSONDecodeError) as error:
        print(f"Framework static check setup failed: {error}", file=sys.stderr)
        sys.exit(2)
