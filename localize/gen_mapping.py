#!/usr/bin/env python3
"""一次性工具：从 diff 抽取“英文原文行 → 中文行”映射，写入 localize/mapping.json。"""
import json, subprocess, sys

FILES = [
    "rdpWrapper/InputForm.Designer.cs",
    "rdpWrapper/LocalUsersManager.cs",
    "rdpWrapper/MainForm.Designer.cs",
    "rdpWrapper/MainForm.cs",
    "rdpWrapper/Program.cs",
    "rdpWrapper/Properties/AssemblyInfo.cs",
    "rdpWrapper/Wrapper.cs",
]

def git(*a):
    return subprocess.run(["git"] + list(a), capture_output=True, text=True).stdout

base = sys.argv[1] if len(sys.argv) > 1 else "dd9e6ed"
head = sys.argv[2] if len(sys.argv) > 2 else "HEAD"
diff = git("diff", "-U0", base + ".." + head, "--", *FILES)

blocks = {}
skipped = []
cur = None
hunk = None

def flush():
    global hunk
    if hunk and hunk["file"]:
        rm, ad = hunk["rm"], hunk["add"]
        if rm and ad and len(rm) == len(ad):
            blocks.setdefault(hunk["file"], []).extend(zip(rm, ad))
        elif rm:
            skipped.append((hunk["file"], len(rm), len(ad), rm[:1]))
    hunk = None

for line in diff.splitlines():
    if line.startswith("diff --git"):
        flush(); cur = None
    elif line.startswith("+++ b/"):
        flush(); cur = line[6:]
    elif line.startswith("@@ "):
        flush(); hunk = {"file": cur, "rm": [], "add": []}
    elif hunk is not None and line.startswith("---"):
        continue
    elif hunk is not None and line.startswith("-"):
        hunk["rm"].append(line[1:])
    elif hunk is not None and line.startswith("+++"):
        continue
    elif hunk is not None and line.startswith("+"):
        hunk["add"].append(line[1:])
flush()

mapping = {f: [{"old": o, "new": n} for o, n in v] for f, v in blocks.items()}
with open("localize/mapping.json", "w", encoding="utf-8") as fh:
    json.dump(mapping, fh, ensure_ascii=False, indent=1)
    fh.write("\n")
print("files", len(mapping), "pairs", sum(len(v) for v in mapping.values()))
for s in skipped:
    print("SKIPPED", s[0], "rm", s[1], "add", s[2], s[3])
