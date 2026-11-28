"""Connect to a BLE device by name prefix, dump its GATT table, read what is readable,
and listen to every notify/indicate characteristic for a while. Never writes."""
import asyncio
import sys
import time

from bleak import BleakClient, BleakScanner


async def find(prefix: str):
    for attempt in range(3):
        try:
            device = await BleakScanner.find_device_by_filter(
                lambda d, adv: (adv.local_name or d.name or "").startswith(prefix), timeout=15
            )
            if device:
                return device
        except Exception as exc:  # first CoreBluetooth init can time out
            print(f"scan attempt {attempt + 1} failed: {exc}")
            await asyncio.sleep(1)
    return None


async def main(prefix: str, listen_s: float) -> None:
    device = await find(prefix)
    if not device:
        print(f"No device whose name starts with {prefix!r}")
        return
    print(f"Connecting to {device.name} [{device.address}] ...")
    async with BleakClient(device, timeout=20) as client:
        print(f"Connected, MTU {client.mtu_size}\n")
        notifiable = []
        for service in client.services:
            print(f"SERVICE {service.uuid}  {service.description}")
            for ch in service.characteristics:
                props = ",".join(ch.properties)
                line = f"   CHAR {ch.uuid}  handle={ch.handle}  [{props}]  {ch.description}"
                if "read" in ch.properties:
                    try:
                        value = await client.read_gatt_char(ch)
                        line += f"\n        value: {value.hex()}  {value!r}"
                    except Exception as exc:
                        line += f"\n        read failed: {exc}"
                print(line)
                if "notify" in ch.properties or "indicate" in ch.properties:
                    notifiable.append(ch)
        if not notifiable:
            print("\nNo notify/indicate characteristics.")
            return
        start = time.time()

        def on_data(ch_uuid):
            def handler(_sender, data: bytearray):
                print(f"[{time.time() - start:6.2f}s] {ch_uuid[4:8]} len={len(data):3} {data.hex()}")
            return handler

        for ch in notifiable:
            await client.start_notify(ch, on_data(ch.uuid))
        print(f"\nListening on {len(notifiable)} characteristic(s) for {listen_s:.0f}s ...")
        await asyncio.sleep(listen_s)


if __name__ == "__main__":
    asyncio.run(main(sys.argv[1], float(sys.argv[2]) if len(sys.argv) > 2 else 15))
