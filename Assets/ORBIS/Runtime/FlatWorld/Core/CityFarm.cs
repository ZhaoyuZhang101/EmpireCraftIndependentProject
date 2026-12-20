using System;
using System.Collections.Generic;
using System.IO;

namespace Orbis.Flat
{
    // The core assembly has no camera or planet presentation dependency. These
    // are the spherical log/exp in the town's east/north frame, in town metres.
    public readonly struct FarmChart
    {
        public readonly double Longitude, Latitude, Unit;
        readonly double sin,cos;
        public FarmChart(double longitude,double latitude,double unit)
        {
            if(!(unit>0 && unit<1 && Math.Abs(longitude)<=Math.PI+.0001 && Math.Abs(latitude)<=Math.PI*.5+.0001))
                throw new InvalidDataException("Invalid farm chart");
            Longitude=longitude;Latitude=latitude;Unit=unit;
            sin=Math.Sin(latitude);cos=Math.Cos(latitude);
        }
        public CityPoint Local(double longitude,double latitude)
        {
            double d=longitude-Longitude,s=Math.Sin(latitude),c=Math.Cos(latitude),z=c*Math.Cos(d);
            double x=c*Math.Sin(d),y=s*cos-z*sin,u=s*sin+z*cos;
            double r=Math.Sqrt(x*x+y*y);
            if(r<1e-12)return u>0?default:new CityPoint(Math.PI/Unit,0);
            return new CityPoint(x,y)*(Math.Atan2(r,u)/(r*Unit));
        }
        public CityPoint Geo(CityPoint point)
        {
            double r=point.Length;
            if(r<1e-9)return new CityPoint(Longitude,Latitude);
            double a=Math.Cos(r*Unit),k=Math.Sin(r*Unit)/r;
            double east=point.X*k,z=cos*a-sin*point.Y*k;
            return new CityPoint(Math.IEEERemainder(Longitude+Math.Atan2(east,z),Math.PI*2),
                Math.Atan2(sin*a+cos*point.Y*k,Math.Sqrt(east*east+z*z)));
        }
    }

    public enum FarmPhase : byte { Survey, Outbound, Picking, Felling, Grubbing, Tilling, Sowing, Reaping, Returning, Unloading, Growing, Lifting }
    public enum FarmTask : byte { Clear, Prepare, Harvest, GatherStone }

