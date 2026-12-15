using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading;
using Orbis.Flat;
using Orbis.Planet;

internal static class ClearingRegression
{
    sealed class Plain:ICityTerrain
    {
        public bool IsWater(double x,double y)=>false;
        public bool IsSteep(double x,double y)=>false;
    }
    public static void Run()
    {
        int checks=0;
        void Check(bool ok,string label) { ++checks; if(!ok)throw new Exception(label); }
        for(int k=0;k<32;k++)
        {
            var village=new CitySite{Seed=(ulong)(k+5),HalfExtent=360,Terrain=new Plain(),RuralStage=k%3,Trade=CountryTrade.Grain};
            village.AddTrunks(k*.27,Math.PI+k*.27+.12);
            var initial=new CityGrowth(village);
            initial.Grow(0,0);
            var plots=CityLayout.Build(initial).Lots.Where(l=>l.Zone==CityZone.Field).Select(l=>FarmPlot.KeyOf(l.Outline)).ToArray();
            initial.Grow(0,2800);
            var later=CityLayout.Build(initial);
            Check(plots.Length>=3 && plots.SequenceEqual(later.Lots.Where(l=>l.Zone==CityZone.Field).Select(l=>FarmPlot.KeyOf(l.Outline))),"population growth redrew the farm survey");
            Check(later.Lots.Where(l=>l.Zone!=CityZone.Field).All(l=>later.Lots.Where(o=>o.Zone==CityZone.Field)
                .All(o=>!CityGeometry.ConvexOverlap(o.Outline,l.Outline))),"new household encroached on a crop");
        }
        var w=FlatGenerator.Generate(64,32,"town-warehouse",TerrainPreset.Continents,CancellationToken.None);
        CheckLooseStones(FlatSave.Decode(FlatSave.Encode(w)),Check);
        var forest=FlatHarvestResources.Of(w);
        var tree=default(FlatTreeInstance);
        bool found=false;
        for(int tile=0;tile<w.Count && !found;tile++)
            for(int slot=0;slot<FlatPhysicalTrees.SlotsPerTile && !found;slot++)
                found=FlatPhysicalTrees.TryGet(w,tile,slot,out tree)&&tree.FruitReady;
        Check(found,"no real fruit tree");
        double unit=2*Math.PI/w.Width/60;
        var origin=new PlanetLocation(tree.Longitude,tree.Latitude);
        var frame=new PlanetLocalProjection(origin);
        var ground=new FarmChart(origin.Longitude,origin.Latitude,unit);
        var near=new List<FlatTreeInstance>();
        FlatPhysicalTrees.CollectNear(w,origin.Longitude,origin.Latitude,unit*100,near);
        double nearest=100;
        foreach(var n in near)
        {
            var local=frame.Log(PlanetCoordinateSystem.SurfaceNormal(new PlanetLocation(n.Longitude,n.Latitude)));
            var p=ground.Local(n.Longitude,n.Latitude);
            Check(Math.Abs(p.X-local.X/unit)<1e-6 && Math.Abs(p.Y-local.Y/unit)<1e-6,"chart drift");
            if(n.Tile!=tree.Tile || n.Slot!=tree.Slot)nearest=Math.Min(nearest,p.Length);
        }
        double half=Math.Min(11,nearest*.48);
        Check(half>1,"test area too small");
        var q=CityGeometry.Quad(default,CityPoint.FromAngle(.57),half,half*.85);
        var site=new CityLayout();
        var lot=new CityLot{Zone=CityZone.Field,Outline=q.ToList()};
        site.Lots.Add(lot);
        const int city=465,realm=2;
        var work=new CityFarm(ground,new CityPoint(-12,12),site);
        var raw=work.Plots[0];
        foreach(var corner in q)
        {
            var field=new CityFarm(ground,corner*1.5,site);
            var plot=field.Plots[0];
            var last=field.Pass(plot,0,out var initial);
            Check(plot.Contains(last) && initial.Length>.99,"worker starts off plot");
            for(int k=1;k<=128;k++)
            {
                var here=field.Pass(plot,k/128d,out var dir);
                Check(plot.Contains(here) && dir.Length>.99 && (last-here).Length<=plot.RunLength/128+.05,"row jump");
                last=here;
            }
            Check((last-field.Pass(plot,0,out _)).Length>plot.HalfDepth,"work remained in the centre");
        }
        int logs=forest.StandingWood[tree.Tile];
        Check(work.Map(0)==null,"a planned field starts off as painted farmland");
        Check(raw.Phase==FarmPhase.Survey&&!raw.Cleared&&work.ReadyCount==0,"preview generated crops");
        work.Advance(w,100,1000,0,realm,city);
        Check(raw.Phase==FarmPhase.Survey&&forest.StandingWood[tree.Tile]==logs,"unstaffed grant");
        bool chopping=false,packed=false,digging=false,planting=false,returned=false;
        byte[] Pack()
        {
            using var ms=new MemoryStream();
            using(var bw=new BinaryWriter(ms,System.Text.Encoding.UTF8,true))work.Write(bw);
            return ms.ToArray();
        }
        void Reload()
        {
            var record=Pack();
            w.TownWork[city]=record;
            var save=FlatSave.Encode(w);
            w=FlatSave.Decode(save);
            forest=FlatHarvestResources.Of(w);
            using var br=new BinaryReader(new MemoryStream(w.TownWork[city]));
            work=CityFarm.Read(br);
            work.Rebind(w);
            raw=work.Plots[0];
            Check(Pack().SequenceEqual(record),"non-repeatable work record");
            Check(br.BaseStream.Position==br.BaseStream.Length,"unread work bytes");
        }
        for(int i=0;i<2000 && !raw.Planted;i++)
        {
            double sec=i*.1;
            w.Day=sec/120;
            work.Advance(w,w.Day,.1,1,realm,city);
            var warehouse=forest.CityStock(city);
            if(raw.Phase==FarmPhase.Felling)
            {
                chopping=true;
                Check(FlatPhysicalTrees.TryGet(w,tree.Tile,tree.Slot,out var trunk)&&!trunk.IsStump,"felling an invisible trunk");
                Check(warehouse.Wood==0 && warehouse.Fruit==0 && !raw.Cleared,"prepaid work");
            }
            if(raw.Phase==FarmPhase.Grubbing)digging=true;
            if(raw.Phase==FarmPhase.Returning && !raw.Cargo.IsEmpty && !packed)
            {
                Check(raw.Cargo.Wood==logs-forest.StandingWood[tree.Tile] && raw.Cargo.Wood>0 && raw.Cargo.Fruit>0,"cut yield");
                Check(warehouse.Wood==0 && warehouse.Fruit==0 && !raw.Cleared,"cargo credited before depot");
                byte[] hauling=Pack();
                CityFarm Restore(byte[] data)
                {
                    using var reader=new BinaryReader(new MemoryStream(data));
                    return CityFarm.Read(reader,w.Count);
                }
                var replaced=new CityLayout();
                replaced.Lots.Add(new CityLot{Zone=CityZone.Field,
                    Outline=CityGeometry.Quad(new CityPoint(17,16),CityPoint.FromAngle(1),4,4).ToList()});
                var second=FlatSave.Decode(FlatSave.Encode(w));
                var copied=FlatHarvestResources.Of(second);
                CityFarm change=new CityFarm(ground,work.Depot,replaced);
                change.Inherit(Restore(hauling));
                change.Advance(second,w.Day,.4,1,realm+1,city+3);
                Check(change.Returning && change.Plots[0].Worker<0,"retired carrier was assigned a second plot");
                using var cache=new MemoryStream();
                using(var writer=new BinaryWriter(cache,System.Text.Encoding.UTF8,true))change.Write(writer);
                change.Release(second);change=Restore(cache.ToArray());
                double pending=raw.Duration-raw.Elapsed+2.5-.4;
                change.Advance(second,w.Day,pending-.05,1,realm+1,city+3);
                Check(change.Returning && change.Plots[0].Worker<0 && copied.CityStock(city+3).Wood==0,"retired cargo credited early");
                change.Advance(second,w.Day,.15,1,realm+1,city+3);
                Check(!change.Returning && change.Plots[0].Worker==0 && change.Plots[0].Elapsed<.101 &&
                    copied.CityStock(city+3).Wood==raw.Cargo.Wood,"lost in-flight cargo or worker time");
                change.Release(second);
                Reload();
                packed=true;
            }
            returned|=warehouse.Wood>0;
            if(raw.Phase==FarmPhase.Tilling)
            {
                Check(!raw.Tilled && raw.Coverage<=raw.Fraction+1e-8,"timber trip was mistaken for ploughing");
                if(raw.Fraction<.20)Check(work.Map(w.Day)==null,"map shows a ploughed field before work");
            }
            if(raw.Phase==FarmPhase.Sowing)
            {
                planting=true;
                Check(raw.Cleared && returned && !FlatPhysicalTrees.TryGet(w,tree.Tile,tree.Slot,out _),"tree in sown field");
            }
        }
        Check(chopping && packed && digging && planting && returned && raw.Planted,"missing real work phases");
        var planted=work.Map(w.Day);
        var mature=work.Map(w.Day+17);
        Check(planted!=null && planted.Get(lot)==FarmCover.Seed && mature.Get(lot)==FarmCover.Ripe,"field maturity in map");
        Check(planted.Get(lot)==FarmCover.Seed && ReferenceEquals(mature,work.Map(w.Day+17.9)),"field snapshot mutated on a worker");
        var region=new CityGrowth(new CitySite{Seed=5,HalfExtent=230,Terrain=new Plain()});
        var a=CityMapRaster.Render(region,site,128,40,true);
        var z=CityMapRaster.Render(region,site,128,40,true,fields:mature);
        Check(!a.SequenceEqual(z) && a[4*(64*128+64)+3]==0 && z[4*(64*128+64)+3]>180,"map renderer faked an unsown field");
        int wood=forest.CityStock(city).Wood,fruit=forest.CityStock(city).Fruit;
        Check(wood==logs-forest.StandingWood[tree.Tile] && fruit>0 && forest.Camp.Wood==wood && forest.RealmStock(realm).Fruit==fruit,"warehouse conservation");
        Reload();
        w.Day+=800;
        Check(!FlatPhysicalTrees.TryGet(w,tree.Tile,tree.Slot,out _),"regrowth on farm");
        Check(!FlatPhysicalTrees.TryCut(w,tree.Tile,tree.Slot,out _),"second timber grant");
        var survivor=near.First(n=>n.Slot!=tree.Slot||n.Tile!=tree.Tile);
        Check(FlatPhysicalTrees.TryGet(w,survivor.Tile,survivor.Slot,out _),"cleared outside parcel");
        work.Advance(w,w.Day,150,1,realm,city);
        Check(forest.CityStock(city).Wood==wood && forest.CityStock(city).Fruit==fruit,"duplicate clearing");
        Check(forest.CityStock(city).Grain>0,"no harvest");
        byte[] after=Pack();
        CityFarm Clone()
        {
            using var input=new BinaryReader(new MemoryStream(after));
            return CityFarm.Read(input,w.Count);
        }
        var a1=Clone();var b1=Clone();
        var noon=a1.Chart.Longitude/(Math.PI*2);
        double begin=1000-noon, end=begin+67.25;
        int grainA=forest.CityStock(city+1).Grain,grainB=forest.CityStock(city+2).Grain;
        a1.AdvanceCalendar(w,begin,begin+.005,120,1,realm,city+1);
        Check(a1.Plots[0].Phase==raw.Phase && a1.Plots[0].Elapsed==raw.Elapsed,"night work");
        a1.AdvanceCalendar(w,begin+.005,end,120,1,realm,city+1);
        for(double cursor=begin;cursor<end;)
        {
            double next=Math.Min(end,cursor+.0171);
            b1.AdvanceCalendar(w,cursor,next,120,1,realm,city+2);
            cursor=next;
        }
        int ga=forest.CityStock(city+1).Grain-grainA,gb=forest.CityStock(city+2).Grain-grainB;
        var left=a1.Plots[0];var right=b1.Plots[0];
        Check(ga==gb && ga>=3 && left.Phase==right.Phase && Math.Abs(left.Sown-right.Sown)<1e-7 &&
            Math.Abs(left.Elapsed-right.Elapsed)<1e-6,$"calendar changed on zoom {ga} vs {gb}: {left.Phase}/{right.Phase} {left.Sown}/{right.Sown}");
        a1.Release(w);b1.Release(w);
        work.Release(w);
        Check(FlatPhysicalTrees.TryGet(w,tree.Tile,tree.Slot,out var grown) && !grown.IsStump,"abandoned land permanently sterile");
        Console.WriteLine($"Clearing passed checks={checks}, wood={wood}, fruit={fruit}, grain={forest.CityStock(city).Grain}, outside tree alive, fallow regrowth ok");
    }

