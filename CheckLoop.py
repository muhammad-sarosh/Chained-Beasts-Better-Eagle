"""Check one isolated arena loop with natural projectile collisions."""
import re
import sys
from pathlib import Path

log = Path(sys.argv[1] if len(sys.argv)>1 else "Smoke/BepInEx/LogOutput.log").read_text(encoding="utf-8-sig",errors="replace")
assert "[Error" not in log, "Loader or loop error"
variant = int(re.search(r"Melee start variant=(\d)",log)[1])
assert f"Arena Eagle {(variant+1)%3} Swords shield=True" in log
for v in range(3):
    skills="/".join(str(int(v==i)) for i in range(3))
    assert f"Active skills {skills}" in log
    assert f"Test switch requested={v} actual={v} held=Sword shield=True" in log
assert "Melee start" in log and "ready=False enemy=" in log
charge, flight = log.split("Delayed physical throw ready=True",1)
assert "After melee" in charge and "ready=True targetHealth=" in charge
assert "launched Sword" not in charge
if variant == 0:
    assert "Lethal nonkill ready=False" in charge
    assert "Player backstab actions" in charge.split("Lethal nonkill")[0]
    assert "Silent mark applied" not in log
    assert re.search(r"Live contact melee=True .*kill=True",charge)
    assert "Recall Sword kill=True" in flight
elif variant == 1:
    assert "Player backstab actions" in charge
    assert "Silent mark applied on backstab" in charge
    assert "Silent mark applied" not in flight and "Mark bonus" in flight
    assert "Live contact melee=True" in charge
elif variant == 2:
    assert "shieldless guard damage=" in charge and "Natural guard health=" in charge
    assert "Input Block control=" in charge
    assert re.search(r"FX EagleEye active=True playing=False particles=[1-9]\d* paused=True",charge)
    for effect in ("light", "light (1)"):
        assert re.search(rf"FX {re.escape(effect)} active=True playing=True particles=[1-9]",charge), effect
else:
    raise AssertionError(variant)
assert "Input Throw control=" in flight
assert flight.count("launched Sword ")==1
assert flight.count("launched Sword empowered=True")==1
assert flight.count("matched=True")==1
assert flight.count("Catch Sword frames=")==1
assert f"Physical result variant={variant} held=Sword ready={variant==0}" in flight
print("PASS",["Lethal","Silent","Patient"][variant],"earned, held, threw, recalled, verified hand and charge")
