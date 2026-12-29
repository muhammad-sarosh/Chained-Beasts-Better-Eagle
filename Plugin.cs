using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BetterEagle;

[BepInPlugin("chainedbeasts.bettereagle", "Better Eagle", "0.1.0")]
[HarmonyPatch]
public sealed class Plugin : BasePlugin
{
    internal static bool Replace;
    internal static GameServerLobby Lobby;
    internal static readonly bool[] Chosen = new bool[4];
    internal static BepInEx.Logging.ManualLogSource Logger;

    public override void Load()
    {
        Logger = Log;
        Replace = Config.Bind("Roster", "ReplaceExistingEagle", false,
            "Enable recall on every Eagle and hide the separate lobby choice. Restart after changing.").Value;
        new Harmony("chainedbeasts.bettereagle").PatchAll(typeof(Plugin).Assembly);

        Log.LogInfo("Recall ready. Replace existing Eagle = " + Replace);
    }

    [HarmonyPatch(typeof(GameServerLobby), "OnNetworkSpawn"), HarmonyPostfix]
    static void Open(GameServerLobby __instance)
    {
        Lobby = __instance;
        if (!Replace && __instance.IsServer)
        {
            if (!Il2CppInterop.Runtime.Injection.ClassInjector.IsTypeRegisteredInIl2Cpp<Roster>())
                Il2CppInterop.Runtime.Injection.ClassInjector.RegisterTypeInIl2Cpp<Roster>();
            if (!__instance.gameObject.GetComponent<Roster>())
                __instance.gameObject.AddComponent<Roster>();
        }
        Array.Clear(Chosen, 0, Chosen.Length);
        Recall.Clear();
    }

    [HarmonyPatch(typeof(GameServerLobby), "OnNetworkDespawn"), HarmonyPrefix]
    static void Close() => Lobby = null;
}

public sealed class Roster : MonoBehaviour
{
    public Roster(IntPtr ptr) : base(ptr) {}
    void Update()
    {
        var lobby = Plugin.Lobby;
        var kb = Keyboard.current;
        if (!lobby || !lobby.IsServer || kb == null) return;
        for (int i = 0; i < 4; i++)
            if (kb[(Key)((int)Key.F5 + i)].wasPressedThisFrame)
                Plugin.Chosen[i] = !Plugin.Chosen[i];
    }

    void OnGUI()
    {
        var lobby = Plugin.Lobby;
        if (!lobby || !lobby.IsServer) return;
        float x = (Screen.width - 600) / 2f;
        GUI.Box(new Rect(x, 4, 600, 62), "Select an Eagle variant, then choose your beast");
        for (int i = 0; i < 4; i++)
        {
            string label = $"P{i+1}  F{i+5}   " + (Plugin.Chosen[i] ? "Better Eagle" : "Eagle");
            if (GUI.Button(new Rect(x + 4 + 149*i, 30, 145, 30), label))
                Plugin.Chosen[i] = !Plugin.Chosen[i];
        }
    }
}

[HarmonyPatch]
static class Recall
{
    sealed class Shot
    {
        public Player Owner;
        public Projectile Missile;
        public int Generation;
        public PickupType Type;
        public int Model;
        public ulong Origin;
        public float Deadline;
        public float Due = -1;
        public Pickup Item;
        public NetworkAgent Target;
        public NetworkAgent.EmbeddedWeapon Embed;

        public bool Matches(PickupData d) => d != null && d.pickupType == Type &&
            d.modelIndex == Model && d.originNetworkObjectID == Origin;
    }

    static readonly List<Shot> shots = new();
    static Shot active;
    static int impactDepth;
    internal static void Clear() { shots.Clear(); active = null; }

    static Shot Find(Projectile p)
    {
        for (int i = shots.Count - 1; i >= 0; i--)
        {
            var s = shots[i];
            if (s.Missile.Pointer == p.Pointer && s.Generation == p.LaunchGeneration) return s;
        }
        return null;
    }

    // Reuse the native throw flag. Ordinary throws, reflections and trap hits are excluded.
    [HarmonyPatch(typeof(Projectile), "DealDamage"), HarmonyPrefix]
    static void BeforeDamage(Projectile __instance, bool __3)
    {
        var p = __instance;
        if (__3 || !p.IsServer || !p.powerThrow || p.isReflection || p.firedByTrap ||
            !p.throwerAgent || Find(p) != null) return;
        var owner = p.throwerAgent.TryCast<Player>();
        if (!owner || owner.PlayerData == null || owner.PlayerData.BeastType != BeastType.Eagle) return;
        int slot = owner.PlayerIndex;
        if (!Plugin.Replace && ((uint)slot >= 4 || !Plugin.Chosen[slot])) return;
        var shot = new Shot { Owner = owner, Missile = p, Generation = p.LaunchGeneration,
            Type = p.pickupType, Model = p.modelIndex, Origin = p.originNetworkObjectID,
            Deadline = Time.time + 15 };
        shots.Add(shot);
        if (impactDepth > 0) active = shot;
    }

