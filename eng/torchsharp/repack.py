"""Repackages TorchSharp for Prima.

Starts from a base TorchSharp .nupkg (the previous Prima package, or the official one), replaces the managed
assemblies and any native libraries that were rebuilt, sets the version, and writes the new .nupkg.

usage: python3 -I repack.py --base BASE.nupkg --out OUT.nupkg --version VERSION [--file PKGPATH=LOCALFILE ...]
"""
import argparse
import re
import zipfile

parser = argparse.ArgumentParser()
parser.add_argument("--base", required=True)
parser.add_argument("--out", required=True)
parser.add_argument("--version", required=True)
parser.add_argument("--note", default="")
parser.add_argument("--file", action="append", default=[])
args = parser.parse_args()

replacements = {}
for spec in args.file:
    pkg_path, local = spec.split("=", 1)
    replacements[pkg_path] = open(local, "rb").read()

DROP = (".signature.p7s",)  # the signature no longer matches once the contents change

with zipfile.ZipFile(args.base) as src, zipfile.ZipFile(args.out, "w", zipfile.ZIP_DEFLATED) as dst:
    names = set()
    for item in src.infolist():
        name = item.filename
        if name in DROP or name.startswith("package/services/metadata/"):
            continue
        data = src.read(name)
        if name in replacements:
            data = replacements.pop(name)
        elif name.endswith(".nuspec"):
            text = data.decode("utf-8-sig")
            text = re.sub(r"<version>[^<]*</version>", f"<version>{args.version}</version>", text, count=1)
            text = re.sub(r"\s*<releaseNotes>.*?</releaseNotes>", "", text, flags=re.S)
            if args.note:
                text = text.replace("</description>", f"</description>\n    <releaseNotes>{args.note}</releaseNotes>", 1)
            data = text.encode("utf-8")
        elif name == "[Content_Types].xml":
            text = data.decode("utf-8-sig")
            for ext in ("so", "dylib", "dll"):
                if f'Extension="{ext}"' not in text:
                    text = text.replace("</Types>", f'<Default Extension="{ext}" ContentType="application/octet" /></Types>')
            data = text.encode("utf-8")
        dst.writestr(name, data)
        names.add(name)
    for name, data in sorted(replacements.items()):  # files new to the package, e.g. runtimes/linux-arm64
        dst.writestr(name, data)
        names.add(name)

print(f"wrote {args.out}")
