using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BetterEagle;

internal static class Tune
{
    static readonly string[] tabs={"Flight","Impact","Charge","Lethal","Silent","Patient","Hits"};
    static readonly List<Setting> all=new();
    static ConfigFile config;
    internal sealed class Setting
    {
        public readonly int Page;
        public readonly string Label, Unit;
        public readonly float Initial, Min, Max, Step;
        public float Value;
        internal ConfigEntry<float> Entry;
        public Setting(int page,string label,float initial,float min=0,float max=1,float step=1,string unit=null)
        {
            Page=page; Label=label; Initial=Value=initial; Min=min; Max=max; Step=step; Unit=unit;
            all.Add(this);
        }
        public bool On => Value>0;
        public float Factor => Value/100f;
        public void Set(float v) => Value=float.IsFinite(v)?Mathf.Clamp(Mathf.Round(v/Step)*Step,Min,Max):Initial;
        public string Text => Unit==null?(On?"On":"Off"):Value.ToString("0.##")+Unit;
    }
    internal static readonly Setting
        Delay=new(0,"Hold at impact",.65f,0,2,.05f," s"),
        Speed=new(0,"Return speed",23,5,60,1," m/s"),
        Fast=new(0,"Minimum flight",.22f,.05f,1,.01f," s"),
        Slow=new(0,"Maximum flight",.55f,.1f,2,.05f," s"),
        Arc=new(0,"Arc height",.6f,0,3,.1f," m"),
        Spin=new(0,"Rotations",1,0,4,.25f,""),
        Embed=new(1,"Stick on piercing hits",1),
        Pull=new(1,"Extraction damage",5,0,50,1,"%"),
        Return=new(1,"Return damage",20,0,100,1,"%"),
        Radius=new(1,"Contact radius",.32f,.05f,1,.01f," m"),
        Cap=new(1,"Enemy limit (0 = all)",0,0,15,1,""),
        Repeat=new(1,"Allow original target",0),
        Scenery=new(1,"Destructible damage",50,0,200,5,"%"),
        Explosive=new(1,"Allow explosive barrels",1),
        Base=new(1,"Outgoing throw bonus",0,0,25,1,"%"),
        Persist=new(2,"Keep until used",1),
        Seconds=new(2,"Timed duration",4,.5f,30,.5f," s"),
        Show=new(2,"Show ready indicator",1),
        GameCredit=new(3,"Use game kill credit",1),
        Refund=new(3,"Direct kill refund",1),
        NormalKill=new(3,"Normal throw kill charge",1),
        Percent=new(3,"Scale by max HP",0),
        MiniPct=new(3,"Miniboss HP per charge",25,5,100,1,"%"),
        BossPct=new(3,"Boss HP per charge",15,5,100,1,"%"),
        Mini=new(3,"Miniboss charge",1),
        MiniDamage=new(3,"Miniboss damage",20,5,150,5," HP"),
        Boss=new(3,"Boss charge",1),
        ByHits=new(3,"Count hits instead of damage",1),
        PerWeapon=new(3,"Hits by weapon",1),
        Hits=new(3,"Hits per charge",5,1,15,1,""),
        Damage=new(3,"Damage per charge",40,10,500,5," HP"),
        ThrowBackstab=new(4,"Throw backstab recharge",0),
        Shieldless=new(5,"Shieldless charge",1),
        Unknown=new(5,"Allow unidentified attacks",1),
        Cost=new(5,"Extra stamina cost",35,0,100,5,"%"),
        Perfect=new(5,"Require perfect timing",0),
        Window=new(5,"Perfect window",.25f,.05f,1,.05f," s");
    // Special versions share
    // the timing of their ordinary counterpart unless noted below.
    static readonly string[] groups={"Sword","Spear","Mace","Flail","Axe","Greatsword","Two-handed club","Unarmed","Heavy flail","Other melee"};
    static readonly Setting[] hitTable=Table(6,new[]{6,12,5,4,3,5,3,6,3,5});
    static Setting[] Table(int tab,int[] values){
        var table=new Setting[groups.Length];
        for(int i=0;i<table.Length;i++)table[i]=new Setting(tab,groups[i],values[i],1,40,1,"");
        return table;
    }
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
        return hitTable[i].Value;
    }
    static int page;
    static bool open,dirty;
    static string note="Changes apply live. Save to keep them.";
    internal static void Bind(ConfigFile cfg)
    {
        config=cfg;
        // BepInEx retains removed settings on upgrade. Drop only our retired keys.
        var unused=typeof(ConfigFile).GetProperty("OrphanedEntries",
            System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        if(unused?.GetValue(cfg) is Dictionary<ConfigDefinition,string> old){
            bool changed=false;
            foreach(var key in new[]{"Mark on melee backstab","Next attack bonus","Mark lifetime",
                "Direct throws consume","Show player marker","Mark on empowered hit"})
                changed|=old.Remove(new ConfigDefinition("Silent",key));
            changed|=old.Remove(new ConfigDefinition("Impact","Empowered body bonus"));
            changed|=old.Remove(new ConfigDefinition("Lethal","Miniboss hits"));
            foreach(var group in groups){
                changed|=old.Remove(new ConfigDefinition("Mini hits",group));
                changed|=old.Remove(new ConfigDefinition("Boss hits",group));
            }
            var previous=new ConfigDefinition("Lethal","Normal weapon kill charge");
            var current=new ConfigDefinition("Lethal",NormalKill.Label);
            if(old.TryGetValue(previous,out var saved)){
                if(!old.ContainsKey(current))old[current]=saved;
                old.Remove(previous);
                changed=true;
            }
            if(changed)cfg.Save();
        }
        foreach(var s in all)
        {
            s.Entry=cfg.Bind(tabs[s.Page],s.Label.Replace(" (0 = all)",""),s.Initial,
                s.Unit==null?"0 off, 1 on":$"{s.Min} to {s.Max} {s.Unit}");
            s.Set(s.Entry.Value);
        }
    }
    static void Save()
    {
        bool auto=config.SaveOnConfigSet;
        config.SaveOnConfigSet=false;
        try { foreach(var s in all)s.Entry.Value=s.Value; config.Save(); }
        finally {config.SaveOnConfigSet=auto;}
        dirty=false;
        note="Saved to Beast Manager config.";
    }
    static bool cursorOwned,previousVisible;
    static CursorLockMode previousLock;
    internal static void SyncCursor()
    {
        if(open){
            if(!cursorOwned){
                previousVisible=Cursor.visible;
                previousLock=Cursor.lockState;
                cursorOwned=true;
            }
            Cursor.lockState=CursorLockMode.None;
            Cursor.visible=true;
        }else if(cursorOwned){
            Cursor.lockState=previousLock;
            Cursor.visible=previousVisible;
            cursorOwned=false;
        }
    }
    internal static void Update()
    {
        var k=Keyboard.current;
        if(k!=null && k.f9Key.wasPressedThisFrame)open=!open;
        SyncCursor();
    }
    static void Changed()
    {
        dirty=true;
        note="Live preview. Save to keep changes.";
    }
    static bool Visible(Setting s){
        if(s.Page!=page)return false;
        if(s==NormalKill || s==Refund)return !GameCredit.On;
        if(s==PerWeapon)return ByHits.On;
        if(s==Hits)return ByHits.On && !PerWeapon.On;
        if(s==Percent)return !ByHits.On;
        if(s==MiniPct || s==BossPct)return !ByHits.On && Percent.On;
        if(s==MiniDamage || s==Damage)return !ByHits.On && !Percent.On;
        return true;
    }
    internal static void Draw()
    {
        SyncCursor();
        Skills.Draw();
        if(!open)return;
        const float width=520;
        float x=Screen.width-width-18, y=74;
        float n=all.FindAll(Visible).Count;
        float height=157+34*n;
        var area=new Rect(x,y,width,height);
        var old=GUI.color;
        GUI.color=new Color(.055f,.055f,.095f,.98f);
        GUI.DrawTexture(area,Texture2D.whiteTexture);
        GUI.color=old;
        GUI.Label(new Rect(x+15,y+9,370,24),"BETTER EAGLE     /     LIVE TUNING");
        if(GUI.Button(new Rect(x+420,y+6,86,26),"Close  F9")){open=false;SyncCursor();}
        for(int i=0;i<tabs.Length;i++)
        {
            GUI.color=i==page?new Color(1,.79f,.34f):old;
            if(GUI.Button(new Rect(x+12+71*i,y+40,69,28),tabs[i]))page=i;
        }
        GUI.color=old;
        float line=y+76;
        foreach(var s in all)
        {
            if(!Visible(s))continue;
            GUI.Label(new Rect(x+16,line+3,211,24),s.Label);
            float was=s.Value;
            if(s.Unit==null)
            {
                GUI.color=s.On?new Color(.5f,1,.77f):old;
                if(GUI.Button(new Rect(x+415,line,87,25),s.Text))s.Set(s.On?0:1);
                GUI.color=old;
            }
            else
            {
                if(GUI.Button(new Rect(x+222,line,25,25),"-"))s.Set(s.Value-s.Step);
                s.Set(GUI.HorizontalSlider(new Rect(x+256,line+6,133,19),s.Value,s.Min,s.Max));
                if(GUI.Button(new Rect(x+397,line,25,25),"+"))s.Set(s.Value+s.Step);
                GUI.Label(new Rect(x+431,line+3,86,25),s.Text);
            }
            if(was!=s.Value)
            {
                if(s==Fast && Slow.Value<Fast.Value)Slow.Set(Fast.Value+.025f);
                if(s==Slow && Fast.Value>Slow.Value)Fast.Set(Slow.Value);
                Changed();
            }
            line+=34;
        }
        GUI.Label(new Rect(x+16,line,490,23),note);
        if(GUI.Button(new Rect(x+14,line+29,154,29),"Reset this tab"))
        {
            foreach(var s in all)if(s.Page==page)s.Set(s.Initial);
            Changed();
        }
        if(GUI.Button(new Rect(x+181,line+29,154,29),"Revert all"))
        {
            foreach(var s in all)s.Set(s.Entry.Value);
            dirty=false; note="Restored saved settings.";
        }
        if(GUI.Button(new Rect(x+348,line+29,154,29),dirty?"Save changes":"Save"))Save();
    }
}
