"""Maintainer tool: rebuilds Payload~/<package>.zip (one zip per package, GitHub refuses files over 100 MB) from the packages embedded in a project's Packages folder.
Run it from the project root:  python Packages/com.remi.hololenskit/Tools~/make-payload.py
The spatializer tarball is unpacked into a plain folder (a tarball makes Unity show a 'missing signature' warning)."""
import os, sys, tarfile, zipfile, tempfile, shutil

PACKAGES = [
    "com.microsoft.mixedreality.openxr", "com.microsoft.mrtk.graphicstools.unity", "com.microsoft.mrtk.tts.windows",
    "org.mixedrealitytoolkit.core", "org.mixedrealitytoolkit.input", "org.mixedrealitytoolkit.spatialmanipulation",
    "org.mixedrealitytoolkit.standardassets", "org.mixedrealitytoolkit.uxcomponents", "org.mixedrealitytoolkit.uxcore",
    "org.mixedrealitytoolkit.windowsspeech", "com.holodemo.environment", "com.holodemo.interaction", "com.holodemo.simulator",
]
SPATIALIZER_TGZ = "com.microsoft.spatialaudio.spatializer.unity-2.0.55.tgz"
SPATIALIZER_NAME = "com.microsoft.spatialaudio.spatializer.unity"

root = os.getcwd()
pk = os.path.join(root, "Packages")
outdir = os.path.join(pk, "com.remi.hololenskit", "Payload~")
os.makedirs(outdir, exist_ok=True)
for old in os.listdir(outdir):
    if old.endswith(".zip"):
        os.remove(os.path.join(outdir, old))

def add_tree(z, name, base):
    for dirpath, dirnames, files in os.walk(base):
        dirnames[:] = [d for d in dirnames if d not in (".git", "Library")]
        for f in files:
            full = os.path.join(dirpath, f)
            z.write(full, name + "/" + os.path.relpath(full, base).replace("\\", "/"))

for name in PACKAGES:
    with zipfile.ZipFile(os.path.join(outdir, name + ".zip"), "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        add_tree(z, name, os.path.join(pk, name))
    print("zipped", name)

tmp = tempfile.mkdtemp()
with tarfile.open(os.path.join(pk, SPATIALIZER_TGZ)) as t:
    t.extractall(tmp)
with zipfile.ZipFile(os.path.join(outdir, SPATIALIZER_NAME + ".zip"), "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
    add_tree(z, SPATIALIZER_NAME, os.path.join(tmp, "package"))
shutil.rmtree(tmp)
print("zipped", SPATIALIZER_NAME, "(from the tarball)")
for f in sorted(os.listdir(outdir)):
    print(f, os.path.getsize(os.path.join(outdir, f)) // 1048576, "MB")