    // One reserved work slot per parcel. In particular, cargo in transit is
    // neither standing timber nor a stockpile entry.
    public sealed class FarmPlot
    {
        public readonly CityPoint Centre,Axis,Location;
        public readonly double HalfWidth,HalfDepth,Radius;
        internal readonly FarmChart Chart;
        public readonly ulong Key;
        public double Area=>4*HalfWidth*HalfDepth;
        internal int Runs=>Math.Clamp((int)Math.Ceiling(HalfDepth*.10),2,6);
        internal double Row=>Math.Max(.1,HalfWidth*2-1.9);
        internal double Rise=>Math.Max(.1,HalfDepth*2-2.4);
        public double RunLength=>Runs*Row+Rise;
        public int Worker {get;internal set;}=-1;
        public FarmPhase Phase {get;internal set;}
        public FarmTask Task {get;internal set;}
        public int StoneKey {get;internal set;}=-1;
        public int TreeKey {get;internal set;}=-1;
        public CityPoint Target {get;internal set;}
        public TownCargo Cargo;
        public double Elapsed {get;internal set;}
        public double Duration {get;internal set;}
        public double Sown {get;internal set;}=double.NaN;
        public bool Cleared {get;internal set;}
        // Clearing timber is not ploughing. A return trip may already have
        // delivered multiple loads before ground is first turned.
        public bool Tilled {get;internal set;}
        public double Coverage=>Tilled?1:Phase==FarmPhase.Tilling?Fraction:0;
        public bool Planted=>!double.IsNaN(Sown);
        public double Fraction=>Duration>0?Math.Clamp(Elapsed/Duration,0,1):0;
        public int Deliveries {get;internal set;}
        internal List<int> Uprooted;
        internal int[] Tiles;
        internal FarmPlot(FarmChart chart,CityPoint centre,CityPoint axis,double halfWidth,double halfDepth)
        {
            if(!(centre.Length<9000 && Math.Abs(axis.Length-1)<.00001 && halfWidth>0 && halfDepth>0 &&
                halfWidth<=500 && halfDepth<=500))throw new InvalidDataException("Invalid farm outline");
            Chart=chart;Centre=centre;Location=chart.Geo(centre);
            Axis=axis;HalfWidth=halfWidth;HalfDepth=halfDepth;
            Radius=Math.Sqrt(halfWidth*halfWidth+halfDepth*halfDepth);
            Key=Identity(centre,axis,halfWidth,halfDepth);
        }
        static ulong Identity(CityPoint centre,CityPoint axis,double width,double depth)
        {
            long Cm(double value)=>(long)Math.Round(value*100);
            ulong h=CityRng.Hash(0x2b75fb47UL,Cm(centre.X),Cm(centre.Y));
            return CityRng.Hash(CityRng.Hash(h,Cm(width),Cm(depth)),(long)Math.Round(axis.X*10000),(long)Math.Round(axis.Y*10000));
        }
        public static ulong KeyOf(IReadOnlyList<CityPoint> poly)
        {
            var side=poly[1]-poly[0];
            return Identity((poly[0]+poly[2])*.5,side.Normalized,side.Length*.5,(poly[3]-poly[0]).Length*.5);
        }
        public bool Contains(CityPoint point,double margin=0)
        {
            var q=point-Centre;
            return Math.Abs(CityPoint.Dot(q,Axis))<=HalfWidth+margin &&
                Math.Abs(CityPoint.Cross(Axis,q))<=HalfDepth+margin;
        }
        internal bool Covers(double lon,double lat)=>Contains(Chart.Local(lon,lat));
        public double Maturity(double day)=>Planted?Math.Clamp((day-Sown)/CityFarm.CropDays,0,1):0;
        internal void Set(FarmPhase phase,double seconds=0)
        {
            Phase=phase;Elapsed=0;Duration=seconds;
        }
        internal void Plant(double day)
        {
            Tilled=true;Sown=day;Worker=-1;TreeKey=-1;Set(FarmPhase.Growing);
        }
    }

    public sealed partial class CityFarm
    {
        public const int MaxCrew=4;
        public const double CropDays=18;
        public readonly FarmChart Chart;
        public readonly CityPoint Depot;
        readonly List<FarmPlot> plots=new();
        public IReadOnlyList<FarmPlot> Plots=>plots;
        public int ReadyCount { get { int n=0;foreach(var p in plots)if(p.Cleared)n++;return n; } }
        public int Revision {get;private set;}
        List<FlatTreeInstance> trees;
        List<SurfaceStone> stones;
        WorldData registered;
        CityFarm(FarmChart chart,CityPoint depot)
        {
            if(!(depot.Length<9000))throw new InvalidDataException("Invalid field depot");
            Chart=chart;Depot=depot;
        }
        public CityFarm(FarmChart chart,CityPoint depot,CityLayout layout):this(chart,depot)
        {
            foreach(var lot in layout.Lots)
            {
                var poly=lot.Outline;
                if(lot.Zone!=CityZone.Field || poly.Count!=4)continue;
                var side=poly[1]-poly[0];
                var plot=new FarmPlot(chart,(poly[0]+poly[2])*.5,side.Normalized,
                    side.Length*.5,(poly[3]-poly[0]).Length*.5);
                plots.Add(plot);
            }
            plots.Sort((a,b)=>
            {
                int k=CityPoint.Distance(a.Centre,depot).CompareTo(CityPoint.Distance(b.Centre,depot));
                return k==0?a.Key.CompareTo(b.Key):k;
            });
        }
        public FarmPlot Find(ulong key)
        {
            foreach(var plot in plots)if(plot.Key==key)return plot;
            return null;
        }

