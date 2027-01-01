using System;
using HarmonyLib;
using UnityEngine;
using Unity.Netcode;
using Page=UIGameServerLobbyPage;
using Column=UIGameServerLobbyCharacter;
using Variant=UIGameServerLobbyCharacterVariant;

namespace BetterEagle;

[HarmonyPatch]
internal static class Picker
{
    const int Eagle=(int)BeastType.Eagle;
    const string Channel="chainedbeasts.bettereagle.choice";
    static readonly Column[] extra=new Column[4];
    static readonly bool[] focus=new bool[4], styled=new bool[4];
    static CustomMessagingManager messages;
    static readonly bool[] dirty=new bool[4];
    static readonly (bool focus,bool chosen,int state,int beast,int variant)[] drawn=new (bool,bool,int,int,int)[4];
    static readonly int[] sentFrame=new int[4];
    static readonly bool[] lastValue=new bool[4];

    internal static void Open(){
        Array.Fill(dirty,true); Array.Fill(sentFrame,-1); Array.Clear(extra); Array.Clear(focus); Array.Clear(styled);
        messages=NetworkManager.Singleton?.CustomMessagingManager;
        if(messages!=null)messages.RegisterNamedMessageHandler(Channel,
            (Action<ulong,FastBufferReader>)Receive);
        // A late joiner missed choices broadcast before its lobby spawned.
        if(messages!=null && !Plugin.Lobby.IsServer){
            var request=new FastBufferWriter(1,Unity.Collections.Allocator.Temp,1);
            try{
                request.WriteByteSafe(255);
                messages.SendNamedMessage(Channel,NetworkManager.ServerClientId,request,NetworkDelivery.ReliableSequenced);
            }finally{request.Dispose();}
        }
    }
    internal static void Close(){
        messages?.UnregisterNamedMessageHandler(Channel);
        messages=null;
    }

    // Only the extra choice travels outside the game's usual Eagle selection.
    static void Receive(ulong sender,FastBufferReader reader){
        // Netcode passes a reader positioned after its message header.
        if(!Plugin.Lobby)return;
        if(Plugin.Lobby.IsServer && reader.Length-reader.Position==1){
            reader.ReadByteSafe(out byte request);
            if(request==255)
                for(int slot=0;slot<4;slot++)
                    if(Plugin.Chosen[slot])Send(slot);
            return;
        }
        if(reader.Length-reader.Position!=2)return;
        reader.ReadByteSafe(out byte i);
        reader.ReadByteSafe(out byte value);
        if(i>=4 || value>1)return;
        if(Plugin.Lobby.IsServer){
            var owner=NetworkSession.Instance.GetClientByPlayerIndex(i);
            if(owner==null || owner.NetworkID!=sender){Plugin.Logger.LogWarning($"Slot {i} owner={owner?.NetworkID} sender={sender}");return;}
        }else if(sender!=NetworkManager.ServerClientId)return;
        Plugin.Logger.LogInfo($"Accepted slot {i} choice={value}");
        Plugin.Chosen[i]=value!=0;
        if(Plugin.Lobby.IsServer)Send(i);
    }
    static void Send(int i){
        if(messages==null || !NetworkManager.Singleton.IsListening)return;
        // Local host RPCs re-enter on delivery. Suppress duplicate messages only within this frame.
        if(sentFrame[i]==Time.frameCount && lastValue[i]==Plugin.Chosen[i])return;
        sentFrame[i]=Time.frameCount;
        lastValue[i]=Plugin.Chosen[i];
        var writer=new FastBufferWriter(2,Unity.Collections.Allocator.Temp,2);
        try{
            writer.WriteByteSafe((byte)i);
            writer.WriteByteSafe((byte)(Plugin.Chosen[i]?1:0));
            if(Plugin.Lobby.IsServer){
                var ids=NetworkManager.Singleton.ConnectedClientsIds;
                int count=ids.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<ulong>>().Count;
                for(int j=0;j<count;j++){
                    var id=ids[j];
                    if(id!=NetworkManager.ServerClientId)messages.SendNamedMessage(Channel,id,writer,NetworkDelivery.ReliableSequenced);
                }
            }else messages.SendNamedMessage(Channel,NetworkManager.ServerClientId,writer,NetworkDelivery.ReliableSequenced);
        }finally{writer.Dispose();}
    }

