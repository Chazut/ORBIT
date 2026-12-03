using EFT;
using Orbit.Entities;
using UnityEngine;

Orbit.Systems.DormancySystem.TestDetection();
namespace Orbit.Systems
{
    public partial class DormancySystem
    {
        public static void TestDetection()
        {
            int checks=0;
            void Check(bool pass,string name) { if(!pass)throw new Exception(name);checks++; }
            GhostUnit Unit(float x,float y,float z,bool sniper=false,float weaponReach=60,bool orbit=false)
            {
                var bot=new BotOwner();bot.GetPlayer.Position=new(x,y,z);
                bot.Profile.Info.Settings.Role=sniper?WildSpawnType.marksman:WildSpawnType.assault;
                var unit=new GhostUnit { Key="test",Label="test",IsSavage=true,KillRange=100,Squad=null,VanillaKey=null,Reach=weaponReach,SniperReach=SniperDetectionReach(bot,weaponReach) };
                if(orbit)unit.Agents.Add(new(){Bot=bot});else unit.VanillaBots.Add(bot);
                return unit;
            }
            bool Find(GhostUnit a,GhostUnit b)=>TryFindGhostContact(a,b,out _,out _,out _,out _,out _);
            foreach(var orbit in new[]{false,true})foreach(var swapped in new[]{false,true})
            {
                var sniper=Unit(0,300,0,true,60,orbit);var target=Unit(200,0,0);
                var a=swapped?target:sniper;var b=swapped?sniper:target;
                Check(TryFindGhostContact(a,b,out var pa,out var pb,out var ds,out var reach,out var horizontal),"elevated sniper detects either direction");
                Check(ds==40000&&reach==200&&horizontal,"200m boundary uses XZ");
                Check((pa-pb).sqrMagnitude==130000,"physical positions keep altitude for sight/combat");
                target.VanillaBots[0].GetPlayer.Position.x=200.01f;
                Check(!Find(a,b),"horizontal range remains bounded");
            }
            var plain=Unit(0,100,0);var ground=Unit(0,0,0);
            Check(!Find(plain,ground),"ordinary scav retains 3D detection");
            plain.VanillaBots[0].GetPlayer.Position=new(0,60,0);
            Check(TryFindGhostContact(plain,ground,out _,out _,out var normalDistance,out _,out var normalHorizontal)&&normalDistance==3600&&!normalHorizontal,"ordinary exact range unchanged");
            var scoped=Unit(0,1000,0,true,360);
            Check(scoped.SniperReach==360&&Find(scoped,Unit(360,0,0)),"optics retain extension above minimum");
            Check(Unit(0,0,0,true,600).SniperReach==400,"sniper range capped at400");
            Check(Unit(0,0,0,false,400).SniperReach==0,"ordinary scoped bot never gains planar detection");
            Check(!Find(Unit(0,0,0),Unit(0,0,61)),"Z axis included in detection");
            Check(Find(Unit(0,-1000,0,true),Unit(120,0,160)),"horizontal Pythagorean boundary ignores signed height");
            var mixed=Unit(0,500,0,true);mixed.VanillaBots.Add(Unit(1000,0,0).VanillaBots[0]);
            Check(!Find(mixed,Unit(1150,0,0)),"regular member cannot borrow sniper reach");
            Check(Find(mixed,Unit(1040,0,0)),"regular member retains own contact");
            Check(TryFindGhostContact(mixed,Unit(150,0,0),out var source,out _,out _,out _,out var sniperSource)&&source.y==500&&sniperSource,"sniper is the selected source");
            var night=new DormancySystem{_darkness=1};var dark=Unit(0,400,0,true,360);
            night.ApplyNightReach(dark);
            Check(dark.SniperReach==35&&dark.Reach==35&&!Find(dark,Unit(36,0,0)),"night penalty preserves35m cap");
            dark=Unit(0,400,0,true,360);dark.NightCapable=true;night.ApplyNightReach(dark);
            Check(dark.SniperReach==360&&Find(dark,Unit(300,0,0)),"night vision preserves detection reach");
            // Non-sniper selection matches the previous nearest-member 3D rule across many layouts.
            var rng=new Random(219);
            for(int run=0;run<250;run++)
            {
                var a=Unit(rng.Next(200),rng.Next(200),rng.Next(200),weaponReach:rng.Next(40,401));
                var b=Unit(rng.Next(200),rng.Next(200),rng.Next(200),weaponReach:rng.Next(40,401));
                a.Agents.Add(new(){Bot=Unit(rng.Next(200),rng.Next(200),rng.Next(200)).VanillaBots[0]});
                var expected=Math.Min((a.Agents[0].Position-b.VanillaBots[0].GetPlayer.Position).sqrMagnitude,(a.VanillaBots[0].GetPlayer.Position-b.VanillaBots[0].GetPlayer.Position).sqrMagnitude);
                var found=TryFindGhostContact(a,b,out _,out _,out var actual,out _,out var planar);
                Check(found==(expected<=MathF.Pow(Math.Max(a.Reach,b.Reach),2))&&(!found||actual==expected&&!planar),"legacy distance selection "+run);
            }
            var probeA=Unit(0,300,0,true);var probeB=Unit(150,0,0);
            for(int i=0;i<10000;i++)Find(probeA,probeB);
            var before=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<10000;i++)Find(probeA,probeB);
            Check(GC.GetAllocatedBytesForCurrentThread()==before,"contact search allocates zero memory per poll");
            Console.WriteLine($"Ghost detection: {checks} checks passed (actual selector, range and night policy; engine doubles)");
        }
    }
}
