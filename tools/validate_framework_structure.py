#!/usr/bin/env python3
"""Read-only template assembly, GUID and documentation checks; Python standard library only."""
import argparse
import json
import re
from collections import Counter
from pathlib import Path
from urllib.parse import unquote


def validate(root):
    assets = root / "client/Assets"
    errors, pending, guids, assemblies, boundaries, asm_guids = [], [], {}, {}, {}, {}
    for path in assets.rglob("*.meta"):
        match = re.search(r"^guid:\s*(\S+)", path.read_text(encoding="utf-8-sig"), re.M)
        if match:
            guid = match[1]
            if guid in guids:
                errors.append(f"Duplicate GUID: {guids[guid]} / {path}")
            guids[guid] = path
    for path in assets.rglob("*.asmdef"):
        data = json.loads(path.read_text(encoding="utf-8-sig"))
        name = data["name"]
        if name in assemblies:
            errors.append(f"Duplicate assembly: {name}")
        assemblies[name] = data
        boundaries[path.parent] = name
        for guid, meta in guids.items():
            if meta == Path(str(path) + ".meta"):
                asm_guids[guid] = name

    def resolve(ref):
        return asm_guids.get(ref[5:], ref) if ref.startswith("GUID:") else ref

    for path in assets.rglob("*.asmref"):
        name = resolve(json.loads(path.read_text(encoding="utf-8-sig"))["reference"])
        if name not in assemblies:
            errors.append(f"Unresolved asmref: {path}: {name}")
        boundaries[path.parent] = name
    graph = {n: [resolve(r) for r in d.get("references", []) if resolve(r) in assemblies]
             for n, d in assemblies.items()}
    visited, active = set(), []

    def visit(name):
        if name in active:
            errors.append("Assembly cycle: " + " -> ".join(active + [name]))
            return
        if name in visited:
            return
        active.append(name)
        for dep in graph[name]:
            if name.startswith("MiniGameKit.") and "Template" not in name and "Template" in dep:
                errors.append(f"Framework references template: {name} -> {dep}")
            visit(dep)
        active.pop()
        visited.add(name)

    for name in graph:
        visit(name)
    owners = Counter()
    for base in (assets / "Scripts", assets / "Editor"):
        for path in base.rglob("*.cs"):
            if not Path(str(path) + ".meta").exists():
                errors.append(f"Script needs Unity-generated metadata: {path}")
            owner = next((boundaries[p] for p in path.parents if p in boundaries), None)
            if owner is None:
                errors.append(f"Source outside an explicit assembly: {path}")
                continue
            owners[owner] += 1
            if (assets / "Scripts/Template") in path.parents and owner != "MiniGameKit.Template":
                errors.append(f"Unexpected template script owner: {path}: {owner}")
            if owner == "MiniGameKit.Template" and (assets / "Scripts/Template") not in path.parents:
                errors.append(f"Template source outside Template: {path}")
    for path in assets.rglob("*"):
        if path.is_dir() and not Path(str(path) + ".meta").exists():
            pending.append(str(path.relative_to(root)))
    docs = [root / "README.md", *sorted((root / "docs").rglob("*.md")),
            *sorted((assets / "Docs").glob("*.md"))]
    for path in docs:
        text = re.sub(r"```.*?```", "", path.read_text(encoding="utf-8-sig"), flags=re.S)
        for target in re.findall(r"\[[^\]]*\]\(([^)]+)\)", text):
            target = unquote(target.strip("<>").split("#")[0])
            if not target or re.match(r"^[a-zA-Z][\w+.-]*:", target) or target.startswith("/"):
                continue
            if not (path.parent / target).exists():
                errors.append(f"Broken documentation link: {path}: {target}")
    return {"errors": errors, "assemblies": len(assemblies), "source_owners": dict(sorted(owners.items())),
            "asset_guids": len(guids), "pending_unity_folder_metadata": sorted(pending),
            "limits": "Assets-internal assembly graph only; external SDK references require the compile check. No Unity import, serialization or runtime validation."}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[1])
    args = parser.parse_args()
    result = validate(args.root.resolve())
    print(json.dumps(result, ensure_ascii=False, indent=2))
    return 1 if result["errors"] else 0


if __name__ == "__main__":
    raise SystemExit(main())
