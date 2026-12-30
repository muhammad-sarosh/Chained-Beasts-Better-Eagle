using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BetterEagle;

[BepInPlugin("chainedbeasts.bettereagle", "Better Eagle", "0.2.16")]
[HarmonyPatch]
public sealed class Plugin : BasePlugin
{
    static GameObject Panel;
    internal static bool Replace;
    internal static GameServerLobby Lobby;
    internal static readonly bool[] Chosen = new bool[4];
    internal static BepInEx.Logging.ManualLogSource Logger;

    public override void Load()
    {
        Logger = Log;
        Tune.Bind(Config);
        Replace = Config.Bind("Roster", "ReplaceExistingEagle", false,
            "Enable recall on every Eagle and hide the separate lobby choice. Restart after changing.").Value;
        new Harmony("chainedbeasts.bettereagle").PatchAll(typeof(Plugin).Assembly);

        Log.LogInfo("Recall ready. Replace existing Eagle = " + Replace);
    }

    [HarmonyPatch(typeof(GameServerLobby), "OnNetworkSpawn"), HarmonyPostfix]
    static void Open(GameServerLobby __instance)
    {
        Lobby = __instance;
        if (__instance.IsServer && !Panel)
        {
            if (!Il2CppInterop.Runtime.Injection.ClassInjector.IsTypeRegisteredInIl2Cpp<Roster>())
                Il2CppInterop.Runtime.Injection.ClassInjector.RegisterTypeInIl2Cpp<Roster>();
            Panel=new GameObject("Better Eagle controls");
            UnityEngine.Object.DontDestroyOnLoad(Panel);
            Panel.AddComponent<Roster>();
        }
        Array.Clear(Chosen, 0, Chosen.Length);
        Recall.Clear();
        Skills.Clear();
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
        Tune.Update();
        var kb = Keyboard.current;
        if (!lobby || !lobby.IsServer || kb == null) return;
        for (int i = 0; i < 4; i++)
            if (kb[(Key)((int)Key.F5 + i)].wasPressedThisFrame)
                Plugin.Chosen[i] = !Plugin.Chosen[i];
    }

    void LateUpdate()=>Tune.SyncCursor();

    void OnGUI()
    {
        var lobby = Plugin.Lobby;
        Tune.Draw();
        if (!lobby || !lobby.IsServer || Plugin.Replace) return;
        float x = (Screen.width - 600) / 2f;
        GUI.Box(new Rect(x, 4, 600, 62), "Choose Eagle in Change Beast. Toggle Better Eagle below.   F9  Settings");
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
        public int Frames, Damage, Count;
        public DamageType Kind;
        public NetworkAgent Target;
        public Vector3 Offset;
        public bool Embedded, Pulled, Falling;
        public Vector3 Landing;
        public float ImpactTime, DropTime;
        public Quaternion RestRotation;
        public readonly HashSet<IntPtr> Seen=new();
    }

    static readonly List<Flight> flights = new();


