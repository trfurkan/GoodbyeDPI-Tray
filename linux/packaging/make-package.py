#!/usr/bin/env python3
"""Builds the ready-made Arch package on any Linux, without makepkg:

    python3 linux/packaging/make-package.py [output folder]     (default: dist)

Name, version and dependencies come from PKGBUILD and the files from "make install", so both ways give the same package.
Needs gcc, make and Python 3.14; the window must already be in linux/ui/publish (see the Makefile). Installs nothing.
"""
import gzip, hashlib, io, os, platform, subprocess, sys, tarfile, tempfile, time
from compression import zstd

here = os.path.dirname(os.path.abspath(__file__))
linux = os.path.dirname(here)
out = os.path.abspath(sys.argv[1] if len(sys.argv) > 1 else os.path.join(linux, "..", "dist"))
window = os.path.join(linux, "ui", "publish", "goodbyedpi-tray")
arch = platform.machine()

ELF_MACHINE = {"x86_64": 0x3E, "aarch64": 0xB7}
if arch not in ELF_MACHINE:
    sys.exit("Unsupported machine: " + arch)
if not os.path.exists(window):
    sys.exit("Build the window first: make -C linux ui")
with open(window, "rb") as f:
    head = f.read(20)
if head[:4] != b"\x7fELF" or int.from_bytes(head[18:20], "little") != ELF_MACHINE[arch]:
    sys.exit("linux/ui/publish was not built for " + arch)
# An old window would silently end up in a new package.
built = os.path.getmtime(window)
for folder in (os.path.join(linux, "ui"), os.path.join(linux, "..", "src")):
    for name in os.listdir(folder):
        if name.endswith((".cs", ".txt", ".csproj", ".targets", ".md")) and os.path.getmtime(os.path.join(folder, name)) > built:
            sys.exit(name + " is newer than linux/ui/publish; build the window again")


def recipe(*names):
    """Values of PKGBUILD variables, as bash reads them."""
    script = "source ./PKGBUILD; for n in \"$@\"; do declare -n v=$n; printf '%s\\0' \"${v[@]}\"; printf '\\1\\0'; done"
    text = subprocess.run(["bash", "-c", script, "-", *names], cwd=here, check=True, capture_output=True, text=True).stdout
    return [part.split("\0")[:-1] for part in text.split("\1\0")[:-1]]


name, ver, rel, desc, url, license_, depends, optdepends, install = recipe(
    "pkgname", "pkgver", "pkgrel", "pkgdesc", "url", "license", "depends", "optdepends", "install")
version = ver[0] + "-" + rel[0]
now = int(os.environ.get("SOURCE_DATE_EPOCH") or time.time())


def entry(path, data=None, mode=0o644):
    info = tarfile.TarInfo(path)
    info.mode, info.mtime, info.uname, info.gname = mode, now, "root", "root"
    if data is None:
        info.type = tarfile.DIRTYPE
    else:
        info.size = len(data)
    return info, data


with tempfile.TemporaryDirectory() as work:
    root = os.path.join(work, "root")
    subprocess.run(["make", "-s", "-C", linux, "BUILD=" + os.path.join(work, "build"), "DESTDIR=" + root, "install"], check=True)
    files = []
    for folder, folders, names in os.walk(root):
        folders.sort()
        if folder != root:
            files.append(entry(os.path.relpath(folder, root), mode=0o755))
        for file in sorted(names):
            path = os.path.join(folder, file)
            with open(path, "rb") as f:
                data = f.read()
            if "/licenses/" in path:
                data = data.replace(b"\r\n", b"\n")  # a Windows checkout
            files.append(entry(os.path.relpath(path, root), data, 0o755 if os.access(path, os.X_OK) else 0o644))

files.sort(key=lambda item: item[0].name)
lines = ["pkgname = " + name[0], "pkgbase = " + name[0], "xdata = pkgtype=pkg", "pkgver = " + version, "pkgdesc = " + desc[0], "url = " + url[0],
         "builddate = %d" % now, "packager = Furkan (trfurkan)", "size = %d" % sum(len(d) for _, d in files if d is not None), "arch = " + arch]
lines += ["license = " + x for x in license_] + ["depend = " + x for x in depends] + ["optdepend = " + x for x in optdepends]
with open(os.path.join(here, install[0]), "rb") as f:
    meta = [entry(".INSTALL", f.read()), entry(".PKGINFO", ("\n".join(lines) + "\n").encode())]
mtree = ["#mtree", "/set type=file uid=0 gid=0 mode=644"]
for info, data in meta + files:
    kind = "type=dir" if data is None else "size=%d sha256digest=%s" % (len(data), hashlib.sha256(data).hexdigest())
    mtree.append("./%s time=%d.0 mode=%o %s" % (info.name, now, info.mode, kind))
meta.append(entry(".MTREE", gzip.compress(("\n".join(mtree) + "\n").encode(), mtime=0)))

os.makedirs(out, exist_ok=True)
target = os.path.join(out, "%s-%s-%s.pkg.tar.zst" % (name[0], version, arch))
with zstd.open(target + ".part", "wb", level=17) as packed, tarfile.open(fileobj=packed, mode="w", format=tarfile.GNU_FORMAT) as tar:
    for info, data in meta + files:
        tar.addfile(info, None if data is None else io.BytesIO(data))
os.replace(target + ".part", target)
with open(target, "rb") as f:
    print(hashlib.sha256(f.read()).hexdigest(), os.path.basename(target))
