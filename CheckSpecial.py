"""Verify a hidden -Probe or -Execution run."""
import re
import sys
from pathlib import Path

path = Path(sys.argv[1] if len(sys.argv)>1 else "Smoke/BepInEx/LogOutput.log")
log = path.read_text(encoding="utf-8-sig", errors="replace")
assert "[Error" not in log, "The hidden test reported an error"
if "Swap complete" in log:
    for i,(old,new) in enumerate([("Sword","Spear"),("Spear","Mace"),("Sword","Sword")]):
        entry=f"Swap result {i} held={new}/{500000+i} ground={old}/{123455+100*i} copies=1 distance="
        distance=float(log.split(entry,1)[1].splitlines()[0].replace(",","."))
        assert 0<=distance<2, distance
        height,feet=re.search(rf"Landing {i} y=([-.,0-9]+) feet=([-.,0-9]+)",log).groups()
        assert abs(float(height.replace(",","."))-float(feet.replace(",",".")))<0.2
    assert log.count("Ground return ")==3
    print("PASS occupied hand, three ground returns")
elif "Execution result" in log:
    assert re.search(r"Execution ready=.* charged=True", log)
    assert "Executing with charged=False" in log
    assert "Execution result completed=True duplicate=False" in log
    print("PASS execution granted one early charge and no duplicate")
else:
    assert "Probe complete" in log
    assert "Ordinary impact refund=False" in log
    assert "Stage reset active=True->False stored=False progress=0" in log
    assert "Execution probe first=True suppress=True duplicate=False" in log
    profiles = re.findall(r"Progression mod=(True|False) beast=Eagle level=(\d+) unlocked=(\S+)",log)
    assert len(profiles)==2 and profiles[0][0]!=profiles[1][0] and profiles[0][1:]==profiles[1][1:], profiles
    print("PASS shared level, unlocks and simulated execution credit")
    assert re.findall(r"Spin start mod=(\w+) powered=(\w+)",log)==[("False","False"),("False","True"),("True","True")]
    spins = re.findall(r"Spin mod=(\w+) powered=(\w+) samples=(\d+) travel=(\d+)",log)
    assert len(spins)==3 and all(int(s[2])>20 for s in spins), spins
    rates = [int(s[3])/int(s[2]) for s in spins]
    assert rates[1]>1.2*rates[0] and abs(1-rates[2]/rates[1])<.1, rates
    print("PASS native flail acceleration and comparable empowered rotation",rates)