    internal static void Clear()
    {
        foreach (var f in flights) if (f.Visual) UnityEngine.Object.Destroy(f.Visual);
        flights.Clear();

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
            if(count==0 && (p.pickupType==PickupType.Crossbow || p.pickupType==PickupType.CrossbowEmpty)){
                foreach(var r in p.GetComponentsInChildren<SkinnedMeshRenderer>(true)){
                    if(!r.enabled || !r.gameObject.activeInHierarchy || !r.sharedMesh)continue;
                    var piece=new GameObject("Crossbow");
                    piece.transform.SetParent(root.transform,false);
                    piece.transform.position=r.transform.position;
                    piece.transform.rotation=r.transform.rotation;
                    piece.transform.localScale=r.transform.lossyScale;
                    piece.AddComponent<MeshFilter>().sharedMesh=r.sharedMesh;
                    piece.AddComponent<MeshRenderer>().sharedMaterials=r.sharedMaterials;
                    count++;
                }
            }
            if (count>0) return root;
            Plugin.Logger.LogWarning($"No active mesh for {p.pickupType}");
        }
        catch(Exception ex){ Plugin.Logger.LogError(ex); }
        UnityEngine.Object.Destroy(root);
        return null;
    }

    // Arena props, body parts and ammunition retain the native impact lifecycle.
    internal static bool ArenaObject(PickupType type)=>
        type is PickupType.Wheel or PickupType.Urn or PickupType.UrnSnake or PickupType.Rock or
            PickupType.Barrel or PickupType.BarrelExplosive or PickupType.CrowdUrn or PickupType.Chair or PickupType.Stool;
    internal static bool Weapon(PickupType type)=>type is
        PickupType.Sword or PickupType.Spear or PickupType.Mace or PickupType.Axe or PickupType.Flail or
        PickupType.Club_2H or PickupType.GreatSword or PickupType.Dagger or PickupType.Javelin or
        PickupType.ThrowingAxe or PickupType.Javelin_Germania or PickupType.SwordDefensive or
        PickupType.FlailDefensive or PickupType.SpearDefensive or PickupType.FlamingSword or
        PickupType.KnockbackClub or PickupType.PiercingSpear or PickupType.Flail_1 or PickupType.HookSpear or
        PickupType.CritSword or PickupType.Bow or PickupType.Crossbow or PickupType.BowEmpty or
        PickupType.CrossbowEmpty or PickupType.BowQuiver or PickupType.BowPoison or PickupType.BowBomb;
    // The game issues its drop RPC before it knows the damage result.
    // Hold just the matching drop for the duration of this contact.
    sealed class ContactState
    {
        public Projectile Missile;
        public bool CanEmbed, Recalled, Shield;
        public NetworkAgent Agent;
        public Action Drop;
    }
    [ThreadStatic] static ContactState current;

    [HarmonyPatch(typeof(Projectile),"HandleTriggerWithAgent"), HarmonyPrefix]
    static void Contact(Projectile __instance, NetworkAgent __0, out ContactState __state)
    {
        __state=current;
        current=null;
        var p=__instance;
        if (!p.IsServer || !Weapon(p.pickupType) || !p.powerThrow || p.isReflection || p.firedByTrap ||
            !p.throwerAgent || !p.convertToPickupOnImpact || p.neverAPickup) return;
        var owner=p.throwerAgent.TryCast<Player>();
        if (!owner || owner.PlayerData==null || owner.PlayerData.BeastType!=BeastType.Eagle) return;
        int slot=owner.PlayerIndex;
        if (!Plugin.Replace && ((uint)slot>=4 || !Plugin.Chosen[slot])) return;
        current=new ContactState {Missile=p,CanEmbed=p.canEmbed,Agent=__0,Shield=__0 && __0.HasShield};
        p.canEmbed=false;
    }

    [HarmonyPatch(typeof(Projectile),"HandleTriggerWithOtherHealthObject"), HarmonyPrefix]
    static void MountContact(Projectile __instance,NetworkHealthObject __0,out ContactState __state){
        var mount=__0?.TryCast<Rhino>();
        if(mount && mount.rider && mount.rider.currentMount==mount)
            Contact(__instance,mount.rider,out __state);
        else{__state=current;current=null;}
    }
    [HarmonyPatch(typeof(Projectile),"HandleTriggerWithOtherHealthObject"), HarmonyPostfix]
    static void MountEnd(Projectile __instance,ContactState __state)=>EndContact(__instance,__state);

    [HarmonyPatch(typeof(PickupManager),"CreatePickupRpc"), HarmonyPrefix]
    static bool Hold(PickupManager __instance, Vector3 __0, Quaternion __1, PickupType __2,
        int __3, int __4, EnemyType __5, int __6, Vector3 __7, Vector3 __8, ulong __9, int __10, bool __11)
    {
        var state=current;
        if (state==null || state.Drop!=null) return true;
        var p=state.Missile;
        if (__2!=p.pickupType || __3!=p.durability || __6!=p.modelIndex ||
            __9!=p.originNetworkObjectID || __10!=p.hallucinationIndex) return true;
        state.Drop=()=>__instance.CreatePickupRpc(__0,__1,__2,__3,__4,__5,__6,__7,__8,__9,__10,__11);
        return false;
    }

    [HarmonyPatch(typeof(Projectile),"HandleTriggerWithAgent"), HarmonyPostfix]
    static void EndContact(Projectile __instance, ContactState __state)
    {
        var state=current;
        if(state!=null && !state.Recalled && state.Shield && state.Agent && !state.Agent.HasShield && __instance)
            StartFlight(__instance,state.Agent,null);
        current=__state;
        if(state==null)return;
        if(__instance) __instance.canEmbed=state.CanEmbed;
        if(!state.Recalled){
            Plugin.Logger.LogInfo("Contact did not qualify for recall. Releasing native drop.");
            state.Drop?.Invoke();
        }
    }

    [HarmonyPatch(typeof(Projectile),"DealDamage"), HarmonyPostfix]
    static void Hit(Projectile __instance, DamageEventData __result, bool __3)
    {
        var p = __instance;
        if(!__3 && p.IsServer && !p.isReflection && !p.firedByTrap && p.throwerAgent &&
            __result!=null && __result.hitObject && (p.pickupType==PickupType.CrossbowBolt || Weapon(p.pickupType) || p.convertToPickupOnImpact || ArenaObject(p.pickupType)))
            Skills.ThrowResult(p.throwerAgent.TryCast<Player>(),__result.hitObject.TryCast<Enemy>(),p.powerThrow,__result);
        if (__3 || current==null || current.Missile!=p || current.Recalled ||
            __result==null || !__result.hitObject)return;
        var agent=__result.hitObject.TryCast<NetworkAgent>();
        if(!agent && __result.hitObject.TryCast<Rhino>())agent=current.Agent;
        if(!agent || agent.IsPlayerTeam)return;
        Plugin.Logger.LogInfo($"Impact {p.pickupType} landed={__result.HitLanded} damage={__result.damageAmount} blocked={__result.blockedDamageAmount} kill={__result.killingBlow}");
        if(__result.damageAmount<=0 && __result.blockedDamageAmount<=0 && !__result.killingBlow)return;
        StartFlight(p,agent,__result);
    }

    static void StartFlight(Projectile p,NetworkAgent agent,DamageEventData result)
    {
        if(!agent || agent.IsPlayerTeam || current.Recalled)return;
        bool killed=result?.killingBlow==true;
        bool shieldOnly=result==null || (result.damageAmount<=0 && !killed);
        var owner=p.throwerAgent.TryCast<Player>();
        var data=p.ToPickup();
        if (data==null || data.pickupType!=p.pickupType) return;
        var visual=Model(p);
        if (!visual) return;
        var f=new Flight {Owner=owner, Data=data, Visual=visual, Start=p.transform.position,
            Rotation=visual.transform.rotation, Due=Time.time+Tune.Delay.Value,
            Target=agent, Damage=result?.damageAmount??0, Kind=p.damageType};
        f.Embedded=Tune.Embed.On && current.CanEmbed && result?.hitObject==agent && !shieldOnly && !killed &&
            !f.Target.IsPlayerTeam && result.blockedDamageAmount==0 &&
            data.pickupType!=PickupType.Mace && data.pickupType!=PickupType.Club_2H;
        if(f.Embedded) f.Offset=f.Target.transform.InverseTransformPoint(f.Start);
        else if(f.Due>Time.time)PrepareDrop(f);
        current.Recalled=true;
        flights.Add(f);
        if(!shieldOnly)Skills.Impact(owner,f.Target,result);
        else Plugin.Logger.LogInfo("Shield recall");
        Plugin.Logger.LogInfo($"Recall {data.pickupType} kill={killed} durability={data.durability} meshes={visual.transform.childCount} hold={Tune.Delay.Value}");
    }

    // Damage uses a swept capsule so a fast return cannot skip thin objects.
    // The visual itself never collides or stops against scenery.
    static void Hurt(Flight f,NetworkHealthObject target,float fraction,bool scenery)
    {
        if(f.Damage<=0 || fraction<=0 || !target || !target.IsSpawned || target.IsDead)return;
        int amount=Mathf.Max(1,Mathf.RoundToInt(f.Damage*fraction));
        var src=new DamageEventSourceExternalDirectionless(f.Owner.NetworkObject);
        bool old=Skills.Secondary;
        Skills.Secondary=true;
        try
        {
            var result=target.TakeDamage(amount,scenery?amount:0,f.Kind,src,false,false,false,false,false);
            if(!scenery)Skills.RecallCredit(f.Owner,target,result);
            Plugin.Logger.LogInfo($"Return contact {target.name} for {result?.damageAmount}");
        }
        finally{Skills.Secondary=old;}
    }
    static void Sweep(Flight f,Vector3 from,Vector3 to)
    {
        if((to-from).sqrMagnitude<0.000001f || (!Tune.Return.On && !Tune.Scenery.On))return;
        foreach(var c in Physics.OverlapCapsule(from,to,Tune.Radius.Value))
        {
            if(!c)continue;
            var h=c.GetComponentInParent<NetworkHealthObject>();
            if(!h || h.IsDead || h==f.Owner || f.Seen.Contains(h.Pointer))continue;
            var enemy=h.TryCast<Enemy>();
            if(enemy)
            {
                if(enemy.IsPlayerTeam || (!Tune.Repeat.On && enemy==f.Target) ||
                   (Tune.Cap.On && f.Count>=Tune.Cap.Value) || !Tune.Return.On)continue;
                f.Seen.Add(h.Pointer);
                f.Count++;
                Hurt(f,h,Tune.Return.Factor,false);
                continue;
            }
            var obstacle=h.TryCast<Obstacle>();
            if(!obstacle || !Tune.Scenery.On || obstacle.TryCast<WarMachine>())continue;
            if(!Tune.Explosive.On && (obstacle.GetComponentInParent<ArenaTrapBarrelExplosive>() ||
                obstacle.GetComponentInChildren<ArenaTrapBarrelExplosive>(true) ||
                obstacle.name.IndexOf("explos",StringComparison.OrdinalIgnoreCase)>=0))continue;
            f.Seen.Add(h.Pointer);
            Hurt(f,h,Tune.Scenery.Factor,true);
        }
    }
    [HarmonyPatch]
    static class DirectHit
    {
        internal static Projectile Active;
        internal static NetworkHealthObject Victim;
        [HarmonyPatch(typeof(Projectile),"DealDamage"), HarmonyPrefix]
        static void Begin(Projectile __instance, NetworkHealthObject __0,bool __3)
        {
            Active=__3?null:__instance;
            Victim=__0;
        }
        [HarmonyPatch(typeof(Projectile),"DealDamage"), HarmonyPostfix]
        static void End(){ Active=null; Victim=null; }
    }
    internal static bool AmmoImpact=>DirectHit.Active && Skills.Ammo(DirectHit.Active.pickupType);
    internal static bool Direct(Player p,NetworkHealthObject h)=>
        DirectHit.Active && DirectHit.Active.throwerAgent==p && DirectHit.Victim==h;

    static bool Empty(Player p)
    {
        var w=p.CurrentWeapon;
        return !w || w==p.defaultMainHand || w.WeaponClass==WeaponClass.Unarmed ||
            w.pickupData?.pickupType==PickupType.MainHandDefault || w.TryCast<WeaponPunch>();
    }

    // Only the visual falls. It cannot deal damage or create a second pickup.
    static void PrepareDrop(Flight f)
    {
        f.ImpactTime=Time.time;
        float floor=f.Owner.transform.position.y;
        if(Physics.Raycast(f.Start+Vector3.up*.1f,Vector3.down,out RaycastHit hit,12f,
            f.Owner.groundLayerMask,QueryTriggerInteraction.Ignore))floor=hit.point.y;

        // Lay the largest mesh on its broad face, accounting for off-centre pivots.
        var root=f.Visual.transform;
        float largest=0;
        Vector3 normal=Vector3.up;
        foreach(var filter in f.Visual.GetComponentsInChildren<MeshFilter>()){
            var tr=filter.transform;
            var size=Vector3.Scale(filter.sharedMesh.bounds.size,tr.lossyScale);
            if(size.sqrMagnitude<=largest)continue;
            largest=size.sqrMagnitude;
            float x=Mathf.Abs(size.x),y=Mathf.Abs(size.y),z=Mathf.Abs(size.z);
            normal=x<=y && x<=z?tr.right:y<=z?tr.up:tr.forward;
        }
        if(normal.y<0)normal=-normal;
        f.RestRotation=Quaternion.FromToRotation(normal,Vector3.up)*f.Rotation;
        root.rotation=f.RestRotation;
        float bottom=float.PositiveInfinity;
        foreach(var r in f.Visual.GetComponentsInChildren<MeshRenderer>())
            bottom=Mathf.Min(bottom,r.bounds.min.y);
        root.rotation=f.Rotation;
        float height=Mathf.Max(0,bottom-floor-.015f);
        f.DropTime=Mathf.Sqrt(2*height/18f);
    }

    static void AdvanceDrop(Flight f)
    {
        float elapsed=Mathf.Clamp(Mathf.Min(Time.time,f.Due)-f.ImpactTime,0,f.DropTime);
        var tr=f.Visual.transform;
        tr.position=f.Start-Vector3.up*(9f*elapsed*elapsed);
        tr.rotation=Quaternion.Slerp(f.Rotation,f.RestRotation,elapsed/f.DropTime);
    }

    static bool Advance(Flight f)
    {
        var p=f.Owner;
        var d=f.Data;
        if (!p || !p.IsSpawned || !f.Visual) return true;
        if(f.Falling){
            float fall=Mathf.Clamp01((Time.time-f.Due)/f.Duration);
            f.Visual.transform.position=Vector3.Lerp(f.Start,f.Landing,fall*fall);
            if(fall<1)return false;
        }
        else if (!p.IsDead)
        {
            if(f.Embedded && !f.Pulled && f.Target && !f.Target.IsDead)
            {
                f.Start=f.Target.transform.TransformPoint(f.Offset);
                f.Visual.transform.position=f.Start;
            }
            if(!f.Pulled && f.DropTime>0)AdvanceDrop(f);
            if (Time.time<f.Due) return false;
            if(!f.Pulled)
            {
                f.Pulled=true;
                if(f.Embedded && f.Target && !f.Target.IsPlayerTeam)
                    try{Hurt(f,f.Target,Tune.Pull.Factor,false);}catch(Exception ex){Plugin.Logger.LogError(ex);}
            }
            Vector3 end=p.MainHandTransform ? p.MainHandTransform.position : p.transform.position+Vector3.up;
            if (f.Duration<=0) f.Duration=Mathf.Clamp(Vector3.Distance(f.Start,end)/Tune.Speed.Value,Tune.Fast.Value,Mathf.Max(Tune.Fast.Value,Tune.Slow.Value));
            // Compute travel time from the original impact, then lift off where
            // the weapon actually is, even if the delay ended during its fall.
            if(f.Frames==0 && f.DropTime>0){
                f.Start=f.Visual.transform.position;
                f.Rotation=f.Visual.transform.rotation;
            }
            float t=Mathf.Clamp01((Time.time-f.Due)/f.Duration);
            float u=t*(0.5f+0.5f*t);
            var arc=Vector3.up*(4*Tune.Arc.Value*u*(1f-u));
            var tr=f.Visual.transform;
            Vector3 previous=tr.position;
            tr.position=f.Start+(end-f.Start)*u+arc;
            try{Sweep(f,previous,tr.position);}catch(Exception ex){Plugin.Logger.LogError(ex);}
            tr.rotation=Quaternion.AngleAxis(360f*Tune.Spin.Value*u,Vector3.up)*f.Rotation;
            f.Frames++;
            if (t<1f) return false;
            Plugin.Logger.LogInfo($"Catch {d.pickupType} frames={f.Frames} distance={Vector3.Distance(f.Start,end):F1} seconds={f.Duration:F2}");
            if (Empty(p))
            {
                p.ReceivePickupRpc(d.pickupType,d.durability,d.specialDurability,d.modelIndex,end,
                    d.originNetworkObjectID,d.hallucinationIndex,d.onFire);
                Skills.CheckCatch(p,d.pickupType,d.durability);
                return true;
            }
            // Once diverted, the weapon falls where it arrived even if the owner moves.
            f.Falling=true;
            f.Start=end;
            f.Landing=end;
            float floor=p.transform.position.y;
            if(Physics.Raycast(end+Vector3.up*.1f,Vector3.down,out RaycastHit ground,4f,p.groundLayerMask,QueryTriggerInteraction.Ignore))
                floor=ground.point.y;
            f.Landing.y=floor+.10f;
            f.Due=Time.time;
            f.Duration=Mathf.Clamp(Mathf.Sqrt(2f*Mathf.Max(0,end.y-f.Landing.y)/18f),.12f,.55f);
            Plugin.Logger.LogInfo($"Divert {d.pickupType} y={end.y:F2} floor={floor:F2}");
            return false;
        }
        Plugin.Logger.LogInfo($"Ground return {d.pickupType}");
        if (PickupManager.InstanceExists)
            PickupManager.Instance.SpawnPickup(f.Visual.transform.position,Quaternion.identity,d.pickupType,
                d.durability,d.specialDurability,default,d.modelIndex,Vector3.zero,Vector3.zero,
                d.originNetworkObjectID,d.onFire,d.hallucinationIndex);
        return true;
    }

    [HarmonyPatch(typeof(Player),"Update"), HarmonyPostfix]
    static void Tick(Player __instance)
    {
        if (!__instance.IsServer) return;
        Skills.Maintain(__instance);
        if (flights.Count==0) return;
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
