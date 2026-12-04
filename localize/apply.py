#!/usr/bin/env python3
"""同步上游后自动汉化：按 mapping.json 替换文案行，按 patches.json 插入汉化专用代码块（幂等）。"""
import json, os

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
README_LINK = "> 简体中文说明见 [README.zh-CN.md](README.zh-CN.md)。"

def read(path):
    with open(path, encoding="utf-8-sig") as fh:
        return fh.read()

def write(path, text):
    with open(path, "w", encoding="utf-8-sig", newline="\n") as fh:
        fh.write(text)

def load(name):
    with open(os.path.join(ROOT, "localize", name), encoding="utf-8") as fh:
        return json.load(fh)

def main():
    mapping = load("mapping.json")
    patches = load("patches.json")
    applied = 0
    total = 0
    for rel, pairs in mapping.items():
        path = os.path.join(ROOT, rel)
        if not os.path.exists(path):
            print("MISSING", rel)
            continue
        text = original = read(path)
        for p in pairs:
            total += 1
            if p["old"] in text:
                text = text.replace(p["old"], p["new"])
                applied += 1
        if text != original:
            write(path, text)
    for rel, items in patches.items():
        path = os.path.join(ROOT, rel)
        if not os.path.exists(path):
            print("MISSING", rel)
            continue
        text = original = read(path)
        for it in items:
            if it["marker"] in text:
                continue
            if it["anchor"] not in text:
                print("ANCHOR_LOST", rel, it["anchor"].strip()[:40])
                continue
            text = text.replace(it["anchor"], it["text"] + it["anchor"], 1)
            print("PATCH", rel, it["marker"])
        if text != original:
            write(path, text)
    rp = os.path.join(ROOT, "README.md")
    if os.path.exists(rp):
        text = read(rp)
        if "README.zh-CN.md" not in text:
            lines = text.split("\n")
            lines[1:1] = ["", README_LINK]
            write(rp, "\n".join(lines))
            print("README 已加中文链接")
    print("matched", applied, "of", total)

if __name__ == "__main__":
    main()