        // A boundary can change between sowing, loading and publication of
        // the next survey. Stop work on just the lost fields immediately.
        // Existing loads keep their worker and their remaining walk home.
        public int ReleaseForeignPlots(ICityDistrict district)
        {
            if(district==null)return 0;
            int retired=0;
            for(int i=plots.Count-1;i>=0;i--)
            {
                var p=plots[i];
                if(CitySite.HoldsRectangle(district,p.Centre,p.Axis*p.HalfWidth,p.Axis.Perp*p.HalfDepth))continue;
                if(registered!=null)FlatPhysicalTrees.DropField(registered,p);
                if(!p.Cargo.IsEmpty)
                {
                    if(p.Phase is not (FarmPhase.Returning or FarmPhase.Unloading))Back(p);
                    carriers.Add(p);
                }
                plots.RemoveAt(i);retired++;
            }
            if(retired>0){sheet=null;Revision++;}
            return retired;
        }

        // Fields on an unchanged survey retain both mature crops and shifts.
        // Re-zoning a returning crew does not consume its load a second time.
        public void Inherit(CityFarm old)
        {
            if(old==null || old==this)return;
            if(old.Chart.Longitude==Chart.Longitude && old.Chart.Latitude==Chart.Latitude && old.Chart.Unit==Chart.Unit)
                for(int i=0;i<plots.Count;i++)
                    if(old.Find(plots[i].Key) is FarmPlot same)plots[i]=same;
            old.TransferLoads(this);
            old.Release(old.registered);
        }

        public void Rebind(WorldData world)
        {
            if(registered==world)return;
            Release(registered);
            registered=world;
            if(world!=null)foreach(var p in plots)
                if(p.Cleared || p.Uprooted!=null)FlatPhysicalTrees.BindField(world,p);
        }
        public void Release(WorldData world)
        {
            if(registered==null || registered!=world)return;
            foreach(var p in plots)FlatPhysicalTrees.DropField(world,p);
            registered=null;
        }

        // Cut the closest remaining physical tree on this exact survey.
        // Check again after every trip. A woodcutter may have arrived first.
        bool FindTree(WorldData world,FarmPlot plot)
        {
            trees??=new List<FlatTreeInstance>();
            FlatPhysicalTrees.CollectNear(world,plot.Location.X,plot.Location.Y,
                (plot.Radius+.02)*Chart.Unit,trees);
            int key=-1;double distance=double.MaxValue;var point=plot.Centre;
            foreach(var t in trees)
            {
                var p=Chart.Local(t.Longitude,t.Latitude);
                if(!plot.Contains(p))continue;
                double d=CityPoint.Distance(p,Depot);
                if(d>=distance)continue;
                key=t.Tile*FlatPhysicalTrees.SlotsPerTile+t.Slot;
                point=p;distance=d;
            }
            plot.TreeKey=key;plot.Target=point;
            trees.Clear();
            return key>=0;
        }
        bool Standing(WorldData world,FarmPlot plot,out FlatTreeInstance tree)
        {
            int key=plot.TreeKey;
            return FlatPhysicalTrees.TryGet(world,key/FlatPhysicalTrees.SlotsPerTile,key%FlatPhysicalTrees.SlotsPerTile,out tree)
                && !tree.IsStump && plot.Contains(Chart.Local(tree.Longitude,tree.Latitude))
                && CityPoint.Distance(Chart.Local(tree.Longitude,tree.Latitude),plot.Target)<.05;
        }
        // Enter the headland nearest the granary. The same continuous walk
        // drives the moving hoe, newly turned ground and harvested rows.
        public int Direction(FarmPlot plot)=>CityPoint.Cross(plot.Axis,Depot-plot.Centre)>0?-1:1;
        public CityPoint Pass(FarmPlot plot,double amount,out CityPoint direction)
        {
            var across=plot.Axis*(CityPoint.Dot(Depot-plot.Centre,plot.Axis)>0?-1:1);
            var along=plot.Axis.Perp*Direction(plot);
            var start=plot.Centre-across*(plot.Row*.5)-along*(plot.Rise*.5);
            double step=plot.Rise/(plot.Runs-1);
            double distance=plot.RunLength*Math.Clamp(amount,0,1);
            int row=Math.Min(plot.Runs-1,(int)(distance/(plot.Row+step)));
            double at=Math.Max(0,distance-row*(plot.Row+step));
            bool reverse=(row&1)!=0;
            direction=at>plot.Row && row<plot.Runs-1?along:reverse?across*(-1):across;
            double travel=Math.Min(at,plot.Row);
            return start+across*(reverse?plot.Row-travel:travel)+along*(row*step+Math.Max(0,at-plot.Row));
        }

