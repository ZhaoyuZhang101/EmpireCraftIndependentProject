using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // A landmark occupies a real buildable parcel. The survey runs on the
    // layout worker, never on selection or while a camera is moving.
    public static partial class CityLandmarkPlanner
    {
        public static MetropolitanStyle StyleFor(CitySite site)
        {
            if(site.Style!=MetropolitanStyle.Auto)return site.Style;
            return site.Form switch
            {
                CityForm.Radial=>MetropolitanStyle.Boulevards,
                CityForm.Organic=>MetropolitanStyle.CastleRail,
                _=>(site.Seed&1)==0?MetropolitanStyle.Imperial:MetropolitanStyle.Manhattan
            };
        }

        public static (int w,int d,int levels) Minimum(CityLandmarkKind role) => role switch
        {
            CityLandmarkKind.DecoTower=>(20,20,12),
            CityLandmarkKind.HelixTower=>(26,26,24),
            CityLandmarkKind.SkyBridge=>(32,22,12),
            CityLandmarkKind.ForestTower=>(18,16,8),
            CityLandmarkKind.OperaHouse=>(36,24,3),
            CityLandmarkKind.Stadium=>(60,42,3),
            CityLandmarkKind.Observatory=>(18,18,2),
            CityLandmarkKind.CornerScreen=>(24,18,4),
            CityLandmarkKind.RailHall=>(44,22,2),
            _=>(0,0,0)
        };

        readonly struct Parcel
        {
            internal readonly CityLot Lot;
            internal readonly CityPoint Centre,Axis;
            internal readonly double Width,Depth,Area;
            internal Parcel(CityLot lot,double area)
            {
                Lot=lot;Area=area;
                Centre=CityGeometry.Centroid(lot.Outline);
                CityGeometry.OrientedBox(lot.Outline,out _,out Axis,out _,out Width,out Depth);
            }
            internal Parcel(Parcel across)
            {
                Lot=across.Lot;Area=across.Area;Centre=across.Centre;
                Axis=across.Axis.Perp;Width=across.Depth;Depth=across.Width;
            }
        }
        readonly struct Target
        {
            internal readonly CityLandmarkKind Role;
            internal readonly CityPoint At;
            internal readonly int Width,Depth,Levels;
            internal Target(CityLandmarkKind kind,CityPoint at,int width,int depth,int levels)
            {
                Role=kind;At=at;Width=width;Depth=depth;Levels=levels;
            }
        }

        public static void Place(CityGrowth city,CityLayout layout)
        {
            // A paid camp may use only its contracted building sites. Protect
            // the old city, its parks, live construction and civic assets.
            if(city.Era<4 || city.Site.UnwalledVillage || city.Contracts!=null ||
                city.Population<25000 || layout.Lots.Count<25)return;
            var parcels=new List<Parcel>();
            foreach(var lot in layout.Lots)
            {
                if(lot.Frontage || lot.Outline==null || lot.Outline.Count<3 ||
                    lot.Zone is not (CityZone.Cbd or CityZone.Slab or CityZone.Grid or CityZone.Mid or CityZone.Industry))
                    continue;
                bool occupied=false;
                foreach(var b in lot.Buildings)
                {
                    if(b.Landmark!=CityLandmarkKind.None)return; // Already surveyed.
                    if(b.Facility!=null || b.Construction>0 || b.ContractIndex>=0)occupied=true;
                }
                // Only the largest civic plots are eligible for an infill search.
                if(occupied || lot.Buildings.Count>0 && lot.Zone!=CityZone.Industry &&
                    lot.Zone!=CityZone.Slab && lot.Zone!=CityZone.Cbd)continue;
                double area=Math.Abs(CityGeometry.SignedArea(lot.Outline));
                if(area<305)continue;
                var test=new Parcel(lot,area);
                if(test.Depth>=16 && !city.Field.Has(test.Centre,CityField.Core|CityField.Park))parcels.Add(test);
            }
            if(parcels.Count==0)
            {
                RenewCommercialFronts(city,layout,new List<CityBuilding>());
                return;
            }
            var style=StyleFor(city.Site);
            var town=city.Site.Centre;
            var hub=city.Station??town;
            var cbd=city.Era>=5 && city.CbdRadius>0?city.CbdCentre:hub;
            var main=hub-town;
            var along=main.Length>2 ? main.Normalized : new CityPoint(1,0);
            var across=along.Perp;
            double radius=Math.Max(135,Math.Min(425,city.CbdRadius*.657));
            // Preserve the ceremonial axis, frame a river promenade, cluster
            // around rail nodes, or build a tall commercial spine respectively.
            var centre=style switch
            {
                MetropolitanStyle.Imperial=>cbd+across*(radius*.57),
                MetropolitanStyle.Boulevards=>cbd+along*(radius*.42),
                MetropolitanStyle.CastleRail=>CityPoint.Lerp(hub,cbd,.61),
                _=>cbd
            };
            int people=city.Population;
            var used=new List<CityBuilding>(10);
            var ranked=new (int index,double score)[128];
            bool modern=city.Era>=5;
            if(modern && city.Station.HasValue)
                Allocate(new Target(CityLandmarkKind.RailHall,hub,68,32,3));
            if(people>=48000)
                Allocate(new Target(CityLandmarkKind.OperaHouse,style==MetropolitanStyle.Boulevards?
                    cbd-across*radius:centre-across*(radius*.6),52,33,4));
            if(people>=68000 || modern && style==MetropolitanStyle.Manhattan)
                Allocate(new Target(CityLandmarkKind.DecoTower,centre-along*(radius*.4),28,25,
                    !modern?14:style==MetropolitanStyle.Manhattan?39:23));
            if(!modern)return;
            if(people>=94000)
                Allocate(new Target(CityLandmarkKind.Stadium,hub+across*(radius*1.23),104,76,5));
            if(people>=74000)
                Allocate(new Target(CityLandmarkKind.SkyBridge,centre+across*(radius*.284),43,28,
                    style==MetropolitanStyle.Imperial?35:24));
            if(people>=101000)
                Allocate(new Target(CityLandmarkKind.HelixTower,centre+along*(radius*.325),34,34,
                    style==MetropolitanStyle.Manhattan?61:style==MetropolitanStyle.Imperial?49:39));
            if(people>=32000)
                Allocate(new Target(CityLandmarkKind.CornerScreen,style==MetropolitanStyle.CastleRail?
                    hub+across*83:centre+across*(radius*.62),35,24,6));
            if(people>=52000)
                Allocate(new Target(CityLandmarkKind.ForestTower,centre-across*radius,27,22,
                    style==MetropolitanStyle.CastleRail?23:15));
            if(people>=127000)
                Allocate(new Target(CityLandmarkKind.Observatory,cbd-along*radius+across*radius,29,28,3));

            RenewCommercialFronts(city,layout,used);

            void Allocate(Target target)
            {
                var role=target.Role;
                var (minW,minD,_)=Minimum(role);
                bool tower=role is CityLandmarkKind.SkyBridge or CityLandmarkKind.HelixTower or
                    CityLandmarkKind.DecoTower or CityLandmarkKind.ForestTower;
                int slots=0;
                for(int k=0;k<parcels.Count;k++)
                {
                    var parcel=parcels[k];
                    var lot=parcel.Lot;
                    if(parcel.Width<minW+.49 || parcel.Depth<minD+.49 || parcel.Area<(minW+1)*(minD+1))continue;
                    if(lot.Zone==CityZone.Industry && role!=CityLandmarkKind.RailHall)continue;
                    bool infill=lot.Buildings.Count>0;
                    if(infill && role is not (CityLandmarkKind.RailHall or CityLandmarkKind.Stadium) &&
                        (lot.Zone!=CityZone.Cbd || lot.Buildings.Count>1))continue;
                    double distance=(parcel.Centre-target.At).Length;
                    if(role==CityLandmarkKind.RailHall && distance>185+parcel.Width*.5 || tower && distance>1150)continue;
                    double score=distance;
                    if(role==CityLandmarkKind.OperaHouse || role==CityLandmarkKind.ForestTower)
                        score+=Math.Min(470,city.Field.WaterDistanceAt(parcel.Centre))*
                            (style==MetropolitanStyle.Boulevards?1.29:.61);
                    if(tower && lot.Zone!=CityZone.Cbd)score+=185;
                    if(infill)score+=role==CityLandmarkKind.RailHall?26:121;
                    if(role==CityLandmarkKind.Stadium && lot.Zone==CityZone.Cbd)score+=600;
                    if(role==CityLandmarkKind.CornerScreen)
                    {
                        int node=city.Graph.FindNode(parcel.Centre,Math.Min(66,parcel.Width*.5+24));
                        if(node<0 || city.Graph.Degree(node)<3)continue;
                    }
                    score+=Math.Max(0,target.Width-parcel.Width)*3+Math.Max(0,target.Depth-parcel.Depth)*4;
                    // A bounded, stable list avoids sorting all metropolitan lots.
                    int p=slots;
                    if(p==ranked.Length && score>=ranked[p-1].score)continue;
                    if(p<ranked.Length)slots++;
                    while(p>0 && ranked[p-1].score>score)
                    {
                        if(p<ranked.Length)ranked[p]=ranked[p-1];
                        p--;
                    }
                    ranked[p]=(k,score);
                }
                // A freight shed can fill the centre of a long industrial
                // block but leave a deep forecourt on either end. If no hall
                // fits parallel to the block, try a transverse entrance before
                // giving up. Never erase the shed or move the rail terminal.
                for(int pass=0;pass<(role==CityLandmarkKind.RailHall?2:1);pass++)
                for(int i=0;i<slots;i++)
                {
                    var parcel=parcels[ranked[i].index];
                    if(pass==1)
                    {
                        if(parcel.Depth<minW+.49)continue;
                        parcel=new Parcel(parcel);
                    }
                    if(TryFit(city,layout,target,parcel,used,out var landmark))
                    {
                        parcel.Lot.Buildings.Add(landmark);
                        used.Add(landmark);
                        return;
                    }
                }
                // A platform can split the same vacant forecourt into several
                // tax lots. Try one street-facing hall spanning those empty
                // fragments, with a clear approach to the public pavement.
                if(role==CityLandmarkKind.RailHall && city.PassengerTerminal!=null &&
                    StationForecourt(city,layout,target) is CityLot court)
                {
                    layout.Lots.Add(court);
                    used.Add(court.Buildings[0]);
                }
            }
        }

        static CityLot StationForecourt(CityGrowth city,CityLayout layout,Target target)
        {
            var graph=city.Graph;
            var (w,d,_)=Minimum(target.Role);
            var occupied=new CityParcelIndex();
            foreach(var lot in layout.Lots)
            {
                if(lot.Zone is CityZone.Field or CityZone.Palace or CityZone.Tribe or CityZone.Park)
                    occupied.Add(lot.Outline?.ToArray());
                foreach(var b in lot.Buildings)
                    if((b.Centre-target.At).Length<230+b.Width+b.Depth)occupied.Add(b.Footprint);
            }
            double best=double.MaxValue;
            CityLot chosen=null;
            foreach(int id in graph.EdgesNear(target.At,target.At,190))
            {
                var edge=graph.Edges[id];
                if(!edge.Alive || edge.Bridge || edge.Class is StreetClass.Lane or > StreetClass.Trunk)continue;
                var a=graph.PA(edge);var b=graph.PB(edge);var u=(b-a).Normalized;
                double length=(b-a).Length;
                double at=CityPoint.Dot(target.At-a,u);
                if(length<14 || CityGeometry.SegmentDistance(target.At,a,b,out _)>203)continue;
                for(double x=Math.Max(6,at-185);x<Math.Min(length-6,at+185);x+=3)
                for(int side=-1;side<=1;side+=2)
                {
                    var axis=u*side;
                    var front=a+u*x+axis.Perp*graph.PavedHalfWidth(edge.Class);
                    var centre=front+axis.Perp*(2.35+d*.5);
                    double distance=(centre-target.At).Length;
                    if(distance>185 || distance>=best || city.Field.Has(centre,CityField.Core|CityField.Park) ||
                        !city.Field.Has(centre,CityField.Urban) || city.IsHistoric(centre) ||
                        occupied.Blocked(centre,centre,d*.5))continue;
                    var shape=CityGeometry.Quad(centre-axis.Perp*.6,axis,w*.5+1,d*.5+1.12);
                    if(occupied.Occupies(shape) || city.Site.Interferes(shape) || CityLayout.OnRoad(graph,shape) ||
                        CityLayout.OnWall(city,shape) || CityLayout.ObstructsMonument(city,shape) ||
                        !CityLayout.OnLand(city,centre,shape) || !Clear(city,centre,axis,w,d))continue;
                    var zone=CityLayout.ZoneAt(city,centre,.5);
                    if(zone is not (CityZone.Cbd or CityZone.Mid or CityZone.Grid or CityZone.Slab or CityZone.Industry))continue;
                    chosen=new CityLot{Frontage=true,Zone=zone,Outline=new List<CityPoint>(shape)};
                    chosen.Buildings.Add(new CityBuilding{Landmark=CityLandmarkKind.RailHall,
                        Kind=CityBuildingKind.Midrise,Centre=centre,Axis=axis,Width=w,Depth=d,
                        Storeys=target.Levels,Footprint=CityGeometry.Quad(centre,axis,w*.5,d*.5)});
                    best=distance;
                }
            }
            return chosen;
        }

        static bool TryFit(CityGrowth city,CityLayout layout,Target target,Parcel p,List<CityBuilding> used,out CityBuilding result)
        {
            result=null;
            var (minW,minD,_)=Minimum(target.Role);
            int bestW=Math.Min(target.Width,(int)Math.Floor(p.Width-1.96));
            int bestD=Math.Min(target.Depth,(int)Math.Floor(p.Depth-1.96));
            CityPoint axis=p.Axis;
            if(target.Role==CityLandmarkKind.RailHall && city.Station.HasValue &&
                CityPoint.Dot(city.Station.Value-p.Centre,axis.Perp)>0)axis=axis*(-1);
            foreach(var mark in used)
            {
                double limit=target.Role==CityLandmarkKind.Stadium || mark.Landmark==CityLandmarkKind.Stadium?79:42;
                if((mark.Centre-p.Centre).Length<limit)return false;
            }
            bool wide=target.Role is CityLandmarkKind.RailHall or CityLandmarkKind.Stadium;
            for(int pass=0;pass<3;pass++)
            {
                int width=minW+Math.Max(0,bestW-minW)*(2-pass)/2;
                int depth=minD+Math.Max(0,bestD-minD)*(2-pass)/2;
                // A rail terminus may have sidings or warehouses in the middle
                // of the parcel. Fit beside them instead of deleting them.
                for(int offset=0;offset<(wide?17:5);offset++)
                {
                    double dx=Math.Max(0,p.Width-width-1.5)*.437;
                    double dz=Math.Max(0,p.Depth-depth-1.5)*.437;
                    // The transverse parcel's negative local depth faces
                    // the tracks. Test that shorter walk before the rear.
                    if(p.Width<p.Depth && target.Role==CityLandmarkKind.RailHall)dz=-dz;
                    CityPoint centre=p.Centre;
                    if(offset>0)
                    {
                        int step=(offset-1)%8;
                        double fraction=offset>8?.5:1;
                        centre+=axis*(step is 0 or 4 or 5?dx:step is 1 or 6 or 7?-dx:0)*fraction+
                            axis.Perp*(step is 2 or 4 or 6?dz:step is 3 or 5 or 7?-dz:0)*fraction;
                    }
                    if(target.Role==CityLandmarkKind.RailHall && (centre-target.At).Length>185)continue;
                    var test=CityGeometry.Quad(centre,axis,width*.5+.294,depth*.5+.294);
                    if(!CityGeometry.ContainsQuad(p.Lot.Outline,test) || CityLayout.OnRoad(city.Graph,test) ||
                        CityLayout.OnWall(city,test) || CityLayout.ObstructsMonument(city,test) || !CityLayout.OnLand(city,centre,test))continue;
                    if(target.Role==CityLandmarkKind.CornerScreen)
                    {
                        bool corner=false;
                        foreach(var pt in test)
                        {
                            int id=city.Graph.FindNode(pt,19.5);
                            if(id>=0 && city.Graph.Degree(id)>=3){corner=true;break;}
                        }
                        if(!corner)continue;
                    }
                    bool conflict=false;
                    foreach(var b in p.Lot.Buildings)
                        if(CityGeometry.ConvexOverlap(test,b.Footprint)){conflict=true;break;}
                    if(conflict || !Clear(city,centre,axis,width,depth) || !Vacant(layout,p.Lot,centre,test,width+depth))continue;
                    result=new CityBuilding
                    {
                        Centre=centre,Axis=axis,Width=width,Depth=depth,
                        Footprint=CityGeometry.Quad(centre,axis,width*.5,depth*.5),Landmark=target.Role,
                        Storeys=target.Levels,Kind=target.Levels>=10 || target.Role==CityLandmarkKind.Observatory ?
                            CityBuildingKind.Highrise:CityBuildingKind.Midrise
                    };
                    return true;
                }
            }
            return false;
        }

        static bool Clear(CityGrowth city,CityPoint centre,CityPoint axis,double width,double depth,double pitch=1.33)
        {
            var terrain=city.Site.Terrain;
            if(terrain==null)return true;
            // The coastal survey can contain slips and channels narrower than
            // a building's corner spacing. Cover the interior and every edge
            // including 22 cm of clearance beyond the finished eaves.
            double w=width+.44,d=depth+.44;
            int nx=(int)Math.Ceiling(w/pitch),nz=(int)Math.Ceiling(d/pitch);
            for(int i=0;i<=nx;i++)
            for(int j=0;j<=nz;j++)
            {
                var p=centre+axis*(w*((double)i/nx-.5))+axis.Perp*(d*((double)j/nz-.5));
                if(terrain.IsWater(p.X,p.Y) || terrain.IsSteep(p.X,p.Y))return false;
            }
            return true;
        }

        static bool Vacant(CityLayout layout,CityLot target,CityPoint centre,CityPoint[] test,double span)
        {
            foreach(var lot in layout.Lots)
            {
                if(lot==target)continue;
                foreach(var b in lot.Buildings)
                {
                    double extent=(span+b.Width+b.Depth)*.5+2;
                    if(Math.Abs(b.Centre.X-centre.X)>extent || Math.Abs(b.Centre.Y-centre.Y)>extent) continue;
                    if(CityGeometry.ConvexOverlap(test,b.Footprint))return false;
                }
            }
            return true;
        }
    }
}
