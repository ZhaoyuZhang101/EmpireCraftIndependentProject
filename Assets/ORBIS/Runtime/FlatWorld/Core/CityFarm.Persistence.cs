using System;
using System.Collections.Generic;
using System.IO;

namespace Orbis.Flat
{
    public sealed partial class CityFarm
    {
        // A changed boundary retires the claim, not the person with a
        // load on their shoulder. Keep the worker and the remaining walk.
        readonly List<FarmPlot> carriers=new(MaxCrew);
        public int OrderCount=>plots.Count+carriers.Count;
        public FarmPlot OrderAt(int index)=>index<plots.Count?plots[index]:carriers[index-plots.Count];
        TownCargo transit; // unassigned, aggregate loads in early FRM1 records
        double remaining;
        public bool Returning=>!transit.IsEmpty || carriers.Count!=0;

        void TransferLoads(CityFarm target)
        {
            target.transit=transit;target.remaining=remaining;
            foreach(var carrier in carriers)target.carriers.Add(carrier);
            foreach(var plot in plots)
            {
                if(plot.Cargo.IsEmpty || target.plots.Contains(plot))continue;
                if(plot.Phase is not (FarmPhase.Returning or FarmPhase.Unloading))
                    Back(plot);
                target.carriers.Add(plot);
            }
        }
        const int Magic=0x314d5246; // FRM1 optional trailer of a TownWork entry
        const int Carriers=0x324d5246;
        const int Stones=0x334d5246;
        public void Write(BinaryWriter w)
        {
            bool stones=false;
            for(int i=0;i<OrderCount && !stones;i++)
            {
                var p=OrderAt(i);
                stones=p.StoneKey>=0 || p.Cargo.Stone!=0 || p.Task==FarmTask.GatherStone;
            }
            w.Write(stones?Stones:carriers.Count==0?Magic:Carriers);
            w.Write(Chart.Longitude);w.Write(Chart.Latitude);w.Write(Chart.Unit);
            w.Write(Depot.X);w.Write(Depot.Y);
            w.Write(transit.Wood);w.Write(transit.Fruit);w.Write(transit.Grain);w.Write(remaining);
            w.Write(plots.Count);
            if(stones || carriers.Count>0)w.Write((byte)carriers.Count);
            for(int i=0;i<OrderCount;i++)
            {
                var p=OrderAt(i);
                w.Write(p.Centre.X);w.Write(p.Centre.Y);w.Write(p.Axis.X);w.Write(p.Axis.Y);
                w.Write(p.HalfWidth);w.Write(p.HalfDepth);
                w.Write((byte)p.Phase);w.Write((byte)p.Task);w.Write((sbyte)p.Worker);
                w.Write(p.TreeKey);w.Write(p.Target.X);w.Write(p.Target.Y);
                w.Write(p.Cargo.Wood);w.Write(p.Cargo.Fruit);w.Write(p.Cargo.Grain);
                if(stones){w.Write(p.StoneKey);w.Write(p.Cargo.Stone);}
                w.Write(p.Elapsed);w.Write(p.Duration);w.Write(p.Sown);w.Write((byte)((p.Cleared?1:0)|(p.Tilled?2:0)));w.Write(p.Deliveries);
                w.Write(p.Uprooted?.Count??0);
                if(p.Uprooted!=null)foreach(int key in p.Uprooted)w.Write(key);
            }
        }
        public static CityFarm Read(BinaryReader r,int worldSize=int.MaxValue)
        {
            void Require(bool ok)
            { if(!ok)throw new InvalidDataException("Invalid field shift"); }
            CityPoint Point()=>new CityPoint(r.ReadDouble(),r.ReadDouble());
            TownCargo Cargo(int max)
            {
                var c=new TownCargo{Wood=r.ReadInt32(),Fruit=r.ReadInt32(),Grain=r.ReadInt32()};
                Require((uint)c.Wood<=max && (uint)c.Fruit<=max && (uint)c.Grain<=max);
                return c;
            }
            bool Slot(int k)=>k>=0 && k/FlatPhysicalTrees.SlotsPerTile<worldSize;
            int tag=r.ReadInt32();
            Require(tag==Magic || tag==Carriers || tag==Stones);
            var chart=new FarmChart(r.ReadDouble(),r.ReadDouble(),r.ReadDouble());
            var farm=new CityFarm(chart,Point()){transit=Cargo(100000),remaining=r.ReadDouble()};
            Require(farm.remaining>=0 && farm.remaining<50000);
            int count=r.ReadInt32();Require((uint)count<=256);
            int returning=tag!=Magic?r.ReadByte():0;
            Require(returning<=MaxCrew);
            int busy=0;
            for(int i=0;i<count+returning;i++)
            {
                var p=new FarmPlot(chart,Point(),Point(),r.ReadDouble(),r.ReadDouble()){
                    Phase=(FarmPhase)r.ReadByte(),Task=(FarmTask)r.ReadByte(),Worker=r.ReadSByte(),
                    TreeKey=r.ReadInt32(),Target=Point(),Cargo=Cargo(650)};
                if(tag==Stones)
                {
                    p.StoneKey=r.ReadInt32();p.Cargo.Stone=r.ReadInt32();
                    Require((p.StoneKey==-1 || p.StoneKey>=0 && p.StoneKey/16<worldSize) && (uint)p.Cargo.Stone<=2);
                }
                p.Elapsed=r.ReadDouble();p.Duration=r.ReadDouble();p.Sown=r.ReadDouble();
                int worked=r.ReadByte();
                Require(worked==0 || worked==1 || worked==3);
                p.Cleared=worked!=0;
                p.Tilled=worked==3 || p.Cleared && p.Phase!=FarmPhase.Tilling;
                p.Deliveries=r.ReadInt32();
                if(p.Phase==FarmPhase.Lifting || p.Task==FarmTask.GatherStone && p.Worker>=0)
                    Require(p.Task==FarmTask.GatherStone && p.Phase is FarmPhase.Lifting or FarmPhase.Outbound or FarmPhase.Returning or FarmPhase.Unloading &&
                        p.StoneKey>=0 && p.TreeKey<0 && !p.Cleared && p.Contains(p.Target,.01));
                if(p.Cargo.Stone!=0)Require(p.Task==FarmTask.GatherStone && p.Phase is FarmPhase.Returning or FarmPhase.Unloading);
                Require(p.Phase<=FarmPhase.Lifting && p.Task<=FarmTask.GatherStone && p.Worker>=-1 && p.Worker<MaxCrew &&
                    (p.TreeKey==-1 || Slot(p.TreeKey)) && p.Target.Length<10000 && p.Elapsed>=0 && p.Elapsed<=p.Duration &&
                    p.Duration<50000 && !double.IsInfinity(p.Sown) && (!p.Planted||p.Cleared) &&
                    p.Deliveries>=0 && (i>=count || farm.Find(p.Key)==null));
                bool idle=p.Phase is FarmPhase.Survey or FarmPhase.Growing;
                Require(idle==(p.Worker==-1) && (idle ? p.Cargo.IsEmpty && p.Duration==0:p.Duration>0) &&
                    (p.Phase!=FarmPhase.Growing||p.Planted) && (p.Phase!=FarmPhase.Survey||!p.Planted) &&
                    (p.Phase!=FarmPhase.Reaping||p.Planted) &&
                    (p.Phase is not (FarmPhase.Tilling or FarmPhase.Sowing) || p.Cleared) &&
                    (p.Phase is not (FarmPhase.Felling or FarmPhase.Picking or FarmPhase.Grubbing) ||
                      (!p.Cleared && p.TreeKey>=0 && p.Contains(p.Target,.01))));
                if(!idle){Require((busy&(1<<p.Worker))==0);busy|=1<<p.Worker;}
                int cuts=r.ReadInt32();Require((uint)cuts<=2048 && (!p.Cleared||cuts==0));
                if(cuts>0)
                {
                    p.Uprooted=new List<int>(cuts);
                    for(int j=0;j<cuts;j++){int key=r.ReadInt32();Require(Slot(key)&&!p.Uprooted.Contains(key));p.Uprooted.Add(key);}
                }
                if(i<count)farm.plots.Add(p);
                else
                {
                    Require(p.Worker>=0 && !p.Cargo.IsEmpty && p.Phase is FarmPhase.Returning or FarmPhase.Unloading);
                    farm.carriers.Add(p);
                }
            }
            return farm;
        }
    }

