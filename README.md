# Better Eagle 0.2.6

Import BetterEagle-0.2.6.zip in Beast Manager for Chained Beasts build 27542405. The host runs the mod. Online play is unverified.

## Controls

Select an Eagle variant in Change Beast. The host uses F5 through F8 to choose Better Eagle for players 1 through 4. The lobby selection is an overlay. The save still records the stock Eagle variant. Set ReplaceExistingEagle in the Beast Manager config to enable every Eagle after a restart.

Press F9 in the lobby or arena to open tuning. Pause first to adjust values without attacking. A slider or toggle changes the live setting immediately. An effect already in progress keeps its assigned duration. Save writes BepInEx/config/chainedbeasts.bettereagle.cfg. Revert all restores the last saved values. Reset this tab loads defaults into the preview.

- Flight adjusts hold time, speed, minimum and maximum travel times, arc and spin.
- Impact adjusts extraction, return contacts, obstacles and the optional outgoing bonus. Set damage to zero to disable it. Direct hits on teammates during return are excluded. Explosions still follow game rules.
- Charge controls persistence, timed duration and the ready indicator. Only one charge is stored. The overhead indicator shows when the next throw is empowered. An empowered hit that damages or breaks an enemy shield qualifies for recall even when the target loses no health. Launching spends the charge even on a miss. Patient needs another qualifying block before the next empowered throw. Guards while already charged do not spend extra stamina.
- Lethal earns a charge on direct normal weapon throw kills and refunds empowered weapon kills. Each rule has its own switch. Only empowered weapons return. Props such as wheels, barrels and urns follow game physics and never spawn a return model. Against one miniboss, 30 melee damage earns a charge. Major bosses require 100. Hit counting uses 3 and 5 hits respectively. Switching boss targets resets progress.
- Silent marks a surviving enemy on a melee backstab. The next damaging melee hit or direct throw consumes the bonus (8% by default). Existing saved bonuses are preserved on upgrade. Throws do not apply a mark. The gold label identifies the owner on the host screen.
- Patient can earn a charge by holding block against frontal enemy attacks without a shield. Health damage still applies. The default additional cost is 35% of maximum stamina. Perfect timing is optional. By default, blockable frontal attacks with no identified attacker also qualify. Disable Allow unidentified attacks under Patient to require a known enemy. Known friendly hits are excluded.

## Local testing

Build.ps1 compiles the plugin and validates the package through the sibling Beast Manager engine. Test.ps1 targets the isolated Smoke copy on monitor 2. It restarts that copy and loads Patient Eagle with sword and shield, then pauses. Quick.dll requires quick-test.flag, blocks the Steam WriteFile method during testing and is excluded from the package. Unity may still access normal local data.

Test.ps1 -Batch -Variant 0 runs Lethal. Use 1 for Silent or 2 for Patient. The Patient test compares shielded and shieldless frontal attacks with a rear hit as a negative control, waits seven seconds each time, and clears the second native charge after 3.5 seconds to check recovery. Other trials supply charges directly. Outgoing contacts use controlled impacts against live enemies. Trials 8 and 9 equip a one-durability shield, force the block check and request shield shatter through the game damage system. Trial 10 checks an ordinary thrown kill. Trial 11 uses a controlled miniboss classification and a wheel throw. Verify.py checks shield loss and the returned weapon independently. It changes the hold time in memory on the second throw. After Batch complete, run python -B Verify.py. Run Test.ps1 again for normal manual testing.

Automated tests run hidden. Test.ps1 -Loop -Variant 0, 1 or 2 positions live enemies for melee kills, backstabs or a shieldless guard, then waits seven seconds before throwing for Lethal and Patient. Silent throws while the mark is active. Each starts on a different variant and switches in the arena. The loop uses a virtual gamepad for throw input and leaves projectile collisions to the game. Patient holds the bound block button and faces nearby enemies until a live attack grants a charge. The batch uses the same block input with controlled damage. Both check the weapon and durability after pickup. Check the most recent loop with python -B CheckLoop.py. The manual launcher uses monitor 2 and reveals the game once the arena pauses.

In the isolated manual arena, press F1 for Lethal, F2 for Silent or F3 for Patient. The top bar shows the selected variant. Changing variants clears stored charges, mark and boss progress while keeping equipment. Returning to the lobby and readying an Eagle starts another test run. These shortcuts and the extra pickup and embed logs belong to Quick.dll only.
