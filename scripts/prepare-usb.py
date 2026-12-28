"""Prepare the optional offline QuickTime driver for Windows x64 builds."""
import hashlib
import io
import os
import sys
import urllib.request
import zipfile
from pathlib import Path

root = Path(__file__).resolve().parents[1]
out = Path(os.environ.get("StudioVideoDir", root / ".feed/video"))
name = "libusb-win32-bin-1.4.0.2"
url = f"https://github.com/mcuee/libusb-win32/releases/download/release_1.4.0.2/{name}.zip"
digest = "00004c92cdb99be36e17fb2377165eb97e63b48ba895bfc04a642ea9c3e26d94"
if len(sys.argv) == 2:
    data = Path(sys.argv[1]).read_bytes()
else:
    with urllib.request.urlopen(url, timeout=60) as response:
        data = response.read()
if hashlib.sha256(data).hexdigest() != digest:
    raise SystemExit("Unexpected libusb-win32 archive SHA-256")

with zipfile.ZipFile(io.BytesIO(data)) as package:
    files = ["libusb0.cat", "libusb0.inf", "amd64/libusb0.sys", "amd64/libusb0.dll", "x86/libusb0_x86.dll"]
    for file in files:
        path = out / "usb" / file
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(package.read(f"{name}/bin/{file}"))
    (out / "libusb0.dll").write_bytes(package.read(f"{name}/bin/amd64/libusb0.dll"))
    for file in ["AUTHORS", "COPYING_GPL", "COPYING_LGPL", "README", "installer_license"]:
        (out / f"libusb0-{file}.txt").write_bytes(package.read(f"{name}/{file}.txt"))
print(f"Prepared {name} in {out}")
