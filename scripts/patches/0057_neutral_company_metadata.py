"""Patch 0057: use the product name as assembly Company metadata (publishing preparation; no BUG).

Company is embedded in every built exe and dll, so it must not name a person. The element is located
by its tags, which must each occur exactly once. The old value is not repeated here, because this
script is published with the source.
"""
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[2]
TARGET = ROOT / "Directory.Build.props"
OPEN, CLOSE = "<Company>", "</Company>"
VALUE = "Void Memory Control"


def main() -> int:
    data = TARGET.read_bytes()
    bom = data.startswith(b"\xef\xbb\xbf")
    text = data.decode("utf-8-sig")
    if text.count(OPEN) != 1 or text.count(CLOSE) != 1:
        print("ABORT: expected exactly one Company element. Nothing written.")
        return 1
    start = text.index(OPEN) + len(OPEN)
    end = text.index(CLOSE)
    if end < start:
        print("ABORT: malformed Company element. Nothing written.")
        return 1
    if text[start:end] == VALUE:
        print(f"SKIP: already applied to {TARGET.relative_to(ROOT)}")
        return 0
    out = (text[:start] + VALUE + text[end:]).encode("utf-8")
    TARGET.write_bytes((b"\xef\xbb\xbf" if bom else b"") + out)
    print(f"PATCHED: {TARGET.relative_to(ROOT)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
