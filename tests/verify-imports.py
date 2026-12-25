"""Check the original import trees and ancestry in a full Git checkout."""
import json
from pathlib import Path
import subprocess

root = Path(__file__).resolve().parents[1]


def git(*args):
    return subprocess.check_output(["git", *args], cwd=root, text=True).strip()


sources = json.loads((root / "docs/migration/sources.json").read_text())
tips = [objects[-1] for source in sources.values() for objects in source["refs"].values()]
if git("rev-list", "--count", *tips, "--not", "HEAD") != "0":
    raise SystemExit("Unreachable plugin history")
merges = {}
for row in git("rev-list", "--parents", "--merges", "HEAD").splitlines():
    commit, first, *others = row.split()
    for parent in others:
        merges.setdefault(parent, []).append(commit)
for source in sources.values():
    tip = source["refs"]["heads/main"][-1]
    tree = git("rev-parse", tip + "^{tree}")
    path = source["path"]
    if not any(git("ls-tree", commit, "--", path).split()[2:3] == [tree]
               for commit in merges.get(tip, [])):
        raise SystemExit(f"Missing exact import of {path}")
print(len(sources), "original trees,", len(tips), "ref targets,", git("rev-list", "--count", *tips), "commits")
