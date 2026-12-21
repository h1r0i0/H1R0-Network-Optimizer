"""Read-only recovery inventory. Never load configuration or execute payloads."""
import argparse
import hashlib
import hmac
from pathlib import Path, PureWindowsPath
import re
import stat


def digest(path):
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(256 * 1024), b""):
            h.update(block)
    return h.hexdigest()


def plain(path):
    info = path.lstat()
    if stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & 0x400:
        raise ValueError("Link")
    return info


def verify(root, trusted):
    if not re.fullmatch("[0-9a-fA-F]{64}", trusted):
        raise ValueError("Untrusted manifest")
    if not stat.S_ISDIR(plain(root).st_mode):
        raise ValueError("Invalid root")
    manifest = root / "SHA256SUMS.txt"
    info = plain(manifest)
    if not stat.S_ISREG(info.st_mode) or not 0 < info.st_size <= 1024 * 1024:
        raise ValueError("Invalid manifest")
    raw = manifest.read_bytes()
    if not hmac.compare_digest(hashlib.sha256(raw).hexdigest(), trusted.lower()):
        raise ValueError("Manifest changed")
    seen = set()
    for line in raw.decode("utf-8-sig").splitlines():
        match = re.fullmatch(r"([0-9a-fA-F]{64})  (.+)", line)
        if not match:
            raise ValueError("Invalid entry")
        expected, name = match.groups()
        parts = name.replace(chr(92), "/").split("/")
        key = "/".join(parts).casefold()
        if key in seen or key == "sha256sums.txt":
            raise ValueError("Duplicate entry")
        seen.add(key)
        path = root
        for part in parts:
            if (not part or part.endswith((" ", ".")) or ":" in part or
                    PureWindowsPath(part).is_reserved() or any(ord(c) < 32 for c in part)):
                raise ValueError("Invalid component")
            path /= part
            info = plain(path)
        if not stat.S_ISREG(info.st_mode) or not hmac.compare_digest(digest(path), expected.lower()):
            raise ValueError("File changed")
    if not seen:
        raise ValueError("Empty manifest")
    return len(seen)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("manifest_sha256")
    args = parser.parse_args()
    try:
        count = verify(args.folder, args.manifest_sha256)
    except (OSError, ValueError):
        parser.exit(1, "STOP: recovery files missing, unsafe or changed. No changes made.\n")
    print(f"Verified {count} files. Restore compatibility unknown. Flash blocked.")
