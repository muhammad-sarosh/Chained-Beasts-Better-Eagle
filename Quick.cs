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
 static int stage;
 static float next, snapshot;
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
    if(stage>=5 && Time.realtimeSinceStartup>snapshot){
        snapshot=Time.realtimeSinceStartup+5;
        log.LogInfo($"State {__instance.State} stage={stage} scale={Time.timeScale}");
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Paths.GameRootPath,"check.png"));
    }
    if(stage>1||__instance.State!=GameManager.eState.MENU||Wait(2))return;
    if(stage++==1){log.LogInfo("Local host");__instance.HostLocalServer();}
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
        g.HandleCharacterVariantFocusedRpc(c,(int)BeastType.Eagle,0);
        g.HandleCharacterVariantSelectedRpc(c,(int)BeastType.Eagle,0);stage++;return;
    }
    if(stage>=4&&g.uiState.beastIndex[i]==(int)BeastType.Eagle){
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
    if(stage>=10||!__instance.IsReady||Wait(1))return;
    var p=UnityEngine.Object.FindObjectOfType<Player>();
    if(!p||p.PlayerData==null)return;
    log.LogInfo($"Arena {p.PlayerData.BeastType} {p.PlayerData.BeastVariantIndex} {p.CurrentWeapon?.WeaponClass}");
    stage=10;
 }
}
