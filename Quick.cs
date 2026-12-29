using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;
using System;

[BepInPlugin("local.eagletest","Eagle test only","1.0.0")]
[BepInDependency("chainedbeasts.bettereagle")]
[HarmonyPatch]
public class Quick : BasePlugin {
 static int stage, variant=2;
 static float next;
 static BepInEx.Logging.ManualLogSource log;
 public override void Load(){
    if (!System.IO.File.Exists(System.IO.Path.Combine(Paths.GameRootPath,"quick-test.flag"))) return;
    log=Log;
    new Harmony("local.eagletest").PatchAll(typeof(Quick));
 }
 [HarmonyPatch(typeof(Platforms.Steam),"WriteFile"),HarmonyPrefix]
 static bool NoSave(ref Il2CppSystem.Threading.Tasks.Task __result){
    __result=Il2CppSystem.Threading.Tasks.Task.CompletedTask; return false;
 }
 static bool Wait(float delay){
    if(Time.realtimeSinceStartup<next)return true;
    next=Time.realtimeSinceStartup+delay;return false;
 }
 [HarmonyPatch(typeof(GameManager),"Update"),HarmonyPostfix]
 static void Menu(GameManager __instance){
    if(stage==12 && Time.realtimeSinceStartup>=next){
        var session=NetworkSession.Instance;
        log.LogInfo($"Pause check paused={session.IsPaused} scale={Time.timeScale}");
        if(session.IsPaused && Time.timeScale==0) stage=13;
        else if(!session.IsPaused) stage=11;
        next=Time.realtimeSinceStartup+1;
    }
    if(stage>1||__instance.State!=GameManager.eState.MENU||Wait(2))return;
    if(stage++==1){log.LogInfo("Local host");__instance.HostSinglePlayer();}
 }
 [HarmonyPatch(typeof(GameServerLobby),"Update"),HarmonyPostfix]
 static void Lobby(GameServerLobby __instance){
    var g=__instance;
    if(stage==6 && g.uiState!=null && !Wait(4)){log.LogInfo($"Ready={g.uiState.allReady} starting={g.uiState.gameStarting}");if(!g.uiState.gameStarting && g.uiState.GetState(0)==GameServerLobby.eState.READY){stage=7;g.HandleGameStart();}return;}
    if(stage<2||stage>=6||!NetworkSession.InstanceExists||g.uiState==null||Wait(0.65f))return;
    var locals=NetworkSession.Instance.LocalClients;
    if(locals.Cast<Il2CppSystem.Collections.Generic.ICollection<ClientIdentifier>>().Count==0){ NetworkManagerEx.Instance.Transport.AddLocalClient(Keyboard.current);next+=2;return;}
    var c=locals[0];int i=(int)c.PlayerIndex;
    if(i!=0||!g.uiState.connected[i])return;
    var st=g.uiState.GetState(i);
    log.LogInfo($"Lobby {stage} {st} {g.uiState.beastIndex[i]}");
    if(stage==2){g.HandleNavigationCharacterSelectRpc(c);stage++;return;}
    if(stage==3&&st==GameServerLobby.eState.CHARACTER_NAVIGATE){
        for(int v=0;v<3;v++){
            string term=StringManager.GetBeastSkillName(BeastType.Eagle,v);
            string name=I2.Loc.LocalizationManager.GetTranslation(term,true,0,true,false,null,null,true);
            log.LogInfo($"Eagle {v}: {name} ({term})");
            if(name?.Contains("Patient",StringComparison.OrdinalIgnoreCase)==true)variant=v;
        }
        g.HandleCharacterVariantFocusedRpc(c,(int)BeastType.Eagle,variant);
        g.HandleCharacterVariantSelectedRpc(c,(int)BeastType.Eagle,variant);stage++;return;
    }
    if(stage>=4&&g.uiState.beastIndex[i]==(int)BeastType.Eagle && g.uiState.beastVariantIndex[i]==variant){
        ((bool[])AccessTools.Field(typeof(BetterEagle.Plugin),"Chosen").GetValue(null))[0]=true;
        if(st==GameServerLobby.eState.READY){stage=6;next+=3;return;}
        g.HandleNavigationCharacterConfirmRpc(c);stage=5;
    }
 }
 [HarmonyPatch(typeof(GameLobby),"Update"),HarmonyPostfix]
 static void Hall(GameLobby __instance){
    if(stage<4||stage>=10||Wait(2))return;
    var g=__instance;
    log.LogInfo($"Hall {g.ActiveSceneState} {g.PreBattleState.Value} {g.readyState}");
    var p=UnityEngine.Object.FindObjectOfType<Player>();
    if(!p||!p.IsSpawned||!g.AllowUpdates||g.isStarting)return;
    g.OnPlayerReady(p,GameLobbyReadyTrigger.eTriggerType.ENTER_BATTLE);
 }
 [HarmonyPatch(typeof(GameLevel),"Update"),HarmonyPostfix]
 static void Level(GameLevel __instance){
    if(stage==15){
        if(Time.realtimeSinceStartup<next)return;
        try { Run(subject); } catch(Exception e){stage=14;log.LogError(e);}
        return;
    }
    if(stage>=12||!__instance.IsReady||Wait(1))return;
    var p=UnityEngine.Object.FindObjectOfType<Player>();
    if(!p||p.PlayerData==null)return;
    log.LogInfo($"Arena {p.PlayerData.BeastType} {p.PlayerData.BeastVariantIndex} {p.CurrentWeapon?.WeaponClass} shield={p.HasShield}");
    if(stage==11){
        if(System.IO.File.Exists(System.IO.Path.Combine(Paths.GameRootPath,"batch.flag"))){
            subject=p;stage=15;p.SetInvulnerable(true);Time.timeScale=1.5f;return;
        }
        var session=NetworkSession.Instance;
        if(!session.CanPause() || !p.HasShield || p.CurrentWeapon?.WeaponClass!=WeaponClass.Swords)return;
        stage=12;
        session.PauseRpc(session.LocalClients[0],true);
        return;
    }
    if(stage==10){
        stage=11;
        if(!p.HasShield) p.ReceivePickupRpc(PickupType.Shield,10,0,0,p.transform.position,0,-1,false);
        return;
    }
    stage=10;
    if(p.PlayerData.BeastType==BeastType.Eagle && (!p.CurrentWeapon || p.CurrentWeapon.WeaponClass==WeaponClass.Unarmed))
        p.ReceivePickupRpc(PickupType.Sword,123456,0,0,p.transform.position,0,-1,false);
 }
    static Player subject;
    [HarmonyPatch(typeof(Projectile),"Launch"), HarmonyPostfix]
    static void Launched(Projectile __instance){
        var proj=__instance;
        if(stage!=15||!launched||contact||proj.throwerAgent!=subject||proj.pickupType!=weapons[trial])return;
        contact=true;
        log.LogInfo($"Launch {trial} powered={proj.powerThrow} durability={proj.durability}");
        if(trial==7)proj.LandedOnGround(proj.transform.position,true);
        else if(target && !target.IsDead){proj.transform.position=target.transform.position+Vector3.up;proj.HandleTriggerWithAgent(target);}
    }
    static int trial;
    static Enemy target;
    static float started;
    static bool launched, contact;
    static int hp;
    static readonly PickupType[] weapons={PickupType.Sword,PickupType.Sword,PickupType.Mace,PickupType.Mace,PickupType.Spear,PickupType.Spear,PickupType.Sword,PickupType.Sword};
    static void Run(Player p){
        if(trial>=weapons.Length){Time.timeScale=1;stage=14;log.LogInfo("Batch complete");return;}
        var type=weapons[trial];
        var w=p.CurrentWeapon;
        if(!launched){
            if(!target || target.IsDead || !target.IsSpawned || target.IsInvulnerable){
                target=null;
                foreach(var e in UnityEngine.Object.FindObjectsOfType<Enemy>())
                    if(e && e.IsSpawned && !e.IsDead && !e.IsInvulnerable && e.health.Value>0){target=e;break;}
                if(!target)return;
            }
            if(w?.pickupData?.pickupType!=type){
                p.ReceivePickupRpc(type,123456,0,0,p.transform.position,0,-1,false);
                next=Time.realtimeSinceStartup+0.5f;return;
            }
            target.health.Value=(trial%2==1 && trial<6)?1:200;
            hp=target.health.Value;
            if(trial!=6)p.ApplyPowerThrow(2f);
            var delta=target.transform.position-p.transform.position;
            delta.y=0;
            p.throwAimDirection.Value=delta.normalized;
            launched=true;contact=false;started=Time.time;
            log.LogInfo($"CASE {trial} {type} hp={hp} starting");
            p.ExecuteThrow(w,NetworkAgent.eAttackMode.ThrowWeapon);
            return;
        }
        if(Time.time-started<2.4f)return;
        int drops=0;
        var items=PickupManager.Instance.activePickups;
        for(int j=0;j<items.Count;j++){
            var d=items[j]?.pickupData;
            if(d!=null && d.pickupType==type && d.durability>=123445 && d.durability<=123456){drops++;log.LogInfo($"Drop id={items[j].NetworkObjectId} durability={d.durability} pos={items[j].transform.position}");}
        }
        log.LogInfo($"RESULT {trial} {type} held={w?.pickupData?.pickupType} durability={w?.pickupData?.durability} contact={contact} hp={(target?target.health.Value:-1)} drops={drops}");
        trial++;launched=false;next=Time.realtimeSinceStartup+0.6f;
    }

