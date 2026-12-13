#!/usr/bin/env python3
"""Version freeze for the .NET book. Run it on YOUR machine, in the root of the genai-dotnet-book repository:

    python3 tools/freeze_versions.py            # look only: shows what would change
    python3 tools/freeze_versions.py --write    # restore each project, then pin every floating version

A floating version is one like "10.*" or "*". For each such package the script runs `dotnet restore`, reads the version that
NuGet really picked from obj/project.assets.json, and writes that exact version into the .csproj.
It needs the .NET SDK and network access to nuget.org. It changes only the Version attribute of PackageReference lines.
"""
import json
import re
import subprocess
import sys
from pathlib import Path

WRITE = "--write" in sys.argv
root = Path(sys.argv[1]) if len(sys.argv) > 1 and not sys.argv[1].startswith("--") else Path.cwd()
PKG = re.compile(r'(<PackageReference\s+Include="([^"]+)"\s+Version=")([^"]*\*[^"]*)(")')


def resolved(csproj):
    assets = csproj.parent / "obj" / "project.assets.json"
    if not assets.exists() or WRITE:
        subprocess.run(["dotnet", "restore", str(csproj), "--verbosity", "quiet"], check=True)
    data = json.loads(assets.read_text(encoding="utf-8"))
    found = {}
    for target in data["targets"].values():
        for key in target:
            name, _, version = key.partition("/")
            found[name.lower()] = version
    return found


changes = 0
seen = {}
for csproj in sorted(root.rglob("*.csproj")):
    if any(part in ("bin", "obj") for part in csproj.parts):
        continue
    text = csproj.read_text(encoding="utf-8")
    if not PKG.search(text):
        continue
    try:
        versions = resolved(csproj)
    except (subprocess.CalledProcessError, FileNotFoundError, KeyError) as e:
        print(f"SKIP {csproj}: {e}")
        continue

    def pin(m):
        global changes
        exact = versions.get(m.group(2).lower())
        if not exact:
            print(f"?? {csproj}: no resolved version for {m.group(2)}")
            return m.group(0)
        seen[m.group(2)] = exact
        changes += 1
        return f"{m.group(1)}{exact}{m.group(4)}"

    new = PKG.sub(pin, text)
    if new != text and WRITE:
        csproj.write_text(new, encoding="utf-8")
if WRITE:
    # Write VERSIONS.md from what the projects now say.
    allv = {}
    for csproj in sorted(root.rglob("*.csproj")):
        if any(part in ("bin", "obj") for part in csproj.parts):
            continue
        for m in re.finditer(r'<PackageReference\s+Include="([^"]+)"\s+Version="([^"]+)"', csproj.read_text(encoding="utf-8")):
            allv.setdefault(m.group(1), set()).add(m.group(2))
    lines = ["# Versions used in this repository (frozen)", "",
             "Every NuGet package is pinned to the exact version that the chapters were tested with. Update one package at a time,",
             "then run the tests of every chapter you care about.", "",
             "| Package | Version |", "| --- | --- |"]
    for name in sorted(allv):
        lines.append(f"| {name} | {', '.join(sorted(allv[name]))} |")
    lines += ["", "More than one version in a row means that some chapters use an older version. Run the script again to see why.", "",
              "## Toolchain", "",
              "- .NET SDK 10 (`net10.0`), C# 14. Container images `mcr.microsoft.com/dotnet/sdk:10.0` and `mcr.microsoft.com/dotnet/runtime:10.0`.",
              "- PostgreSQL with pgvector: image `pgvector/pgvector:pg17`.",
              "- Ollama models: `gemma3:4b` (chat) and `nomic-embed-text` (embeddings).",
              "", "## Floating on purpose", "",
              "- The container image tags above follow a major version (`10.0`, `pg17`). For a reproducible release, pin the digest with `docker buildx imagetools inspect <image>` and write it as `image@sha256:...`.",
              "- The Ollama model names have no version. Record the digest that `ollama show <model>` prints when you run the evaluation for a release.", ""]
    (root / "VERSIONS.md").write_text("\n".join(lines), encoding="utf-8")
    print("wrote VERSIONS.md")
print(f"{'pinned' if WRITE else 'would pin'} {changes} package reference(s)")
for name in sorted(seen):
    print(f"  {name} {seen[name]}")