    [HarmonyPatch(typeof(Projectile), "DealDamage"), HarmonyPostfix]
    static void Hit(Projectile __instance, DamageEventData __result, bool __3)
    {
        var s = Find(__instance);
        if (s == null || s.Due >= 0 || __3 || __result == null || !__result.HitLanded ||
            __result.damageAmount <= 0 || !__result.hitObject || !__result.hitObject.TryCast<NetworkAgent>()) return;
        s.Due = Time.time + 1f;
        Plugin.Logger.LogInfo($"Empowered hit P{s.Owner.PlayerIndex+1}: {s.Type}");
    }

    // Limit pickup matching to the projectile's own impact or the exact embed's ejection.
    [HarmonyPatch]
    static class Impact
    {
        [HarmonyTargetMethods]
        static IEnumerable<System.Reflection.MethodBase> Targets()
        {
            foreach (string name in new[]{"HandleTriggerWithAgent","LandedOnGround","OnWorldContact","OnTriggerEnter","OnCollisionEnter"})
                yield return AccessTools.Method(typeof(Projectile), name);
        }
        static void Prefix(Projectile __instance, out Shot __state)
        {
            __state = active;
            impactDepth++;
            active = Find(__instance);
        }
        static void Postfix(Shot __state) { impactDepth--; active = __state; }
    }

    [HarmonyPatch(typeof(NetworkAgent), "EmbedProjectile"), HarmonyPrefix]
    static void Count(NetworkAgent __instance, out int __state) =>
        __state = __instance.embeddedWeapons?.Count ?? 0;

    [HarmonyPatch(typeof(NetworkAgent), "EmbedProjectile"), HarmonyPostfix]
    static void Embedded(NetworkAgent __instance, Projectile __0, int __state)
    {
        var s = Find(__0);
        if (s == null) return;
        var list = __instance.embeddedWeapons;
        if (list == null || list.Count != __state + 1) return;
        var e = list[__state];
        if (e.pickupType != s.Type || e.originNetworkObjectID != s.Origin || e.pickupModelIndex != s.Model) return;
        s.Target = __instance;
        s.Embed = e;
    }

    [HarmonyPatch(typeof(NetworkAgent), "EjectEmbeddedWeaponRPC"), HarmonyPrefix]
    static void Eject(NetworkAgent __instance, int __0, out Shot __state)
    {
        __state = active;
        active = shots.Find(s => s.Target == __instance && s.Embed != null && s.Embed.embedID == __0);
    }

    [HarmonyPatch(typeof(NetworkAgent), "EjectEmbeddedWeaponRPC"), HarmonyPostfix]
    static void Ejected(Shot __state) => active = __state;

    [HarmonyPatch(typeof(PickupManager), "SpawnPickup"), HarmonyPostfix]
    static void Spawned(Pickup __result)
    {
        if (active != null && !active.Item && __result && active.Matches(__result.pickupData))
            active.Item = __result;
    }

    [HarmonyPatch(typeof(Player), "Update"), HarmonyPostfix]
    static void Tick(Player __instance)
    {
        if (shots.Count == 0 || !__instance.IsServer) return;
        for (int i = shots.Count - 1; i >= 0; i--)
        {
            var s = shots[i];
            if (!s.Owner || !s.Owner.IsSpawned || s.Owner.IsDead || Time.time > s.Deadline)
            {
                shots.RemoveAt(i);
                continue;
            }
            if (s.Owner != __instance || s.Due < 0 || Time.time < s.Due) continue;
            if (s.Owner.CurrentWeapon && !s.Owner.CurrentWeapon.TryCast<WeaponPunch>())
            {
                shots.RemoveAt(i);
                continue;
            }
            if (!s.Item && s.Target && s.Embed != null && !s.Embed.isShattered && s.Embed.willBecomePickup &&
                s.Target.embeddedWeapons.Contains(s.Embed))
            {
                var previous = active;
                active = s;
                try { s.Target.PopEmbeddedWeapon(s.Embed); }
                finally { active = previous; s.Embed = null; }
            }
            if (!s.Item) continue;
            shots.RemoveAt(i);
            if (!s.Item.IsSpawned || s.Item.HasHolder || s.Item.unpickupable || !s.Matches(s.Item.pickupData)) continue;
            s.Item.transform.position = s.Owner.transform.position;
            s.Item.RequestPickup(s.Owner);
            Plugin.Logger.LogInfo($"Requested recall of {s.Type} for P{s.Owner.PlayerIndex+1}");
        }
    }
}

