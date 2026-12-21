using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // Source geometry is the same surveyed layout as the 3D stage. The
    // atlas owns no independent growth, traffic or transit simulation.
    public sealed partial class GoogleMaps2DRenderer
    {
        readonly CityGrowth city;
        readonly CityLayout layout;
        readonly ZoningAndLandValueEngine audit;
        readonly List<CityStreetInk.Segment> streets;
        readonly HashSet<int> connectingLanes;
        readonly List<CityStreetWallPlan> walls;
        readonly CityLightRail trams;
        readonly bool[] rings;
        readonly Dictionary<long,List<int>> lots=new Dictionary<long,List<int>>();
        readonly FarmSheet fields;
        CityAtlasRail[] approaches;
        // The town survey is immutable. Cache one viewport only, never an
        // unbounded series of textures or a mask from an earlier city.
        sealed class Coast
        {
            public readonly CityMapViewport View;
            public readonly int Step;
            // High digit: neighbours across the bank. Low digit: subpixel fill.
            public readonly byte[] Coverage;
            public Coast(CityMapViewport view,int step)
            {View=view;Step=step;Coverage=new byte[view.Width*view.Height];}
            public bool Matches(CityMapViewport v,int step)=>Step==step && View.Centre.Equals(v.Centre) &&
                View.Width==v.Width && View.Height==v.Height && View.Scale==v.Scale;
        }
        volatile Coast coast;

        public GoogleMaps2DRenderer(CityGrowth city,CityLayout layout,ZoningAndLandValueEngine survey,
            FarmSheet fields=null,CityAtlasRail[] approaches=null,CityAtlasRegion region=null)
        {
            this.city=city??throw new ArgumentNullException(nameof(city));
            this.layout=layout??throw new ArgumentNullException(nameof(layout));
            this.fields=fields;
            this.region=region;
            this.approaches=approaches??region?.Rails.ToArray()??Array.Empty<CityAtlasRail>();
            audit=survey??ZoningAndLandValueEngine.Survey(city,layout);
            if(audit.Parcels.Length!=layout.Lots.Count)throw new ArgumentException("Survey does not match parcel layout");
            SurveyDistricts();
            var graph=city.Graph;
            streets=CityStreetInk.Trace(graph,true,layout);
            connectingLanes=CityStreetInk.ConnectingLanes(graph);
            walls=CityStreetWallPlan.Build(city,true);
            if(city.Era>=4 && !city.Site.UnwalledVillage)trams=layout.LightRail(city);
            rings=new bool[graph.Edges.Count];
            foreach(var wall in city.Walls)
            {
                var loop=wall.RingStreet;
                if(!wall.Demolished || loop==null)continue;
                for(int i=0;i<loop.Count;i++)
                {
                    var a=loop[i];var b=loop[(i+1)%loop.Count];
                    foreach(int index in graph.EdgesNear(a,b,.8))
                    {
                        var e=graph.Edges[index];
                        if(e.Class!=StreetClass.Arterial)continue;
                        if(CityGeometry.SegmentDistance(graph.PA(e),a,b,out _)<.55 &&
                           CityGeometry.SegmentDistance(graph.PB(e),a,b,out _)<.55)rings[index]=true;
                    }
                }
            }
            for(int i=0;i<audit.Parcels.Length;i++)
            {
                var shape=audit.Parcels[i].Lot.Outline;
                if(shape==null || shape.Count<3)continue;
                int left=Cell(shape[0].X),right=left,low=Cell(shape[0].Y),high=low;
                for(int j=1;j<shape.Count;j++)
                {
                    int x=Cell(shape[j].X),y=Cell(shape[j].Y);
                    left=Math.Min(left,x);right=Math.Max(right,x);
                    low=Math.Min(low,y);high=Math.Max(high,y);
                }
                for(int x=left;x<=right;x++)for(int y=low;y<=high;y++)
                {
                    long key=Key(x,y);
                    if(!lots.TryGetValue(key,out var indices))lots.Add(key,indices=new List<int>());
                    indices.Add(i);
                }
            }
        }
        static int Cell(double x)=>(int)Math.Floor(x/64);
        static long Key(int x,int y)=>((long)x<<32)|(uint)y;
        public int ParcelAt(CityPoint point)
        {
            if(!lots.TryGetValue(Key(Cell(point.X),Cell(point.Y)),out var indices))return -1;
            for(int k=indices.Count-1;k>=0;k--)
            {
                int i=indices[k];
                if(CityGeometry.Contains(audit.Parcels[i].Lot.Outline,point))return i;
            }
            return -1;
        }

        public CityMapSheet Draw(CityMapViewport view,CityTheme theme,double hour=12,float[] queue=null,double pixelRatio=1)
        {
            if(view.Width<1 || view.Height<1 || !(pixelRatio>=.5 && pixelRatio<=4))throw new ArgumentOutOfRangeException(nameof(view));
            return new Paper(this,view,theme,hour,queue,pixelRatio).Render();
        }

        public static int UseInk(CivicUse use)=>use switch
        {
            CivicUse.Homes=>0x9ED9BA, CivicUse.Flats=>0x60C09E, CivicUse.Towers=>0x208577,
            CivicUse.Shops=>0x9BCFF8, CivicUse.Commerce=>0x468CCD, CivicUse.Industry=>0xE4A667,
            CivicUse.Farming=>0xDED487, CivicUse.Office=>0x9580CC, CivicUse.Heritage=>0xD47B73,
            CivicUse.Park=>0xA5D6A7,_=>0x6BBBC8
        };

        public static string UseName(CivicUse use)=>use switch
        {
            CivicUse.Homes=>"低密住宅", CivicUse.Flats=>"中密住宅", CivicUse.Towers=>"高密住宅",
            CivicUse.Shops=>"沿街商业", CivicUse.Commerce=>"商业中心", CivicUse.Industry=>"工业",
            CivicUse.Farming=>"农地", CivicUse.Office=>"办公金融", CivicUse.Heritage=>"历史保护",
            CivicUse.Park=>"绿地",_=>"公共服务"
        };
        public static string PolicyName(DistrictPolicy policy)=>policy switch
        {
            DistrictPolicy.Finance=>"金融核心",DistrictPolicy.Relocate=>"重工外迁",
            DistrictPolicy.Eco=>"生态居住",DistrictPolicy.Historic=>"历史限高",_=>"随城发展"
        };
        public static int PolicyInk(DistrictPolicy policy)=>policy switch
        {
            DistrictPolicy.Finance=>0x7653B2,DistrictPolicy.Relocate=>0xB96A28,
            DistrictPolicy.Eco=>0x167947,DistrictPolicy.Historic=>0xAB4943,_=>0x727C87
        };
        public static int EraInk(int era)=>era switch
        {
            0=>0x9B5746,1=>0xD18755,2=>0xEBB86D,3=>0xAED1A4,4=>0x7DBAD6,_=>0x637ABC
        };
        public static int TrafficInk(double level)=>level<.51?0x2BAB7A:level<.77?0xF1A140:0xDF594C;
        public static int MetricInk(int score,bool cost)
        {
            double t=Math.Clamp(score*.01,0,1);
            if(cost)t=1-t;
            return t<.5?Paper.Ramp(0xCF6058,0xF9DB95,2*t):Paper.Ramp(0xF9DB95,0x249783,2*t-1);
        }
        public static int ThemeInk(CityTheme theme,in ZoningAndLandValueEngine.Assessment p)=>theme switch
        {
            CityTheme.Zoning=>UseInk(p.Use), CityTheme.Value=>MetricInk(p.Value,false),
            CityTheme.Safety=>MetricInk(p.Safety,false),CityTheme.Pollution=>MetricInk(p.Pollution,true),
            CityTheme.Noise=>MetricInk(p.Noise,true),CityTheme.History=>EraInk(p.Era),
            _=>p.Use==CivicUse.Park?0xC8E6C9:p.Use==CivicUse.Heritage?0xF0E4CE:0xEAE8E1
        };

        sealed partial class Paper
        {
            internal static int Ramp(int a,int b,double t)=>Mix(a,b,t);
            bool Analytical=>theme!=CityTheme.Streets && theme!=CityTheme.Traffic;
            double LogicalScale=>scale/design;

            internal CityMapSheet Render()
            {
                Land();
                GradedLand();
                NeighbourHouses();
                Parcels();
                RoadWorks(false);
                Water();
                RoadWorks(true);
                Roads();
                Fortifications();
                StationNames();
                Transport();
                Names();
                return sheet;
            }

            void Land()
            {
                // Warm limestone, with a single restrained tint for the
                // built-up ground. Keep the rural space between settlements.
                for(int k=0;k<pixels.Length;k+=4)
                {pixels[k]=244;pixels[k+1]=243;pixels[k+2]=239;pixels[k+3]=255;}
                foreach(var block in map.layout.Ground)Fill(block,0xEAE8E1);
                if(map.city.Chronicle.Park.Count>=3)Fill(map.city.Chronicle.Park,0xC8E6C9);
            }

            void Water()
            {
                // Sample the same analytic river and shoreline as the bridge
                // survey. Interpolate the occupancy only over a small screen
                // interval, never over the strategic ten-metre cells.
                var surface=(map.city.Site.Terrain as ICityRoadSurvey)?.StreetGround??map.city.Site.Terrain;
                if(surface==null)return;
                int step=LogicalScale<=.35?1:2;
                var coast=map.coast;
                if(coast==null || !coast.Matches(view,step))
                {
                    coast=new Coast(view,step);
                    TraceCoast(surface,step,coast.Coverage);
                    map.coast=coast;
                }
                var coverage=coast.Coverage;
                for(int y=0,i=0;y<height;y++)
                for(int x=0;x<width;x++,i++)
                {
                    int code=coverage[i];
                    if(code==0)continue;
                    if(code==0x99){Ink(x,y,0xAADAFF);continue;}
                    double bank=1.0-Math.Min(1,Math.Max(0,(code>>4)-4)/4.0);
                    Ink(x,y,Mix(0xAADAFF,0x78B6DA,bank),(code&15)/9.0);
                }
            }

            void TraceCoast(ICityTerrain surface,int step,byte[] coverage)
            {
                int nx=(width+step-1)/step+3,ny=(height+step-1)/step+3;
                var mask=new byte[nx*ny];
                for(int j=0;j<ny;j++)
                {
                    double y=view.Centre.Y+(height*.5-(j-1)*step-.5)/scale;
                    double x=view.Centre.X+(.5-step-width*.5)/scale;
                    for(int i=0;i<nx;i++,x+=step/scale)
                        if(surface.IsWater(x,y))mask[j*nx+i]=1;
                }
                // Supersample only boundary cells, including the adjacent
                // dry pixel. A single centre hit used to staircase quiet bays
                // and make shorelines disappear on exact one-pixel steps.
                for(int j=1,y=0;y<height;j++,y+=step)
                for(int i=1,x=0;x<width;i++,x+=step)
                {
                    int k=j*nx+i;
                    int wet=mask[k-nx-1]+mask[k-nx]+mask[k-nx+1]+mask[k-1]+mask[k]+mask[k+1]+
                        mask[k+nx-1]+mask[k+nx]+mask[k+nx+1];
                    if(wet==0)continue;
                    int top=Math.Min(height,y+step),right=Math.Min(width,x+step);
                    for(int py=y;py<top;py++)
                    for(int px=x;px<right;px++)
                    {
                        if(wet==9){coverage[py*width+px]=0x99;continue;}
                        var p=view.Ground(px+.5,py+.5);
                        int count=0;
                        double offset=1/(scale*3);
                        for(int sy=-1;sy<=1;sy++)for(int sx=-1;sx<=1;sx++)
                            if(surface.IsWater(p.X+sx*offset,p.Y+sy*offset))count++;
                        if(count==0)continue;
                        coverage[py*width+px]=(byte)((wet<<4)|count);
                    }
                }
            }

            void Parcels()
            {
                foreach(ref readonly var p in map.audit.Parcels.AsSpan())
                {
                    var lot=p.Lot;
                    int ink=ThemeInk(theme,p);
                    if(!Analytical)
                    {
                        switch(p.Use)
                        {
                            case CivicUse.Farming:
                                ink=map.fields?.Get(lot) switch
                                {
                                    FarmCover.Soil=>0xE4D0AF,FarmCover.Seed=>0xE1DBA6,FarmCover.Leaf=>0xB8D899,
                                    FarmCover.Ripe=>0xEAD187,FarmCover.Survey=>0xE8E5D3,_=>0xDBE7C8
                                };break;
                            case CivicUse.Industry:ink=0xE3E0E8;break;
                            case CivicUse.Office:ink=0xE4E8EB;break;
                            case CivicUse.Shops:case CivicUse.Commerce:ink=0xF4E5CC;break;
                        }
                    }
                    Fill(lot.Outline,ink,Analytical?.87:1);
                    if(LogicalScale>.74 && (Analytical || p.Use==CivicUse.Farming))
                        Border(lot.Outline,.5*design,0xFFFFFF,.65);
                    if(p.District.Policy!=DistrictPolicy.Inherit && theme==CityTheme.Zoning)
                        Border(lot.Outline,.71*design,PolicyInk(p.District.Policy),.8);
                }
                if(!Analytical)
                    foreach(var lawn in map.layout.Commons)Fill(lawn.Bound,0xC8E6C9);
                foreach(var route in map.layout.Greenways)
                {Path(route,Math.Max(1.4*scale,2.3*design),0xA5D6A7);Path(route,Math.Max(.6*scale,.55*design),0xF8F6DF);}
                if(!Analytical)
                {
                    // Carry the pale path through each entrance casing and
                    // all the way to the pavilion, as on the street mesh.
                    if(LogicalScale>.35)
                    foreach(var lawn in map.layout.Commons)
                    {
                        double walk=Math.Max(.92*scale,.46*design);
                        Path(lawn.Circuit,walk,0xFFF9EB);
                        Line(lawn.Centre,lawn.Centre,Math.Max(3*scale,walk),0xFFF9EB);
                        if(lawn.Pavilion is CityPoint roof)Line(lawn.Centre,roof,walk,0xFFF9EB);
                    }
                    foreach(var yard in map.layout.GardenParts)
                    {
                        if(yard.Kind is CityGardenKind.Tablet or CityGardenKind.ParkSeat or CityGardenKind.FlowerBed)continue;
                        double r=Math.Clamp(yard.Radius*scale,1*design,25*design);
                        int ink=yard.Kind==CityGardenKind.Fountain?0x78BFD6:
                            yard.Kind==CityGardenKind.Pavilion?0x769C86:0xA5D6A7;
                        Line(yard.Position,yard.Position,r,ink,.84);
                    }
                }
                foreach(var lot in map.layout.Lots)
                    foreach(var b in lot.Buildings)House(b);
                foreach(var b in map.layout.Facilities)House(b);
                if(map.layout.UpgradeStation is CityBuilding station)House(station);
            }

            void House(CityBuilding b)
            {
                if(b.Footprint==null || b.Kind==CityBuildingKind.FishingBoat ||
                   !Visible(b.Centre,(b.Width+b.Depth)*scale+12))return;
                bool monument=b.Landmark!=CityLandmarkKind.None || b.Kind is CityBuildingKind.Hall or CityBuildingKind.Palace;
                if(!monument && Math.Max(b.Width,b.Depth)*LogicalScale<1.7)return;
                if(!Analytical && b.FrontDoorReady && LogicalScale>.85)
                    Line(b.EntryKerb,b.FrontStep,b.EntryHalfWidth*scale,0xFDF7EA,.86);
                double alpha=Analytical?.34:1;
                int phase=Math.Max(b.Construction,b.Facility?.Construction??0);
                if(phase>0){Worksite(b,phase,alpha);return;}
                double lift=design*Math.Min(5.5,.85+Math.Sqrt(Math.Max(b.Storeys,1))*.47);
                Fill(b.Footprint,0x727B81,alpha*.26,lift*.64,lift);
                int fill=b.Landmark==CityLandmarkKind.ForestTower ?
                    0xADD4B9 : monument?0xF4D8AA :
                    b.Storeys>=6?0xD6DCE2:b.Kind is CityBuildingKind.Factory or CityBuildingKind.Warehouse?0xD9D6E1:0xE0DED9;
                Fill(b.Footprint,fill,alpha);
                if(LogicalScale>.25 || monument)
                    Border(b.Footprint,(monument?.68:.41)*design,monument?0xB38D53:0xBBBAB5,alpha*.89);
                if(!Analytical && b.Storeys>=5 && LogicalScale>1.2 && b.Width>7 && b.Depth>7)
                    Fill(CityGeometry.Quad(b.Centre,b.Axis,b.Width*.29,b.Depth*.29),0xEDF0F2,.80);
            }

            void Fortifications()
            {
                foreach(var wall in map.walls)
                {
                    double r=Math.Max(1.22*design,scale*1.71);
                    foreach(var span in wall.Spans)if(span.Gate<0)
                    {
                        var work=map.layout.WallAt(span.Centre);
                        int colour=!work.Unfinished?0x977663:work.Order==null?0xC7BBA5:
                            work.Order.Demolishing?0xB17C68:0xD99957;
                        Line(span.A,span.B,r*(.55+.45*work.Height),colour,.95);
                    }
                    foreach(var gate in wall.Portals)
                    {
                        var v=gate.Along*gate.Width*.5;
                        var work=map.layout.WallAt(gate.Centre);
                        int post=work.Unfinished?0xCA955B:0x815D45;
                        double jamb=r*(.8+.5*work.Height);
                        Line(gate.Centre-v,gate.Centre-v,jamb,post);
                        Line(gate.Centre+v,gate.Centre+v,jamb,post);
                    }
                }
                foreach(var gate in map.layout.PreservedGates)
                {Fill(gate.Shape,0xD39974);Border(gate.Shape,.61*design,0x94593F);}
            }
        }
    }

    // Geographic approaches are captured on the main thread. Dashes
    // follow the measured track length, even as the view is panned.
    public readonly struct CityAtlasRail
    {
        public readonly CityPoint[] Points;
        public readonly bool Tunnel;
        public CityAtlasRail(CityPoint[] points,bool tunnel){Points=points;Tunnel=tunnel;}
    }
}