        bool FindStone(WorldData world,FarmPlot plot)
        {
            stones??=new List<SurfaceStone>();
            FlatPhysicalTrees.CollectStones(world,plot.Location.X,plot.Location.Y,(plot.Radius+.02)*Chart.Unit,stones);
            plot.StoneKey=-1;
            double distance=double.MaxValue;
            foreach(var stone in stones)
            {
                if(stone.Units==0)continue;
                var p=Chart.Local(stone.Longitude,stone.Latitude);
                if(!plot.Contains(p))continue;
                double d=CityPoint.Distance(p,Depot);
                if(d>=distance)continue;
                plot.StoneKey=stone.Key;plot.Target=p;distance=d;
            }
            stones.Clear();
            return plot.StoneKey>=0;
        }

        void Send(WorldData world,FarmPlot plot,int worker)
        {
            plot.Worker=worker;
            plot.StoneKey=-1;
            plot.Task=plot.Planted ? FarmTask.Harvest :
                !plot.Cleared && FindTree(world,plot) ? FarmTask.Clear :
                !plot.Cleared && FindStone(world,plot) ? FarmTask.GatherStone : FarmTask.Prepare;
            if(plot.Task is FarmTask.Harvest or FarmTask.Prepare){plot.TreeKey=-1;plot.Target=Pass(plot,0,out _);}
            plot.Set(FarmPhase.Outbound,Travel(plot,false));
        }
        double Travel(FarmPlot plot,bool heavy)=>Math.Max(1.8,CityPoint.Distance(Depot,plot.Target)*(heavy?1.04:.81));
        void Back(FarmPlot plot)=>plot.Set(FarmPhase.Returning,Travel(plot,!plot.Cargo.IsEmpty));
        void Till(WorldData world,FarmPlot plot)
        {
            if(!plot.Cleared)
            {
                // A new stand may have matured during the walk. Older saves
                // can also have a hand here before the first rock survey.
                // Finish the walk home before collecting the right tools.
                var arrival=plot.Target;
                if(FindTree(world,plot) || FindStone(world,plot))
                {
                    plot.Target=arrival;
                    plot.TreeKey=plot.StoneKey=-1;
                    Back(plot);
                    return;
                }
                plot.Cleared=true;
                plot.Uprooted=null;
                FlatPhysicalTrees.BindField(world,plot);
                Revision++;
            }
            plot.Target=Pass(plot,0,out _);
            plot.Set(FarmPhase.Tilling,Math.Max(8,plot.RunLength*.88));
        }
        void Next(WorldData world,FarmPlot plot,double day,int realm,int city,float yield)
        {
            int tile=plot.TreeKey/FlatPhysicalTrees.SlotsPerTile,slot=plot.TreeKey%FlatPhysicalTrees.SlotsPerTile;
            switch(plot.Phase)
            {
                case FarmPhase.Outbound:
                    if(plot.Task==FarmTask.GatherStone){plot.Set(FarmPhase.Lifting,4);break;}
                    if(plot.Task==FarmTask.Prepare){Till(world,plot);break;}
                    if(plot.Task==FarmTask.Harvest){plot.Set(FarmPhase.Reaping,Math.Max(8,plot.RunLength*.82));break;}
                    if(!Standing(world,plot,out var tree))plot.Set(FarmPhase.Grubbing,3.6);
                    else if(tree.FruitReady)plot.Set(FarmPhase.Picking,3.6);
                    else plot.Set(FarmPhase.Felling,Math.Clamp(4+tree.HeightInTiles*21,4,12));
                    break;
                case FarmPhase.Lifting:
                    if(FlatPhysicalTrees.TryStone(world,plot.StoneKey,out var rock) &&
                        plot.Contains(Chart.Local(rock.Longitude,rock.Latitude)) &&
                        CityPoint.Distance(Chart.Local(rock.Longitude,rock.Latitude),plot.Target)<.05)
                        FlatPhysicalTrees.TakeStone(world,plot.StoneKey,out plot.Cargo.Stone);
                    Back(plot);
                    break;
                case FarmPhase.Picking:
                    if(Standing(world,plot,out tree))
                    {
                        if(tree.FruitReady)FlatPhysicalTrees.TryGatherFruit(world,tile,slot,out plot.Cargo.Fruit);
                        plot.Set(FarmPhase.Felling,Math.Clamp(4+tree.HeightInTiles*21,4,12));
                    }
                    else plot.Set(FarmPhase.Grubbing,3.6);
                    break;
                case FarmPhase.Felling:
                    if(Standing(world,plot,out _))FlatPhysicalTrees.TryCut(world,tile,slot,out plot.Cargo.Wood);
                    plot.Set(FarmPhase.Grubbing,4.5);
                    break;
                case FarmPhase.Grubbing:
                    if(Standing(world,plot,out _)){plot.Set(FarmPhase.Felling,5);break;}
                    (plot.Uprooted??=new List<int>()).Add(plot.TreeKey);
                    FlatPhysicalTrees.BindField(world,plot);
                    Back(plot);break;
                case FarmPhase.Tilling:
                    plot.Tilled=true;Revision++;
                    plot.Set(FarmPhase.Sowing,Math.Max(6,plot.RunLength*.71));break;
                case FarmPhase.Sowing:
                    plot.Sown=day;
                    Revision++;
                    Back(plot);break;
                case FarmPhase.Reaping:
                    plot.Target=Pass(plot,1,out _);
                    plot.Sown=double.NaN;
                    plot.Cargo.Grain=Math.Clamp((int)Math.Round(Math.Max(1,plot.Area/300)*Math.Clamp(yield,0,4)),0,250);
                    Revision++;
                    Back(plot);break;
                case FarmPhase.Returning:
                    plot.Set(FarmPhase.Unloading,plot.Cargo.IsEmpty?.65:2.5);break;
                case FarmPhase.Unloading:
                    if(!plot.Cargo.IsEmpty)
                    {
                        FlatHarvestResources.StoreCargo(world,realm,city,plot.Cargo);
                        plot.Deliveries++;
                        plot.Cargo=default;
                    }
                    plot.TreeKey=plot.StoneKey=-1;plot.Worker=-1;
                    plot.Set(plot.Planted?FarmPhase.Growing:FarmPhase.Survey);
                    break;
                default:throw new InvalidOperationException("Missing field worker");
            }
        }

