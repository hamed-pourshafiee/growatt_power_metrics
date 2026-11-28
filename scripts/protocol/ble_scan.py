"""Scan for nearby BLE devices and print everything they advertise."""
import asyncio
import sys

from bleak import BleakScanner


async def main(seconds: float) -> None:
    found = await BleakScanner.discover(timeout=seconds, return_adv=True)
    rows = sorted(found.values(), key=lambda pair: pair[1].rssi, reverse=True)
    print(f"Found {len(rows)} BLE devices in {seconds:.0f}s\n")
    for device, adv in rows:
        name = adv.local_name or device.name or "(no name)"
        print(f"{adv.rssi:>5} dBm  {name}  [{device.address}]")
        if adv.service_uuids:
            print(f"        services: {', '.join(adv.service_uuids)}")
        for company_id, payload in adv.manufacturer_data.items():
            print(f"        manufacturer 0x{company_id:04X}: {payload.hex()}")
        for uuid, payload in adv.service_data.items():
            print(f"        service data {uuid}: {payload.hex()}")


if __name__ == "__main__":
    asyncio.run(main(float(sys.argv[1]) if len(sys.argv) > 1 else 12))
