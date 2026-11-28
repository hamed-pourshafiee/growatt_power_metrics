frames = [
 "574c00105000040000002afe6c",
 "574c001052002400000000000000000000000000000000000000010000000000000000000000000000000072fd",
 "574c0010530035626400000019fffffea200000000000000000000000000000000000000010143000000000000000000000000000000000000010cf27210",
]
def crc16(data, poly, init, refin, xorout):
    crc = init
    for b in data:
        if refin:
            crc ^= b
            for _ in range(8):
                crc = (crc >> 1) ^ poly if crc & 1 else crc >> 1
        else:
            crc ^= b << 8
            for _ in range(8):
                crc = ((crc << 1) ^ poly) & 0xFFFF if crc & 0x8000 else (crc << 1) & 0xFFFF
    return crc ^ xorout
algos = {"MODBUS": (0xA001, 0xFFFF, True, 0), "CCITT-FALSE": (0x1021, 0xFFFF, False, 0),
         "XMODEM": (0x1021, 0, False, 0), "KERMIT": (0x8408, 0, True, 0), "ARC": (0xA001, 0, True, 0),
         "X25": (0x8408, 0xFFFF, True, 0xFFFF)}
for name, a in algos.items():
    for start in (0, 2):
        for order in ("big", "little"):
            ok = all(crc16(bytes.fromhex(f)[start:-2], *a).to_bytes(2, order) == bytes.fromhex(f)[-2:] for f in frames)
            if ok: print("MATCH", name, "from byte", start, order)
print("done")
