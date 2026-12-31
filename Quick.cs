using UnityEngine.InputSystem.LowLevel;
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
    // Only the manual harness reveals a window. SW_SHOWNOACTIVATE leaves
    // the foreground application alone until the tester clicks the game.
    static class Preview {
        delegate bool Visitor(IntPtr window,IntPtr state);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool EnumWindows(Visitor visitor,IntPtr state);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr window,out int id);
        [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int GetClassName(IntPtr window,System.Text.StringBuilder name,int size);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool ShowWindowAsync(IntPtr window,int mode);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr window);
        static IntPtr handle;
        public static void Set(bool show){
            if(handle==IntPtr.Zero){
                EnumWindows((window,unused)=>{
                    GetWindowThreadProcessId(window,out int id);
                    if(id!=Environment.ProcessId)return true;
                    var name=new System.Text.StringBuilder(128);
                    GetClassName(window,name,128);
                    if(name.ToString()!="UnityWndClass")return true;
                    handle=window;
                    return false;
                },IntPtr.Zero);
            }
            if(handle!=IntPtr.Zero && IsWindowVisible(handle)!=show)ShowWindowAsync(handle,show?4:0);
        }
    }
 static readonly SkillType[] eagleSkills={SkillType.Beast_Eagle_Lv1,SkillType.Beast_Eagle_Lv2,SkillType.Beast_Eagle_Lv3};
 static int cycle;
 static bool checkedNonkill;
 static readonly string[] names={"Lethal","Silent","Patient"};
 static void Switch(Player p,int v){
    if(!p || !p.IsServer || !p.IsSpawned || p.PlayerIndex!=0 || p.PlayerData?.BeastType!=BeastType.Eagle)return;
    if(p.PlayerData.BeastVariantIndex!=v){
        p.AttackEffects.CancelTimedEffect(NetworkAttackEffects.eType.PowerThrow);
        AccessTools.Method(typeof(BetterEagle.Plugin).Assembly.GetType("BetterEagle.Skills"),"Clear").Invoke(null,null);
        var data=p.PlayerData;
        data.SetBeastType(BeastType.Eagle,v);
        foreach(var skill in eagleSkills){
            int count=data.HasSkill(skill);
            if(skill!=eagleSkills[v] && count>0)data.RemoveSkill(skill,count);
        }
        if(data.HasSkill(eagleSkills[v])==0)data.AddSkill(eagleSkills[v],1);
        p.OnPlayerDataChanged(data);
        log.LogInfo($"Active skills {p.HasSkill(eagleSkills[0])}/{p.HasSkill(eagleSkills[1])}/{p.HasSkill(eagleSkills[2])}");
    }
    variant=p.PlayerData.BeastVariantIndex;
    log.LogInfo($"Test switch requested={v} actual={variant} held={p.CurrentWeapon?.pickupData?.pickupType} shield={p.HasShield}");
 }
 static void Keys(){
    var kb=Keyboard.current;
    if(kb==null || stage!=13 || Application.isBatchMode)return;
    for(int v=0;v<3;v++)
        if(kb[(Key)((int)Key.F1+v)].wasPressedThisFrame && UnityEngine.Object.FindObjectOfType<GameLevel>())
            Switch(UnityEngine.Object.FindObjectOfType<Player>(),v);
 }
 [HarmonyPatch(typeof(Projectile),"EmbedInTarget"),HarmonyPrefix]
 static void EmbedTrace(Projectile __instance,WeaponEmbedTarget __1){
    if(stage==13 && __instance.throwerAgent && __instance.throwerAgent.TryCast<Player>())
        log.LogInfo($"Embed {__instance.pickupType} powered={__instance.powerThrow} target={__1?.name} shield={__1?.isShield} agent={__1?.GetComponentInParent<NetworkAgent>()?.name}");
 }
 [HarmonyPatch(typeof(NetworkAgent),"ReceivePickupRpc"),HarmonyPrefix]
 static void PickupTrace(NetworkAgent __instance,PickupType __0){
    if(stage==13 && __instance.TryCast<Player>())log.LogInfo($"Pickup t={Time.time:F2} incoming={__0} held={__instance.CurrentWeapon?.pickupData?.pickupType}");
 }
 public sealed class Banner:MonoBehaviour {
    public Banner(IntPtr ptr):base(ptr){}
    void OnGUI(){
        if(stage!=13 || !UnityEngine.Object.FindObjectOfType<GameLevel>())return;
        GUI.Box(new Rect(Screen.width/2-178,6,356,28),$"F1 Lethal    F2 Silent    F3 Patient     |    {names[variant]} Eagle");
    }
 }
 static int stage, variant=2;
 static float next;
 static BepInEx.Logging.ManualLogSource log;
 public override void Load(){
    if (!System.IO.File.Exists(System.IO.Path.Combine(Paths.GameRootPath,"quick-test.flag"))) return;
    log=Log;
    AccessTools.Field(typeof(BetterEagle.Plugin),"Diagnostics").SetValue(null,AccessTools.Field(typeof(BetterEagle.Plugin),"Logger").GetValue(null));
    if(Application.isBatchMode)Application.targetFrameRate=90;
    else {Application.runInBackground=true; Preview.Set(false); AddComponent<Banner>();}
    new Harmony("local.eagletest").PatchAll(typeof(Quick));
 }
 [HarmonyPatch(typeof(Platforms.Steam),"WriteFile"),HarmonyPrefix]
 static bool NoSave(ref Il2CppSystem.Threading.Tasks.Task __result){
    __result=Il2CppSystem.Threading.Tasks.Task.CompletedTask; return false;
 }
 [HarmonyPatch(typeof(GameManager),"OnApplicationQuit"),HarmonyPrefix]
 static void OnExit()=>StopRumble();
 [HarmonyPatch(typeof(GameManager),"QuitToMenu"),HarmonyPrefix]
 static void StopRumble(){
    if(!Application.isBatchMode && Gamepad.current!=null)Gamepad.current.ResetHaptics();
 }
 static int lastCount=-1;
 static Gamepad Preferred(){
    if(pad!=null)return pad;
    var pads=Gamepad.all;
    var current=Gamepad.current;
    if(lastCount!=pads.Count){
        lastCount=pads.Count;
        log.LogInfo($"Gamepads={lastCount}, current={current?.displayName}, focus={Application.isFocused}");
    }
    if(current!=null && current.added && current.enabled)return current;
    for(int i=0;i<pads.Count;i++)if(pads[i].enabled)return pads[i];
    return null;
 }
 static float nextDeviceCheck;
 static IntPtr lastDevice;
 static void CheckController(){
    if(stage<2 || Time.realtimeSinceStartup<nextDeviceCheck || !NetworkSession.InstanceExists)return;
    nextDeviceCheck=Time.realtimeSinceStartup+1;
    var locals=NetworkSession.Instance.LocalClients;
    if(locals.Cast<Il2CppSystem.Collections.Generic.ICollection<ClientIdentifier>>().Count!=1)return;
    var c=locals[0];
    var pad=Preferred();
    if(pad==null || !pad.added || !pad.enabled){lastDevice=IntPtr.Zero;return;}
    var input=GameInput.GetClientInput(c);
    if(input==null)return;
    var user=input.TryCast<GameInput.LocalUser>();
    if(user==null){
        if(lastDevice!=pad.Pointer)log.LogInfo($"Global input device={input.Device?.displayName}, assigned={GameInput.GetClientDevice(c)?.displayName}");
        lastDevice=pad.Pointer;
        return;
    }
    if(GameInput.GetClientDevice(c)?.Pointer!=pad.Pointer || user.Device?.Pointer!=pad.Pointer){
        log.LogInfo($"P1 switching from {GameInput.GetClientDevice(c)?.displayName} to {pad.displayName}");
        user.ReassignDevice(pad);
        GameInput.assignedDevices[c]=pad;
        GameInput.clientsAwaitingDeviceReplacement?.Remove(c);
    }
    if(lastDevice!=pad.Pointer && GameInput.GetClientDevice(c)?.Pointer==pad.Pointer && user.Device?.Pointer==pad.Pointer){
        log.LogInfo($"P1 input verified: {pad.displayName} ({pad.layout})");
        lastDevice=pad.Pointer;
    }
 }
 static bool Wait(float delay){
    if(Time.realtimeSinceStartup<next)return true;
    next=Time.realtimeSinceStartup+delay;return false;
 }
 [HarmonyPatch(typeof(GameManager),"Update"),HarmonyPostfix]
 static void Menu(GameManager __instance){
    if(stage==14 && Application.isBatchMode){
        stage=19;
        next=Time.realtimeSinceStartup+20;
        Time.timeScale=1;
        __instance.QuitToMenu(GameManager.eQuitToMenuReason.QUIT_BUTTON);
        return;
    }
    if(stage==19 && Application.isBatchMode){
        if(__instance.State==GameManager.eState.MENU || Time.realtimeSinceStartup>next){
            stage=20;
            log.LogInfo($"Hidden shutdown from {__instance.State}");
            Application.Quit();
        }
        return;
    }
    if(!Application.isBatchMode && stage<13)Preview.Set(false);
    CheckController();
    Keys();
    if(stage==12 && Time.realtimeSinceStartup>=next){
        var session=NetworkSession.Instance;
        log.LogInfo($"Pause check paused={session.IsPaused} scale={Time.timeScale}");
        if(session.IsPaused && Time.timeScale==0){
            stage=13;
            if(!Application.isBatchMode)Preview.Set(true);
        }
        else if(!session.IsPaused) stage=11;
        next=Time.realtimeSinceStartup+1;
    }
    if(stage>1||__instance.State!=GameManager.eState.MENU||Wait(2))return;
    if(stage++==1){
        if(barca){
            var opts=SROptions.Current;
            opts.disableDebugDaySnapshots=true;
            opts.forceStartingDay=GladiatorConsts.GetDaysPerAct(EnemyAct.Carthage_0);
            opts.enemyAct=EnemyAct.Carthage_0;
            opts.forceBossType=EnemyType.BigBoss_Rhino;
            log.LogInfo($"Barca day={opts.ForceStartingDay} act={opts.ForceAct} boss={opts.ForceBossType}");
        }
        if(Application.isBatchMode)pad=InputSystem.AddDevice("Gamepad","ArenaPad",null).Cast<Gamepad>();
        __instance.HostLocalServer();
    }
 }
 [HarmonyPatch(typeof(RunDataManager),"StartNewRunRpc"),HarmonyPrefix]
 static void BarcaStart(ref int __6,ref int __7){
    if(!barca)return;
    __6=GladiatorConsts.GetDaysPerAct(EnemyAct.Carthage_0);
    __7=0;
 }
 [HarmonyPatch(typeof(RunDataManager),"StartNewRunRpc"),HarmonyPostfix]
 static void BarcaRun(RunDataManager __instance){
    if(!barca)return;
    int last=GladiatorConsts.GetDaysPerAct(EnemyAct.Carthage_0)-1;
    log.LogInfo($"Barca run completed={__instance.completedLevels} last={last}");
    __instance.completedLevels=last;
    __instance.runStartCompletedLevels=last;
    log.LogInfo($"Barca scene {GladiatorConsts.GetNextArenaLevelSceneName()}");
 }
 [HarmonyPatch(typeof(GameServerLobby),"Update"),HarmonyPostfix]
 static void Lobby(GameServerLobby __instance){
    var g=__instance;
    if(stage>=14 && stage<40)return;
    if(stage==13 && g.IsServer && g.uiState!=null && g.uiState.connected[0] && !g.uiState.gameStarting && g.uiState.GetState(0)==GameServerLobby.eState.READY && !Wait(1)){
        if(g.uiState.beastIndex[0]!=(int)BeastType.Eagle)return;
        variant=g.uiState.beastVariantIndex[0];
        stage=7;
        g.HandleGameStart();
        return;
    }
    if(stage==6 && Array.IndexOf(Environment.GetCommandLineArgs(),"-rosterTest")<0 && g.uiState!=null && !Wait(4)){log.LogInfo($"Ready={g.uiState.allReady} starting={g.uiState.gameStarting}");if(!g.uiState.gameStarting && g.uiState.GetState(0)==GameServerLobby.eState.READY){stage=7;g.HandleGameStart();}return;}
    if(stage<2||(stage>=6 && Array.IndexOf(Environment.GetCommandLineArgs(),"-rosterTest")<0)||!NetworkSession.InstanceExists||g.uiState==null||Wait(0.65f))return;
    var locals=NetworkSession.Instance.LocalClients;
    if(locals.Cast<Il2CppSystem.Collections.Generic.ICollection<ClientIdentifier>>().Count==0){ NetworkManagerEx.Instance.Transport.AddLocalClient((InputDevice)Preferred() ?? Keyboard.current);next+=2;return;}
    var c=locals[0];int i=(int)c.PlayerIndex;
    if(i!=0||!g.uiState.connected[i])return;
    var st=g.uiState.GetState(i);
    log.LogInfo($"Lobby {stage} {st} {g.uiState.beastIndex[i]}");
    if(Array.IndexOf(Environment.GetCommandLineArgs(),"-eagleLobby")>=0){stage=31;Preview.Set(true);return;}
    if(stage==2){g.HandleNavigationCharacterSelectRpc(c);stage++;return;}
    if(stage>=3 && Array.IndexOf(Environment.GetCommandLineArgs(),"-rosterTest")>=0){
        var page=g.ui.pages[0];
        if(stage==3){
            foreach(var opt in page.characterOptions)log.LogInfo($"Picker {opt.beastType} {opt.transform.localPosition} {opt.transform.parent.name} {opt.transform.Cast<RectTransform>().rect}");
            g.HandleCharacterVariantFocusedRpc(c,1,0);next+=2;
        }
        log.LogInfo($"Picker stage={stage} nav={g.uiState.navBeastIndex[i]} v={g.uiState.navBeastVariantIndex[i]}");
        log.LogInfo($"Preview {page.characterName.GetComponent<TMPro.TMP_Text>().text} columns={page.characterOptions[0].transform.parent.GetComponentsInChildren<UIGameServerLobbyCharacter>().Length} description={page.characterDescription.GetComponent<TMPro.TMP_Text>().text.Replace("\n"," / ")}");
        bool merged=(bool)AccessTools.Field(typeof(BetterEagle.Plugin),"Replace").GetValue(null);
        if(stage==4 && !merged){
            stage=40;
        }
        if(stage>=40){
            var path=new[]{eNavigation.Right,eNavigation.Right,eNavigation.Left,eNavigation.Left,eNavigation.Left,eNavigation.Right,eNavigation.Right};
            if(stage>40){
                int expected=new[]{1,0,1,1,2,1,1}[stage-41];
                bool better=stage==41 || stage==43 || stage==47;
                bool actual=page.characterName.GetComponent<TMPro.TMP_Text>().text.StartsWith("Better ");
                if(g.uiState.navBeastIndex[i]!=expected || better!=actual)log.LogError($"Navigation mismatch at {stage}");
            }
            if(stage<47){g.HandleNavigationRpc(c,(int)path[stage-40]);stage++;return;}
            stage=5;
        }
        if(stage==5)g.HandleNavigationRpc(c,(int)eNavigation.Down);
        if(stage==6)g.HandleNavigationRpc(c,(int)eNavigation.Up);
        if(stage==7)g.HandleNavigationRpc(c,(int)eNavigation.Down);
        if(stage==8)g.HandleNavigationRpc(c,(int)eNavigation.Down);
        if(stage==9){
            var button=page.GetNavigationBeastPage(1,2).Cast<UIGameServerLobbyCharacterVariant>();
            log.LogInfo($"Test button={button.GetComponentInParent<UIGameServerLobbyCharacter>().name} v={button.beastVariantIndex}");
            button.HandleSelectedInternal(c);
        }
        if(stage==10)log.LogInfo($"Confirmed {st} {g.uiState.beastVariantIndex[i]}");
        log.LogInfo($"Choice={((bool[])AccessTools.Field(typeof(BetterEagle.Plugin),"Chosen").GetValue(null))[0]} text={page.characterName.GetComponent<TMPro.TMP_Text>()?.text}");
        if(stage==10){stage=31;Application.Quit();}else stage++;
        return;
    }
    if(stage==3&&st==GameServerLobby.eState.CHARACTER_NAVIGATE){
        for(int v=0;v<3;v++){
            string term=StringManager.GetBeastSkillName(BeastType.Eagle,v);
            string name=I2.Loc.LocalizationManager.GetTranslation(term,true,0,true,false,null,null,true);
            log.LogInfo($"Eagle {v}: {name} ({term})");
            if(name?.Contains("Patient",StringComparison.OrdinalIgnoreCase)==true)variant=v;
        }
        var flag=System.IO.Path.Combine(Paths.GameRootPath,"batch.flag");
        if(System.IO.File.Exists(flag))variant=int.Parse(System.IO.File.ReadAllText(flag));
        if(crossbow || mace)variant=0;
        if(variant==30){mountCheck=true;probe=true;variant=0;}
        if(variant==29){grab=true;probe=true;variant=0;}
        if(variant==28){creditTest=true;probe=true;variant=0;}
        if(variant==27){archery=true;probe=true;variant=0;}
        if(variant==26){special=true;probe=true;variant=0;trial=3;log.LogInfo("Grapple tests only");}
        if(variant==25){cadence=true;probe=true;variant=0;}
        if(variant==24){special=true;probe=true;variant=0;}
        if(variant==23){measure=true;variant=0;}
        if(variant==22){swapTest=true;variant=2;}
        if(variant==21){executionTest=true;variant=0;}
        if(variant==20){probe=true;variant=0;}
        if(variant>=10){physical=true;variant=(variant-10+1)%3;}
        g.HandleCharacterVariantFocusedRpc(c,(int)BeastType.Eagle,variant);
        stage++;return;
    }
    if(stage==4 && st==GameServerLobby.eState.CHARACTER_NAVIGATE){
        bool merged=(bool)AccessTools.Field(typeof(BetterEagle.Plugin),"Replace").GetValue(null);
        if(!merged)g.HandleNavigationRpc(c,(int)eNavigation.Right);
        stage=5;return;
    }
    if(stage==5 && st==GameServerLobby.eState.CHARACTER_NAVIGATE){
        log.LogInfo($"Submitting {g.ui.pages[0].characterName.GetComponent<TMPro.TMP_Text>().text}");
        g.HandleSubmit(c);return;
    }
    if(stage>=4&&g.uiState.beastIndex[i]==(int)BeastType.Eagle && g.uiState.beastVariantIndex[i]==variant){
        log.LogInfo($"Selected {g.ui.pages[0].characterName.GetComponent<TMPro.TMP_Text>().text}");
        if(st==GameServerLobby.eState.READY){stage=6;next+=3;return;}
        g.HandleNavigationCharacterConfirmRpc(c);stage=5;
    }
 }
 [HarmonyPatch(typeof(GameLobby),"Update"),HarmonyPostfix]
 static void Hall(GameLobby __instance){
    if(Array.IndexOf(Environment.GetCommandLineArgs(),"-rosterTest")>=0||stage<4||stage>=10||Wait(2))return;
    var g=__instance;
    log.LogInfo($"Hall {g.ActiveSceneState} {g.PreBattleState.Value} {g.readyState}");
    var p=UnityEngine.Object.FindObjectOfType<Player>();
    if(!p||!p.IsSpawned||!g.AllowUpdates||g.isStarting)return;
    g.OnPlayerReady(p,GameLobbyReadyTrigger.eTriggerType.ENTER_BATTLE);
 }
 [HarmonyPatch(typeof(GameLevel),"Update"),HarmonyPostfix]
 static void Level(GameLevel __instance){
    if(stage==21){
        try{SwapTrial(subject);}catch(Exception ex){stage=14;log.LogError(ex);}
        return;
    }
    if(stage==18){
        try{ExecutionTrial(subject);}catch(Exception ex){stage=14;log.LogError(ex);}
        return;
    }
    if(stage==17){
        try{if(mountCheck)MountCheck(subject);else if(grab)Grab(subject);else if(creditTest)CreditTest(subject);else if(archery)Archery(subject);else if(cadence)Cadence(subject);else if(special)Special(subject);else if(measure)Measure(subject);else Probe(subject);}catch(Exception ex){stage=14;log.LogError(ex);}
        return;
    }
    if(stage==16){
        try{Arena(subject);}catch(Exception ex){stage=14;log.LogError(ex);}
        return;
    }
    if(stage==15){
        if(trial==0 && blockChecked && !guarding && Time.time-blockTime>1.5f && subject.powerThrowPFX){
            foreach(var fx in subject.powerThrowPFX.GetComponentsInChildren<ParticleSystem>(true))
                if(fx.name=="EagleEye"){
                    eyeFrames++;
                    if(!fx.isPaused || fx.particleCount==0)eyeGaps++;
                }
        }
        if(Time.realtimeSinceStartup<next)return;
        try { Run(subject); } catch(Exception e){stage=14;log.LogError(e);}
        return;
    }
    if(stage>=12||!__instance.IsReady||Wait(1))return;
    var p=UnityEngine.Object.FindObjectOfType<Player>();
    if(!p||p.PlayerData==null)return;
    if(barca){
        log.LogInfo($"Completed levels={NetworkSession.Instance.runDataManager.CompletedLevels} rhinos={UnityEngine.Object.FindObjectsOfType<Rhino>().Length}");
        foreach(var e in UnityEngine.Object.FindObjectsOfType<Enemy>())log.LogInfo($"Boss check {e.MyEnemyType}");
    }
    var enabled=AccessTools.Method(typeof(BetterEagle.Plugin).Assembly.GetType("BetterEagle.Skills"),"Enabled").Invoke(null,new object[]{p});
    log.LogInfo($"Arena Better Eagle enabled={enabled}");
    log.LogInfo($"Arena {p.PlayerData.BeastType} {p.PlayerData.BeastVariantIndex} {p.CurrentWeapon?.WeaponClass} shield={p.HasShield}");
    if(stage==11){
        if(System.IO.File.Exists(System.IO.Path.Combine(Paths.GameRootPath,"batch.flag"))){
            if(swapTest)CheckRosterModes(p);
            if(variant==2)weapons[11]=PickupType.Barrel;
            subject=p;stage=swapTest?21:executionTest?18:(probe||measure)?17:physical?16:15;deadline=Time.time+50;p.SetInvulnerable(true);Time.timeScale=(measure||special)?3f:1.5f;return;
        }
        var session=NetworkSession.Instance;
        if(!session.CanPause())return;
        if(crossbow || mace){
            if(p.CurrentWeapon?.pickupData?.pickupType!=testWeapon)return;
            p.ApplyPowerThrow(4);
            log.LogInfo($"{testWeapon} equipped powered={p.IsEffectActive(NetworkAttackEffects.eType.PowerThrow)}");
        }else if(!p.HasShield || p.CurrentWeapon?.WeaponClass!=WeaponClass.Swords)return;
        stage=12;
        session.PauseRpc(session.LocalClients[0],true);
        return;
    }
    if(stage==10){
        stage=11;
        if(!crossbow && !mace && !p.HasShield) p.ReceivePickupRpc(PickupType.Shield,10,0,0,p.transform.position,0,-1,false);
        return;
    }
    stage=10;
    if(p.PlayerData.BeastType==BeastType.Eagle && (!p.CurrentWeapon || p.CurrentWeapon.WeaponClass==WeaponClass.Unarmed))
        p.ReceivePickupRpc(testWeapon,123456,0,0,p.transform.position,0,-1,false);
 }
    [HarmonyPatch(typeof(Player),"PerformBackstabActions"), HarmonyPostfix]
    static void Backstab(Player __instance){
        if(stage==16 && __instance==subject)log.LogInfo("Player backstab actions");
    }
    static bool barca => Array.IndexOf(Environment.GetCommandLineArgs(),"-eagleBarca")>=0;
    static bool mace => !Application.isBatchMode && Array.IndexOf(Environment.GetCommandLineArgs(),"-eagleMace")>=0;
    static PickupType testWeapon => mace?PickupType.Mace:crossbow?PickupType.Crossbow:PickupType.Sword;
    static bool crossbow => !Application.isBatchMode && Array.IndexOf(Environment.GetCommandLineArgs(),"-eagleCrossbow")>=0;
    static bool swapTest;
    static int swapCase;
    [HarmonyPatch(typeof(Sonity.SoundEvent),"Play",new Type[]{typeof(Transform)}),HarmonyPrefix]
    static void PickupAudio(Sonity.SoundEvent __instance){
        if(__instance.name.Contains("WeaponPickup"))log.LogInfo($"Pickup clip {__instance.name} frame={Time.frameCount}");
    }
    static Vector3? arrivalFeet;
    static readonly PickupType[] incoming={PickupType.Sword,PickupType.Spear,PickupType.Sword,PickupType.Mace};
    static readonly PickupType[] replacement={PickupType.Spear,PickupType.Mace,PickupType.Sword,PickupType.Spear};
    // Exercise client choice and host eligibility with independent settings.
    // This runs inside the isolated single-player test, without a network peer.
    static void CheckRosterModes(Player p){
        var plugin=typeof(BetterEagle.Plugin);
        var picker=plugin.Assembly.GetType("BetterEagle.Picker");
        var merge=AccessTools.Field(plugin,"Replace");
        var choices=(bool[])AccessTools.Field(plugin,"Chosen").GetValue(null);
        var focus=(bool[])AccessTools.Field(picker,"focus").GetValue(null);
        var select=AccessTools.Method(picker,"Select");
        var enabled=AccessTools.Method(plugin.Assembly.GetType("BetterEagle.Skills"),"Enabled");
        int i=p.PlayerIndex;
        var client=NetworkSession.Instance.LocalClients[0];
        bool old=(bool)merge.GetValue(null), selected=choices[i], focused=focus[i];
        try{
            foreach(bool host in new[]{false,true})
                foreach(bool merged in new[]{false,true})
                    foreach(bool better in new[]{false,true}){
                        merge.SetValue(null,merged);
                        focus[i]=better;
                        select.Invoke(null,new object[]{client,(int)BeastType.Eagle});
                        merge.SetValue(null,host);
                        bool active=(bool)enabled.Invoke(null,new object[]{p});
                        if(active!=(merged || better))throw new Exception($"Roster mismatch {host}/{merged}/{better}");
                    }
            log.LogInfo("Roster matrix passed");
        }finally{merge.SetValue(null,old);choices[i]=selected;focus[i]=focused;}
    }
    static void SwapTrial(Player p){
        if(Time.time>deadline){stage=14;log.LogError($"Swap timeout case={swapCase} step={step}");return;}
        var type=incoming[swapCase];
        var other=replacement[swapCase];
        int durability=123456+100*swapCase;
        // Compare to the player at arrival, before a subsequent hit can move them.
        if(step==2 && !arrivalFeet.HasValue){
            var recall=typeof(BetterEagle.Plugin).Assembly.GetType("BetterEagle.Recall");
            var flights=(System.Collections.IEnumerable)AccessTools.Field(recall,"flights").GetValue(null);
            foreach(var flight in flights)
                if((bool)AccessTools.Field(flight.GetType(),"Falling").GetValue(flight))arrivalFeet=p.transform.position;
        }
        if(type==PickupType.Mace && contact && step>0 && Time.time-started<.9f){
            var visual=GameObject.Find("Better Eagle return");
            if(visual){
                foreach(var fx in visual.GetComponentsInChildren<ParticleSystem>())
                    log.LogInfo($"Flight effect {fx.name} t={Time.time-started:F2} playing={fx.isPlaying} count={fx.particleCount}");
                float bottom=float.PositiveInfinity;
                foreach(var r in visual.GetComponentsInChildren<MeshRenderer>())bottom=Mathf.Min(bottom,r.bounds.min.y);
                log.LogInfo($"Mace sample t={Time.time-started:F3} y={visual.transform.position.y:F3} bottom={bottom:F3} floor={p.transform.position.y:F3}");
            }
        }
        if(Time.time<due)return;
        if(step==0){
            target=null;
            foreach(var e in UnityEngine.Object.FindObjectsOfType<Enemy>())
                if(e && e.IsSpawned && !e.IsDeadOrDying && !e.IsPlayerTeam && !e.IsInvulnerable){target=e;break;}
            if(!target)return;
            if(target.HasShield)target.UnequipShield();
            if(p.CurrentWeapon?.pickupData?.pickupType!=type || p.CurrentWeapon?.pickupData?.durability!=durability){
                p.ReceivePickupRpc(type,durability,0,0,p.transform.position,0,-1,false);
                due=Time.time+.4f;return;
            }
            target.health.Value=100;
            var delay=AccessTools.Field(panel,"Delay").GetValue(null);
            AccessTools.Method(delay.GetType(),"Set").Invoke(delay,new object[]{swapCase==1?0f:.65f});
            var duration=AccessTools.Field(panel,"Fast").GetValue(null);
            AccessTools.Method(duration.GetType(),"Set").Invoke(duration,new object[]{.5f});
            p.ApplyPowerThrow(4);
            p.throwAimDirection.Value=(target.transform.position-p.transform.position).normalized;
            step=1;contact=false;
            p.ExecuteThrow(p.CurrentWeapon,NetworkAgent.eAttackMode.ThrowWeapon);
            return;
        }
        if(step==1){
            if(!contact)return;
            log.LogInfo($"Swap {swapCase} giving={other} elapsed={Time.time-started:F2}");
            p.ReceivePickupRpc(other,500000+swapCase,0,0,p.transform.position,0,-1,false);
            step=2;due=Time.time+1.8f;return;
        }
        var held=p.CurrentWeapon?.pickupData;
        int count=0;
        float distance=-1;
        var items=PickupManager.Instance.activePickups;
        for(int i=0;i<items.Count;i++){
            var d=items[i]?.pickupData;
            if(d==null || d.pickupType!=type || d.durability!=durability-1)continue;
            count++;
            distance=Vector3.Distance(items[i].transform.position,arrivalFeet.Value);
            log.LogInfo($"Landing {swapCase} y={items[i].transform.position.y:F2} feet={arrivalFeet.Value.y:F2}");
        }
        log.LogInfo($"Swap result {swapCase} held={held?.pickupType}/{held?.durability} ground={type}/{durability-1} copies={count} distance={distance:F2}");
        arrivalFeet=null;
        if(++swapCase==incoming.Length){stage=14;log.LogInfo("Swap complete");return;}
        step=0;due=Time.time+.4f;
    }
    [HarmonyPatch(typeof(Player),"OnBattleEventActor"),HarmonyPostfix]
    static void ObserveKill(Player __instance,BattleEventData __0){
        if(!Application.isBatchMode || __0?.damageEvents==null)return;
        for(int i=0;i<__0.damageEvents.Count;i++){
            var hit=__0.damageEvents[i];
            if(hit?.hitObject && (hit.killingBlow || hit.startsExecution || hit.missionKillCredit))
                log.LogInfo($"Battle P{__instance.PlayerIndex+1} actor={__0.actor==__instance} type={__0.eventType} pickup={__0.pickupType} victim={hit.hitObject.name} kill={hit.killingBlow} mission={hit.missionKillCredit} exec={hit.startsExecution} count={__0.KillCount}");
        }
    }
    static bool executionTest,executed,waitingForExecution;
    [HarmonyPatch(typeof(Player),"CompleteExecution"),HarmonyPostfix]
    static void Finished(Player __instance,Enemy __0){
        if(stage==18 && __instance==subject && __0==target)executed=true;
    }
    static void ExecutionTrial(Player p){
        if(Time.time>deadline){stage=14;log.LogError($"Execution timeout step={step}");return;}
        if(Time.time<due)return;
        var power=NetworkAttackEffects.eType.PowerThrow;
        if(step==0){
            target=null;
            foreach(var e in UnityEngine.Object.FindObjectsOfType<Enemy>()){
                if(!e || !e.IsSpawned || e.IsDead || e.IsPlayerTeam || e.IsInvulnerable || e.IsReadyForExecution)continue;
                target=e;
                if(e.MyEnemyType.ToString().Contains("Boss"))break;
            }
            if(!target)return;
            if(!p.CurrentWeapon || p.CurrentWeapon.pickupData.pickupType!=PickupType.Sword){
                p.ReceivePickupRpc(PickupType.Sword,123456,0,0,p.transform.position,0,-1,false);
                due=Time.time+.5f;return;
            }
            if(target.HasShield)target.UnequipShield();
            forward=p.agentModel.transform.forward;
            target.TeleportBody(p.transform.position+forward*3,Quaternion.LookRotation(forward));
            target.health.Value=1;
            p.ApplyPowerThrow(4);
            p.throwAimDirection.Value=forward;
            waitingForExecution=false;
            step=1;due=Time.time+1.6f;
            p.ExecuteThrow(p.CurrentWeapon,NetworkAgent.eAttackMode.ThrowWeapon);
            return;
        }
        if(step==1){
            if(!target || !waitingForExecution){step=0;return;}
            log.LogInfo($"Target alive={!target.IsDead} hp={target.health.Value} canExecute={p.CanExecuteAgent(target)} state={target.IsReadyForExecution} group={target.IsReadyForGroupExecution}");
            if(target.IsDead){step=0;return;}
            log.LogInfo($"Execution ready={target.name} charged={p.IsEffectActive(power)}");
            if(!p.IsEffectActive(power)){log.LogError("Missing early reward");stage=14;return;}
            // Spend the entitlement without damaging the waiting enemy.
            var skills=typeof(BetterEagle.Plugin).Assembly.GetType("BetterEagle.Skills");
            var state=AccessTools.Method(skills,"Get").Invoke(null,new object[]{p});
            AccessTools.Field(state.GetType(),"Stored").SetValue(state,false);
            p.AttackEffects.CancelTimedEffect(power);
            p.TeleportBody(target.transform.position-forward,Quaternion.LookRotation(forward));
            step=2;due=Time.time+.3f;return;
        }
        if(step==2){
            if(!target){log.LogError("Execution target lost");stage=14;return;}
            log.LogInfo($"Executing with charged={p.IsEffectActive(power)} canExecute={p.CanExecuteAgent(target)}");
            step=3;due=Time.time+5;
            p.ExecuteAgent(target);
            return;
        }
        if(p.IsExecuting)return;
        log.LogInfo($"Execution result completed={executed} duplicate={p.IsEffectActive(power)}");
        stage=14;
    }
    static bool cadence,heldAttack;
    static float tap;
    [HarmonyPatch(typeof(Weapon),"TriggerCooldown"),HarmonyPrefix]
    static void TimedAttack(Weapon __instance){
        if(cadence && stage==17 && __instance.holderAgent==subject)
            log.LogInfo($"Swing {__instance.pickupData.pickupType} {Time.time:F3}");
    }
    static void Cadence(Player p){
        p.RestoreStamina(100);
        if(trial>=7 || Time.time>deadline+30){
            log.LogInfo("Cadence complete");cadence=false;special=true;trial=3;step=0;
            deadline=Time.time+30;due=Time.time+1;return;
        }
        if(step==0){
            p.ReceivePickupRpc(sampleTypes[trial],123456,0,0,p.transform.position,0,-1,false);
            step=1;due=Time.time+.8f;return;
        }
        if(step==1){
            if(Time.time<due)return;
            log.LogInfo($"Timing start {p.CurrentWeapon.pickupData.pickupType}");
            step=2;due=Time.time+6f;
        }
        if(Time.time>=due){
            if(heldAttack)Press(p.InputUser.Player.Attack,false);
            heldAttack=false;step=0;trial++;return;
        }
        if(Time.time>=tap){
            heldAttack=!heldAttack;
            Press(p.InputUser.Player.Attack,heldAttack);
            tap=Time.time+.045f;
        }
    }
    static bool sharedChecked;
    static void CheckShared(Player p){
        Enemy first=null,second=null;
        foreach(var e in UnityEngine.Object.FindObjectsOfType<Enemy>()){
            if(!e || !e.IsSpawned || e.IsDeadOrDying || e.IsInvulnerable || e.IsPlayerTeam)continue;
            if(!first)first=e;else{second=e;break;}
        }
        if(!second)return;
        var skills=typeof(BetterEagle.Plugin).Assembly.GetType("BetterEagle.Skills");
        var reset=AccessTools.Method(skills,"ClearStageCharges");
        var state=AccessTools.Method(skills,"Get").Invoke(null,new object[]{p});
        float Progress()=>(float)AccessTools.Field(state.GetType(),"Progress").GetValue(state);
        void Strike(Enemy e,bool major,bool eligible=true){
            target=e;checkingMini=eligible;checkingMajor=major;
            if(e.HasShield)e.UnequipShield();
            e.health.Value=200;
            var src=new DamageEventSourceDirectionalAttack(p.NetworkObject,true,p.transform.position,Vector3.forward,Vector3.forward,true,true);
            e.TakeDamage(2,0,DamageType.Slash,src,false,false,false,false,false);
        }
        try{
            reset.Invoke(null,null);
            Strike(first,false);Strike(first,false);Strike(first,false);
            Strike(second,false,false);
            float before=Progress();
            Strike(second,false);
            float after=Progress();
            Strike(first,true);
            bool earned=p.IsEffectActive(NetworkAttackEffects.eType.PowerThrow);
            reset.Invoke(null,null);
            Strike(second,true);
            float partial=Progress();
            reset.Invoke(null,null);
            log.LogInfo($"Shared mace before={before:F2} switched={after:F2} earned={earned} partial={partial:F2} reset={Progress():F2}");
            sharedChecked=true;
        }finally{checkingMini=false;checkingMajor=false;reset.Invoke(null,null);}
    }
    static int row;
    static bool checkingMajor;
    static void CheckCounts(Player p){
        if(Time.time<due)return;
        if(row==4 && !sharedChecked){
            CheckShared(p);return;
        }
        if(row==14){row++;deadline=Time.time+50;log.LogInfo("Count checks complete");return;}
        var type=sampleTypes[row/2];
        if(p.CurrentWeapon?.pickupData?.pickupType!=type){
            p.ReceivePickupRpc(type,123456,0,0,p.transform.position,0,-1,false);
            due=Time.time+.25f;return;
        }
        target=null;
        foreach(var e in UnityEngine.Object.FindObjectsOfType<Enemy>())
            if(e && e.IsSpawned && !e.IsDeadOrDying && !e.IsInvulnerable && !e.IsPlayerTeam){target=e;break;}
        if(!target)return;
        if(target.HasShield)target.UnequipShield();
        var skills=typeof(BetterEagle.Plugin).Assembly.GetType("BetterEagle.Skills");
        var reset=AccessTools.Method(skills,"ClearStageCharges");
        reset.Invoke(null,null);
        checkingMini=true;checkingMajor=row%2==1;
        try{
            int n=0;
            while(n<30 && !p.IsEffectActive(NetworkAttackEffects.eType.PowerThrow)){
                target.health.Value=200;
                var src=new DamageEventSourceDirectionalAttack(p.NetworkObject,true,p.transform.position,Vector3.forward,Vector3.forward,true,true);
                src.skipAvoidRoll=true;
                var result=target.TakeDamage(n%2==0?2:10,0,DamageType.Slash,src,false,false,false,false,false);
                if(result==null || !result.HitLanded || result.damageAmount<=0){
                    log.LogInfo($"Count {type} missed contact. Retrying row {row}");
                    due=Time.time+.3f;
                    return;
                }
                n++;
            }
            log.LogInfo($"Count {type} major={checkingMajor} landed={n} ready={p.IsEffectActive(NetworkAttackEffects.eType.PowerThrow)}");
        }finally{checkingMini=false;checkingMajor=false;reset.Invoke(null,null);}
        row++;
    }
    static bool mountCheck;
    static Rhino mount;
    static void MountCheck(Player p){
        if(Time.time>deadline){stage=14;log.LogError("Mount timeout");return;}
        if(Time.time<due)return;
        var power=NetworkAttackEffects.eType.PowerThrow;
        if(step==0){
            mount=UnityEngine.Object.FindObjectOfType<Rhino>();
            if(!mount || !mount.rider)return;
            target=mount.rider;
            p.ReceivePickupRpc(PickupType.Axe,100,0,0,p.transform.position,0,-1,false);
            step=1;due=Time.time+4;return;
        }
        var skills=typeof(BetterEagle.Plugin).Assembly.GetType("BetterEagle.Skills");
        var reset=AccessTools.Method(skills,"ClearStageCharges");
        var state=AccessTools.Method(skills,"Get").Invoke(null,new object[]{p});
        float Progress()=>(float)AccessTools.Field(state.GetType(),"Progress").GetValue(state);
        void Strike(NetworkHealthObject victim,int amount){
            var src=new DamageEventSourceDirectionalAttack(p.NetworkObject,true,p.transform.position,Vector3.forward,Vector3.forward,true,true);
            src.skipAvoidRoll=true;
            var hit=victim.TakeDamage(amount,0,DamageType.Slash,src,false,false,false,false,false);
            log.LogInfo($"Strike {victim.name} landed={hit?.HitLanded} amount={hit?.damageAmount} blocked={hit?.blockedDamageAmount} progress={Progress():F2} charged={p.IsEffectActive(power)}");
        }
        log.LogInfo($"Mount step={step} rider={mount.rider==target} mounted={target.currentMount==mount} state={mount.State} hp={mount.health.Value}/{target.health.Value} held={p.CurrentWeapon?.pickupData?.pickupType} charged={p.IsEffectActive(power)}");
        if(step==1){
            reset.Invoke(null,null);
            for(int i=0;i<3;i++)Strike(mount,2);
            if(!p.IsEffectActive(power))p.ApplyPowerThrow(4);
            p.throwAimDirection.Value=(mount.transform.position-p.transform.position).normalized;
            step=2;due=Time.time+2.5f;
            p.ExecuteThrow(p.CurrentWeapon,NetworkAgent.eAttackMode.ThrowWeapon);
        }else if(step==2){
            reset.Invoke(null,null);
            Strike(mount,Mathf.Max(2,target.health.Value/2));
            step=3;due=Time.time+5;
        }else if(target.currentMount==mount || mount.launchingRider && mount.rider || target.IsInvulnerable){
            if(target.currentMount==mount && !mount.launchingRider && target.health.Value>10)
                Strike(mount,8);
            due=Time.time+1;
        }else{
            reset.Invoke(null,null);
            Strike(mount,2);
            log.LogInfo($"Dismounted mount progress={Progress():F2}");
            for(int i=0;i<3;i++)Strike(target,2);
            log.LogInfo($"Mount check complete charged={p.IsEffectActive(power)}");
            stage=14;
        }
    }
    static bool grab,bodyLaunched;
    [HarmonyPatch(typeof(NetworkAgent),"LaunchGrappledAgentRPC"),HarmonyPrefix]
    static void GrabRelease(NetworkAgent __instance){
        if(grab && __instance==subject)bodyLaunched=true;
    }
    static void Grab(Player p){
        if(Time.time>deadline || trial>=3){log.LogInfo($"Grab complete {trial}");stage=14;return;}
        if(Time.time<due)return;
        var power=NetworkAttackEffects.eType.PowerThrow;
        var type=trial==0?PickupType.CrossbowEmpty:trial==1?PickupType.Crossbow:PickupType.Sword;
        log.LogInfo($"Grab {trial} step={step} held={p.CurrentWeapon?.pickupData?.pickupType} ready={p.IsEffectActive(power)} carried={p.HasGrappledAgent} release={bodyLaunched}");
        switch(step){
            case 0:
                bodyLaunched=false;body=null;
                foreach(var e in UnityEngine.Object.FindObjectsOfType<Enemy>())
                    if(e && e.IsSpawned && !e.IsDeadOrDying && !e.IsPlayerTeam && !e.IsInvulnerable && e.IsTrippable){body=e;break;}
                if(!body){due=Time.time+.5f;return;}
                body.health.Value=100;
                p.ReceivePickupRpc(type,100,0,0,p.transform.position,0,-1,false);
                due=Time.time+.7f;break;
            case 1:
                p.ApplyPowerThrow(4);
                forward=p.agentModel.transform.forward;forward.y=0;forward=forward.normalized;
                body.TeleportBody(p.transform.position+forward,Quaternion.LookRotation(-forward));
                body.TripRPC(5,false,true);
                due=Time.time+.4f;break;
            case 2:
                body.TeleportBody(p.transform.position+forward,Quaternion.LookRotation(-forward));
                Press(p.InputUser.Player.Interact,true);due=Time.time+.15f;break;
            case 3:
                Press(p.InputUser.Player.Interact,false);due=Time.time+.9f;break;
            case 4:
                if(!p.HasGrappledAgent){p.GrappleAgent(body);due=Time.time+1;return;}
                Press(p.InputUser.Player.Throw,true);due=Time.time+.45f;break;
            case 5:
                Press(p.InputUser.Player.Throw,false);due=Time.time+1.7f;break;
            default:
                trial++;step=0;return;
        }
        step++;
    }
    static bool creditTest;
    static void CreditTest(Player p){
        if(Time.time>deadline || trial==2){log.LogInfo($"Credit complete {trial}");stage=14;return;}
        if(Time.time<due)return;
        var power=NetworkAttackEffects.eType.PowerThrow;
        var asm=typeof(BetterEagle.Plugin).Assembly;
        var skills=asm.GetType("BetterEagle.Skills");
        var reset=AccessTools.Method(skills,"ClearStageCharges");
        if(step==0){
            target=null;
            foreach(var e in UnityEngine.Object.FindObjectsOfType<Enemy>())
                if(e && e.IsSpawned && !e.IsDeadOrDying && !e.IsPlayerTeam && !e.IsInvulnerable && !e.IsReadyForExecution){target=e;break;}
            if(!target)return;
            reset.Invoke(null,null);
            if(target.HasShield)target.UnequipShield();
            target.health.Value=1;
            log.LogInfo($"Credit start {trial} victim={target.name} ready={p.IsEffectActive(power)}");
            if(trial==0){
                target.BurningRPC(6f,p.PlayerIndex,BattleEventType.FireDamage,PickupType.Torch,ulong.MaxValue);
            }else{
                var recall=asm.GetType("BetterEagle.Recall");
                var ft=recall.GetNestedType("Flight",System.Reflection.BindingFlags.NonPublic);
                var flight=Activator.CreateInstance(ft,true);
                AccessTools.Field(ft,"Owner").SetValue(flight,p);
                AccessTools.Field(ft,"Damage").SetValue(flight,20);
                AccessTools.Field(ft,"Kind").SetValue(flight,DamageType.Slash);
                AccessTools.Method(recall,"Hurt").Invoke(null,new object[]{flight,target,.20f,false});
            }
            step=1;due=Time.time+(trial==0?3f:.5f);return;
        }
        log.LogInfo($"Credit result {trial} ready={p.IsEffectActive(power)} victimHP={target?.health.Value}");
        trial++;step=0;
    }
    static bool archery;
    static void Archery(Player p){
        if(trial>=6 || Time.time>deadline){log.LogInfo($"Archery complete {trial}");stage=14;return;}
        if(Time.time<due)return;
        var power=NetworkAttackEffects.eType.PowerThrow;
        var type=trial%2==0?PickupType.Crossbow:PickupType.Bow;
        var skills=typeof(BetterEagle.Plugin).Assembly.GetType("BetterEagle.Skills");
        if(step==0){
            target=null;
            foreach(var e in UnityEngine.Object.FindObjectsOfType<Enemy>())
                if(e && e.IsSpawned && !e.IsDeadOrDying && !e.IsPlayerTeam && !e.IsInvulnerable){target=e;break;}
            if(!target)return;
            if(target.HasShield)target.UnequipShield();
            AccessTools.Method(skills,"ClearStageCharges").Invoke(null,null);
            p.ReceivePickupRpc(type,100,0,0,p.transform.position,0,-1,false);
            step=1;due=Time.time+.7f;return;
        }
        if(step==1){
            if(trial>=2)p.ApplyPowerThrow(4);
            target.health.Value=200;
            forward=p.agentModel.transform.forward;forward.y=0;forward=forward.normalized;
            target.TeleportBody(p.transform.position+forward*3,Quaternion.LookRotation(-forward));
            p.throwAimDirection.Value=forward;
            checkingMini=true;
            log.LogInfo($"Archery start {trial} weapon={p.CurrentWeapon.pickupData.pickupType} ready={p.IsEffectActive(power)}");
            if(trial>=4)p.ExecuteThrow(p.CurrentWeapon,NetworkAgent.eAttackMode.ThrowWeapon);
            else Press(p.InputUser.Player.Attack,true);
            step=2;due=Time.time+.85f;return;
        }
        if(step==2){
            if(trial<4)Press(p.InputUser.Player.Attack,false);
            step=3;due=Time.time+1.6f;return;
        }
        checkingMini=false;
        var state=AccessTools.Method(skills,"Get").Invoke(null,new object[]{p});
        var progress=AccessTools.Field(state.GetType(),"Progress").GetValue(state);
        log.LogInfo($"Archery end {trial} ready={p.IsEffectActive(power)} progress={progress} held={p.CurrentWeapon?.pickupData?.pickupType}");
        trial++;step=0;
    }
    static bool special,timings;
    static Enemy body;
    static void Special(Player p){
        if(row<=14 && trial==0 && Time.time<deadline){
            CheckCounts(p);return;
        }
        if(trial==0 && step==0 && !timings){
            timings=true;
            foreach(var w in Resources.FindObjectsOfTypeAll<Weapon>())
                if(!w.name.Contains("Clone") && !w.name.Contains("Hostile"))
                    log.LogInfo($"Timing {w.name} cd={w.cooldown} flurry={w.flurryLength} post={w.postFlurryCooldown} wind={w.windupDuration}+{w.windDownDuration} end={w.postFlurryWinddown}");
        }
        if(Time.time>deadline || trial>=6){stage=14;log.LogInfo($"Special complete {trial}");return;}
        if(Time.time<due)return;
        var power=NetworkAttackEffects.eType.PowerThrow;
        if(step==0){
            target=null;body=null;
            foreach(var e in UnityEngine.Object.FindObjectsOfType<Enemy>()){
                if(!e || !e.IsSpawned || e.IsDeadOrDying || e.IsInvulnerable || e.IsPlayerTeam)continue;
                if(!target)target=e;else {body=e;break;}
            }
            if(!target)return;
            if(!body && (trial<3 || trial==5))body=target;
            if(!body)return;
            if(target.HasShield)target.UnequipShield();
            if(body.HasShield)body.UnequipShield();
            var skills=typeof(BetterEagle.Plugin).Assembly.GetType("BetterEagle.Skills");
            AccessTools.Method(skills,"ClearStageCharges").Invoke(null,null);
            forward=p.agentModel.transform.forward;forward.y=0;forward=forward.normalized;
            target.health.Value=trial==0 || trial==4?1:100;
            if(body!=target || trial==5)body.health.Value=trial==5?1:100;
            target.TeleportBody(p.transform.position+forward*3,Quaternion.LookRotation(-forward));
            if(trial<3)p.ReceivePickupRpc(trial==2?PickupType.CrossbowEmpty:PickupType.Crossbow,100,0,0,p.transform.position,0,-1,false);
            else{
                body.TeleportBody(p.transform.position+forward,Quaternion.LookRotation(-forward));
                p.GrappleAgent(body);
            }
            log.LogInfo($"Test start {trial} body={body.name} target={target.name}");
            step=1;due=Time.time+1;return;
        }
        if(step==1){
            if(trial is 1 or 2 or 3)p.ApplyPowerThrow(4);
            if(target!=body)target.TeleportBody(p.transform.position+forward*3,Quaternion.LookRotation(-forward));
            p.throwAimDirection.Value=forward;
            log.LogInfo($"Release {trial} grapple={p.HasGrappledAgent} ready={p.IsEffectActive(power)}");
            if(trial==0)p.CurrentWeapon.Attack(forward);
            else if(trial<3)p.ExecuteThrow(p.CurrentWeapon,NetworkAgent.eAttackMode.ThrowWeapon);
            else p.LaunchGrappledAgentRPC(forward,p.transform.position+Vector3.up*1.5f);
            step=2;due=Time.time+2.5f;return;
        }
        log.LogInfo($"Result {trial} powered={p.IsEffectActive(power)} held={p.CurrentWeapon?.pickupData?.pickupType} body={body?.health.Value} target={target?.health.Value}");
        trial++;step=0;
    }
    [HarmonyPatch(typeof(NetworkHealthObject),"TakeDamage"),HarmonyPostfix]
    static void TraceBody(NetworkHealthObject __instance,DamageEventSource __3, DamageEventData __result){
        if(!special || trial<3 || __result==null)return;
        log.LogInfo($"BodyDamage {trial} victim={__instance.name} dealer={__3?.DamageDealer?.name} src={__3?.SourceNetworkObject?.name} amount={__result.damageAmount} melee={__3?.isMelee} death={__result.killingBlow} exec={__result.startsExecution} thrown={body?.IsThrown} type={body?.ThrowDamagePickupType}");
    }
    static bool measure;
    static readonly PickupType[] sampleTypes={PickupType.Sword,PickupType.Mace,PickupType.Spear,PickupType.Flail,PickupType.Axe,PickupType.GreatSword,PickupType.Club_2H,PickupType.Javelin,PickupType.Dagger,PickupType.ThrowingAxe,PickupType.Bow,PickupType.Crossbow};
    static void Measure(Player p){
        if(Time.time>deadline+90 || trial>=sampleTypes.Length*2){log.LogInfo($"Damage end {trial}");stage=14;return;}
        var type=sampleTypes[trial/2];
        if(step==0){
            if(Time.time<due)return;
            if(trial==0){
                foreach(var w in Resources.FindObjectsOfTypeAll<Weapon>())
                    log.LogInfo($"Stats {w.name} base={w.damage}");
            }
            target=null;
            foreach(var e in UnityEngine.Object.FindObjectsOfType<Enemy>())
                if(e && e.IsSpawned && !e.IsDeadOrDying && !e.IsInvulnerable && !e.IsPlayerTeam){target=e;break;}
            if(!target)return;
            if(target.HasShield)target.UnequipShield();
            target.health.Value=200;
            p.AttackEffects.CancelTimedEffect(NetworkAttackEffects.eType.PowerThrow);
            p.ReceivePickupRpc(type,123456,0,0,p.transform.position,0,-1,false);
            forward=p.agentModel.transform.forward;forward.y=0;forward=forward.normalized;
            due=Time.time+.55f;step=1;return;
        }
        if(!target || target.IsDead){step=0;trial++;return;}
        target.TeleportBody(p.transform.position+forward*(step<3?1.2f:3f),Quaternion.LookRotation(-forward));
        target.agentModel.transform.rotation=Quaternion.LookRotation(-forward);
        p.agentModel.transform.rotation=Quaternion.LookRotation(forward);
        p.throwAimDirection.Value=forward;
        if(Time.time<due)return;
        var weapon=p.CurrentWeapon;
        if(step==1){
            log.LogInfo($"Sample {trial} {type} equipped={weapon?.pickupData?.pickupType} base={weapon?.damage}");
            if(weapon?.pickupData?.pickupType!=type){trial++;step=0;return;}
            step=2;due=Time.time+1.2f;
            if(trial%2==0 && !weapon.ThrowOnAttack)weapon.Attack(forward);
        }else if(step==2){
            step=3;due=Time.time+.35f;
            if(trial%2==1)p.ApplyPowerThrow(4);
        }else if(step==3){
            step=4;due=Time.time+1.4f;
            if(weapon?.pickupData?.pickupType==type)p.ExecuteThrow(weapon,NetworkAgent.eAttackMode.ThrowWeapon);
        }else{trial++;step=0;}
    }
    static bool probe;
    static int mode;
    static float priorAngle,travel,lastTravel,spinSample;
    static int samples;
    static void Probe(Player p){
        p.RestoreStamina(100);
        if(Time.frameCount%10==0)
            foreach(var enemy in UnityEngine.Object.FindObjectsOfType<Enemy>()){
                var offset=enemy.transform.position-p.transform.position;
                if(!enemy.IsDead && offset.magnitude<5)enemy.TeleportBody(p.transform.position+offset.normalized*7,Quaternion.identity);
            }
        if(Time.time>deadline){log.LogError("Probe timeout");stage=14;return;}
        if(Time.time<due)return;
        var power=NetworkAttackEffects.eType.PowerThrow;
        var chosen=(bool[])AccessTools.Field(typeof(BetterEagle.Plugin),"Chosen").GetValue(null);
        var skills=typeof(BetterEagle.Plugin).Assembly.GetType("BetterEagle.Skills");
        if(step==0){
            var session=NetworkSession.Instance;
            var client=session.LocalClients[0];
            foreach(bool useMod in new[]{false,true}){
                chosen[0]=useMod;
                log.LogInfo($"Progression mod={useMod} beast={p.PlayerData.BeastType} level={session.GetBeastLevel(client,BeastType.Eagle)} unlocked={session.IsBeastVariantUnlocked(client,BeastType.Eagle,0)}/{session.IsBeastVariantUnlocked(client,BeastType.Eagle,1)}/{session.IsBeastVariantUnlocked(client,BeastType.Eagle,2)}");
            }
            foreach(var e in UnityEngine.Object.FindObjectsOfType<Enemy>())
                if(e && !e.IsDead && e.IsSpawned && !e.IsPlayerTeam){target=e;break;}
            if(!target)return;
            var hit=new DamageEventData(target,2,false,false);
            var credit=AccessTools.Method(skills,"ThrowExecution");
            hit.startsExecution=false;
            hit.killingBlow=false;
            credit.Invoke(null,new object[]{p,target,hit});
            log.LogInfo($"Ordinary impact refund={p.IsEffectActive(power)}");
            hit.startsExecution=true;
            credit.Invoke(null,new object[]{p,target,hit});
            bool first=p.IsEffectActive(power);
            var state=AccessTools.Method(skills,"Get").Invoke(null,new object[]{p});
            AccessTools.Field(state.GetType(),"Stored").SetValue(state,false);
            p.AttackEffects.CancelTimedEffect(power);
            hit.startsExecution=false;
            hit.killingBlow=true;
            credit.Invoke(null,new object[]{p,target,hit});
            var finish=skills.GetNestedType("Finish",System.Reflection.BindingFlags.NonPublic);
            object[] args={p,target,false};
            AccessTools.Method(finish,"Begin").Invoke(null,args);
            p.ApplyPowerThrow(4);
            AccessTools.Method(finish,"End").Invoke(null,new object[]{p,args[2]});
            log.LogInfo($"Execution probe first={first} suppress={args[2]} duplicate={p.IsEffectActive(power)}");
            p.ApplyPowerThrow(4);
            var progress=AccessTools.Field(state.GetType(),"Progress");
            progress.SetValue(state,12f);
            bool wasActive=p.IsEffectActive(power);
            AccessTools.Method(skills,"ClearStageCharges").Invoke(null,null);
            var stored=AccessTools.Field(state.GetType(),"Stored").GetValue(state);
            log.LogInfo($"Stage reset active={wasActive}->{p.IsEffectActive(power)} stored={stored} progress={progress.GetValue(state)}");
            step=1;
        }
        if(step==4){stage=14;log.LogInfo("Probe complete");return;}
        if(step==1){
            chosen[0]=mode==2;
            AccessTools.Method(skills,"Clear").Invoke(null,null);
            p.AttackEffects.CancelTimedEffect(power);
            if(p.CurrentWeapon?.pickupData?.pickupType!=PickupType.Flail)
                p.ReceivePickupRpc(PickupType.Flail,888,0,0,p.transform.position,0,-1,false);
            step=2;due=Time.time+.75f;return;
        }
        if(step==2){
            if(mode!=0)p.ApplyPowerThrow(12);
            log.LogInfo($"Spin start mod={chosen[0]} powered={p.IsEffectActive(power)}");
            Press(p.InputUser.Player.Throw,true);
            step=3;started=Time.time;travel=lastTravel=0;spinSample=.5f;samples=0;return;
        }
        var flail=p.CurrentWeapon?.TryCast<WeaponFlail>();
        if(flail && flail.isCharging){
            var delta=flail.flailHead.transform.position-flail.flailRoot.transform.position;
            float angle=Mathf.Atan2(delta.z,delta.x)*Mathf.Rad2Deg;
            if(samples++>0)travel+=Mathf.Abs(Mathf.DeltaAngle(priorAngle,angle));
            priorAngle=angle;
        }
        if(flail && flail.timeSpentRotating>=spinSample){
            log.LogInfo($"Rate mode={mode} time={spinSample} speed={(travel-lastTravel)*2:F0} timer={flail.rotationTimer} max={flail.maxSpinDuration} active={p.IsEffectActive(power)}");
            lastTravel=travel;spinSample+=.5f;
        }
        if(Time.time-started<10.4f)return;
        log.LogInfo($"Spin mod={chosen[0]} powered={p.IsEffectActive(power)} samples={samples} travel={travel:F0} speed={flail?.rotationSpeed} time={flail?.timeSpentRotating}");
        Press(p.InputUser.Player.Throw,false);
        if(++mode==3){step=4;due=Time.time+1f;return;}
        step=1;due=Time.time+2;
    }
    static bool physical;
    static Player subject;
    // End-to-end arena check. Only stage 15 uses synthetic launch contacts.
    static float deadline, due;
    static int step;
    static Vector3 forward;
    static int eyeFrames,eyeGaps;
    static void InspectEffects(Player p){
            if(p.powerThrowPFX)foreach(var fx in p.powerThrowPFX.GetComponentsInChildren<ParticleSystem>(true))
                log.LogInfo($"FX {fx.name} active={fx.gameObject.activeInHierarchy} playing={fx.isPlaying} particles={fx.particleCount} paused={fx.isPaused} loop={fx.main.loop} duration={fx.main.duration}");
    }
    static void Arena(Player p){
        if(Time.time>deadline){log.LogError($"Loop timed out at {step}");stage=14;return;}
        bool ready=p.IsEffectActive(NetworkAttackEffects.eType.PowerThrow);
        if(cycle<5){
            Switch(p,(variant+1)%3);
            cycle++;
            return;
        }
        if(step==0 || step==2){
            if(step==2 && Time.time<due)return;
            if(step==0 || variant!=1)target=null;
            if(!target || target.IsDead)foreach(var e in UnityEngine.Object.FindObjectsOfType<Enemy>())
                if(e && e.IsSpawned && !e.IsDeadOrDying && !e.IsInvulnerable && !e.IsPlayerTeam && e.health.Value>0){target=e;if(!e.HasShield)break;}
            if(!target)return;
            if(target.HasShield)target.UnequipShield();
            forward=p.agentModel.transform.forward;forward.y=0;forward=forward.normalized;
            target.health.Value=(step==0 && variant==0 && checkedNonkill)||(step==2 && variant==0)?1:100;
            step++;
            due=Time.time+.45f;
        }
        if(step==1 || step==3){
            if(!target || target.IsDead){step--;return;}
            var distance=step==1?1.25f:3.1f;
            target.TeleportBody(p.transform.position+forward*distance,Quaternion.LookRotation(forward));
            target.agentModel.transform.rotation=Quaternion.LookRotation(forward);
            p.agentModel.transform.rotation=Quaternion.LookRotation(forward);
            p.throwAimDirection.Value=forward;
            if(step==1 && variant==2 && !guarding){
                p.UnequipShield();
                guarding=true;
                Press(p.InputUser.Player.Block,true);
            }
            if(Time.time<due)return;
            if(step==1){
                log.LogInfo($"Melee start variant={variant} ready={ready} enemy={target.name} hp={target.health.Value}");
                if(variant==2){
                    p.SetInvulnerable(false);
                    step=7;
                    return;
                }else p.CurrentWeapon.Attack(forward);
                step=5;due=Time.time+.7f;return;
            }
            InspectEffects(p);
            log.LogInfo($"Delayed physical throw ready={ready} direction={p.CalculateThrowDirection(p.CurrentWeapon,NetworkAgent.eAttackMode.ThrowWeapon)}");
            if(!ready || p.CurrentWeapon?.pickupData?.pickupType!=PickupType.Sword){log.LogError("Lost charge or weapon before delayed throw");stage=14;return;}
            Press(p.InputUser.Player.Throw,true);
            step=6;due=Time.time+.45f;return;
        }
        if(step==6 && target && !target.IsDead){
            target.TeleportBody(p.transform.position+forward*2.6f,Quaternion.LookRotation(forward));
            target.agentModel.transform.rotation=Quaternion.LookRotation(forward);
            p.agentModel.transform.rotation=Quaternion.LookRotation(forward);
            p.throwAimDirection.Value=forward;
        }
        if(step==6 && Time.time>=due){
            Press(p.InputUser.Player.Throw,false);
            step=4;due=Time.time+3;return;
        }
        if(step==7){
            if(!ready){
                float closest=float.MaxValue;
                foreach(var e in UnityEngine.Object.FindObjectsOfType<Enemy>()){
                    if(!e || e.IsDeadOrDying || e.IsPlayerTeam)continue;
                    var delta=e.transform.position-p.transform.position;
                    delta.y=0;
                    if(delta.sqrMagnitude>=closest || delta.sqrMagnitude<.001f)continue;
                    if(delta.sqrMagnitude>9 && closest==float.MaxValue && !e.HasShield)
                        e.TeleportBody(p.transform.position+delta.normalized*1.5f,Quaternion.LookRotation(-delta));
                    closest=delta.sqrMagnitude;
                    p.agentModel.transform.rotation=Quaternion.LookRotation(delta);
                }
                return;
            }
            log.LogInfo($"Natural guard health={p.health.Value} stamina={p.Stamina}");
            p.SetInvulnerable(true);
            Press(p.InputUser.Player.Block,false);
            step=5;due=Time.time;return;
        }
        if(step==5 && target && !target.IsDead && Time.time<due){
            target.agentModel.transform.rotation=Quaternion.LookRotation(forward);
            target.TeleportBody(p.transform.position+forward*1.25f,Quaternion.LookRotation(forward));
        }
        if(step==5 && Time.time>=due){
            log.LogInfo($"After melee duration={p.GetEffectDuration(NetworkAttackEffects.eType.PowerThrow)} ready={ready} targetHealth={(target?target.health.Value:-1)}");
            if(variant==0 && !checkedNonkill){
                log.LogInfo($"Lethal nonkill ready={ready}");
                checkedNonkill=true;
                step=0;return;
            }
            if(!ready){step=0;return;}
            step=2;due=Time.time+(variant==1?1:7);return;
        }
        if(step==4 && Time.time>=due){
            if(p.powerThrowPFX)foreach(var fx in p.powerThrowPFX.GetComponentsInChildren<ParticleSystem>(true))
                if(fx.name=="EagleEye")log.LogInfo($"Spent eye active={fx.gameObject.activeInHierarchy} playing={fx.isPlaying} particles={fx.particleCount}");
            log.LogInfo($"Physical result variant={variant} held={p.CurrentWeapon?.pickupData?.pickupType} ready={ready}");
            stage=14;Time.timeScale=1;
        }
    }

    [HarmonyPatch(typeof(NetworkHealthObject),"TakeDamage"),HarmonyPostfix]
    static void MeleeResult(DamageEventSource __3,DamageEventData __result){
        if((measure||archery) && stage==17 && __3!=null && __3.DamageDealer==subject && __result!=null)log.LogInfo($"Measured {trial} step={step} melee={__3.isMelee} back={__result.isBackstab} amount={__result.damageAmount} blocked={__result.blockedDamageAmount}");
        if(stage==16 && __3!=null && __3.DamageDealer==subject && __result!=null)
            log.LogInfo($"Live contact melee={__3.isMelee} backstab={__result.isBackstab} kill={__result.killingBlow} damage={__result.damageAmount}");
    }

    [HarmonyPatch(typeof(Projectile),"Launch"), HarmonyPostfix]
    static void Launched(Projectile __instance){
        var proj=__instance;
        if(mountCheck && step==2 && proj.throwerAgent==subject && proj.pickupType==PickupType.Axe){
            proj.transform.position=mount.mainCollider.bounds.center;
            proj.HandleTriggerWithOtherHealthObject(mount,mount.mainCollider,true);return;
        }
        if(grab && proj.throwerAgent==subject)log.LogInfo($"Grab projectile {proj.pickupType} powered={proj.powerThrow} carrying={subject.HasGrappledAgent} released={bodyLaunched} step={step}");
        if((measure||special||archery) && stage==17 && proj.throwerAgent==subject && target && !target.IsDead){
            log.LogInfo($"Shot {trial} {proj.pickupType} empowered={proj.powerThrow} damage={proj.damage} scale={proj.damageScale} charge={proj.throwCharge}");
            proj.transform.position=target.transform.position+Vector3.up;
            proj.HandleTriggerWithAgent(target);return;
        }
        if(stage==21 && step==1 && !contact && proj.throwerAgent==subject && target && !target.IsDead){
            contact=true;started=Time.time;due=started+.2f;
            proj.transform.position=target.transform.position+Vector3.up;
            proj.HandleTriggerWithAgent(target);
            return;
        }
        if(stage==18 && step==1 && proj.throwerAgent==subject && target && !target.IsDead){
            proj.transform.position=target.transform.position+Vector3.up;
            proj.HandleTriggerWithAgent(target);return;
        }
        if(stage!=15||!launched||contact||proj.throwerAgent!=subject||proj.pickupType!=weapons[trial])return;
        contact=true;
        log.LogInfo($"Launch {trial} powered={proj.powerThrow} durability={proj.durability}");
        if(trial>=11 && target)target.health.Value=1;
        if(trial is 8 or 9){
            proj.throwCharge=1f;
            target.agentModel.transform.rotation=Quaternion.LookRotation(-proj.throwDirection);
            log.LogInfo($"Shield trial {target.name}");
        }
        if(trial==7)proj.LandedOnGround(proj.transform.position,true);
        else if(target && !target.IsDead){proj.transform.position=target.transform.position+Vector3.up+(trial is 8 or 9?target.agentModel.transform.forward:Vector3.zero);proj.HandleTriggerWithAgent(target);}
    }
    static Type panel=typeof(BetterEagle.Plugin).Assembly.GetType("BetterEagle.Tune");
    [HarmonyPatch(typeof(Projectile),"DealDamage"),HarmonyPrefix]
    static void Controlled(Projectile __instance,ref bool __1,ref bool __4){
        if((stage==18 || stage==21) && __instance.throwerAgent==subject){__1=true;__4=true;return;}
        if(stage!=15 || !launched || __instance.throwerAgent!=subject)return;
        __1=(trial!=8 && trial!=9); __4=true;
    }
    [HarmonyPatch(typeof(Projectile),"DealDamage"),HarmonyPostfix]
    static void Inspect(Projectile __instance,DamageEventData __result){
        if(stage==18 && __instance.throwerAgent==subject && __result!=null && __result.hitObject==target && __result.startsExecution)
            waitingForExecution=true;
        if(stage==13 && __instance.throwerAgent && __instance.throwerAgent.TryCast<Player>())
            log.LogInfo($"Throw impact t={Time.time:F2} weapon={__instance.pickupType} empowered={__instance.powerThrow} victim={__result?.hitObject?.name} damage={__result?.damageAmount} blocked={__result?.blockedDamageAmount} kill={__result?.killingBlow}");
        if(stage==15 && __instance.throwerAgent==subject)
            log.LogInfo($"Test impact landed={__result?.HitLanded} damage={__result?.damageAmount} blocked={__result?.blockedDamageAmount} kill={__result?.killingBlow}");
    }
    [HarmonyPatch(typeof(NetworkAgent),"get_IsBlocking"),HarmonyPostfix]
    static void TestGuard(NetworkAgent __instance,ref bool __result){
        if(stage==15 && trial is 8 or 9 && __instance==target)__result=true;
    }
    [HarmonyPatch(typeof(NetworkAgent),"get_ShieldCurrentlyActive"),HarmonyPostfix]
    static void TestRaisedShield(NetworkAgent __instance,ref bool __result){
        if(stage==15 && trial is 8 or 9 && __instance==target && target.HasShield)__result=true;
    }
    [HarmonyPatch(typeof(NetworkAgent),"WillHitShield"),HarmonyPostfix]
    static void TestShield(NetworkAgent __instance,ref bool __result){
        if(stage==15 && trial is 8 or 9 && __instance==target && target.HasShield)__result=true;
    }
    [HarmonyPatch(typeof(NetworkAgent),"WillInstaSmashShatterShield"),HarmonyPostfix]
    static void TestShatterAngle(NetworkAgent __instance,ref bool __result){
        if(stage==15 && trial is 8 or 9 && __instance==target && target.HasShield)__result=true;
    }
    // Request the game's own shield shatter for both controlled shield trials.
    [HarmonyPatch(typeof(NetworkHealthObject),"TakeDamage"),HarmonyPrefix]
    static void Shatter(NetworkHealthObject __instance,DamageEventSource __3){
        if(stage!=15 || (trial!=8 && trial!=9) || __instance!=target || !launched || __3==null || __3.DamageDealer!=subject)return;
        var attack=__3.TryCast<DamageEventSourceDirectionalAttack>();
        if(attack==null)return;
        attack.attackOrigin=target.transform.position+target.agentModel.transform.forward*2;
        attack.attackDirection=-target.agentModel.transform.forward;
        attack.instaSmashShield=true;
        attack.shieldShatterPassThrough=0;
        log.LogInfo("Requested shield shatter");
    }
    static bool guarding;
    static Gamepad pad;
    static void Press(InputAction action,bool down){
        var buttons=action.controls;
        for(int j=0;j<buttons.Count;j++){
            var control=buttons[j];
            if(control.device.Pointer!=pad.Pointer)continue;
            InputEventPtr evt;
            var memory=StateEvent.From(pad,out evt,Unity.Collections.Allocator.Temp);
            try{
                InputControlExtensions.WriteValueFromObjectIntoEvent(control,evt,(Il2CppSystem.Object)(down?1f:0f));
                InputSystem.QueueEvent(evt);
                log.LogInfo($"Input {action.name} control={control.path} down={down}");
            }finally{memory.Dispose();}
            return;
        }
        throw new InvalidOperationException("No virtual binding for "+action.name);
    }

    static bool checkingMini,miniDone,wheelReleased;
    [HarmonyPatch(typeof(Enemy),"get_MyEnemyType"),HarmonyPostfix]
    static void Mini(Enemy __instance,ref EnemyType __result){
        if(checkingMini && __instance==target)__result=checkingMajor?EnemyType.BigBoss_Rhino:EnemyType.JavBoss;
    }
    static bool rearTested, removed;
    static bool blockChecked; static float blockTime;
    static int trial;
    static Enemy target;
    static float started;
    static bool launched, contact;
    static int hp;
    static readonly PickupType[] weapons={PickupType.Sword,PickupType.Sword,PickupType.Mace,PickupType.Mace,PickupType.Spear,PickupType.Spear,PickupType.Sword,PickupType.Sword,PickupType.Sword,PickupType.Spear,PickupType.Sword,PickupType.Wheel};
    static void Run(Player p){
        if(trial>=weapons.Length){Time.timeScale=1;stage=14;log.LogInfo("Batch complete");return;}
        var type=weapons[trial];
        var w=p.CurrentWeapon;
        if(!launched){
            if(trial==11 && target && (target.IsDeadOrDying || target.IsReadyForExecution || target.health.Value<=0))target=null;
            if(trial is 8 or 9)
                foreach(var e in UnityEngine.Object.FindObjectsOfType<Enemy>())
                    if(e && e.IsSpawned && !e.IsDead && !e.IsInvulnerable && e.health.Value>0 && e.MyEnemyType.ToString().Contains("Defensive")){target=e;break;}
            if(!target || target.IsDead || !target.IsSpawned || target.IsInvulnerable){
                target=null;
                foreach(var e in UnityEngine.Object.FindObjectsOfType<Enemy>())
                    if(e && e.IsSpawned && !e.IsDead && !e.IsReadyForExecution && !e.IsInvulnerable && e.health.Value>0){target=e;break;}
                if(!target)return;
            }
            if(trial==10 && variant!=0)Switch(p,0);
            if(trial==11 && !miniDone){
                miniDone=true;
                var basis=AccessTools.Field(panel,"ByHits").GetValue(null);
                AccessTools.Method(basis.GetType(),"Set").Invoke(basis,new object[]{0f});
                p.AttackEffects.CancelTimedEffect(NetworkAttackEffects.eType.PowerThrow);
                AccessTools.Method(typeof(BetterEagle.Plugin).Assembly.GetType("BetterEagle.Skills"),"Clear").Invoke(null,null);
                if(target.HasShield)target.UnequipShield();
                checkingMini=true;
                try{
                    for(int j=0;j<6 && !p.IsEffectActive(NetworkAttackEffects.eType.PowerThrow);j++){
                        target.health.Value=200;
                        var src=new DamageEventSourceDirectionalAttack(p.NetworkObject,true,p.transform.position,Vector3.forward,Vector3.forward,true,true);
                        target.TakeDamage(10,0,DamageType.Slash,src,false,false,false,false,false);
                    }
                }finally{checkingMini=false;}
                log.LogInfo($"Mini earned={p.IsEffectActive(NetworkAttackEffects.eType.PowerThrow)}");
            }
            if(trial>=11?!p.IsCarryingOverhead:w?.pickupData?.pickupType!=type){
                p.ReceivePickupRpc(type,trial>=11?1:trial is 8 or 9?223456:123456,0,0,p.transform.position,0,-1,false);
                next=Time.realtimeSinceStartup+0.5f;return;
            }
            if(variant==2 && trial<2){
                var power=NetworkAttackEffects.eType.PowerThrow;
                if(!blockChecked){
                    if(trial==1 && p.HasShield)p.UnequipShield();
                    blockChecked=true;
                    guarding=true;
                    Press(p.InputUser.Player.Block,true);
                    blockTime=Time.time;
                    return;
                }
                if(guarding){
                    if(Time.time-blockTime<0.55f)return;
                    var dir=p.agentModel.transform.forward;
                    if(trial==1 && !rearTested){
                        rearTested=true;
                        var rear=new DamageEventSourceDirectionalAttack(target.NetworkObject,true,p.transform.position-dir*2,dir,dir,false,false);
                        p.SetInvulnerable(false);
                        var back=p.TakeDamage(1,0,DamageType.Slash,rear,false,false,false,false,false);
                        log.LogInfo($"Rear guard damage={back?.damageAmount} active={p.IsEffectActive(power)} stamina={p.Stamina}");
                        p.SetInvulnerable(true);
                        blockTime=Time.time;
                        return;
                    }
                    var origin=p.transform.position+dir*2;
                    var src=new DamageEventSourceDirectionalAttack(trial==1?UnityEngine.Object.FindObjectOfType<GameLevel>().GetComponent<Unity.Netcode.NetworkObject>():target.NetworkObject,trial!=1,origin,-dir,-dir,false,false);
                    p.SetInvulnerable(false);
                    log.LogInfo($"Pre-hit shield={p.HasShield} blocking={p.IsBlocking} down={p.BlockDown} stamina={p.Stamina} angle={p.BlockAngle}");
                    var hit=p.TakeDamage(5,0,DamageType.Slash,src,false,false,false,false,false);
                    log.LogInfo($"Incoming blocking={p.IsBlocking} damage={hit?.damageAmount} blocked={hit?.blockedDamageAmount} stamina={p.Stamina}");
                    p.SetInvulnerable(true);
                    guarding=false;
                    Press(p.InputUser.Player.Block,false);
                    blockTime=Time.time;
                    log.LogInfo($"Block {trial} shield={p.HasShield} active={p.IsEffectActive(power)} duration={p.GetEffectDuration(power)}");
                    return;
                }
                if(trial==1 && !removed && Time.time-blockTime>3.5f){
                    removed=true;
                    p.AttackEffects.CancelTimedEffect(power);
                    log.LogInfo($"Interrupted charge active={p.IsEffectActive(power)}");
                }
                if(Time.time-blockTime<7f)return;
                log.LogInfo($"Eye samples={eyeFrames} gaps={eyeGaps}");
                InspectEffects(p);
                log.LogInfo($"Delayed throw {trial} elapsed={Time.time-blockTime} active={p.IsEffectActive(power)} remaining={p.GetEffectDuration(power)}");
                blockChecked=false;
            }
            target.health.Value=(trial>=10 || (trial%2==1 && trial<6))?1:200;
            hp=target.health.Value;
            if(trial==6){
                // The preceding lethal hit can earn a persistent charge.
                var skillType=typeof(BetterEagle.Plugin).Assembly.GetType("BetterEagle.Skills");
                var chargeState=AccessTools.Method(skillType,"Get").Invoke(null,new object[]{p});
                AccessTools.Field(chargeState.GetType(),"Stored").SetValue(chargeState,false);
            }
            if(trial==6 && p.IsEffectActive(NetworkAttackEffects.eType.PowerThrow))
                p.AttackEffects.CancelTimedEffect(NetworkAttackEffects.eType.PowerThrow);
            if(trial!=6 && trial<10 && (trial>=2 || variant!=2))p.ApplyPowerThrow(2f);
            if(trial==1){
                var duration=AccessTools.Field(panel,"Delay").GetValue(null);
                AccessTools.Method(duration.GetType(),"Set").Invoke(duration,new object[]{0.2f});
            }
            var delta=target.transform.position-p.transform.position;
            delta.y=0;
            p.throwAimDirection.Value=delta.normalized;
            if(trial is 8 or 9){
                if(target.HasShield)target.UnequipShield();
                target.EquipShield(new PickupData(PickupType.Shield,1,0,0,0,-1,false),target.MyEnemyType,false);
                target.agentModel.transform.rotation=Quaternion.LookRotation(-delta);
                log.LogInfo($"Shield before={target.HasShield} blocking={target.IsBlocking}");
            }
            launched=true;contact=false;started=Time.time;
            log.LogInfo($"CASE {trial} {type} hp={hp} starting");
            if(trial>=11){wheelReleased=false;Press(p.InputUser.Player.Throw,true);return;}
            p.ExecuteThrow(w,NetworkAgent.eAttackMode.ThrowWeapon);
            return;
        }
        if(trial>=11 && !wheelReleased && Time.time-started>.45f){Press(p.InputUser.Player.Throw,false);wheelReleased=true;}
        if(Time.time-started<(trial>=11?7f:2.4f))return;
        if(trial>=11)InspectEffects(p);
        if(trial==0)log.LogInfo($"Tuning visible={Cursor.visible} lock={Cursor.lockState}");
        int drops=0;
        var items=PickupManager.Instance.activePickups;
        for(int j=0;j<items.Count;j++){
            var d=items[j]?.pickupData;
            if(d!=null && d.pickupType==type && d.durability>=(trial is 8 or 9?223445:123445) && d.durability<=(trial is 8 or 9?223456:123456)){drops++;log.LogInfo($"Drop id={items[j].NetworkObjectId} durability={d.durability} pos={items[j].transform.position}");}
        }
        if(trial is 8 or 9)log.LogInfo($"Shield after={target.HasShield}");
        log.LogInfo($"RESULT {trial} {type} held={w?.pickupData?.pickupType} durability={w?.pickupData?.durability} contact={contact} hp={(target?target.health.Value:-1)} drops={drops}");
        log.LogInfo($"Charge after trial {trial} = {p.IsEffectActive(NetworkAttackEffects.eType.PowerThrow)}");
        trial++;launched=false;next=Time.realtimeSinceStartup+0.6f;
    }
}
