using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // The position is the surveyed span or portal centre, shared by the
    // street mesh, the map and the panorama. A workbench is neither a
    // dwelling nor a new collision object. Unchanged stretches have a
    // default record (full height, no delivery or worker).
    public readonly struct CityWallWork
    {
        public readonly CityBuilding Order;
        public readonly bool Gate,Timber,Fortifying;
        public readonly int Tier,Circuit;
        public readonly CityPoint Outside;
        readonly float rise;
        public float Height=>rise==0?1:rise;
        public bool Unfinished=>rise>0;
        public int TierOf(int built)=>Tier>0?Tier:built;
        public bool FramedGate=>Unfinished && (!Fortifying || Height<.999f);
        internal CityWallWork(CityBuilding order,bool gate,bool timber,CityPoint outside,float height,
            bool fortifying=false,int tier=0,int circuit=0)
        {
            Order=order;Gate=gate;Timber=timber;Outside=outside;rise=height;
            Fortifying=fortifying;Tier=tier;Circuit=circuit;
        }
    }

    public sealed partial class CityLayout
    {
        static readonly Dictionary<CityPoint,CityWallWork> noWallWorks=new();
        Dictionary<CityPoint,CityWallWork> wallWorks;
        public object WallEdition {get;private set;}
        public IReadOnlyDictionary<CityPoint,CityWallWork> WallWorks=>wallWorks??noWallWorks;
        public CityWallWork WallAt(CityPoint p)=>
            wallWorks!=null && wallWorks.TryGetValue(p,out var work)?work:default;

        internal void SurveyFortification(CityGrowth city)
        {
            if(city==null || city.Walls.Count==0)return;
            var ticket=Fortification;
            bool multiple=city.Contracts?.ExpansionWalls.Planned==true;
            if(!multiple && !ticket.Active && !ticket.Pioneer && ticket.PreviousTier<3)return;
            // The manual works ledger refers to the outer defensive line.
            // Inner historical circuits do not get a second copy of its crew.
            var rings=CityStreetWallPlan.Build(city,true);
            if(rings.Count==0 || rings[0].Rank<0)return;
            if(!multiple)SurveyCircuit(rings[0],ticket,0);
            else foreach(var ring in rings)
            {
                int circuit=ring.Wall.PioneerRing;
                var receipt=city.Contracts.WallOrder(circuit);
                if(receipt.TargetTier>0)SurveyCircuit(ring,receipt,circuit);
            }
        }

        void SurveyCircuit(CityStreetWallPlan ring,CityFortificationOrder ticket,int circuit)
        {
            int rated=ring.Timber?1:ring.Wall.Era>=3?3:2;
            int baseline=ticket.Pioneer?0:rated;
            int previous=Math.Max(baseline,ticket.PreviousTier);
            int target=Math.Max(baseline,ticket.TargetTier);
            CityPoint anchor=default;
            double best=double.NegativeInfinity;
            if(ticket.Active)
            {
                foreach(var s in ring.Spans)if(s.Gate<0)
                    Candidate(s.Centre,s.Section,s.Length,false);
                foreach(var g in ring.Portals)if(!g.WaterGate)
                    Candidate(g.Centre,g.Section,g.Width,true);
            }
            foreach(var s in ring.Spans)if(s.Gate<0)
                Visit(s.Centre,(s.B-s.A).Normalized,s.Outside,s.Length,s.Section,false);
            foreach(var g in ring.Portals)
                Visit(g.Centre,g.Along,g.Outside,g.Width,g.Section,true);

            void Candidate(CityPoint centre,int section,double width,bool gate)
            {
                if(WallAt(centre).Unfinished)return;
                int distance=Math.Abs(section-ticket.Section);
                distance=Math.Min(distance,CityFortificationOrder.SectionCount-distance);
                // Use a real jamb or a work face, never the geometric centre
                // of the whole enclosure. A door can occupy an entire sector.
                double value=-distance*100+Math.Min(16,width)+(gate==(ticket.Section%5==2)?20:0);
                if(value>best){best=value;anchor=centre;}
            }

            void Visit(CityPoint centre,CityPoint axis,CityPoint outside,double width,int section,bool gate)
            {
                if(WallAt(centre).Unfinished)return;
                bool post=ticket.Active && best>double.NegativeInfinity && centre.Equals(anchor);
                bool active=ticket.Active && (section==ticket.Section || post);
                bool future=ticket.Active && section>ticket.Section && !post;
                int tier=future && previous!=0?previous:target;
                float rise=0;
                if(ticket.Removing)
                    rise=active?1-.925f*ticket.Progress:future?0:.075f;
                else if(active)
                {
                    // A reinforcement keeps the previous defensive height.
                    float floor=previous==0?.075f:previous==target?1:previous==1?.49f:.716f;
                    rise=floor+(1-floor)*ticket.Progress;
                }
                else if(future && previous==0)rise=.075f;
                if(rise==0 && tier==rated)return;
                CityBuilding face=post?new CityBuilding{Centre=centre,Axis=axis,Width=width,
                    Depth=tier==1?1.5:tier==2?4:5.2,Kind=CityBuildingKind.Watchtower,
                    Demolishing=ticket.Removing,
                    Construction=1+Math.Min(2,(int)((ticket.Removing?1-ticket.Progress:ticket.Progress)*3)),Storeys=1}:null;
                wallWorks??=new Dictionary<CityPoint,CityWallWork>();
                WallEdition??=new object();
                wallWorks[centre]=new CityWallWork(face,gate,tier==1,outside,rise,true,tier,circuit);
            }
        }

        sealed partial class UpgradeSurvey
        {
            readonly List<WallOrder> stripWalls=new(),raiseWalls=new();
            readonly struct WallOrder
            {
                internal readonly CityBuilding Bench;
                internal readonly CityPoint Outside;
                internal readonly int Section,Era;
                internal readonly bool Gate;
                internal readonly ulong Key;
                internal WallOrder(CityPoint centre,CityPoint axis,CityPoint outside,double width,
                    int section,int era,bool gate,int type)
                {
                    Section=section;Era=era;Gate=gate;Outside=outside;
                    Bench=new CityBuilding{Centre=centre,Axis=axis,Width=width,
                        Depth=era==0?1.5:era>=3?5.2:4,Kind=CityBuildingKind.Watchtower,Storeys=1};
                    // The same survey may have reversed winding or a new
                    // vertex zero. A new material or wider gate is a job.
                    if(axis.X<0 || axis.X==0 && axis.Y<0)axis=axis*-1;
                    ulong seed=CityRng.Hash((ulong)type,era,gate?1:0);
                    Key=Position(Position(seed,centre-axis*(width*.5)),centre+axis*(width*.5));
                }
            }

            static Dictionary<ulong,WallOrder> WallSurvey(CityGrowth city)
            {
                var found=new Dictionary<ulong,WallOrder>();
                if(city.Walls.Count==0)return found;
                foreach(var ring in CityStreetWallPlan.Build(city,true))
                {
                    foreach(var s in ring.Spans)
                    {
                        if(s.Gate>=0 || s.Length<.001)continue;
                        var face=new WallOrder(s.Centre,(s.B-s.A).Normalized,s.Outside,s.Length,
                            s.Section,ring.Wall.Era,false,0);
                        found[face.Key]=face;
                    }
                    foreach(var gate in ring.Portals)
                    {
                        var face=new WallOrder(gate.Centre,gate.Along,gate.Outside,gate.Width,gate.Section,
                            ring.Wall.Era,true,gate.WaterGate?3:gate.Compact?2:1);
                        found[face.Key]=face;
                    }
                }
                return found;
            }

            ulong wallSeed;
            void SurveyWalls(CityGrowth previous,CityGrowth target,ulong seed)
            {
                if(previous.Walls.Count==0 && target.Walls.Count==0)return;
                wallSeed=seed;
                var before=WallSurvey(previous);
                var after=WallSurvey(target);
                foreach(var pair in before)if(!after.ContainsKey(pair.Key))stripWalls.Add(pair.Value);
                foreach(var pair in after)if(!before.ContainsKey(pair.Key))raiseWalls.Add(pair.Value);
            }

            void PrintWalls(CityLayout sheet,int phase,bool open)
            {
                var orders=open?raiseWalls:stripWalls;
                if(orders.Count==0)return;
                // Keep access control on the accepted ring until the roads
                // and portal IDs change together. At the handover only
                // footings and temporary framed gates should be standing.
                int first=open?Open:1, last=(open?Duration:Open)-1;
                int span=Math.Max(3,(last-first)*3/5);
                int slack=Math.Max(0,last-first-span);
                int offset=(int)(wallSeed%20);
                foreach(var part in orders)
                {
                    // Adjacent sections share a moving front. Do not
                    // scatter individual stones at unrelated random dates.
                    int wave=(part.Section+offset)%20;
                    int start=first+Math.Min(wave,20-wave)*slack/10;
                    int done=phase-start;
                    if(open?done>=span:done<0)continue;
                    float build=Math.Clamp((done+.5f)/span,0,1);
                    float rise=.09f+.91f*(open?build:1-build);
                    CityBuilding order=null;
                    if(done>=0 && done<span)
                        order=part.Bench.WithUpgrade(Job(wallSeed,part.Key,open?23:22),
                            1+done*Courses/span,!open,start,span,Duration,open?afterEra:beforeEra);
                    sheet.WallEdition??=new object();
                    sheet.wallWorks??=new Dictionary<CityPoint,CityWallWork>(orders.Count);
                    sheet.wallWorks[part.Bench.Centre]=new CityWallWork(order,part.Gate,part.Era==0,part.Outside,rise);
                }
            }
        }
    }
}