    public static partial class FlatPhysicalTrees
    {
        // Index only active claims. The immutable geographic tree addresses and
        // the old save schema for ordinary fruit/wood harvests remain unchanged.
        internal static void BindField(WorldData world,FarmPlot plot)
        {
            var state=Of(world);
            lock(state)
            {
                if(plot.Tiles==null)
                {
                    var tiles=new List<int>();
                    VisitTiles(world,plot.Location.X,plot.Location.Y,(plot.Radius+.02)*plot.Chart.Unit,tile=>{
                        if(!state.Fields.TryGetValue(tile,out var fields))state.Fields[tile]=fields=new List<FarmPlot>();
                        fields.Add(plot);tiles.Add(tile);
                    });
                    plot.Tiles=tiles.ToArray();
                }
                state.Revision++;
            }
        }
        internal static void DropField(WorldData world,FarmPlot plot)
        {
            if(plot.Tiles==null)return;
            var state=Of(world);
            lock(state)
            {
                foreach(int tile in plot.Tiles)
                {
                    if(!state.Fields.TryGetValue(tile,out var fields))continue;
                    fields.Remove(plot);
                    if(fields.Count==0)state.Fields.Remove(tile);
                }
                plot.Tiles=null;
                state.Revision++;
            }
        }
        static bool InField(State state,FlatTreeInstance tree,int key)
        {
            if(state.Fields.Count==0 || !state.Fields.TryGetValue(tree.Tile,out var plots))return false;
            foreach(var plot in plots)
                if((plot.Cleared || plot.Uprooted?.Contains(key)==true) && plot.Covers(tree.Longitude,tree.Latitude))return true;
            return false;
        }
        public static bool Cultivated(WorldData world,double lon,double lat)
        {
            if(world==null || !Worlds.TryGetValue(world,out var state))return false;
            lock(state)
            {
                if(state.Fields.Count==0)return false;
                int x=FMath.Wrap((int)Math.Floor((Wrap(lon)+Math.PI)*world.Width/Tau),world.Width);
                int y=Math.Clamp((int)Math.Floor((lat+Math.PI*.5)*world.Width/Tau),0,world.Height-1);
                if(!state.Fields.TryGetValue(y*world.Width+x,out var plots))return false;
                foreach(var p in plots)if(p.Cleared && p.Covers(lon,lat))return true;
                return false;
            }
        }
    }
}
