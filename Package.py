import json
import sys
from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED
from unittest.mock import patch
from tempfile import TemporaryDirectory

root = Path(__file__).resolve().parent
sys.path.insert(0, str(root.parent / "Chained Beasts Mod Manager"))
import engine

m = json.loads(Path("mod.json").read_bytes())
dll = f"BepInEx/plugins/{m['id']}/BetterEagle.dll"
archive = Path(f"BetterEagle-{m['version']}.zip")
with ZipFile(archive, "w", ZIP_DEFLATED) as z:
    z.write("mod.json")
    z.write("work/BetterEagle.dll", dll)
raw = archive.read_bytes()
meta, files = engine.unpack(raw)
assert list(files) == [dll]
with TemporaryDirectory(dir=root / "work") as tmp, patch.object(engine, "detect", return_value=""):
    manager = engine.Manager(Path(tmp))
    manager.add(raw)
    print("Beast Manager accepted", archive)
game = root / "Smoke"
if "--deploy-test" in sys.argv:
    with patch.object(engine, "detect", return_value=str(game)):
        lib = engine.Manager(root / "work/library")
    assert lib.game.resolve() == game.resolve()
    mod = lib.add(raw)
    if mod not in lib.active:
        lib.active.append(mod)
    lib.apply()
    assert (game / dll).read_bytes() == files[dll]
    lib.active.remove(mod)
    lib.apply()
    assert not (game / dll).exists()
    lib.active.append(mod)
    lib.apply()
    assert (game / dll).read_bytes() == files[dll]
    print("Deployment, disable and re-enable passed")

if "--standalone" in sys.argv:
    from hashlib import sha256
    loader = root.parent / "Chained Beasts Mod Manager" / "loader.zip"
    assert sha256(loader.read_bytes()).hexdigest() == loader.with_suffix(".sha256").read_text().strip()
    with ZipFile(loader) as base:
        for flavor in ("Standalone", "With-BepInEx"):
            out = archive.with_name(f"{archive.stem}-{flavor}.zip")
            entries = base.namelist() if flavor == "With-BepInEx" else []
            with ZipFile(out, "w", ZIP_DEFLATED, compresslevel=3) as z:
                for entry in entries:
                    z.writestr(entry, base.read(entry))
                z.writestr(dll, files[dll])
            with ZipFile(out) as z:
                assert z.namelist() == entries + [dll] and z.testzip() is None
                assert z.read(dll) == files[dll]
                print("Verified", out.name)