    [HarmonyPatch(typeof(NetworkAgent),"EmbedProjectile"),HarmonyPrefix]
    static void Embed(Projectile __0){log.LogInfo($"Embed {__0.durability} frame={Time.frameCount}");}
    [HarmonyPatch(typeof(NetworkAgent),"EmbedWeaponRpc"),HarmonyPrefix]
    static void EmbedRpc(int __3){log.LogInfo($"EmbedRpc {__3} frame={Time.frameCount}");}
    [HarmonyPatch(typeof(PickupManager),"SpawnPickup"),HarmonyPrefix]
    static void Spawn(int __3){if(__3>123400 && __3<123500)log.LogInfo($"Spawn {__3} frame={Time.frameCount}");}
    [HarmonyPatch(typeof(PickupManager),"CreatePickupRpc"),HarmonyPrefix]
    static void Create(int __3){if(__3>123400 && __3<123500)log.LogInfo($"Create {__3} frame={Time.frameCount}");}
    [HarmonyPatch(typeof(Projectile),"DealDamage"),HarmonyPostfix]
    static void Damage(Projectile __instance){if(__instance.powerThrow)log.LogInfo($"Damage {__instance.durability} frame={Time.frameCount}");}
    [HarmonyPatch(typeof(Projectile),"HandleTriggerWithAgent"),HarmonyPostfix]
    static void End(Projectile __instance){if(__instance.powerThrow)log.LogInfo($"End {__instance.durability} frame={Time.frameCount}");}
}
