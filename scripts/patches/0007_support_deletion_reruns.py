"""Patch 0007: allow an exact, uniquely present deletion result to skip on rerun.

BUG-003 (tooling): existing addition/replacement checks are preserved.
"""
from pathlib import Path

TARGET = Path(__file__).with_name("0002_add_memory_timeline.py")
OLD = "if new not in old and text.count(new) == 1:"
NEW = "if text.count(new) == 1 and (new not in old or text.count(old) == 0):"


def main():
    data = TARGET.read_bytes()
    text = data.decode("utf-8-sig")
    if text.count(NEW) == 1:
        print(f"SKIP: {TARGET.name} deletion-aware rerun check already applied")
        return 0
    if text.count(OLD) != 1:
        print(f"ABORT: anchor matched {text.count(OLD)} times; nothing written")
        return 1
    result = text.replace(OLD, NEW, 1).encode("utf-8")
    TARGET.write_bytes((b"\xef\xbb\xbf" if data.startswith(b"\xef\xbb\xbf") else b"") + result)
    print(f"PATCHED: {TARGET.name}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
