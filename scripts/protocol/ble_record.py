"""Record every frame the power station sends on 0xABF1 to a TSV file (epoch_s, hex). Never writes."""
import asyncio
import sys
import time

from bleak import BleakClient, BleakScanner

CHAR = "0000abf1-0000-1000-8000-00805f9b34fb"


async def find(prefix: str):
    for attempt in range(3):
        try:
            device = await BleakScanner.find_device_by_filter(
                lambda d, adv: (adv.local_name or d.name or "").startswith(prefix), timeout=15
            )
            if device:
                return device
        except Exception as exc:  # first CoreBluetooth init can time out
            print(f"scan attempt {attempt + 1} failed: {exc}", flush=True)
            await asyncio.sleep(1)
    return None


async def main(out_path: str, seconds: float) -> None:
    device = await find("YIchu")
    if not device:
        sys.exit("power station not found")
    async with BleakClient(device, timeout=20) as client:
        start = time.time()
        count = 0
        with open(out_path, "w") as out:
            def on_data(_sender, data: bytearray) -> None:
                nonlocal count
                count += 1
                out.write(f"{time.time():.3f}\t{data.hex()}\n")
                out.flush()

            await client.start_notify(CHAR, on_data)
            print(f"recording started at {time.strftime('%H:%M:%S')}", flush=True)
            await asyncio.sleep(seconds)
        print(f"recorded {count} frames in {time.time() - start:.0f}s -> {out_path}", flush=True)


if __name__ == "__main__":
    asyncio.run(main(sys.argv[1], float(sys.argv[2])))