    static void CheckLooseStones(WorldData w,Action<bool,string> check)
    {
        var all=new List<SurfaceStone>();
        FlatPhysicalTrees.CollectStones(w,0,0,Math.PI,all);
        check(all.Count>64 && all.Select(p=>p.Key).Distinct().Count()==all.Count,"no unique 3D stone sites");
        foreach(var stone in all)
        {
            check(!FlatTerrainAnalysis.AreaWater(w.Water[stone.Tile]) && stone.Scale>.22 && stone.Scale<1.4,"floating or oversized rock");
            check(FlatPhysicalTrees.TryStone(w,stone.Key,out var again) && again.Longitude==stone.Longitude &&
                again.Latitude==stone.Latitude && again.Turn==stone.Turn && again.Form==stone.Form,"stone changed on zoom");
        }
        var stock=FlatHarvestResources.Of(w);
        var sample=all.First(s=>s.Units>0);
        var land=new FarmChart(sample.Longitude,sample.Latitude,2*Math.PI/w.Width/60);
        var site=new CityLayout();
        site.Lots.Add(new CityLot{Zone=CityZone.Field,Outline=CityGeometry.Quad(default,new CityPoint(1,0),2,2).ToList()});
        var farm=new CityFarm(land,new CityPoint(10,4),site);
        const int id=17,realm=3;
        bool lifted=false,carried=false;
        var plot=farm.Plots[0];
        for(int i=0;i<2000 && !plot.Planted;i++)
        {
            farm.Advance(w,2,.25,1,realm,id);
            if(plot.Phase==FarmPhase.Lifting)
            {
                lifted=true;
                check(!plot.Cleared && plot.StoneKey==sample.Key && FlatPhysicalTrees.TryStone(w,sample.Key,out _),"rock vanished before hand contact");
            }
            if(plot.Cargo.Stone>0&&!carried)
            {
                check(lifted && plot.Cargo.Stone==sample.Units && stock.CityStock(id).Stone==0 && !FlatPhysicalTrees.TryStone(w,sample.Key,out _),"stone collection before labour or before depot");
                using var payload=new MemoryStream();
                using(var writer=new BinaryWriter(payload,System.Text.Encoding.UTF8,true))farm.Write(writer);
                w.TownWork[id]=payload.ToArray();
                w=FlatSave.Decode(FlatSave.Encode(w));
                stock=FlatHarvestResources.Of(w);
                using var reader=new BinaryReader(new MemoryStream(w.TownWork[id]));
                farm=CityFarm.Read(reader,w.Count);farm.Rebind(w);plot=farm.Plots[0];
                check(!FlatPhysicalTrees.TryStone(w,sample.Key,out _) && plot.Cargo.Stone==sample.Units && !plot.Cargo.IsEmpty,"loaded duplicate or empty bag");
                carried=true;
            }
        }
        check(lifted&&carried&&plot.Planted&&stock.CityStock(id).Stone==sample.Units,"stone never reached warehouse");
        farm.Release(w);
        check(!FlatPhysicalTrees.TryStone(w,sample.Key,out _) && !FlatPhysicalTrees.TakeStone(w,sample.Key,out _),"resurvey created infinite stone");
        check(FlatPhysicalTrees.TryStone(w,all.Last().Key,out _),"cleared neighbour's stones");
        Console.WriteLine($"Ground stone survey sites={all.Count}, grades={all.Select(p=>p.Form).Distinct().Count()}, stowed={stock.CityStock(id).Stone}");
    }
}
