using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BetterEagle;

[BepInPlugin("chainedbeasts.bettereagle", "Better Eagle", "0.1.4")]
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
        public readonly HashSet<(ulong, IntPtr)> Existing = new();
        public readonly HashSet<int> OldEmbeds = new();
        public Vector3 Contact, LastPosition;
        public bool RestoreEmbed, Reserved;
        public PickupData Data;
        public readonly HashSet<IntPtr> Seen = new();
        public bool CheckedHand;
        public bool Requested;
        public float CheckAt;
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
    static void BeforeDamage(Projectile __instance, NetworkHealthObject __0, bool __3)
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
        shot.LastPosition = shot.Contact = p.transform.position;
        shot.Target = __0 ? __0.TryCast<NetworkAgent>() : null;
        if (shot.Target && shot.Target.embeddedWeapons != null)
        {
            var embeds = shot.Target.embeddedWeapons;
            for (int i = 0; i < embeds.Count; i++) shot.OldEmbeds.Add(embeds[i].embedID);
        }
        if (PickupManager.InstanceExists)
        {
            var items = PickupManager.Instance.activePickups;
            for (int i = 0; i < items.Count; i++)
                if (items[i]) shot.Existing.Add((items[i].NetworkObjectId, items[i].Pointer));
        }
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
        s.Deadline = s.Due + 5;
        s.Target = __result.hitObject.TryCast<NetworkAgent>();
        // Keep a qualifying weapon recoverable on all qualifying impacts. Restore
        // the pooled projectile before the next throw.
        if (impactDepth > 0 && __instance.convertToPickupOnImpact &&
            !__instance.neverAPickup)
        {
            s.Data = __instance.ToPickup();
            s.Reserved = s.Data != null && s.Data.pickupType == s.Type;
            if (s.Reserved) __instance.convertToPickupOnImpact = false;
            s.RestoreEmbed = __instance.canEmbed;
            __instance.canEmbed = false;
        }
        Plugin.Logger.LogInfo($"Impact reserved={s.Reserved} kill={__result.killingBlow} suppressedEmbed={s.RestoreEmbed} model={s.Model} origin={s.Origin} durability={__instance.durability} pickup={__instance.convertToPickupOnImpact} embed={__instance.canEmbed}");
        Plugin.Logger.LogInfo($"Empowered hit P{s.Owner.PlayerIndex+1}: {s.Type}");
    }

    // Limit pickup matching to the projectile's own impact or the exact embed's ejection.
    [HarmonyPatch]
    static class Impact
    {
        [HarmonyTargetMethods]
        static IEnumerable<System.Reflection.MethodBase> Targets()
        {
            foreach (string name in new[]{"HandleTriggerWithAgent","LandedOnGround"})
                yield return AccessTools.Method(typeof(Projectile), name);
        }
        static void Prefix(Projectile __instance, out Shot __state)
        {
            __state = active;
            impactDepth++;
            active = Find(__instance);
        }
        static void Postfix(Projectile __instance, Shot __state)
        {
            impactDepth--;
            active = __state;
            if (!__instance || shots.Count == 0) return;
            var s = Find(__instance);
            if (s == null) return;
            s.LastPosition = __instance.transform.position;
            if (s.Reserved) __instance.convertToPickupOnImpact = true;
            if (s.RestoreEmbed)
            {
                __instance.canEmbed = true;
                s.RestoreEmbed = false;
            }
        }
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

    // Spawns can be deferred past the impact callback. Never take a pre-existing
    // pickup, or choose arbitrarily between two otherwise identical drops.
    static void Locate(Shot s)
    {
        if (s.Missile && s.Missile.LaunchGeneration == s.Generation && !s.Missile.returnedToPool)
            s.LastPosition = s.Missile.transform.position;
        if (s.Embed != null && (!s.Target || !s.Target.embeddedWeapons.Contains(s.Embed))) s.Embed = null;
        if (s.Item || s.Embed != null) return;
        if (s.Target && s.Target.embeddedWeapons != null)
        {
            var list = s.Target.embeddedWeapons;
            for (int j = 0; j < list.Count; j++)
            {
                var e = list[j];
                if (s.OldEmbeds.Contains(e.embedID) || e.pickupType != s.Type ||
                    e.pickupModelIndex != s.Model || e.originNetworkObjectID != s.Origin) continue;
                s.Embed = e;
                Plugin.Logger.LogInfo($"Located embedded {s.Type} id={e.embedID}");
                return;
            }
        }
        if (!PickupManager.InstanceExists) return;
        var items = PickupManager.Instance.activePickups;
        Pickup found = null;
        for (int j = 0; j < items.Count; j++)
        {
            var item = items[j];
            if (!item || !item.IsSpawned || s.Existing.Contains((item.NetworkObjectId, item.Pointer)) ||
                item.pickupData == null || item.pickupData.pickupType != s.Type) continue;
            if (s.Seen.Add(item.Pointer))
                Plugin.Logger.LogInfo($"New {s.Type} id={item.NetworkObjectId} holder={item.HasHolder} model={item.pickupData.modelIndex} origin={item.pickupData.originNetworkObjectID} distance={Vector3.Distance(item.transform.position, s.LastPosition):F1}");
            if (!s.Matches(item.pickupData) || item.HasHolder) continue;
            var pos = item.transform.position;
            bool close = Vector3.Distance(pos, s.LastPosition) < 4f || Vector3.Distance(pos, s.Contact) < 4f ||
                (s.Target && Vector3.Distance(pos, s.Target.transform.position) < 3f) ||
                (s.Missile && s.Missile.LaunchGeneration == s.Generation &&
                 Vector3.Distance(pos, s.Missile.transform.position) < 2f);
            if (!close || shots.Exists(other => other != s && other.Item == item)) continue;
            if (found) return;
            found = item;
        }
        if (found)
        {
            s.Item = found;
            Plugin.Logger.LogInfo($"Located deferred {s.Type} id={found.NetworkObjectId}");
        }
    }

    static bool Empty(Player p)
    {
        var w = p.CurrentWeapon;
        return !w || w == p.defaultMainHand || w.WeaponClass == WeaponClass.Unarmed ||
            w.pickupData?.pickupType == PickupType.MainHandDefault || w.TryCast<WeaponPunch>();
    }

    static bool Finished(Shot s)
    {
        var p = s.Owner;
        if (s.Requested)
        {
            if (Time.time < s.CheckAt) return false;
            Plugin.Logger.LogInfo($"Recall check {s.Type}: held={p.CurrentWeapon?.pickupData?.pickupType}, empty={Empty(p)}");
            return true;
        }
        if (Time.time > s.Deadline)
        {
            if (s.Due >= 0) Plugin.Logger.LogWarning($"Recall timeout {s.Type}: pickup={(bool)s.Item}, embed={s.Embed != null}");
            return true;
        }
        if (s.Due < 0) return false;
        if (!s.Reserved) Locate(s);
        if (Time.time < s.Due) return false;
        if (!s.CheckedHand)
        {
            s.CheckedHand = true;
            Plugin.Logger.LogInfo($"Recall due {s.Type}: hand={p.CurrentWeapon?.WeaponClass} empty={Empty(p)} pickup={(bool)s.Item} embed={s.Embed != null}");
        }
        if (s.Reserved && !s.Item && s.Embed == null)
        {
            var d = s.Data;
            s.Requested = true;
            s.CheckAt = Time.time + 0.5f;
            if (!Empty(p))
            {
                PickupManager.Instance.SpawnPickup(p.transform.position, Quaternion.identity, s.Type,
                    d.durability, d.specialDurability, default, d.modelIndex, Vector3.zero, Vector3.zero,
                    d.originNetworkObjectID, d.onFire, d.hallucinationIndex);
                return true;
            }
            p.ReceivePickupRpc(s.Type, d.durability, d.specialDurability, d.modelIndex,
                p.transform.position, d.originNetworkObjectID, d.hallucinationIndex, d.onFire);
            Plugin.Logger.LogInfo($"Returned reserved {s.Type}");
            return false;
        }
        if (!Empty(p)) return true;
        if (!s.Item && s.Target && s.Embed != null && !s.Embed.isShattered &&
            s.Target.embeddedWeapons.Contains(s.Embed))
        {
            if (!s.Embed.willBecomePickup) return false;
            s.OldEmbeds.Add(s.Embed.embedID);
            var previous = active;
            active = s;
            try { s.Target.PopEmbeddedWeapon(s.Embed); }
            finally { active = previous; s.Embed = null; }
            if (!s.Reserved) Locate(s);
        }
        if (!s.Item) return false;
        if (!s.Item.IsSpawned || s.Item.HasHolder || !s.Matches(s.Item.pickupData)) return true;
        if (s.Item.unpickupable) return false;
        s.Item.transform.position = p.transform.position;
        s.Requested = true;
        s.CheckAt = Time.time + 0.5f;
        s.Item.RequestPickup(p);
        Plugin.Logger.LogInfo($"Requested recall of {s.Type} for P{p.PlayerIndex+1}");
        return false;
    }

    [HarmonyPatch(typeof(Player), "Update"), HarmonyPostfix]
    static void Tick(Player __instance)
    {
        if (shots.Count == 0 || !__instance.IsServer) return;
        for (int i = shots.Count - 1; i >= 0; i--)
        {
            var s = shots[i];
            try
            {
                if (!s.Owner || !s.Owner.IsSpawned || s.Owner.IsDead ||
                    (s.Owner == __instance && Finished(s))) shots.RemoveAt(i);
            }
            catch (Exception ex)
            {
                shots.Remove(s);
                Plugin.Logger.LogError(ex);
            }
        }
    }
}
