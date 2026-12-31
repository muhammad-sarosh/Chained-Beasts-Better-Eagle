"""Verify a hidden -Probe or -Execution run."""
import re
import sys
from pathlib import Path

path = Path(sys.argv[1] if len(sys.argv)>1 else "Smoke/BepInEx/LogOutput.log")
log = path.read_text(encoding="utf-8-sig", errors="replace")
assert "[Error" not in log, "The hidden test reported an error"
if "Mount check complete" in log:
    mounted,rest=log.split("Mount step=2",1)
    assert "Mount step=1 rider=True mounted=True" in mounted
    assert mounted.count("Axe +1/3")==3 and "progress=0.00 charged=True" in mounted.replace(",",".")
    assert "post-catch expected=Axe/99 held=Axe/99 matched=True" in mounted
    assert "rider=False mounted=False" in rest
    after=rest.replace(",",".").split("Dismounted mount progress=0.00",1)[1]
    assert after.count("Axe +1/3")==3 and "Mount check complete charged=True" in after
    print("PASS mounted hits, axe recall, riderless exclusion and dismounted boss hits")
elif "Credit complete" in log:
    assert "Credit complete 2" in log
    for i in (0,1):
        start=log.split(f"Credit start {i} ",1)[1]
        segment,end=start.split(f"Credit result {i} ready=True",1)
        assert "ready=False" in segment and segment.count("Lethal credit P1")==1, segment
    print("PASS credited burn and return contact")
elif "Archery complete" in log:
    assert "Archery complete 6" in log and "restoring unspent charge" not in log
    for i in (0,1):
        baseline,charged=[log.split(f"Shot {j} ",1)[1].splitlines()[0] for j in (i,i+2)]
        assert baseline==charged, (baseline,charged)
    for i,kind in enumerate(("CrossbowBolt","Arrow","CrossbowBolt","Arrow","Crossbow","Bow")):
        assert f"Archery start {i} " in log
        assert f"Shot {i} {kind} empowered={i>=4} " in log, kind
        assert f"Archery end {i} ready={i in (2,3)} progress=0 " in log, i
        if i>=4:
            assert any(f"post-catch expected={kind}/" in line and "matched=True" in line for line in log.splitlines())
    print("PASS arrows and bolts preserve charge, physical throws spend it and return, no meter gain")
elif "Special complete" in log:
    if "Cadence complete" in log:
        for weapon in ("Sword","Spear","Mace","Flail","Axe","GreatSword","Club_2H"):
            assert log.count(f"Swing {weapon} ") >= 2, weapon
        print("PASS controller attack timing captured")
    elif "Grapple tests only" not in log:
        assert "Shared mace before=0.60 switched=0.80 earned=True partial=0.20 reset=0.00" in log.replace(",","."), "Shared progress or stage reset failed"
        print("PASS shared progress across two enemies, both tiers and stage reset")
        for weapon,n in (("Sword",6),("Mace",5),("Spear",12),
                         ("Flail",4),("Axe",3),("GreatSword",5),("Club_2H",3)):
            for major in (False,True):
                assert f"Count {weapon} major={major} landed={n} ready=True" in log, (weapon,major)
        assert "Shot 0 CrossbowBolt empowered=False" in log and "Result 0 powered=True" in log
        for i,weapon in enumerate(("Crossbow","CrossbowEmpty"),1):
            assert f"Result {i} powered=False held={weapon} " in log
            assert any(f"post-catch expected={weapon}/" in l and "matched=True" in l for l in log.splitlines())
        print("PASS 14 hit targets, bolt kill and both crossbow returns")
    if "Special complete 3" in log and len(sys.argv)>2:
        log=Path(sys.argv[2]).read_text(encoding="utf-8-sig",errors="replace")
        assert "Grapple tests only" in log and "[Error" not in log
    for i in (3,4,5):
        run=log.split(f"Release {i} grapple=True ready={i==3}",1)[1].split(f"Result {i} powered=True",1)
        assert len(run)==2, i
        assert run[0].count("Lethal credit P1")==int(i!=3), i
        assert f"BodyDamage {i}" in run[0], i
        if i!=3:
            assert any(f"BodyDamage {i}" in line and "dealer=Player" in line and
                       ("death=True" in line or "exec=True" in line) for line in run[0].splitlines()), i
    assert re.search(r"Result 4 .*body=[1-9]",log)
    assert re.search(r"Result 5 .*body=[01] ",log)
    print("PASS retained charge and both kinds of grapple kill credit")
elif "Swap complete" in log:
    assert "Roster matrix passed" in log
    assert "Catch audio " not in log and log.count("Return glow PowerThrowTrailPFX")>=4
    for i,(old,new) in enumerate([("Sword","Spear"),("Spear","Mace"),("Sword","Sword"),("Mace","Spear")]):
        entry=f"Swap result {i} held={new}/{500000+i} ground={old}/{123455+100*i} copies=1 distance="
        distance=float(log.split(entry,1)[1].splitlines()[0].replace(",","."))
        assert 0<=distance<2, distance
        height,feet=re.search(rf"Landing {i} y=([-.,0-9]+) feet=([-.,0-9]+)",log).groups()
        assert abs(float(height.replace(",","."))-float(feet.replace(",",".")))<0.2
    assert log.count("Ground return ")==4
    for drop in log.split("Divert ")[1:]:
        assert "Pickup clip " not in drop.split("Ground return ",1)[0]
    lights=[float(x.replace(",",".")) for x in re.findall(r"Flight effect light t=([\d.,]+) playing=True count=[1-9]",log)]
    assert lights and min(lights)<.2 and max(lights)>.72, lights
    samples=[tuple(map(float,row)) for row in re.findall(
        r"Mace sample t=([\d.]+) y=([-\d.]+) bottom=([-\d.]+) floor=([-\d.]+)",log.replace(",","."))]
    rest=[y for t,y,b,f in samples if .45<t<.64 and abs(b-f)<.08]
    assert rest and max(rest)-min(rest)<.02, samples
    assert any(y>rest[0]+.2 for t,y,b,f in samples if t<.2), samples
    assert any(y>rest[0]+.1 for t,y,b,f in samples if t>.72), samples
    print("PASS occupied hand, four ground returns and mace landing before recall")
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
    # Compare angular distance over equal half-second windows, independent of FPS.
    rows=re.findall(r"Rate mode=(\d+) time=([\d.,]+) speed=(\d+) .*active=(\w+)",log)
    def speed(mode, start, end):
        values=[int(rate) for m,t,rate,active in rows if int(m)==mode and start<float(t.replace(",","."))<=end]
        assert len(values)==round(2*(end-start)), (mode,start,end,values)
        return sum(values)/len(values)
    base=speed(0,1,3)
    powered=speed(1,1,3)
    early=speed(2,1,2.5)
    late=speed(2,3,5)
    assert abs(speed(2,3,3.5)/base-1)<.08 and abs(speed(2,8,10)/base-1)<.08
    assert powered>base*1.2 and abs(early/powered-1)<.08 and abs(late/base-1)<.08, (base,powered,early,late)
    assert "launched Flail empowered=True" in log
    print("PASS normal, empowered, early and late Better Eagle spin speeds",base,powered,early,late)
