import json
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
meta = json.loads((ROOT / "fork/upstream.json").read_text(encoding="utf-8"))

def git(*args):
    return subprocess.check_output(["git", "-C", str(ROOT), *args], text=True).strip()

def version():
    tag = meta["tag"]
    commit = meta["commit"]
    if meta["repository"] != "uaswitch/UaSwitch" or not re.fullmatch(r"v\d+\.\d+\.\d+", tag) or not re.fullmatch(r"[0-9a-f]{40}", commit):
        raise ValueError("Invalid upstream metadata")
    if subprocess.run(["git", "-C", str(ROOT), "merge-base", "--is-ancestor", commit, "HEAD"]).returncode:
        raise ValueError("Upstream release commit must be an ancestor of HEAD")
    revision = int(git("rev-list", "--count", f"{commit}..HEAD"))
    if not 1 <= revision <= 65534:
        raise ValueError(f"Invalid fork revision: {revision}")
    number = tag[1:] + "." + str(revision)
    if any(not 0 <= int(i) <= 65534 for i in number.split(".")):
        raise ValueError("Version exceeds .NET constraints")
    return number

if __name__ == "__main__":
    number = version()
    if sys.argv[1:] == ["--stamp"]:
        path = ROOT / "src/AssemblyInfo.cs"
        text = path.read_text(encoding="utf-8")
        for attr in ["AssemblyVersion", "AssemblyFileVersion", "AssemblyInformationalVersion"]:
            text, n = re.subn(r'(' + attr + r'\(")[^"]+("\))', lambda m: m[1] + number + m[2], text)
            if n != 1:
                raise ValueError("Missing or repeated " + attr)
        path.write_text(text, encoding="utf-8")
    elif sys.argv[1:]:
        raise SystemExit("Usage: version.py [--stamp]")
    print(number)