    static void Add(Page page,int i){
        var options=page.characterOptions;
        if(options==null || options.Length<2)return;
        int k=0;
        while(k<options.Length && options[k].beastType!=BeastType.Eagle)k++;
        if(k==options.Length)return;
        var source=options[k];
        var clone=UnityEngine.Object.Instantiate(source.gameObject,source.transform.parent,false).GetComponent<Column>();
        extra[i]=clone;
        clone.name="Better Eagle";
        clone.transform.SetSiblingIndex(source.transform.GetSiblingIndex()+1);
        clone.Initialise(page.controller,i,BeastType.Eagle);
        float scale=options.Length/(options.Length+1f);
        float step=(options[1].transform.localPosition.x-options[0].transform.localPosition.x)*scale;
        for(int j=0;j<=options.Length;j++){
            var t=(j==k+1?clone:options[j>k?j-1:j]).transform;
            var pos=t.localPosition;
            pos.x=(j-options.Length*.5f)*step;
            t.localPosition=pos;
            t.localScale=new Vector3(scale,1,1);
        }
    }

    [HarmonyPatch(typeof(GameServerLobby),"HandleNavigationCharacterSelectRpc"),HarmonyPrefix]
    static void StartChoice(ClientIdentifier __0){
        int i=(int)__0.PlayerIndex;
        if((uint)i<4)focus[i]=Plugin.Chosen[i];
    }
    [HarmonyPatch(typeof(GameServerLobby),"HandleNavigationRpc"),HarmonyPrefix]
    static bool Move(GameServerLobby __instance, ClientIdentifier __0,int __1){
        int i=(int)__0.PlayerIndex;
        if(Plugin.Replace || (uint)i>=4 || !NetworkSession.Instance.IsLocalClient(__0))return true;
        var s=__instance.uiState;
        if(s.GetState(i)!=GameServerLobby.eState.CHARACTER_NAVIGATE)return true;
        var dir=(eNavigation)__1;
        if(dir!=eNavigation.Left && dir!=eNavigation.Right)return true;
        bool right=dir==eNavigation.Right;
        if(s.navBeastIndex[i]==Eagle && focus[i]!=right){
            focus[i]=right;
            // Both columns use the same native ID. Moving between them does
            // not always dirty the game's navigation state.
            int v=s.navBeastVariantIndex[i];
            if(extra[i] && (uint)v<3){
                foreach(var opt in extra[i].transform.parent.GetComponentsInChildren<Column>())
                    if(opt.beastType==BeastType.Eagle)
                        opt.GetNavigationVariant(v).SetFocus((opt==extra[i])==right,false,true);
            }
            // No remote cursor change is needed between identical native indices.
            return false;
        }
        // A local host can enter the RPC again on delivery. Keep the
        // current column until the native move has actually left Eagle.
        if(s.navBeastIndex[i]!=Eagle)focus[i]=!right;
        return true;
    }

    [HarmonyPatch(typeof(Variant),"HandleFocusInternal"),HarmonyPrefix]
    static void FocusVariant(Variant __instance,ClientIdentifier __0,bool __1){
        if(__1)Point(__instance,__0);
    }
    [HarmonyPatch(typeof(Variant),"HandleSelectedInternal"),HarmonyPrefix]
    static void ChooseVariant(Variant __instance,ClientIdentifier __0)=>Point(__instance,__0);

    static void Point(UIClientNavigationButton button,ClientIdentifier client){
        var v=button?.TryCast<Variant>();
        int i=(int)client.PlayerIndex;
        if(v && (uint)i<4 && extra[i] && v.beastType==BeastType.Eagle)
            focus[i]=v.GetComponentInParent<Column>()==extra[i];
    }
    [HarmonyPatch(typeof(Page),"HandleNavigationButtonHover"),HarmonyPrefix]
    static void Hover(UIClientNavigationButton __0,ClientIdentifier __1,bool __2){
        if(__2)Point(__0,__1);
    }
    [HarmonyPatch(typeof(Page),"HandleNavigationButtonSelected"),HarmonyPrefix]
    static void Press(UIClientNavigationButton __0,ClientIdentifier __1)=>Point(__0,__1);

    [HarmonyPatch(typeof(Page),"GetNavigationBeastPage"),HarmonyPostfix]
    static void Target(Page __instance,int __0,int __1,ref UIClientNavigationButton __result){
        int i=__instance.playerIndex;
        if((uint)i<4 && focus[i] && extra[i] && __0==Eagle && (uint)__1<3)
            __result=extra[i].GetNavigationVariant(__1);
    }

    // Controller submit can commit the highlighted entry without invoking
    // the pointer's variant selection callback. Capture it before leaving.
    [HarmonyPatch(typeof(GameServerLobby),"HandleSubmitRpc"),HarmonyPrefix]
    static void Submit(GameServerLobby __instance,ClientIdentifier __0){
        int i=(int)__0.PlayerIndex;
        var s=__instance.uiState;
        if((uint)i>=4 || s==null)return;
        if(s.GetState(i)==GameServerLobby.eState.CHARACTER_NAVIGATE)
            Select(__0,s.navBeastIndex[i]);
        else if(s.GetState(i)==GameServerLobby.eState.CHARACTER_CONFIRM || s.GetState(i)==GameServerLobby.eState.CHARACTER_SELECT)Confirm(__instance,__0);
    }

