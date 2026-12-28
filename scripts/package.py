"""Publish a self-contained native desktop build on a matching host."""
import json
import os
import plistlib
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

root = Path(__file__).resolve().parents[1]
os.chdir(root)
rid = sys.argv[1]
if rid not in {"osx-arm64", "win-x64", "linux-x64"}:
    raise SystemExit("Expected osx-arm64, win-x64 or linux-x64")
mac = rid.startswith("osx")
artifacts = root / "artifacts"
artifacts.mkdir(exist_ok=True)
# Keep the signing tree outside of Finder-managed and cloud-synced folders.
stage = tempfile.TemporaryDirectory(prefix="idevicestudio-")
out = Path(stage.name)
name = "iDeviceStudio"
app = out / (name + ".app")
target = app / "Contents" / "MacOS" if mac else out / name
project = Path("src") / name
subprocess.run(["dotnet", "publish", str(project), "-c", "Release", "-r", rid,
                "--self-contained", "true", "-o", str(target),
                "-p:DebugType=None", "-p:DebugSymbols=false"], check=True)
licenses = app / "Contents/Resources/licenses" if mac else target / "licenses"
shutil.copytree("scripts/licenses", licenses)
assets = json.loads((project / "obj/project.assets.json").read_text(encoding="utf-8-sig"))
cache = Path(next(iter(assets["packageFolders"])))
for key, lib in assets["libraries"].items():
    if "path" not in lib:
        continue
    if lib["type"] == "project":
        if key.startswith("iMobileDevice.Managed/"):
            sdk = (project / lib["path"]).resolve()
            shutil.copyfile(sdk.parent.parent / "LICENSE.txt", licenses / "iMobileDevice.Managed-local-LICENSE.txt")
        continue
    folder = cache / lib["path"]
    for notice in folder.iterdir():
        if notice.is_file() and notice.name.lower().startswith(("license", "third-party-notices")):
            shutil.copyfile(notice, licenses / (key.replace("/", "-") + "-" + notice.name))
deps = json.loads((target / "iDeviceStudio.deps.json").read_text(encoding="utf-8-sig"))
runtime = next(key for key in deps["libraries"] if key.lower().startswith("runtimepack.microsoft.netcore.app.runtime."))
runtime_cache = cache / runtime.removeprefix("runtimepack.").lower()
for notice in ("LICENSE.TXT", "THIRD-PARTY-NOTICES.TXT"):
    shutil.copyfile(runtime_cache / notice, licenses / ("dotnet-" + notice))
assert (target / "iMobileDevice.Managed.dll").is_file()
assert any(licenses.glob("iMobileDevice.Managed-*"))
if mac:
    info = dict(CFBundleExecutable=name, CFBundleName=name, CFBundleDisplayName=name,
                CFBundleIdentifier="io.github.xutongqing.iDeviceStudio", CFBundlePackageType="APPL",
                CFBundleShortVersionString="0.1.0", CFBundleVersion="3", CFBundleIconFile="Studio.icns",
                NSHighResolutionCapable=True, NSPrincipalClass="NSApplication",
                NSCameraUsageDescription="通过 USB 读取所选 iPhone 的投屏画面。",
                NSLocalNetworkUsageDescription="访问通过 Wi-Fi 与这台 Mac 配对的设备。")
    (app / "Contents/Info.plist").write_bytes(plistlib.dumps(info))
    shutil.copyfile("scripts/Studio.icns", app / "Contents/Resources/Studio.icns")
    subprocess.run(["codesign", "--force", "--deep", "--sign", "-", str(app)], check=True)
    subprocess.run(["codesign", "--verify", "--deep", "--strict", str(app)], check=True)
    subprocess.run(["ditto", "-c", "-k", "--keepParent", "--sequesterRsrc", str(app),
                    f"artifacts/{name}-{rid}.zip"], check=True)
    unpack = out / "verify"
    subprocess.run(["ditto", "-x", "-k", f"artifacts/{name}-{rid}.zip", str(unpack)], check=True)
    subprocess.run(["codesign", "--verify", "--deep", "--strict", str(unpack / app.name)], check=True)
else:
    shutil.make_archive(f"artifacts/{name}-{rid}", "zip" if rid == "win-x64" else "gztar",
                        root_dir=out, base_dir=name)

stage.cleanup()
