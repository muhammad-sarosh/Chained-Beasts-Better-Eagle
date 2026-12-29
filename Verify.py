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
        assert case.count("matched=True")==1, case
        assert len(frames)==1 and int(frames[0])>1, case
        assert f"held={name} durability={123455-i%2}" in result and result.endswith("drops=0"), result
    else:
        assert "held=MainHandDefault" in result and "Catch " not in case, result
    print("PASS", i, name)


for i,name in [(8,"Sword"),(9,"Spear")]:
    before,case=log.split(f"CASE {i} {name} ",1)
    assert "Shield before=True" in before.splitlines()[-2], before.splitlines()[-2:]
    case=case.split("Charge after trial",1)[0]
    assert "Shield recall" in case and "Requested shield shatter" in case,case
    assert "Shield after=False" in case and case.count("matched=True")==1,case
    assert f"RESULT {i} {name} held={name}" in case and "drops=0" in case, case
    assert case.count("Catch ")==1 and "Silent mark applied" not in case,case
    print("PASS shield break",name)
if "Arena Eagle 2 " in log:
    assert "Guard source=Root dealer= unblockable=False" in log
    assert log.count("Input Block control=")==4
    assert re.search(r"Eye samples=[1-9]\d+ gaps=0",log)
    assert log.count("FX EagleEye active=True playing=False")==2
    assert len(re.findall(r"FX EagleEye .*particles=[1-9]\d* paused=True",log))==2
    for effect in ("light", "light (1)"):
        assert len(re.findall(rf"FX {re.escape(effect)} active=True playing=True particles=[1-9]",log))==2, effect
    assert "Incoming blocking=True damage=0 blocked=5" in log
    assert re.search(r"Rear guard damage=[1-9]\d* active=False", log)
    assert re.search(r"shieldless guard damage=[1-9]\d* cost=10[.,]5 active=True", log)
    assert re.search(r"Incoming blocking=False damage=[1-9]\d* blocked=0 stamina=19[.,]5", log)
    for i in (0, 1):
        assert f"Block {i} shield={i==0} active=True" in log
        delayed = re.search(rf"Delayed throw {i} elapsed=([0-9.,]+) active=True", log)
        assert delayed and float(delayed[1].replace(",", ".")) >= 7
        assert f"Charge after trial {i} = False" in log
    interrupted = log.split("Interrupted charge active=False", 1)[1].split("Delayed throw 1", 1)[0]
    assert "restoring unspent charge" in interrupted
    assert "Charge after trial 7 = False" in log
    print("PASS delayed shield charges, interrupted effect recovery and consumption")

ordinary,wheel=log.split("CASE 10 Sword",1)[1].split("CASE 11 Wheel",1)
assert "Launch 10 powered=False" in ordinary and "Lethal kill charge empowered=False" in ordinary
assert "Recall Sword" not in ordinary and "Charge after trial 10 = True" in ordinary
assert "Lethal JavBoss progress=30/30" in ordinary and "Mini earned=True" in ordinary
assert "Launch 11 powered=True" in wheel and "kill=True" in wheel
assert "Recall Wheel" not in wheel and "Catch Wheel" not in wheel and "Ground return Wheel" not in wheel
assert "Charge after trial 11 = False" in wheel
print("PASS normal kill charge, miniboss threshold, empowered wheel kill without recall")
