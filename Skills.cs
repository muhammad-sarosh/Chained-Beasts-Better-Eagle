using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Effect=NetworkAttackEffects.eType;

namespace BetterEagle;

[HarmonyPatch]
static class Skills
{
    sealed class State
    {
        internal Player Player;
        internal float Progress, BlockStart=-100;
        internal float SpinStart=-1;
        internal bool Stored;
        internal Enemy Thrown;
        internal int GrappleFrame=-10;
        internal readonly HashSet<(IntPtr,ulong)> Credited=new();
        internal PickupType? Expected;
        internal int Durability;
        internal ParticleSystem Root;
        internal readonly List<ParticleSystem> Visuals=new();
        internal float RetryAt, IgnoreUntil;
    }
    static readonly Dictionary<int,State> players=new();
    [ThreadStatic] internal static bool Secondary;

    internal static bool Enabled(Player p)
    {
        if(!p || !p.IsServer || p.PlayerData==null || p.PlayerData.BeastType!=BeastType.Eagle)return false;
        int slot=p.PlayerIndex;
        return Plugin.Replace || ((uint)slot<4 && Plugin.Chosen[slot]);
    }
    static State Get(Player p)
    {
        int i=p.PlayerIndex;
        if(!players.TryGetValue(i,out var s)||s.Player!=p)players[i]=s=new State{Player=p};
        return s;
    }
    static bool Charged(Player p)=>p.IsEffectActive(Effect.PowerThrow);
    internal static void Clear(){
        foreach(var s in players.Values)ReleaseEye(s);
        players.Clear();
    }
    static void ReleaseEye(State s){
        foreach(var fx in s.Visuals)
            if(fx && fx.name=="EagleEye" && fx.isPaused)
                fx.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    [HarmonyPatch(typeof(GameLevel),"OnLevelCompleteForPeer"), HarmonyPostfix]
    static void ClearStageCharges()
    {
        foreach(var s in players.Values){
            s.SpinStart=-1; s.Stored=false;
            s.Progress=0;
            s.Thrown=null;
            ReleaseEye(s);
            if(s.Player && s.Player.IsSpawned && Enabled(s.Player) && Charged(s.Player))
                s.Player.AttackEffects.CancelTimedEffect(Effect.PowerThrow);
        }
    }

    [HarmonyPatch(typeof(GameLevel),"OnNetworkDespawn"), HarmonyPrefix]
    static void End()
    {
        ClearStageCharges();
        Recall.Clear();
        Clear();
    }

    [HarmonyPatch(typeof(Player),"ApplyPowerThrow"), HarmonyPrefix]
    static bool Charge(Player __instance,ref float __0)
    {
        if(!Enabled(__instance))return true;
        if(Secondary)return false;
        Get(__instance).Progress=0;
        __0=Tune.Persist.On?86400f:Tune.Seconds.Value;
        return true;
    }

    // The root loops forever but the eye and lights are one-shot children.
    static void SustainVisuals(Player p,State s)
    {
        var root=p.powerThrowPFX;
        if(!root || !root.gameObject.activeInHierarchy)return;
        if(root!=s.Root){
            s.Root=root;
            s.Visuals.Clear();
            foreach(var fx in root.GetComponentsInChildren<ParticleSystem>(true))
                if(fx.name is "EagleEye" or "electricArc" or "light" or "light (1)")
                    s.Visuals.Add(fx);
        }
        foreach(var fx in s.Visuals)
        {
            if(!fx || !fx.gameObject.activeInHierarchy || fx.isPaused)continue;
            // Hold the native eye after its entrance, before its fade-out.
            if(fx.name=="EagleEye" && fx.time>=1f && fx.particleCount>0)fx.Pause(false);
            else if(!fx.isPlaying)fx.Play(false);
        }
    }
    internal static void CheckCatch(Player p,PickupType type,int durability)
    {
        var s=Get(p);
        s.Expected=type;
        s.Durability=durability;
    }

    // Keep a separate, single-use entitlement. The native effect may be
    // removed by another game system before the player throws.
    internal static void Maintain(Player p)
    {
        if(!Enabled(p))return;
        var s=Get(p);
        if(s.Expected.HasValue){
            var held=p.CurrentWeapon?.pickupData;
            Plugin.Diagnostics?.LogInfo($"P{p.PlayerIndex+1} post-catch expected={s.Expected}/{s.Durability} held={held?.pickupType}/{held?.durability} matched={held?.pickupType==s.Expected && held?.durability==s.Durability}");
            s.Expected=null;
        }
        if(p.IsDead || !p.IsSpawned || !Tune.Persist.On)
        {
            ReleaseEye(s);
            s.SpinStart=-1; s.Stored=false;
            return;
        }
        if(Charged(p))
        {
            if(s.Stored)SustainVisuals(p,s);
            if(!s.Stored && Time.time>=s.IgnoreUntil)
            {
                s.Stored=true;
                float remaining=p.GetEffectDuration(Effect.PowerThrow);
                Plugin.Diagnostics?.LogInfo($"P{p.PlayerIndex+1} charge stored remaining={remaining}");
                // Some native beast triggers start the timer without calling ApplyPowerThrow.
                if(remaining<3600f)p.ApplyPowerThrow(86400f);
            }
            return;
        }
        if(!s.Stored || Time.time<s.RetryAt)return;
        s.RetryAt=Time.time+.25f;
        Plugin.Diagnostics?.LogInfo($"P{p.PlayerIndex+1} restoring unspent charge");
        p.ApplyPowerThrow(86400f);
    }

    // Native Patient Eagle grants eight game seconds on a shield block.
    const float SpinDuration=8f;
    [HarmonyPatch(typeof(WeaponFlail),"ChargeUpdate"),HarmonyPrefix]
    static void Spin(WeaponFlail __instance,out float __state){
        __state=__instance.rotationSpeed;
        var p=__instance.holderAgent?.TryCast<Player>();
        if(!Enabled(p) || !Charged(p))return;
        var s=Get(p);
        if(s.SpinStart<0){s.SpinStart=Time.time;Plugin.Diagnostics?.LogInfo("Spin timer started");}
        float elapsed=Time.time-s.SpinStart;
        // Native empowered rotation is 1.5 times the normal rate.
        if(elapsed>=SpinDuration-.5f)
            __instance.rotationSpeed=__state*Mathf.Lerp(1f,2f/3f,Mathf.InverseLerp(SpinDuration-.5f,SpinDuration,elapsed));
    }
    [HarmonyPatch(typeof(WeaponFlail),"ChargeUpdate"),HarmonyPostfix]
    static void RestoreSpeed(WeaponFlail __instance,float __state)=>__instance.rotationSpeed=__state;

    internal static bool Ammo(PickupType type)=>type is PickupType.CrossbowBolt or PickupType.Arrow
        or PickupType.ArrowPoison or PickupType.ArrowBomb;

    // A grapple can eject a held item as a projectile. Only intentional
    // weapon throws should spend the charge.
    // Cover nested launches before the carry flag is set or just after it clears.
    [HarmonyPatch(typeof(NetworkAgent),"GrappleAgent"),HarmonyPrefix]
    static void Grip(NetworkAgent __instance,NetworkAgent __0){
        var p=__instance.TryCast<Player>();
        if(Enabled(p) && __0 && __0.TryCast<Enemy>())Get(p).GrappleFrame=Time.frameCount;
    }
    static bool Grappling(Player p)=>p.HasGrappledAgent || p.IsGrappling || p.WaitingForGrapple ||
        Time.frameCount-Get(p).GrappleFrame<=1;
    static bool Preserve(Player p,PickupType type)=>Ammo(type) || type==PickupType.ThrownEnemy || Grappling(p);
    [ThreadStatic] static Player shooting;
    [HarmonyPatch(typeof(Projectile),"Launch"),HarmonyPrefix]
    static void BeginShot(Unity.Netcode.NetworkObject __5,PickupType __6,out Player __state){
        __state=shooting;
        shooting=null;
        if(!__5)return;
        var p=__5.GetComponent<Player>();
        if(Enabled(p) && Preserve(p,__6))shooting=p;
    }
    [HarmonyPatch(typeof(NetworkAgent),"IsEffectActive"),HarmonyPrefix]
    static bool ShotEffect(NetworkAgent __instance,Effect __0,ref bool __result){
        if(__0!=Effect.PowerThrow || shooting is null || __instance!=shooting)return true;
        __result=false;
        return false;
    }

    // Consume at the actual weapon launch, even on misses. An impact may
    // grant a fresh charge synchronously, so run before contact callbacks.
    [HarmonyPatch(typeof(Projectile),"Launch"),HarmonyPostfix,HarmonyPriority(Priority.First)]
    static void Launched(Projectile __instance,Player __state)
    {
        var protectedPlayer=shooting;
        shooting=__state;
        var missile=__instance;
        if(protectedPlayer && missile.throwerAgent==protectedPlayer && !missile.firedByTrap && !missile.isReflection){
            missile.powerThrow=false;
            return;
        }
        if(!missile.IsServer || missile.firedByTrap || missile.isReflection ||
           !missile.throwerAgent || Ammo(missile.pickupType) || (!Recall.ArenaObject(missile.pickupType) && (!missile.convertToPickupOnImpact || missile.neverAPickup)))return;
        var p=missile.throwerAgent.TryCast<Player>();
        if(!Enabled(p))return;
        var s=Get(p);
        bool stored=Tune.Persist.On && s.Stored;
        if(stored && !missile.powerThrow)
        {
            missile.powerThrow=true;
            if(Charged(p))p.AttackEffects.CancelTimedEffect(Effect.PowerThrow);
        }
        s.SpinStart=-1; s.Stored=false;
        ReleaseEye(s);
        s.IgnoreUntil=Time.time+.25f;
        Plugin.Diagnostics?.LogInfo($"P{p.PlayerIndex+1} launched {missile.pickupType} empowered={missile.powerThrow} stored={stored} t={Time.time:F2}");
    }

    [HarmonyPatch(typeof(Player),"ApplyPowerThrow"), HarmonyPostfix]
    static void Remember(Player __instance)
    {
        if(Secondary || !Tune.Persist.On || !Enabled(__instance) || !Charged(__instance))return;
        var s=Get(__instance);
        s.Stored=true;
        s.RetryAt=0;
        Plugin.Diagnostics?.LogInfo($"P{__instance.PlayerIndex+1} earned a charge");
    }

    [HarmonyPatch(typeof(NetworkAgent),"LaunchGrappledAgentRPC"),HarmonyPrefix]
    static void BeginBody(NetworkAgent __instance)
    {
        var p=__instance.TryCast<Player>();
        if(!Enabled(p) || !p.grappledAgent)return;
        Get(p).GrappleFrame=Time.frameCount;
        if(Tune.GameCredit.On || !Lethal(p))return;
        var body=p.grappledAgent.TryCast<Enemy>();
        // Track attribution only. The game owns the entire grapple throw.
        if(body && !body.IsPlayerTeam)Get(p).Thrown=body;
    }

    [ThreadStatic] static NetworkAgent collision;
    [HarmonyPatch(typeof(NetworkAgent),"OnCollisionEnter"),HarmonyPrefix]
    static void Enter(NetworkAgent __instance,out NetworkAgent __state){
        __state=collision;
        collision=__instance;
    }
    [HarmonyPatch(typeof(NetworkAgent),"OnCollisionEnter"),HarmonyPostfix]
    static void Exit(NetworkAgent __state){collision=__state;}

    [HarmonyPatch(typeof(NetworkHealthObject),"TakeDamage")]
    static class BodyImpact
    {
        static void Prefix(NetworkHealthObject __instance,float __0,DamageEventSource __3,out State __state){
            __state=null;
            if(Tune.GameCredit.On || Secondary || __3==null || __3.isMelee || !__3.DamageDealer || __0<=0)return;
            var p=__3.DamageDealer.TryCast<Player>();
            if(!Enabled(p) || Recall.Direct(p,__instance))return;
            var s=Get(p);
            var body=s.Thrown;
            if(!body || !body.IsThrown || body.ThrowDamagePickupType!=PickupType.ThrownEnemy)return;
            var victim=__instance.TryCast<Enemy>();
            if(!victim || victim.IsPlayerTeam || (victim!=body && collision!=body))return;
            __state=s;
        }
        static void Postfix(State __state,NetworkHealthObject __instance,DamageEventData __result){
            if(__state!=null && __result!=null)
                ThrowResult(__state.Player,__instance.TryCast<Enemy>(),false,__result);
        }
    }

    static bool Lethal(Player p)=>Enabled(p) && p.PlayerData.BeastVariantIndex==0;
    static (IntPtr,ulong) Key(Enemy enemy)=>(enemy.Pointer,enemy.NetworkObjectId);
    // Some impacts are delivered more than once, and an execution has two phases.
    // Record credit even when already charged, so no later event can bank a second charge.
    static void Credit(Player p,Enemy enemy,DamageEventData hit,string source)
    {
        if(!Lethal(p) || !enemy || enemy.IsPlayerTeam || hit==null ||
           (!hit.startsExecution && !hit.killingBlow) || p.IsDead || !p.IsSpawned)return;
        var s=Get(p);
        if(!s.Credited.Add(Key(enemy)))return;
        if(!Charged(p) && !s.Stored){
            bool previous=Secondary;
            try{Secondary=false;p.ApplyPowerThrow(4);}
            finally{Secondary=previous;}
        }
        Plugin.Diagnostics?.LogInfo($"Lethal credit P{p.PlayerIndex+1} source={source} execution={hit.startsExecution} enemy={enemy.name}");
    }

    [HarmonyPatch(typeof(Player),"OnBattleEventActor"),HarmonyPostfix]
    static void BattleCredit(Player __instance,BattleEventData __0)
    {
        if(!Tune.GameCredit.On || !Lethal(__instance) || __0==null || __0.actor!=__instance)return;
        var hits=__0.damageEvents;
        if(hits==null)return;
        for(int i=0;i<hits.Count;i++){
            var hit=hits[i];
            if(hit!=null && (hit.killingBlow || hit.startsExecution) && hit.hitObject)
                Credit(__instance,hit.hitObject.TryCast<Enemy>(),hit,__0.eventType.ToString());
        }
    }

    // Mod-created extraction and return damage need not produce a native battle event.
    internal static void RecallCredit(Player p,NetworkHealthObject target,DamageEventData hit)
    {
        if(Tune.GameCredit.On && target)Credit(p,target.TryCast<Enemy>(),hit,"Recall");
    }

    internal static void ThrowResult(Player p,Enemy enemy,bool powered,DamageEventData hit)
    {
        if(Tune.GameCredit.On){
            if(hit.startsExecution)Credit(p,enemy,hit,"Throw execution");
            return;
        }
        if(!Lethal(p) || !enemy || enemy.IsPlayerTeam ||
            !(powered?Tune.Refund.On:Tune.NormalKill.On))return;
        // Readiness flags can be set on a living miniboss before a lethal hit.
        if(!hit.killingBlow && !hit.startsExecution)return;
        if(!Get(p).Credited.Add(Key(enemy)))return;
        p.ApplyPowerThrow(4);
        Plugin.Diagnostics?.LogInfo($"Lethal kill charge empowered={powered} execution={hit.startsExecution} enemy={enemy.name}");
    }

    // Suppress only an additional grant made while finishing an already credited enemy.
    [HarmonyPatch]
    static class Finish
    {
        [HarmonyPatch(typeof(Player),"CompleteExecution"),HarmonyPrefix]
        static void Begin(Player __instance,Enemy __0,out bool __state)
        {
            __state=Lethal(__instance) && __0 && Get(__instance).Credited.Contains(Key(__0)) &&
                !Charged(__instance) && !Get(__instance).Stored;
        }
        [HarmonyPatch(typeof(Player),"CompleteExecution"),HarmonyPostfix]
        static void End(Player __instance,bool __state)
        {
            if(!__state)return;
            Get(__instance).SpinStart=-1;
            Get(__instance).Stored=false;
            if(Charged(__instance))__instance.AttackEffects.CancelTimedEffect(Effect.PowerThrow);
        }
    }
    internal static void Impact(Player p,NetworkAgent target,DamageEventData damage)
    {
        if(target && !target.IsPlayerTeam && p.PlayerData.BeastVariantIndex==1 &&
           Tune.ThrowBackstab.On && damage.isBackstab)p.ApplyPowerThrow(4);
    }

    [HarmonyPatch(typeof(Player),"OnBlockStart"), HarmonyPostfix]
    static void BeginBlock(Player __instance)
    {
        if(Enabled(__instance))Get(__instance).BlockStart=Time.time;
    }

    // Without a shield the game leaves IsBlocking false and never calls
    // OnBlock. Snapshot the button and facing before the hit reaction.
    [HarmonyPatch]
    static class Shieldless
    {
        [HarmonyPatch(typeof(NetworkHealthObject),"TakeDamage"), HarmonyPrefix]
        static void Guard(NetworkHealthObject __instance,float __0,DamageEventSource __3,out Player __state)
        {
            __state=null;
            if(Secondary || !Tune.Shieldless.On || __0<=0 || __3==null)return;
            var p=__instance.TryCast<Player>();
            if(!Enabled(p) || p.PlayerData.BeastVariantIndex!=2 || p.HasShield ||
               p.IsDead || !p.agentModel)return;
            bool pressed=p.BlockDown || (p.InputUser!=null && p.InputUser.Player.Block.IsPressed());
            Plugin.Diagnostics?.LogInfo($"Patient hit t={Time.time:F2} guard={pressed} charged={Charged(p)} stamina={p.Stamina:F1} source={__3.GetIl2CppType().Name}");
            if(!pressed || Charged(p))return;
            var attack=__3.TryCast<DamageEventSourceDirectionalAttack>();
            if(attack==null)return;
            var dealer=attack.DamageDealer;
            var source=attack.SourceNetworkObject;
            if(!dealer && source){
                dealer=source.GetComponentInParent<NetworkAgent>();
                var projectile=source.GetComponent<Projectile>();
                if(!dealer && projectile)dealer=projectile.throwerAgent;
            }
            Plugin.Diagnostics?.LogInfo($"Guard source={source?.name} dealer={dealer?.name} unblockable={attack.isUnblockable} ally={dealer?.IsPlayerTeam} melee={attack.isMelee}");
            if(attack.isUnblockable || (dealer ? dealer.IsPlayerTeam : !Tune.Unknown.On))return;
            var incoming=attack.attackOrigin-p.transform.position;
            if(!dealer && attack.attackDirection.sqrMagnitude>.0001f)incoming=-attack.attackDirection;
            incoming.y=0;
            if(incoming.sqrMagnitude<.0001f){incoming=-attack.attackDirection;incoming.y=0;}
            var facing=p.agentModel.transform.forward;
            facing.y=0;
            Plugin.Diagnostics?.LogInfo($"Guard angle={Vector3.Angle(facing,incoming):F1} limit={p.BlockAngle*.5f}");
            if(incoming.sqrMagnitude<.0001f || Vector3.Angle(facing,incoming)>p.BlockAngle*.5f)return;
            if(Tune.Perfect.On && Time.time-Get(p).BlockStart>Tune.Window.Value)return;
            __state=p;
        }

        [HarmonyPatch(typeof(NetworkHealthObject),"TakeDamage"), HarmonyPostfix]
        static void Reward(Player __state, DamageEventData __result)
        {
            var p=__state;
            if(!p || p.IsDead || __result==null || __result.killingBlow ||
               (__result.damageAmount<=0 && __result.blockedDamageAmount<=0) || Charged(p))return;
            float cost=p.StaminaMax*Tune.Cost.Factor;
            if(p.Stamina<cost){
                Plugin.Diagnostics?.LogInfo($"P{p.PlayerIndex+1} shieldless guard requires {cost:F1} stamina");
                return;
            }
            if(cost>0)p.ConsumeStamina(cost,false,0);
            p.ApplyPowerThrow(4);
            Plugin.Diagnostics?.LogInfo($"P{p.PlayerIndex+1} shieldless guard damage={__result.damageAmount} cost={cost:F1} active={Charged(p)}");
        }
    }

    [HarmonyPatch(typeof(NetworkHealthObject),"TakeDamage"), HarmonyPrefix]
    static void Before(NetworkHealthObject __instance,ref float __0,DamageEventSource __3,out Player __state)
    {
        __state=null;
        if(Secondary || __3==null || !__3.DamageDealer || __0<=0)return;
        var p=__3.DamageDealer.TryCast<Player>();
        if(!Enabled(p))return;
        if(Recall.Direct(p,__instance)){
            if(!Recall.AmmoImpact)__0*=1+Tune.Base.Factor;
            return;
        }
        if(__3.isMelee)__state=p;
    }

    [HarmonyPatch(typeof(NetworkHealthObject),"TakeDamage"), HarmonyPostfix]
    static void After(NetworkHealthObject __instance,DamageEventSource __3,DamageEventData __result,Player __state)
    {
        if(Tune.GameCredit.On && !Secondary && __result!=null && __result.startsExecution &&
           __3!=null && __3.DamageDealer)
            Credit(__3.DamageDealer.TryCast<Player>(),__instance.TryCast<Enemy>(),__result,"Execution entry");
        var p=__state;
        if(!p || __result==null)return;
        if(!Tune.GameCredit.On && __result.startsExecution && Lethal(p)){
            var victim=__instance.TryCast<Enemy>();
            if(victim && !victim.IsPlayerTeam && Get(p).Credited.Add(Key(victim)))p.ApplyPowerThrow(4);
        }
        if(!__result.HitLanded || __result.damageAmount<=0)return;
        var s=Get(p);
        if(p.PlayerData.BeastVariantIndex!=0 || Charged(p) || __result.killingBlow)return;
        var enemy=__instance.TryCast<Enemy>();
        var mount=__instance.TryCast<Rhino>();
        if(mount){
            enemy=mount.rider;
            if(!enemy || enemy.currentMount!=mount || mount.launchingRider)return;
        }
        if(!enemy || enemy.IsPlayerTeam)return;
        var type=enemy.MyEnemyType;
        bool major=type.ToString().StartsWith("BigBoss_",StringComparison.Ordinal) || type==EnemyType.Emperor;
        bool mini=!major && type.ToString().Contains("Boss");
        if(!(major?Tune.Boss.On:mini && Tune.Mini.On))return;
        // Each eligible hit adds its share to this player's stage-wide charge.
        // Normalize damage too, since different enemies may have different thresholds.
        if(Tune.ByHits.On){
            var weapon=p.CurrentWeapon?.pickupData?.pickupType??PickupType.MainHandDefault;
            float required=Tune.RequiredHits(weapon);
            s.Progress+=1f/required;
            Plugin.Diagnostics?.LogInfo($"Lethal {type} {weapon} +1/{required} progress={s.Progress:P1}");
        }else{
            float threshold=mini?Tune.MiniDamage.Value:Tune.Damage.Value;
            if(Tune.Percent.On)
                threshold=Mathf.Max(1,Mathf.CeilToInt(enemy.MaxHealth*(mini?Tune.MiniPct.Value:Tune.BossPct.Value)/100f));
            s.Progress+=__result.damageAmount/threshold;
            Plugin.Diagnostics?.LogInfo($"Lethal {type} progress={s.Progress*threshold:0.##}/{threshold} max={enemy.MaxHealth}");
        }
        if(s.Progress>=.99999f)p.ApplyPowerThrow(4);
    }

}
