using System;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace BetterEagle;

static partial class Recall
{
    // Peers only draw a copy. Damage, drops and inventory stay on the server.
    const string Feedback="chainedbeasts.bettereagle.feedback";
    static CustomMessagingManager channel;
    static readonly Flight[] previews=new Flight[4];

    [HarmonyPatch(typeof(GameLevel),"OnNetworkSpawn"), HarmonyPostfix]
    static void Connect(){
        channel=NetworkManager.Singleton.CustomMessagingManager;
        if(channel!=null && !NetworkManager.Singleton.IsServer)
            channel.RegisterNamedMessageHandler(Feedback,(Action<ulong,FastBufferReader>)ReceiveFeedback);
    }

    static void Disconnect(){
        if(channel!=null && NetworkManager.Singleton && !NetworkManager.Singleton.IsServer)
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
        if(p.IsServer || !p.throwerAgent || !Weapon(p.pickupType) || !ChannelReady())return;
        var owner=p.throwerAgent.TryCast<Player>();
        if(!owner || owner.PlayerData?.BeastType!=BeastType.Eagle)return;
        int i=owner.PlayerIndex;
        if((uint)i>=4)return;
        var data=p.ToPickup();
        if(data==null)return;
        var visual=Model(p);
        if(!visual)return;
        if(previews[i]?.Visual!=null)UnityEngine.Object.Destroy(previews[i].Visual);
        previews[i]=new Flight{Owner=owner,Data=data,Visual=visual,Rotation=visual.transform.rotation};
        visual.SetActive(false);
        AddGlow(p,visual);
    }
    static bool ChannelReady()=>channel!=null && NetworkManager.Singleton && NetworkManager.Singleton.IsListening;

    internal static void Notify(Player owner,PickupType type,Vector3 point){
        if(!ChannelReady() || !owner.IsServer)return;
        try{
            var ids=NetworkManager.Singleton.ConnectedClientsIds;
            int count=ids.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<ulong>>().Count;
            if(count<2)return;
            var writer=new FastBufferWriter(17,Unity.Collections.Allocator.Temp,17);
            try{
                writer.WriteByteSafe((byte)owner.PlayerIndex);
                foreach(var b in BitConverter.GetBytes((int)type))writer.WriteByteSafe(b);
                foreach(var value in new[]{point.x,point.y,point.z})
                    foreach(var b in BitConverter.GetBytes(value))writer.WriteByteSafe(b);
                for(int j=0;j<count;j++)
                    if(ids[j]!=NetworkManager.ServerClientId)
                        channel.SendNamedMessage(Feedback,ids[j],writer,NetworkDelivery.ReliableSequenced);
            }finally{writer.Dispose();}
        }catch(Exception ex){Plugin.Logger.LogWarning(ex);}
    }
    static void ReceiveFeedback(ulong sender,FastBufferReader reader){
        if(sender!=NetworkManager.ServerClientId || reader.Length!=17 || NetworkManager.Singleton.IsServer)return;
        var bytes=new byte[17];
        for(int j=0;j<bytes.Length;j++)reader.ReadByteSafe(out bytes[j]);
        int i=bytes[0];
        if(i>=4)return;
        var type=(PickupType)BitConverter.ToInt32(bytes,1);
        var f=previews[i];
        if(f==null || !f.Visual || !f.Owner || f.Data.pickupType!=type)return;
        previews[i]=null;
        f.Start=new Vector3(BitConverter.ToSingle(bytes,5),BitConverter.ToSingle(bytes,9),BitConverter.ToSingle(bytes,13));
        f.Visual.transform.position=f.Start;
        f.Visual.SetActive(true);
        foreach(var fx in f.Visual.GetComponentsInChildren<ParticleSystem>())fx.Play(false);
        f.Due=Time.time+Tune.Delay.Value;
        flights.Add(f);
    }
}