        // Split at local dawn/dusk, midnight and crop maturity. A 60-day
        // catch-up must give exactly the same labour and dates as observing
        // the very same village one video frame at a time.
        public void AdvanceCalendar(WorldData world,double from,double until,double secondsPerDay,
            int workers,int realm,int city,float yield=1)
        {
            if(world?.Facts==null || workers<=0 || !(secondsPerDay>0) || !double.IsFinite(secondsPerDay) ||
                !(until>from) || !double.IsFinite(from) || !double.IsFinite(until))return;
            Rebind(world);
            var offset=Chart.Longitude/(Math.PI*2);
            while(from<until)
            {
                if(!Returning)
                {
                    double next=until;
                    foreach(var p in plots)
                    {
                        if(p.Worker>=0 || !p.Planted){next=from;break;}
                        next=Math.Min(next,p.Sown+CropDays);
                    }
                    from=Math.Max(from,next);
                    if(from>=until)break;
                }
                double day=Math.Floor(from),stop=Math.Min(until,day+1);
                if(stop<=from)return;
                double season=(day%360+.5-80)*Math.PI/180;
                double decl=Math.Asin(Math.Sin(23.44*Math.PI/180)*Math.Sin(season));
                double cosine=-Math.Tan(Chart.Latitude)*Math.Tan(decl);
                if(cosine<1)
                {
                    double half=cosine<=-1?.5:Math.Acos(cosine)/(2*Math.PI);
                    double noon=day+.5-offset;
                    // A village near the date line sees two portions of the
                    // same solar day in adjacent campaign-day intervals.
                    for(int i=-1;i<=1;i++)
                    {
                        double begin=Math.Max(from,noon+i-half),end=Math.Min(stop,noon+i+half);
                        if(end>begin)Work(world,begin,(end-begin)*secondsPerDay,secondsPerDay,workers,realm,city,yield);
                    }
                }
                from=stop;
            }
        }
        public void Advance(WorldData world,double day,double seconds,int workers,int realm,int city,float yield=1)
            =>Work(world,day,seconds,0,workers,realm,city,yield);

