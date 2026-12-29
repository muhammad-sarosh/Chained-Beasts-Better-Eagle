using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BetterEagle;

[BepInPlugin("chainedbeasts.bettereagle", "Better Eagle", "0.1.5")]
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
    sealed class Flight
    {
        public Player Owner;
        public PickupData Data;
        public GameObject Visual;
        public Vector3 Start;
        public Quaternion Rotation;
        public float Due, Duration;
        public int Frames;
    }

    static readonly List<Flight> flights = new();
    static readonly Dictionary<IntPtr, bool> suppressed = new();

    internal static void Clear()
    {
        foreach (var f in flights) if (f.Visual) UnityEngine.Object.Destroy(f.Visual);
        flights.Clear();
        suppressed.Clear();
    }

    // Copy only the mesh and material references. The returning model never
    // has a collider, rigidbody, projectile script or network identity.
    static GameObject Model(Projectile p)
    {
        var root = new GameObject("Better Eagle return");
        try
        {
            root.transform.position = p.transform.position;
            int count = 0;
            foreach (var source in p.GetComponentsInChildren<MeshRenderer>(true))
            {
                var filter = source.GetComponent<MeshFilter>();
                if (!source.enabled || !source.gameObject.activeInHierarchy || !filter || !filter.sharedMesh) continue;
                var piece = new GameObject("Weapon mesh");
                piece.transform.SetParent(root.transform,false);
                piece.transform.position = source.transform.position;
                piece.transform.rotation = source.transform.rotation;
                piece.transform.localScale = source.transform.lossyScale;
                piece.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                piece.AddComponent<MeshRenderer>().sharedMaterials = source.sharedMaterials;
                count++;
            }
            if (count>0) return root;
            Plugin.Logger.LogWarning($"No active mesh for {p.pickupType}");
        }
        catch(Exception ex){ Plugin.Logger.LogError(ex); }
        UnityEngine.Object.Destroy(root);
        return null;
    }

    // A killing blow may leave the projectile in flight for another frame.
    // Keep pickup conversion disabled until the game finishes with it.
    [HarmonyPatch(typeof(Projectile),"Launch"), HarmonyPrefix]
    static void Restore(Projectile __instance)
    {
        if (suppressed.Remove(__instance.Pointer, out bool canEmbed))
        {
            __instance.canEmbed = canEmbed;
            __instance.neverAPickup = false;
            __instance.convertToPickupOnImpact = true;
        }
    }

    static readonly HashSet<IntPtr> pending = new();

    static bool Eligible(Projectile p)
    {
        if (!p.IsServer || !p.powerThrow || p.isReflection || p.firedByTrap ||
            !p.throwerAgent || !p.convertToPickupOnImpact || p.neverAPickup) return false;
        var owner = p.throwerAgent.TryCast<Player>();
        if (!owner || owner.PlayerData == null || owner.PlayerData.BeastType != BeastType.Eagle) return false;
        int slot=owner.PlayerIndex;
        return Plugin.Replace || ((uint)slot<4 && Plugin.Chosen[slot]);
    }

    // The game decides whether to embed/drop a weapon before DealDamage returns.
    [HarmonyPatch(typeof(Projectile),"HandleTriggerWithAgent"), HarmonyPrefix]
    static void Contact(Projectile __instance, out bool __state)
    {
        var p=__instance;
        __state=Eligible(p) && pending.Add(p.Pointer);
        if (!__state) return;
        suppressed[p.Pointer]=p.canEmbed;
        p.canEmbed=false;
        p.neverAPickup=true;
        p.convertToPickupOnImpact=false;
    }

    [HarmonyPatch(typeof(Projectile),"HandleTriggerWithAgent"), HarmonyPostfix]
    static void EndContact(Projectile __instance, bool __state)
    {
        if (__state && pending.Remove(__instance.Pointer)) Restore(__instance);
    }

    [HarmonyPatch(typeof(Projectile),"DealDamage"), HarmonyPostfix]
    static void Hit(Projectile __instance, DamageEventData __result, bool __3)
    {
        var p = __instance;
        if (__3 || !pending.Contains(p.Pointer) ||
            __result == null || !__result.HitLanded || __result.damageAmount<=0 ||
            !__result.hitObject || !__result.hitObject.TryCast<NetworkAgent>()) return;
        var owner=p.throwerAgent.TryCast<Player>();
        var data=p.ToPickup();
        if (data==null || data.pickupType!=p.pickupType) return;
        var visual=Model(p);
        if (!visual) return;
        var f=new Flight {Owner=owner, Data=data, Visual=visual, Start=p.transform.position,
            Rotation=visual.transform.rotation, Due=Time.time+0.65f};
        pending.Remove(p.Pointer);
        flights.Add(f);
        Plugin.Logger.LogInfo($"Recall {data.pickupType} kill={__result.killingBlow} durability={data.durability} meshes={visual.transform.childCount}");
    }

    static bool Empty(Player p)
    {
        var w=p.CurrentWeapon;
        return !w || w==p.defaultMainHand || w.WeaponClass==WeaponClass.Unarmed ||
            w.pickupData?.pickupType==PickupType.MainHandDefault || w.TryCast<WeaponPunch>();
    }

    static bool Advance(Flight f)
    {
        var p=f.Owner;
        var d=f.Data;
        if (!p || !p.IsSpawned || !f.Visual) return true;
        if (!p.IsDead)
        {
            if (Time.time<f.Due) return false;
            Vector3 end=p.MainHandTransform ? p.MainHandTransform.position : p.transform.position+Vector3.up;
            if (f.Duration<=0) f.Duration=Mathf.Clamp(Vector3.Distance(f.Start,end)/23f,0.22f,0.55f);
            float t=Mathf.Clamp01((Time.time-f.Due)/f.Duration);
            float u=t*(0.5f+0.5f*t);
            var arc=Vector3.up*(2.4f*u*(1f-u));
            var tr=f.Visual.transform;
            tr.position=f.Start+(end-f.Start)*u+arc;
            tr.rotation=Quaternion.AngleAxis(360f*u,Vector3.up)*f.Rotation;
            f.Frames++;
            if (t<1f) return false;
            Plugin.Logger.LogInfo($"Catch {d.pickupType} frames={f.Frames} distance={Vector3.Distance(f.Start,end):F1} seconds={f.Duration:F2}");
            if (Empty(p))
            {
                p.ReceivePickupRpc(d.pickupType,d.durability,d.specialDurability,d.modelIndex,end,
                    d.originNetworkObjectID,d.hallucinationIndex,d.onFire);
                return true;
            }
        }
        if (PickupManager.InstanceExists)
            PickupManager.Instance.SpawnPickup(f.Visual.transform.position,Quaternion.identity,d.pickupType,
                d.durability,d.specialDurability,default,d.modelIndex,Vector3.zero,Vector3.zero,
                d.originNetworkObjectID,d.onFire,d.hallucinationIndex);
        return true;
    }

    [HarmonyPatch(typeof(Player),"Update"), HarmonyPostfix]
    static void Tick(Player __instance)
    {
        if (flights.Count==0 || !__instance.IsServer) return;
        for(int i=flights.Count-1;i>=0;i--)
        {
            var f=flights[i];
            if (f.Owner && f.Owner.IsSpawned && f.Owner!=__instance) continue;
            try { if (!Advance(f)) continue; }
            catch(Exception ex){ Plugin.Logger.LogError(ex); }
            if (f.Visual) UnityEngine.Object.Destroy(f.Visual);
            flights.RemoveAt(i);
        }
    }
}
