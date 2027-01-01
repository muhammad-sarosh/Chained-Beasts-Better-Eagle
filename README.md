# Better Eagle 1.0.1

Empowered weapons fly back to your hand on hit. Choose Better Eagle next to Eagle in **Change Beast**. Both share XP and variant unlocks.

## Installation

For Chained Beasts 1.2.0 (Steam build 27542405), Windows x64. Choose one package.

- **BetterEagle-1.0.1.zip** - Import directly into Beast Manager. Import this version manually if you used a preview. Beast Manager can check future public releases for updates.
- **BetterEagle-1.0.1-Standalone.zip** - Requires BepInEx 6 IL2CPP. Extract beside ChainedBeasts.exe with the game closed.

For multiplayer, everyone needs the same mod version. Each player can choose their own roster setting. Mixed settings were tested locally. Multiplayer tests use two game processes on the same PC. Steam internet play still needs verification.

### Multiplayer regression checks

- Join after the host selects Better Eagle. Check the name on both screens, then switch between Eagle and Better Eagle and confirm the other player sees the final choice.
- Try a regular Eagle host with a Better Lethal Eagle guest, then two Better Eagles. Wait at least seven seconds after earning a charge. Both players should still see the eye.
- Throw at a surviving enemy, then repeat with a killing blow. Watch for one returning weapon on both screens. Check that the same weapon and durability arrive, with a new charge only on the kill.
- Compare guest navigation in character selection, pause and upgrade menus. Record whether the delay affects highlighting, confirmation or both.

[Loadout Presets 1.4.0](https://github.com/muhammad-sarosh/Chained-Beasts-Presets/releases/tag/v1.4.0) adds support for saving the Better Eagle choice. Presets is optional.

## Choosing an Eagle

Open Change Beast. Better Eagle appears immediately to the right of Eagle and shares its XP, level and unlocks. Both use the original portraits. Look for Better at the start of the variant name.

The only setting is ReplaceExistingEagle in BepInEx/config/chainedbeasts.bettereagle.cfg. It defaults to false. Set it to true and restart the game to use Better Eagle in the original Eagle slot. Upgrading removes old tuning keys and uses the tested combat defaults.

Empowered weapons fly back on hit. If you pick up another weapon first, the returning weapon drops at your feet. The blue throw trail follows the returning weapon until it reaches you. A catch plays the pickup sound once. A diverted weapon lands without that cue. Normal throws and props do not return. Empowered flail spins slow to normal speed over the last half-second of a three-second window starting with the first spin per charge. The throw stays empowered. Shooting a bow or throwing a grappled enemy preserves your charge.

- Better Lethal Eagle earns charges from kills and repeated melee hits on bosses and minibosses. The meter preserves progress when changing weapons or targets. A victim entering execution grants credit once.
- Better Silent Eagle earns charges from melee backstabs.
- Better Patient Eagle earns charges from blocks. Shieldless blocks still cost health and extra stamina.

## Local testing

Test.ps1 -RosterTest exercises the picker in the hidden isolated copy. Test.ps1 -Lobby opens the isolated lobby for manual selection. The test harness is excluded from the ZIP.

Build.ps1 compiles the plugin and validates the package through the sibling Beast Manager engine. Test.ps1 targets the isolated Smoke copy on monitor 2. It restarts that copy and loads Patient Eagle with sword and shield, then pauses. Quick.dll requires quick-test.flag, blocks the Steam WriteFile method during testing and is excluded from the package. Unity may still access normal local data.

Test.ps1 -Batch -Variant 0 runs Lethal. Use 1 for Silent or 2 for Patient. The Patient test compares shielded and shieldless frontal attacks with a rear hit as a negative control, waits seven seconds each time, and clears the second native charge after 3.5 seconds to check recovery. Other trials supply charges directly. Outgoing contacts use controlled impacts against live enemies. Trials 8 and 9 equip a one-durability shield, force the block check and request shield shatter through the game damage system. Trial 10 checks an ordinary thrown kill. Trial 11 uses a controlled miniboss classification and a barrel or wheel throw. Verify.py checks shield loss and the returned weapon independently. It changes the hold time in memory on the second throw. After Batch complete, run python -B Verify.py. Run Test.ps1 again for normal manual testing.

Automated tests run hidden. Test.ps1 -Loop -Variant 0, 1 or 2 positions live enemies for melee kills, backstabs or a shieldless guard, then waits seven seconds before throwing for Lethal and Patient. Silent throws after a short delay. Each starts on a different variant and switches in the arena. The loop uses a virtual gamepad for throw input and leaves projectile collisions to the game. Patient holds the bound block button and faces nearby enemies until a live attack grants a charge. The batch uses the same block input with controlled damage. Both check the weapon and durability after pickup. Check the most recent loop with python -B CheckLoop.py. The manual launcher uses monitor 2 and reveals the game once the arena pauses.

Test.ps1 -Barca starts at the first boss with debug day snapshots disabled. While Barca is mounted, melee hits on his rhino earn progress and empowered weapons can return from it. Once he dismounts, only Barca counts for that fight. Test.ps1 -MountCheck tests both phases and an axe return with controlled impacts. Check with python -B CheckSpecial.py.

Test.ps1 -Barca -Mace starts the boss test with a mace for checking the fall and return. Test.ps1 -Crossbow starts a paused Lethal Eagle run with an empowered crossbow throw ready. In the isolated manual arena, press F1 for Lethal, F2 for Silent or F3 for Patient. The top bar shows the selected variant. Changing variants clears stored charges and boss progress while keeping equipment. Returning to the lobby and readying an Eagle starts another test run. These shortcuts and the extra pickup and embed logs belong to Quick.dll only.

Test.ps1 -Credit tests a credited burn and a controlled recall hit on live enemies. Test.ps1 -Probe compares the native and modified flail charge, reads Eagle unlocks for both lobby choices and exercises repeat execution credit with simulated damage events. Test.ps1 -Execution runs a live execution after a controlled thrown hit and clears the first charge to simulate spending it. Check either run with python -B CheckSpecial.py. Hidden tests exit after completion. Use only one isolated session at a time and keep Steam running.
Test.ps1 -Swap simulates separate client and host roster settings in a single process and checks pickups during the impact delay and return flight, including another weapon of the same type. Run python -B CheckSpecial.py to verify hand and ground durability, count and distance.

Test.ps1 -Damage runs a hidden Lethal Eagle weapon survey. In Smoke/BepInEx/LogOutput.log, Sample records equipped weapons and base damage. Even trials request a basic attack where supported and a normal throw. Odd trials request an empowered throw. Shot records the projectile's actual power state. Measured records damage events on live targets. Check for blocks, backstabs and extra contacts before comparing results. Missing events are unmeasured, not zero damage.

Test.ps1 -Archery checks shooting with and without a charge, then physically throwing each ranged weapon. Test.ps1 -Cadence times repeated virtual gamepad attacks with stamina restored. Test.ps1 -Special checks both boss tiers on controlled live targets, a crossbow bolt kill and loaded and empty crossbow recall. Use the stock per-weapon values with hit counting enabled for this test. Both runs end with grapple throws. Test.ps1 -Bodies runs just the grapple cases in a fresh arena if too few enemies remain. Run python -B CheckSpecial.py afterward. The tests require enough surviving enemies to complete all cases.
