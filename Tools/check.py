"""Static checks that stand in for a compile until the editor is opened.

Run from anywhere: `python Tools/check.py`. Reports and exits non-zero on:
- unbalanced { } ( ) [ ] in any script (strings and comments stripped first);
- a .cs containing non-ASCII bytes without a UTF-8 BOM (the compiler may read it in the system codepage);
- an asset under Assets/BoxCo without a .meta, or two .meta files sharing a GUID;
- a public field of BalanceConfig / DepotGreyboxConfig / AudioConfig missing from its .asset YAML, or
  a YAML key with no field behind it (the assets are hand-edited).
"""
import glob
import io
import os
import re
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
os.chdir(ROOT)

problems = []


def read(path):
    return io.open(path, "rb").read().decode("utf-8-sig").replace("\r\n", "\n")


# ---- brackets
for path in glob.glob("Assets/BoxCo/Scripts/**/*.cs", recursive=True):
    s = read(path)
    t = re.sub(r'@"(?:[^"]|"")*"', '""', s, flags=re.S)
    t = re.sub(r'\$?"(?:\\.|[^"\\])*"', '""', t)
    t = re.sub(r"'(?:\\.|[^'\\])'", "''", t)
    t = re.sub(r"//[^\n]*", "", t)
    t = re.sub(r"/\*.*?\*/", "", t, flags=re.S)
    for o, c in (("{", "}"), ("(", ")"), ("[", "]")):
        if t.count(o) != t.count(c):
            problems.append(f"unbalanced {o}{c} in {path}: {t.count(o)} vs {t.count(c)}")

# ---- BOM, meta coverage, GUID uniqueness
seen = {}
for path in glob.glob("Assets/BoxCo/**/*", recursive=True):
    if os.path.isdir(path) or path.endswith(".meta"):
        continue
    if not os.path.exists(path + ".meta"):
        problems.append("no meta: " + path)
    if path.endswith(".cs"):
        raw = io.open(path, "rb").read()
        if any(b > 127 for b in raw) and not raw.startswith(b"\xef\xbb\xbf"):
            problems.append("no BOM: " + path)
for meta in glob.glob("Assets/BoxCo/**/*.meta", recursive=True):
    m = re.search(r"guid: ([0-9a-f]{32})", read(meta))
    if not m:
        problems.append("no guid: " + meta)
        continue
    if m.group(1) in seen:
        problems.append(f"guid collision {m.group(1)}: {meta} vs {seen[m.group(1)]}")
    seen[m.group(1)] = meta

# ---- config field parity
UNITY_KEYS = {
    "m_ObjectHideFlags", "m_CorrespondingSourceObject", "m_PrefabInstance", "m_PrefabAsset",
    "m_GameObject", "m_Enabled", "m_EditorHideFlags", "m_Script", "m_Name", "m_EditorClassIdentifier",
}


def cs_fields(path):
    body = read(path)
    body = body[body.index("class "):]
    return {
        m.group(2)
        for m in re.finditer(
            r"^\s+public\s+(?!static\b|const\b)([\w\[\]<>]+)\s+(\w+)\s*(=|;)", body, re.M)
    }


def yaml_keys(path):
    return set(re.findall(r"^  (\w+):", read(path), re.M)) - UNITY_KEYS


for cs, asset in [
    ("Assets/BoxCo/Scripts/Data/BalanceConfig.cs", "Assets/BoxCo/Content/Config/BalanceConfig.asset"),
    ("Assets/BoxCo/Scripts/Data/DepotGreyboxConfig.cs", "Assets/BoxCo/Content/Config/DepotGreyboxConfig.asset"),
    ("Assets/BoxCo/Scripts/Data/AudioConfig.cs", "Assets/BoxCo/Content/Config/AudioConfig.asset"),
    ("Assets/BoxCo/Scripts/Data/CustomerLinesConfig.cs", "Assets/BoxCo/Content/Config/CustomerLinesConfig.asset"),
]:
    if not os.path.exists(cs) or not os.path.exists(asset):
        problems.append(f"missing config pair: {cs} / {asset}")
        continue
    f, y = cs_fields(cs), yaml_keys(asset)
    if f - y:
        problems.append(f"{os.path.basename(cs)}: fields missing in asset: {sorted(f - y)}")
    if y - f:
        problems.append(f"{os.path.basename(cs)}: asset keys without a field: {sorted(y - f)}")
    print(f"{os.path.basename(cs)}: {len(f)} fields")

if problems:
    print("PROBLEMS:")
    for p in problems:
        print(" -", p)
    sys.exit(1)
print("clean")
