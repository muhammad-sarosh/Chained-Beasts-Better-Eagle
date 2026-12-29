"""Check a completed isolated arena run with python -B Verify.py."""
from pathlib import Path
import re
import sys

path = Path(sys.argv[1] if len(sys.argv)>1 else "Smoke/BepInEx/LogOutput.log")
log = path.read_text(encoding="utf-8-sig", errors="replace")
assert "Batch complete" in log and "[Error" not in log, "Incomplete run or loader errors"
for i, name in enumerate(["Sword", "Sword", "Mace", "Mace", "Spear", "Spear", "Sword", "Sword"]):
    case = log.split(f"CASE {i} {name} ",1)[1].split(f"CASE {i+1} ",1)[0]
    assert f"Launch {i} powered={i!=6}" in case, case
    result = next(line for line in case.splitlines() if f"RESULT {i} " in line)
    assert "contact=True" in result, result
    if i<6:
        assert f"Recall {name} kill={bool(i%2)}" in case, case
        frames = re.findall(rf"Catch {name} frames=(\d+)",case)
        assert len(frames)==1 and int(frames[0])>1, case
        assert f"held={name} durability={123455-i%2}" in result and result.endswith("drops=0"), result
    else:
        assert "held=MainHandDefault" in result and "Catch " not in case, result
    print("PASS", i, name)

