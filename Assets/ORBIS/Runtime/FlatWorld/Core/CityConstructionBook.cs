using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // Paid orders are packed for the census. Their owners keep the
    // original ledger and slot even when an earlier parcel is funded.
    public enum CityContractLedger : byte { None, Core, Expansion, Reclaimed, Modern, Farmstead }

    public readonly struct CityContractSource
    {
        public readonly CityContractLedger Ledger;
        public readonly int Town, Slot;

        public CityContractSource(CityContractLedger ledger,int town,int slot)
        { Ledger=ledger;Town=town;Slot=slot; }

        public long Job => Ledger==CityContractLedger.None ? 0 :
            unchecked((long)CityRng.Hash((uint)Town,Slot+1L,-(long)Ledger))|1;
    }

    // Snapshot the paid works on the game thread. Only value types cross into map painting.
    public readonly struct CityContract
    {
        public readonly CityBuildingKind Kind;
        // Zero is finished. Values 1..3 are the three visible construction phases.
        public readonly int Construction;
        internal readonly bool Reserved;
        public readonly CityContractSource Source;
        public CityContract(CityBuildingKind kind, int construction = 0, bool reserved = false)
            : this(kind,construction,reserved,default) { }
        public CityContract(CityBuildingKind kind,int construction,bool reserved,CityContractSource source)
        {
            Kind = kind;
            Reserved = reserved;
            Source = source;
            Construction = Math.Min(3, Math.Max(0, construction));
        }
    }

    public sealed class CityConstructionBook
    {
        readonly CityContract[] works;
        readonly CityContract[] survey;
        internal int ParcelCount => survey.Length;
        internal CityContract Parcel(int slot) => survey[slot];
        public readonly int Population, WallTier, Finished;
        public readonly CityFortificationOrder Fortification;
        public readonly CityExpansionWalls ExpansionWalls;
        public CityFortificationOrder WallOrder(int ring)=>ring switch
        {
            0=>Fortification,1=>ExpansionWalls.Middle,2=>ExpansionWalls.Outer,_=>default
        };
        internal bool DrawWallLine=>WallTier>0 || Fortification.NewCircuit;
        public int Count => works.Length;
        public int Active => Count - Finished;
        public CityContract this[int index] => works[index];
        public readonly long Signature;

        public CityConstructionBook(IList<CityContract> contracts, int population, int wallTier,
            CityFortificationOrder fortification=default,CityExpansionWalls expansionWalls=default)
        {
            Population = Math.Max(0, population);
            WallTier = Math.Max(0, Math.Min(3, wallTier));
            Fortification=fortification;
            ExpansionWalls=expansionWalls;
            // Two crews may start out of order. Keep a gap in the founding
            // plan without counting, painting, or opening a street to it.
            int length=contracts.Count, paid=0;
            while(length>0 && contracts[length-1].Reserved) length--;
            for(int i=0;i<length;i++) if(!contracts[i].Reserved) paid++;
            works = new CityContract[paid];
            survey = paid==length ? works : new CityContract[length];
            long hash = 127 + WallTier;
            if(fortification.TargetTier>0)hash=unchecked(hash*397+fortification.Signature);
            if(expansionWalls.Planned)
                hash=unchecked((hash*397+expansionWalls.Middle.Signature)*397+expansionWalls.Outer.Signature);
            int next=0;
            for (int i = 0; i < length; i++)
            {
                var order = survey[i] = contracts[i];
                hash = unchecked(hash * 397 + 8 * (int)order.Kind + (order.Reserved ? 4 : order.Construction));
                if(order.Source.Ledger!=CityContractLedger.None)
                    hash=unchecked(hash*397+order.Source.Job);
                if (order.Reserved) continue;
                works[next++]=order;
                if (order.Construction == 0) Finished++;
            }
            // The census changes every month. It drives residents independently from the road and roof survey.
            Signature = hash;
        }
    }

    public sealed partial class CityGrowth
    {
        public CityConstructionBook Contracts { get; private set; }
        public IReadOnlyList<CityBuilding> Frontages { get; private set; }
        public double FrontageRadius { get; private set; }

        // A founded town has an actual bill of works. It uses the normal street graph and layout.
        // Feeding it into the hypothetical population replay would start with a stockade and 600 residents.
        public static CityGrowth FromContracts(CitySite site, CityConstructionBook book, int era, CitySizes sizes = null)
        {
            if (book == null) throw new ArgumentNullException(nameof(book));
            var town = new CitySite {
                Centre = site.Centre, Seed = site.Seed, Form = site.Form, Style = site.Style, Terrain = site.Terrain, Soil = site.Soil,
                HalfExtent = Math.Min(site.HalfExtent, 40 * Math.Ceiling(11 + Math.Sqrt(book.ParcelCount) * 1.4))
            };
            var city = new CityGrowth(town) {
                Contracts = book, Era = Math.Min(5, Math.Max(1, era)), Population = book.Population
            };
            city.Graph.PlanEra = city.Era;
            city.Graph.LimitedFrontage = true;
            city.LayFrontages(sizes ?? CitySizes.Default);
            return city;
        }

        // Survey connected streets in walking distance order. A route can leave a narrow coast to follow
        // a headland. No contract can leap a channel. The planned right of way is reserved before a house
        // is placed. Only inhabited street fronts, their approaches and enclosing lanes are published.
        void LayFrontages(CitySizes sizes)
        {
            var plots = new List<CityBuilding>(Contracts.Count);
            Frontages = plots;
            FrontageRadius = 18;
            var terrain = Site.Terrain;
            bool Dry(CityPoint p) => Field.Index(p) >= 0 && !terrain.IsWater(p.X,p.Y) && !terrain.IsSteep(p.X,p.Y);
            bool Link(CityPoint a, CityPoint b, double radius)
            {
                int n = Math.Max(1, (int)Math.Ceiling(CityPoint.Distance(a,b)/2));
                var side = (b-a).Normalized.Perp * radius;
                for (int i=0; i<=n; i++)
                {
                    var p = CityPoint.Lerp(a,b,(double)i/n);
                    if (!Dry(p) || !Dry(p-side) || !Dry(p+side)) return false;
                }
                return true;
            }

            // Find the longest dry axis through the founding junction. No neighbouring town name or
            // population participates in the angle, so another expedition cannot rotate existing blocks.
            double baseAngle = (Site.Seed % 8191) * (Math.PI / 8191), best = -1;
            CityPoint along = CityPoint.FromAngle(baseAngle);
            for (int i=0; i<24; i++)
            {
                var axis = CityPoint.FromAngle(baseAngle + i*Math.PI/24);
                double score = 0;
                foreach (int sign in new[]{1,-1})
                {
                    for (int r=8; r<=144 && Dry(C+axis*(sign*r)); r+=8) score += 1;
                    for (int r=8; r<=48 && Dry(C+axis.Perp*(sign*r)); r+=8) score += .4;
                }
                if (score > best) { best = score; along = axis; }
            }
            if(Site.Style!=MetropolitanStyle.Auto)Chronicle.Axis=along;
            var across = along.Perp;
            bool avenue=Site.Style==MetropolitanStyle.Manhattan;
            var block=avenue?new CityPoint(58,32):new CityPoint(42,39);
            CityPoint Corner(int x, int y)
            {
                // A paid camp keeps the exact parcel count and construction
                // order. Only the continuous street survey changes with style.
                double u=x*block.X,v=y*block.Y;
                if (!avenue && Site.Form==CityForm.Organic)
                {
                    u+=4*Math.Sin(y*.92+x*.46);
                    v+=5*Math.Sin(x*1.2-y*.37);
                }
                else if (Site.Form==CityForm.Radial)
                {
                    double a=.19*Math.Sin(Math.Sqrt(x*x+y*y)*.74);
                    double bend=Math.Min(1,3/Math.Max(1,Math.Sqrt(x*x+y*y)));
                    (u,v)=(u-v*a*bend,v+u*a*bend);
                }
                return C + along*u + across*v;
            }
            // Reserve the eventual avenue and its verge before the first
            // receipt. The public Graph still draws the current era's road
            // width. Widening it must never shift an existing doorstep.
            var survey = new CityStreetGraph { PlanEra = 5, LimitedFrontage = true };
            var fringe = new Queue<(int x,int y)>();
            var visited = new HashSet<(int,int)> { (0,0) };
            var back = new Dictionary<int,int>();
            var sides = new Dictionary<(int,int),List<int>>();
            var neighbours = new[]{(1,0),(-1,0),(0,-1),(0,1)};
            var edges = new HashSet<(int,int,int,int)>();
            int origin = survey.NodeAt(C);
            fringe.Enqueue((0,0));
            int limit = Math.Max(Contracts.ParcelCount<=8 ? 64 : 194, 36 + Contracts.ParcelCount*2);
            // Before the first wall is paid, survey the same approaches
            // that can reach the four sides of the outermost enclosure.
            if(Contracts.ExpansionWalls.Planned)limit=Math.Max(340,limit);
            while (fringe.Count!=0 && survey.Edges.Count < limit)
            {
                var (x,y) = fringe.Dequeue();
                var a = Corner(x,y);
                foreach (var (dx,dy) in neighbours)
                {
                    int u=x+dx, v=y+dy;
                    if (!edges.Add(dx+dy>0 ? (x,y,u,v) : (u,v,x,y))) continue;
                    var b=Corner(u,v);
                    var cls = y==0 && v==0 ? StreetClass.Trunk :
                        x==0 && u==0 || (dy==0 ? y : x)%3==0 ? StreetClass.Street : StreetClass.Lane;
                    bool full = Link(a,b,survey.PavedHalfWidth(cls));
                    if (!full)
                    {
                        // Clip the last block on a headland to a short cul-de-sac.
                        var delta=(b-a).Normalized;
                        double length=CityPoint.Distance(a,b);
                        while (length>=14 && !Link(a,a+delta*length,survey.PavedHalfWidth(cls))) length-=2;
                        if (length<14) continue;
                        b=a+delta*length;
                    }
                    var ids=survey.Insert(a,b,cls,(byte)Era);
                    if (ids.Count==0) continue;
                    int edge=ids[0];
                    if (!full) continue;
                    if (visited.Add((u,v)))
                    {
                        back[survey.FindNode(b,.1)] = edge;
                        fringe.Enqueue((u,v));
                    }
                    void Side(int ix,int iy)
                    {
                        if(!sides.TryGetValue((ix,iy),out var list)) sides[(ix,iy)]=list=new List<int>(4);
                        list.Add(edge);
                    }
                    int mx=Math.Min(x,u), my=Math.Min(y,v);
                    Side(mx,my);
                    Side(mx-Math.Abs(dy), my-Math.Abs(dx));
                }
            }
            var used = new HashSet<int>();
            void Open(int edge)
            {
                while (used.Add(edge))
                {
                    int parent=survey.Edges[edge].A;
                    if(parent==origin || !back.TryGetValue(parent,out edge)) break;
                }
            }

            var approaches=new Dictionary<int,double>();
            var circuits=Contracts.ExpansionWalls.Planned ?
                PioneerCircuits(Corner,along,block,survey,back,Open,approaches):null;

            // Each order tries the nearest available frontage. Widths include the actual eaves
            // measured from the culture model. Full-sized doors and clear sidewalks survive infill.
            var occupied = new List<CityPoint[]>();
            var reserved = new List<CityBuilding>(Contracts.ParcelCount);
            int paidIndex=-1;
            for (int i=0;i<Contracts.ParcelCount;i++)
            {
                var order=Contracts.Parcel(i);
                if (!order.Reserved) paidIndex++;
                double w=sizes.Width[(int)order.Kind], d=sizes.Depth[(int)order.Kind];
                if (w<=0 || d<=0) { w=15; d=13; }
                CityBuilding found=null;
                int selected=-1;
                double score=double.MaxValue;
                for(int dense=0;dense<2 && found==null;dense++)
                foreach(var edge in survey.Edges)
                {
                    if(!edge.Alive)continue;
                    var a=survey.PA(edge); var b=survey.PB(edge);
                    var line=(b-a).Normalized;
                    double length=CityPoint.Distance(a,b);
                    if(Math.Min((a-C).Length,(b-C).Length)>score+length) continue;
                    double offset=survey.PavedHalfWidth(edge.Class)+d*.5+(dense==0?2.15:1.05);
                    double start=dense==0 ? Math.Max(4.1+w*.5,length*.31) : 1.3+w*.5;
                    double gap=dense==0 ? Math.Max(.1,length-2*start) : 1.6;
                    int samples=dense==0 ? 3 : (int)((length-2*start)/gap)+1;
                    for(int n=0;n<samples;n++)
                    {
                        double step=dense==0 && n==2 ? length*.5 : start+gap*n;
                        if (step+w*.5>length || step<w*.5) continue;
                        for(int hand=-1;hand<=1;hand+=2)
                        {
                            var axis=line*hand;
                            var centre=a+line*step+axis.Perp*offset;
                            double cost=(centre-C).Length+Math.Abs(length*.5-step)*.05;
                            if(order.Kind==CityBuildingKind.Hall || order.Kind==CityBuildingKind.Market)
                                cost+=edge.Class==StreetClass.Trunk?0:11;
                            if(cost>=score)continue;
                            double pad=dense==0?.85:.38;
                            var quad=CityGeometry.Quad(centre,axis,w*.5+pad,d*.5+pad);
                            if(!CityLayout.OnLand(this,centre,quad) || CityLayout.OnRoad(survey,quad) ||
                                circuits?.Occupies(quad)==true)continue;
                            bool free=true;
                            for(int j=0;j<reserved.Count;j++)
                                if(CityPoint.Distance(reserved[j].Centre,centre)<w+d+reserved[j].Width &&
                                    CityGeometry.ConvexOverlap(occupied[j],quad)) {free=false;break;}
                            if(!free)continue;
                            found=new CityBuilding { Kind=order.Kind, Centre=centre, Axis=axis, Width=w, Depth=d,
                                Footprint=CityGeometry.Quad(centre,axis,w*.5,d*.5), Construction=order.Construction,
                                ContractIndex=paidIndex, FrontageSlot=i, ContractSource=order.Source,
                                Storeys=order.Kind==CityBuildingKind.Highrise?9:order.Kind==CityBuildingKind.Midrise?5:1 };
                            selected=edge.Id;
                            score=cost;
                        }
                    }
                }
                if (found==null) continue;
                occupied.Add(CityGeometry.Quad(found.Centre,found.Axis,w*.5+.55,d*.5+.55));
                reserved.Add(found);
                if (order.Reserved) continue;
                plots.Add(found);
                Open(selected);
                Field.FillPolygon(CityField.Urban,found.Footprint);
            }

            // Close an inhabited block on its back lane, never a ring of vacant suburbs.
            if (circuits==null && Contracts.DrawWallLine && Era<4)
                foreach (var edge in survey.Edges)
                    if (edge.A==origin) Open(edge.Id);
            var active = new HashSet<int>(used);
            if (plots.Count>=3)
            foreach (var cell in sides.Values)
            {
                if (cell.Count!=4) continue;
                int touched=0;
                foreach(int id in cell) if(active.Contains(id)) touched++;
                if (touched>=2) foreach(int id in cell) used.Add(id);
            }
            foreach(var edge in survey.Edges)
            {
                var a=survey.PA(edge); var b=survey.PB(edge);
                if(!used.Contains(edge.Id))
                {
                    if(!approaches.TryGetValue(edge.Id,out double station))continue;
                    b=CityPoint.Lerp(a,b,station);
                }
                Graph.Insert(a,b,edge.Class,(byte)Era);
                Field.StampSegment(CityField.Urban,a,b,6);
                FrontageRadius=Math.Max(FrontageRadius,Math.Max((a-C).Length,(b-C).Length));
            }
            foreach(var plot in plots)
                foreach(var p in plot.Footprint) FrontageRadius=Math.Max(FrontageRadius,(p-C).Length);
            if (circuits==null && Contracts.DrawWallLine && Era<4 && plots.Count>0) EncloseFrontages(Link, along);
        }

        // Survey the full defensive line when its first kit arrives. The
        // layout records the active section and which walls are still low.
        // Never enclose a bay or route an approach through somebody's house.
        void EncloseFrontages(Func<CityPoint, CityPoint, double, bool> dry, CityPoint axis)
        {
            var rim = new List<CityPoint>();
            void Include(CityPoint p, double gap)
            {
                for(int i=0;i<8;i++) rim.Add(p+CityPoint.FromAngle(i*Math.PI/4,gap));
            }
            foreach(var b in Frontages)
                foreach(var p in b.Footprint) Include(p,6);
            foreach(var n in Graph.Nodes) Include(n.P,7);
            var outline = CityGeometry.ConvexHull(rim);
            if (outline.Count<3) return;
            for (int i=0;i<outline.Count;i++)
                if (!dry(outline[i],outline[(i+1)%outline.Count],1.2)) return;
            var wall=new CityWall { Era=2, Outline=outline };
            var approach=new List<(CityPoint a,CityPoint b)>();
            foreach (var direction in new[]{axis,axis.Perp,axis*(-1),axis.Perp*(-1)})
            {
                double best=double.MaxValue;
                CityPoint start=default,end=default;
                foreach (var n in Graph.Nodes)
                {
                    double reach=CityPoint.Dot(n.P-C,direction);
                    if (reach<=5) continue;
                    for (int k=0;k<outline.Count;k++)
                    {
                        if(!CityGeometry.Intersect(n.P,n.P+direction*Site.HalfExtent,
                            outline[k],outline[(k+1)%outline.Count],out var t,out _)) continue;
                        var q=n.P+direction*(t*Site.HalfExtent);
                        double score=Math.Abs(CityPoint.Dot(q-C,direction.Perp))+.5*CityPoint.Distance(n.P,q);
                        if (score>=best || !dry(n.P,q,2.9)) continue;
                        bool free=true;
                        foreach(var pair in approach)
                            if (CityPoint.Distance(pair.b,q)<15) { free=false; break; }
                        foreach(var b in Frontages)
                        {
                            if (!free) break;
                            foreach(var p in b.Footprint)
                                if(CityGeometry.SegmentDistance(p,n.P,q,out _)<3.3) { free=false;break; }
                            if(CityGeometry.SegmentDistance(b.Centre,n.P,q,out _)<Math.Min(b.Width,b.Depth)*.5+3)
                                free=false;
                        }
                        if(!free) continue;
                        foreach(var edge in Graph.Edges)
                            if (edge.Alive && CityGeometry.Intersect(n.P,q,Graph.PA(edge),Graph.PB(edge),out var s,out _)
                                && s>.01) {free=false;break;}
                        if(free) { best=score; start=n.P; end=q; }
                    }
                }
                if(best<double.MaxValue) approach.Add((start,end));
            }
            foreach(var (a,b) in approach)
                if(Graph.Insert(a,b,StreetClass.Street,(byte)Era).Count>0) wall.Gates.Add(b);
            if (wall.Gates.Count==0) return;
            Walls.Add(wall);
            Core=outline;
            foreach (var p in outline) FrontageRadius=Math.Max(FrontageRadius,(p-C).Length);
        }
    }
}
