using System;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace BetterEagle;

static partial class Recall
{
    // Projectile.DealDamage runs on the thrower's peer, even for online games.
    // Other peers only animate their cached model and never grant a pickup.
    const string Feedback="chainedbeasts.bettereagle.feedback";
    static CustomMessagingManager channel;
    static readonly Flight[] previews=new Flight[4];

    [HarmonyPatch(typeof(GameLevel),"OnNetworkSpawn"), HarmonyPostfix]
    static void Connect(){
        channel=NetworkManager.Singleton.CustomMessagingManager;
        if(channel!=null)
            channel.RegisterNamedMessageHandler(Feedback,(Action<ulong,FastBufferReader>)ReceiveFeedback);
    }

    static void Disconnect(){
        if(channel!=null && NetworkManager.Singleton)
            channel.UnregisterNamedMessageHandler(Feedback);
        channel=null;
        for(int i=0;i<previews.Length;i++){
            if(previews[i]?.Visual!=null)UnityEngine.Object.Destroy(previews[i].Visual);
            previews[i]=null;
        }
    }

    [HarmonyPatch(typeof(Projectile),"Launch"),HarmonyPostfix]
    static void SaveModel(Projectile __instance){
        var p=__instance;
        if(p.IsOwnerOfThrower || !p.throwerAgent || !Weapon(p.pickupType) || !ChannelReady())return;
        var owner=p.throwerAgent.TryCast<Player>();
        if(!owner || owner.PlayerData?.BeastType!=BeastType.Eagle)return;
        int i=owner.PlayerIndex;
        if((uint)i>=4)return;
        var data=p.ToPickup();
        if(data==null)return;
        var visual=Model(p);
        if(!visual)return;
        if(previews[i]?.Visual!=null)UnityEngine.Object.Destroy(previews[i].Visual);
        previews[i]=new Flight{Replica=true,Owner=owner,Data=data,Visual=visual,Rotation=visual.transform.rotation};
        visual.SetActive(false);
        AddGlow(p,visual);
    }
    static bool ChannelReady()=>channel!=null && NetworkManager.Singleton && NetworkManager.Singleton.IsListening;

    internal static void Notify(Player owner,PickupType type,Vector3 point){
        if(!ChannelReady())return;
        try{
            var net=NetworkManager.Singleton;
            var writer=new FastBufferWriter(17,Unity.Collections.Allocator.Temp,17);
            try{
                writer.WriteByteSafe((byte)owner.PlayerIndex);
                foreach(var b in BitConverter.GetBytes((int)type))writer.WriteByteSafe(b);
                foreach(var value in new[]{point.x,point.y,point.z})
                    foreach(var b in BitConverter.GetBytes(value))writer.WriteByteSafe(b);
                if(!net.IsServer){
                    channel.SendNamedMessage(Feedback,NetworkManager.ServerClientId,writer,NetworkDelivery.ReliableSequenced);
                    return;
                }
                var ids=net.ConnectedClientsIds;
                int count=ids.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<ulong>>().Count;
                for(int j=0;j<count;j++)
                    if(ids[j]!=NetworkManager.ServerClientId && ids[j]!=owner.OwnerClientId)
                        channel.SendNamedMessage(Feedback,ids[j],writer,NetworkDelivery.ReliableSequenced);
            }finally{writer.Dispose();}
        }catch(Exception ex){Plugin.Logger.LogWarning(ex);}
    }
    // The native timed-effect API only takes effect on the owning peer.
    // Only the server may request a charge; the owner replicates it normally.
    internal static bool GrantOwner(Player player){
        if(!ChannelReady() || !player.IsServer || player.IsOwner)return false;
        var writer=new FastBufferWriter(1,Unity.Collections.Allocator.Temp,1);
        try{
            writer.WriteByteSafe((byte)player.PlayerIndex);
            channel.SendNamedMessage(Feedback,player.OwnerClientId,writer,NetworkDelivery.ReliableSequenced);
            return true;
        }finally{writer.Dispose();}
    }
    static void ReceiveFeedback(ulong sender,FastBufferReader reader){
        // Length includes the Netcode header. Position points at our payload.
        bool server=NetworkManager.Singleton.IsServer;
        if(!server && sender!=NetworkManager.ServerClientId)return;
        int length=reader.Length-reader.Position;
        if(length==1 && !server){
            reader.ReadByteSafe(out byte slot);
            if(slot>=4 || !Plugin.Chosen[slot])return;
            foreach(var p in UnityEngine.Object.FindObjectsOfType<Player>())
                if(p.IsOwner && p.PlayerIndex==slot && p.IsSpawned && !p.IsDead && p.PlayerData?.BeastType==BeastType.Eagle){
                    p.ApplyPowerThrow(86400f);
                    break;
                }
            return;
        }
        if(length!=17)return;
        var bytes=new byte[17];
        for(int j=0;j<bytes.Length;j++)reader.ReadByteSafe(out bytes[j]);
        int i=bytes[0];
        if(i>=4)return;
        var type=(PickupType)BitConverter.ToInt32(bytes,1);
        var f=previews[i];
        Plugin.Diagnostics?.LogInfo($"Return {i} for {type} cached={f?.Data?.pickupType}");
        if(f==null || !f.Visual || !f.Owner || f.Data.pickupType!=type)return;
        if(server && f.Owner.OwnerClientId!=sender)return;
        if(!Plugin.Chosen[i])return;
        f.Start=new Vector3(BitConverter.ToSingle(bytes,5),BitConverter.ToSingle(bytes,9),BitConverter.ToSingle(bytes,13));
        if(!float.IsFinite(f.Start.sqrMagnitude))return;
        previews[i]=null;
        if(server)Notify(f.Owner,type,f.Start);
        f.Visual.transform.position=f.Start;
        f.Visual.SetActive(true);
        foreach(var fx in f.Visual.GetComponentsInChildren<ParticleSystem>())fx.Play(false);
        f.Due=Time.time+Tune.Delay.Value;
        flights.Add(f);
    }
}