    [HarmonyPatch(typeof(GameServerLobby),"HandleNavigationCharacterConfirmRpc"),HarmonyPrefix]
    static void Confirm(GameServerLobby __instance,ClientIdentifier __0){
        int i=(int)__0.PlayerIndex;
        if((uint)i>=4 || !NetworkSession.Instance.IsLocalClient(__0))return;
        var s=__instance.uiState;
        if(s==null || s.GetState(i)==GameServerLobby.eState.CHARACTER_NAVIGATE)return;
        Plugin.Chosen[i]=s.beastIndex[i]==Eagle && (Plugin.Replace || Plugin.Chosen[i]);
        Send(i);
    }

    [HarmonyPatch(typeof(GameServerLobby),"HandleCharacterVariantSelectedRpc"),HarmonyPrefix]
    static void Select(ClientIdentifier __0,int __1){
        int i=(int)__0.PlayerIndex;
        if((uint)i>=4 || !NetworkSession.Instance.IsLocalClient(__0))return;
        Plugin.Chosen[i]=__1==Eagle && (Plugin.Replace || focus[i]);
        Send(i);
    }

    static readonly string[] names={"Better Lethal Eagle","Better Silent Eagle","Better Patient Eagle"};
    static readonly string[] skills={
        "Empowered throws return.\nKills empower throws.\nBuild charge with melee hits on bosses and minibosses.",
        "Empowered throws return.\nBackstabs empower throws.",
        "Empowered throws return.\nBlocks empower throws.\nShieldless blocks cost 35% stamina."
    };
    [HarmonyPatch(typeof(Page),"Refresh"),HarmonyPostfix]
    static void Invalidate(Page __instance){
        int i=__instance.playerIndex;
        if((uint)i<4)dirty[i]=true;
    }

    [HarmonyPatch(typeof(Page),"Update"),HarmonyPostfix]
    static void Display(Page __instance){
        var page=__instance;
        int i=page.playerIndex;
        var s=page.uiState;
        if(!Plugin.Lobby || (uint)i>=4 || s==null || !s.connected[i])return;
        var state=s.GetState(i);
        bool nav=state==GameServerLobby.eState.CHARACTER_NAVIGATE;
        var key=(focus[i],Plugin.Chosen[i],(int)state,nav?s.navBeastIndex[i]:s.beastIndex[i],nav?s.navBeastVariantIndex[i]:s.beastVariantIndex[i]);
        if(!dirty[i] && drawn[i]==key)return;
        if(!nav && s.beastIndex[i]!=Eagle && !styled[i])return;
        var client=NetworkSession.Instance.GetClientByPlayerIndex((ulong)i);
        if(client==null)return;
        bool local=NetworkSession.Instance.IsLocalClient(client);
        dirty[i]=false;
        drawn[i]=key;
        // A saved Eagle can be readied without opening the picker.
        if(local && Plugin.Replace && !nav && Plugin.Chosen[i]!=(s.beastIndex[i]==Eagle)){
            Plugin.Chosen[i]=s.beastIndex[i]==Eagle;
            Send(i);
        }
        if(nav && !Plugin.Replace){
            if(!extra[i])Add(page,i);
            if(extra[i]){
                int b=s.navBeastIndex[i],chosen=s.beastIndex[i];
                try{
                    foreach(var opt in page.characterOptions)
                        if(opt.beastType==BeastType.Eagle){
                            s.navBeastIndex[i]=focus[i]?-1:b;
                            s.beastIndex[i]=Plugin.Chosen[i]?-1:chosen;
                            opt.Refresh(s,local);
                            break;
                        }
                    s.navBeastIndex[i]=focus[i]?b:-1;
                    s.beastIndex[i]=Plugin.Chosen[i]?chosen:-1;
                    extra[i].Refresh(s,local);
                }finally{s.navBeastIndex[i]=b;s.beastIndex[i]=chosen;}
            }
        }
        bool better=nav && local ? Plugin.Replace || focus[i] : Plugin.Chosen[i];
        int v=nav?s.navBeastVariantIndex[i]:s.beastVariantIndex[i];
        if(!better || (nav?s.navBeastIndex[i]:s.beastIndex[i])!=Eagle || (uint)v>=3){
            if(styled[i]){
                page.characterName.OnLocalize(true);
                page.characterDescription.OnLocalize(true);
                styled[i]=false;
            }
            return;
        }
        styled[i]=true;
        page.characterName.GetComponent<TMPro.TMP_Text>().text=names[v];
        page.characterDescription.GetComponent<TMPro.TMP_Text>().text=skills[v];
    }
}