        void Work(WorldData world,double day,double seconds,double secondsPerDay,int workers,int realm,int city,float yield)
        {
            if(world?.Facts==null || workers<=0 || !(seconds>0) || double.IsInfinity(seconds) || !double.IsFinite(day))return;
            Rebind(world);
            // Shared event clock, independent of frame subdivision. Inactive
            // fields cost one bounded scan per shift, never one update per tree.
            if(!transit.IsEmpty)
            {
                // Older records did not retain the worker slot. Finish this
                // single aggregate trip before releasing the anonymous crew.
                double used=Math.Min(seconds,remaining);
                seconds-=used;remaining-=used;
                if(remaining>0)return;
                FlatHarvestResources.StoreCargo(world,realm,city,transit);
                transit=default;
                if(secondsPerDay>0)day+=used/secondsPerDay;
            }
            int limit=Math.Min(workers,MaxCrew);
            while(seconds>1e-8)
            {
                int busy=0;
                double step=seconds;
                for(int j=0;j<OrderCount;j++)
                {
                    var p=OrderAt(j);
                    if(p.Worker<0)continue;
                    busy|=1<<p.Worker;
                    if(p.Worker<limit)step=Math.Min(step,Math.Max(0,p.Duration-p.Elapsed));
                }
                for(int i=0;i<limit;i++)
                {
                    if((busy&(1<<i))!=0)continue;
                    // A smaller crew can take over an unfinished trip. Give
                    // paid-for cargo priority over a new survey.
                    FarmPlot next=null;
                    for(int j=OrderCount-1;j>=0;j--)
                    {
                        var pending=OrderAt(j);
                        if(pending.Worker>=limit){next=pending;break;}
                    }
                    if(next!=null)
                    {
                        busy&=~(1<<next.Worker);
                        next.Worker=i;
                        busy|=1<<i;
                        step=Math.Min(step,Math.Max(0,next.Duration-next.Elapsed));
                        continue;
                    }
                    foreach(var p in plots)
                    {
                        if(p.Worker>=0)continue;
                        if(p.Planted)
                        {
                            double wait=p.Sown+CropDays-day;
                            if(wait<=1e-9)
                            {
                                // Oldest crop first, with the initial survey
                                // ahead of repeat sowing to avoid starvation.
                                if(next==null || next.Tilled && (!next.Planted || p.Sown<next.Sown))next=p;
                            }
                            else if(secondsPerDay>0)step=Math.Min(step,wait*secondsPerDay);
                            continue;
                        }
                        if(next==null || !p.Tilled && next.Tilled)next=p;
                    }
                    if(next==null)break;
                    Send(world,next,i);
                    step=Math.Min(step,next.Duration);
                    busy|=1<<i;
                }
                if((busy&((1<<limit)-1))==0 && step>=seconds)break;
                if(secondsPerDay>0)day+=step/secondsPerDay;
                foreach(var p in plots)
                {
                    if(p.Worker<0 || p.Worker>=limit)continue;
                    p.Elapsed+=step;
                    if(p.Elapsed+1e-8>=p.Duration)Next(world,p,day,realm,city,yield);
                }
                for(int j=carriers.Count-1;j>=0;j--)
                {
                    var p=carriers[j];
                    if(p.Worker>=limit)continue;
                    p.Elapsed+=step;
                    if(p.Elapsed+1e-8>=p.Duration)Next(world,p,day,realm,city,yield);
                    if(p.Worker<0)carriers.RemoveAt(j);
                }
                seconds-=step;
            }
        }
    }
}
