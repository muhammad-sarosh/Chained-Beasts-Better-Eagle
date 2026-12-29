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
        internal NetworkAgent Mark;
        internal float Until, Progress, BlockStart=-100;
        internal bool CountingHits;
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
    static bool Marked(State s)=>Tune.Mark.On && s.Mark && !s.Mark.IsDead && s.Until>Time.time;
    internal static void Clear()=>players.Clear();

    [HarmonyPatch(typeof(GameLevel),"OnNetworkDespawn"), HarmonyPrefix]
    static void End()
    {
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

    internal static void Impact(Player p,NetworkAgent target,DamageEventData damage)
    {
        if(!target || target.IsPlayerTeam)return;
        var s=Get(p);
        switch(p.PlayerData.BeastVariantIndex)
        {
            case 0:
                if(Tune.Refund.On && damage.killingBlow)p.ApplyPowerThrow(4);
                break;
            case 1:
                if(Tune.Mark.On && !damage.killingBlow)
                {
                    Plugin.Logger.LogInfo("Silent mark applied");
                    s.Mark=target;
                    s.Until=Time.time+Tune.Life.Value;
                }
                if(Tune.ThrowBackstab.On && damage.isBackstab)p.ApplyPowerThrow(4);
                break;
        }
    }

    [HarmonyPatch(typeof(Player),"OnBlockStart"), HarmonyPostfix]
    static void BeginBlock(Player __instance)
    {
        if(Enabled(__instance))Get(__instance).BlockStart=Time.time;
    }

    [HarmonyPatch(typeof(Player),"OnBlock"), HarmonyPrefix]
    static void Block(Player __instance,int __1,out bool __state)
    {
        var p=__instance;
        __state=Enabled(p) && p.PlayerData.BeastVariantIndex==2 && !p.HasShield &&
            !Charged(p) && __1>0 && Tune.Shieldless.On && !Secondary;
    }
    [HarmonyPatch(typeof(Player),"OnBlock"), HarmonyPostfix]
    static void Blocked(Player __instance,bool __state)
    {
        if(!__state)return;
        var p=__instance;
        float amount=p.StaminaMax*Tune.Cost.Factor;
        if(p.Stamina<amount || (Tune.Perfect.On && Time.time-Get(p).BlockStart>Tune.Window.Value))return;
        if(amount>0)p.ConsumeStamina(amount,false,0);
        if(!Charged(p))p.ApplyPowerThrow(4);
    }

    // Only the attacker's direct hit may spend their mark. Splash, traps,
    // extraction and return contacts cannot consume it.
    [HarmonyPatch(typeof(NetworkHealthObject),"TakeDamage"), HarmonyPrefix]
    static void Before(NetworkHealthObject __instance,ref float __0,DamageEventSource __3,out Player __state)
    {
        __state=null;
        if(Secondary || __3==null || !__3.DamageDealer || __0<=0)return;
        var p=__3.DamageDealer.TryCast<Player>();
        if(!Enabled(p))return;
        bool thrown=Recall.Direct(p,__instance);
        if(!thrown && !__3.isMelee)return;
        __state=p;
        if(thrown)__0*=1+Tune.Base.Factor;
        var s=Get(p);
        if(Marked(s) && s.Mark==__instance && (!thrown||Tune.ThrowConsumes.On)){
            Plugin.Logger.LogInfo($"Mark bonus {Tune.Bonus.Value}% on throw={thrown}");
            __0*=1+Tune.Bonus.Factor;
        }
    }

    [HarmonyPatch(typeof(NetworkHealthObject),"TakeDamage"), HarmonyPostfix]
    static void After(NetworkHealthObject __instance,DamageEventData __result,Player __state)
    {
        var p=__state;
        if(!p || __result==null || !__result.HitLanded || __result.damageAmount<=0)return;
        var s=Get(p);
        bool thrown=Recall.Direct(p,__instance);
        if(s.Mark==__instance && (!thrown || Tune.ThrowConsumes.On))s.Mark=null;
        if(thrown || !Tune.Boss.On || p.PlayerData.BeastVariantIndex!=0 || Charged(p))return;
        var enemy=__instance.TryCast<Enemy>();
        if(!enemy || !enemy.MyEnemyType.ToString().Contains("Boss"))return;
        if(s.CountingHits!=Tune.ByHits.On){s.CountingHits=Tune.ByHits.On;s.Progress=0;}
        s.Progress+=s.CountingHits?1:__result.damageAmount;
        if(s.Progress>=(s.CountingHits?Tune.Hits.Value:Tune.Damage.Value))p.ApplyPowerThrow(4);
    }

    internal static void Draw()
    {
        foreach(var s in players.Values)
        {
            var p=s.Player;
            if(!p || !p.IsSpawned || p.IsDead || !Enabled(p))continue;
            int slot=p.PlayerIndex;
            if(Tune.Show.On && Charged(p))
                GUI.Box(new Rect(16,88+slot*31,162,27),$"P{slot+1}   THROW READY");
            if(!Tune.Marker.On || !Marked(s) || !Camera.main)continue;
            var pt=Camera.main.WorldToScreenPoint(s.Mark.transform.position+Vector3.up*2.35f);
            if(pt.z<0)continue;
            var old=GUI.color;
            var rect=new Rect(pt.x-56,Screen.height-pt.y-slot*25-38,112,23);
            GUI.color=new Color(.06f,.04f,.09f,.96f);
            GUI.DrawTexture(rect,Texture2D.whiteTexture);
            GUI.color=new Color(1,.85f,.43f);
            rect.x+=8;
            GUI.Label(rect,$"P{slot+1}   MARK   {Mathf.CeilToInt(s.Until-Time.time)}s");
            GUI.color=old;
        }
    }
}
