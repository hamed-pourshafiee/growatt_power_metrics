"""Find which bytes change in each frame type and print them as a time series."""
import sys
from collections import defaultdict


def crc16_modbus(data: bytes) -> int:
    crc = 0xFFFF
    for b in data:
        crc ^= b
        for _ in range(8):
            crc = (crc >> 1) ^ 0xA001 if crc & 1 else crc >> 1
    return crc


def load(path: str):
    frames = defaultdict(list)
    bad = 0
    t0 = None
    for line in open(path):
        t, hexdata = line.split()
        raw = bytes.fromhex(hexdata)
        t = float(t)
        t0 = t0 or t
        if raw[:2] != b"WL" or crc16_modbus(raw[:-2]).to_bytes(2, "little") != raw[-2:]:
            bad += 1
            continue
        length = int.from_bytes(raw[5:7], "big")
        frames[raw[4]].append((t - t0, raw[7:7 + length]))
    return frames, bad


def varying_runs(payloads):
    n = min(len(p) for p in payloads)
    vary = [len({p[i] for p in payloads}) > 1 for i in range(n)]
    runs, i = [], 0
    while i < n:
        if vary[i]:
            j = i
            while j + 1 < n and vary[j + 1]:
                j += 1
            runs.append((i, j))
            i = j + 1
        else:
            i += 1
    return runs


def main(path: str, step: float) -> None:
    frames, bad = load(path)
    print(f"bad frames: {bad}")
    for ftype, rows in sorted(frames.items()):
        payloads = [p for _, p in rows]
        runs = varying_runs(payloads)
        print(f"\n=== type 0x{ftype:02X}: {len(rows)} frames, payload {len(payloads[0])} B")
        print(f"first payload: {payloads[0].hex()}")
        if not runs:
            print("constant")
            continue
        fields = [(max(0, e - 1), e) for _, e in runs]
        print("varying byte runs (offset): " + ", ".join(f"{s}-{e}" for s, e in runs))
        print("   t(s)  " + "  ".join(f"@{s:>2}-{e:<2}" for s, e in fields))
        next_t = 0.0
        for t, p in rows:
            if t < next_t:
                continue
            next_t = t + step
            vals = [int.from_bytes(p[s:e + 1], "big", signed=True) for s, e in fields]
            print(f"{t:7.1f}  " + "  ".join(f"{v:>7}" for v in vals))


if __name__ == "__main__":
    main(sys.argv[1], float(sys.argv[2]) if len(sys.argv) > 2 else 3)
