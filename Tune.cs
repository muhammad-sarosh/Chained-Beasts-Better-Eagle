using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BetterEagle;

internal static class Tune
{
    internal sealed class Setting
    {
        public float Value;
        public Setting(float value) => Value=value;
        public bool On => Value>0;
        public float Factor => Value/100f;
        public void Set(float value) => Value=value;
    }
    internal static readonly Setting
        Delay=new(.65f),
        Speed=new(23),
        Fast=new(.22f),
        Slow=new(.55f),
        Arc=new(.6f),
        Spin=new(1),
        Embed=new(1),
        Pull=new(5),
        Return=new(20),
        Radius=new(.32f),
        Cap=new(0),
        Repeat=new(0),
        Scenery=new(50),
        Explosive=new(1),
        Base=new(0),
        Persist=new(1),
        Seconds=new(4),
        GameCredit=new(1),
        Refund=new(1),
        NormalKill=new(1),
        Percent=new(0),
        MiniPct=new(25),
        BossPct=new(15),
        Mini=new(1),
        MiniDamage=new(20),
        Boss=new(1),
        ByHits=new(1),
        PerWeapon=new(1),
        Hits=new(5),
        Damage=new(40),
        ThrowBackstab=new(0),
        Shieldless=new(1),
        Unknown=new(1),
        Cost=new(35),
        Perfect=new(0),
        Window=new(.25f);
    // Special versions share
    // the timing of their ordinary counterpart unless noted below.
    static readonly int[] hitTable={6,12,5,4,3,5,3,6,3,5};
    internal static float RequiredHits(PickupType type){
        if(!PerWeapon.On)return Hits.Value;
        int i=type switch{
            PickupType.Sword or PickupType.SwordDefensive or PickupType.FlamingSword or PickupType.CritSword=>0,
            PickupType.Spear or PickupType.SpearDefensive or PickupType.PiercingSpear or PickupType.HookSpear or PickupType.Javelin or PickupType.Javelin_Germania=>1,
            PickupType.Mace or PickupType.CrossbowEmpty=>2,
            PickupType.Flail or PickupType.FlailDefensive=>3,
            PickupType.Axe=>4,
            PickupType.GreatSword=>5,
            PickupType.Club_2H or PickupType.KnockbackClub or PickupType.Chair=>6,
            PickupType.MainHandDefault or PickupType.None=>7,
            PickupType.Flail_1=>8,
            _=>9
        };
        return hitTable[i];
    }

    // The roster switch has already been bound. Remove retired preview settings.
    internal static void Clean(ConfigFile cfg)
    {
        var unused=typeof(ConfigFile).GetProperty("OrphanedEntries",
            System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        if(unused?.GetValue(cfg) is Dictionary<ConfigDefinition,string> old && old.Count>0){
            old.Clear();
            cfg.Save();
        }
    }
}
