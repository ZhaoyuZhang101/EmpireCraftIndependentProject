using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public static partial class CityLandmarkPlanner
    {
        // The original occupied ground floor is still a shop. Extra, recessed
        // floors of a shop-house never change the type or displace its dwellings.
        // Ordinary terraces have at most three storeys, markets have one.
        public static bool AdaptedShop(CityBuilding b) => b.Storeys>=4 && b.Facility==null &&
            b.Construction==0 && b.ContractIndex<0 && b.FrontageSlot<0 &&
            b.Kind is CityBuildingKind.Rowhouse or CityBuildingKind.Market or CityBuildingKind.Store or CityBuildingKind.TradeMarket;

        // The interior schedule and the survey identify a front door by the
        // same immutable coordinates. Treat only ground-floor retail as retail.
        public static uint DoorKey(ulong seed,CityPoint p) =>
            unchecked((uint)CityRng.Hash(seed,(long)Math.Round(p.X*16),(long)Math.Round(p.Y*16)));

        static bool ShoppingFront(CityGrowth city,CityBuilding b)
        {
            if(b.Kind!=CityBuildingKind.Rowhouse)
                return b.Kind is CityBuildingKind.Market or CityBuildingKind.TradeMarket or CityBuildingKind.Store;
            uint key=DoorKey(city.Site.Seed,b.Centre);
            return key%3==0 || key%17 is 3 or 4 or 5;
        }

        readonly struct Renewal
        {
            internal readonly CityLot Lot;
            internal readonly CityBuilding Building;
            internal readonly double Grade;
            internal readonly bool Corner,Historic,Vacant;
            internal Renewal(CityLot lot,CityBuilding b,double grade,bool corner,bool historic,bool vacant)
            {
                Lot=lot; Building=b; Grade=grade; Corner=corner; Historic=historic; Vacant=vacant;
            }
        }

        static void RenewCommercialFronts(CityGrowth city,CityLayout layout,List<CityBuilding> landmarks)
        {
            // Full-size business districts already have their own renewal rules.
            // These small sites come into play only where a large population is
            // hemmed in by another settlement, a coast or a mountain pass.
            if(city.Era<5 || city.Population<36000 || landmarks.Count>=4 || layout.Lots.Count>2400)return;
            int built=0;
            bool display=false;
            var protectedPlaces=new List<CityBuilding>();
            var services=new List<CityPoint>();
            foreach(var lot in layout.Lots)
            foreach(var b in lot.Buildings)
            {
                built++;
                display|=b.Landmark==CityLandmarkKind.CornerScreen;
                if(b.Kind is CityBuildingKind.Hall or CityBuildingKind.Palace or CityBuildingKind.Academy
                    or CityBuildingKind.Watchtower or CityBuildingKind.Totem or CityBuildingKind.Hearth)
                    protectedPlaces.Add(b);
                if(b.Kind is CityBuildingKind.Longhouse or CityBuildingKind.Hall or CityBuildingKind.Market or
                    CityBuildingKind.Granary or CityBuildingKind.TownCentre or CityBuildingKind.Academy or
                    CityBuildingKind.TradeMarket)services.Add(b.Centre);
            }
            if(built==0 || city.Population<24L*built)return;

            var options=new List<Renewal>();
            int outside=0;
            foreach(var lot in layout.Lots)
            {
                if(lot.Zone is CityZone.Palace or CityZone.Park or CityZone.Tribe or CityZone.Field or CityZone.Industry)continue;
                if(lot.Buildings.Count==0)
                {
                    // A courtyard inside the old wall is not spare building land.
                    if(lot.Zone is CityZone.Old or CityZone.Suburb || lot.Outline==null || lot.Outline.Count<3)continue;
                    var p=CityGeometry.Centroid(lot.Outline);
                    if(city.Field.Has(p,CityField.Core|CityField.Park))continue;
                    CityGeometry.OrientedBox(lot.Outline,out _,out var t,out _,out var width,out var depth);
                    // An open frontage records its street side as the first
                    // edge. The long axis of its parcel may point inland.
                    // Face the entrance to the pavement, not its neighbour.
                    if(lot.Frontage && lot.Outline.Count==4)
                    {
                        var frontage=lot.Outline[1]-lot.Outline[0];
                        var side=lot.Outline[2]-lot.Outline[1];
                        if(frontage.Length>=11.5 && Math.Abs(CityPoint.Dot(frontage.Normalized,side.Normalized))<.01)
                        {
                            t=frontage.Normalized;width=frontage.Length;depth=side.Length;
                        }
                    }
                    double w=Math.Min(17,Math.Floor(width-2.4)),d=Math.Min(14,Math.Floor(depth-2.4));
                    if(w<9 || d<8)continue;
                    var b=new CityBuilding{Centre=p,Axis=t,Kind=CityBuildingKind.Market,Storeys=1,Width=w,Depth=d,
                        Footprint=CityGeometry.Quad(p,t,w*.5,d*.5)};
                    Consider(lot,b,true);
                }
                else foreach(var b in lot.Buildings)
                {
                    if(b.Storeys>3 || b.Landmark!=CityLandmarkKind.None || b.Construction>0 || b.Facility!=null ||
                        b.ContractIndex>=0 || b.FrontageSlot>=0 || b.Width<6 || b.Depth<6 ||
                        !ShoppingFront(city,b))continue;
                    Consider(lot,b,false);
                }
            }
            if(options.Count==0)return;
            options.Sort((a,b)=>
            {
                int c=b.Grade.CompareTo(a.Grade);
                if(c!=0)return c;
                c=a.Building.Centre.X.CompareTo(b.Building.Centre.X);
                return c==0?a.Building.Centre.Y.CompareTo(b.Building.Centre.Y):c;
            });
            int quota=Math.Min(14,Math.Min(1+city.Population/55000,1+built/21));
            var chosen=new List<CityBuilding>(quota);
            foreach(var choice in options)
            {
                if(chosen.Count>=quota)break;
                if(choice.Historic && outside>0)continue;
                var b=choice.Building;
                bool adjacent=false;
                foreach(var previous in chosen)
                    if((previous.Centre-b.Centre).Length<19){adjacent=true;break;}
                if(adjacent)continue;
                var pad=CityGeometry.Quad(b.Centre,b.Axis,b.Width*.5+.22,b.Depth*.5+.22);
                if(!Vacant(layout,choice.Lot,b.Centre,pad,b.Width+b.Depth))continue;
                if(choice.Vacant)choice.Lot.Buildings.Add(b);
                uint key=DoorKey(city.Site.Seed,b.Centre);
                b.Storeys=choice.Historic ? 4+(int)(key&1):Math.Min(9,5+(int)(key%3)+city.Population/175000);
                if(!display && choice.Corner && b.Width>=6.4 && b.Depth>=6.4)
                {
                    b.Landmark=CityLandmarkKind.CornerScreen;
                    display=true;
                }
                chosen.Add(b);
            }

            void Consider(CityLot lot,CityBuilding b,bool vacant)
            {
                var p=b.Centre;
                bool historic=lot.Zone==CityZone.Old || city.Field.Has(p,CityField.Core);
                if(vacant && historic || city.Field.Has(p,CityField.Park))return;
                var r=p-city.Site.Centre;
                if(historic && (r.Length<Math.Max(32,Math.Min(73,city.OldRadius*.29)) ||
                    city.Site.Form==CityForm.Grid && (Math.Abs(r.X)<11 || Math.Abs(r.Y)<11)))return;

                // Rank actual street access. A fenced expressway or a track
                // does not provide a storefront. A junction needs three roads.
                var g=city.Graph;
                int access=0;
                bool corner=false;
                double reach=Math.Max(b.Width,b.Depth)*.6;
                foreach(int i in g.EdgesNear(p,p,reach+22))
                {
                    var e=g.Edges[i];
                    if(!e.Alive || e.Bridge || e.Class>=StreetClass.Expressway)continue;
                    double setback=CityGeometry.SegmentDistance(p,g.PA(e),g.PB(e),out _)-g.RoadHalfWidth(e.Class);
                    if(setback>reach+5.5)continue;
                    access=Math.Max(access,e.Class>=StreetClass.Arterial?3:e.Class==StreetClass.Street?2:1);
                    foreach(int v in new[]{e.A,e.B})
                    {
                        if(corner || (g.P(v)-p).Length>reach+14 || g.Degree(v)<3)continue;
                        int n=0;
                        foreach(int edge in g.Nodes[v].Edges)
                            if(g.Edges[edge].Alive && g.Edges[edge].Class<StreetClass.Expressway)n++;
                        if(n>=3)corner=true;
                    }
                }
                if(access<(historic?2:1))return;
                double coverage=0;
                foreach(var a in services)
                {
                    double distance=(a-p).Length;
                    if(distance>1 && distance<120)coverage+=1-distance/120;
                }
                foreach(var a in protectedPlaces)
                    if((p-a.Centre).Length<.5*(a.Width+a.Depth)+Math.Max(11,reach))return;

                var test=CityGeometry.Quad(p,b.Axis,b.Width*.5+.22,b.Depth*.5+.22);
                if(!CityGeometry.ContainsQuad(lot.Outline,test) || CityLayout.OnRoad(g,test) ||
                    CityLayout.OnWall(city,test) || !CityLayout.OnLand(city,p,test))return;
                foreach(var other in lot.Buildings)
                    if(other!=b && CityGeometry.ConvexOverlap(test,other.Footprint))return;
                if(!Clear(city,p,b.Axis,b.Width,b.Depth,.8))return;
                double grade=access*45+Math.Min(5,coverage)*11+(corner?52:0)+(vacant?13:0)+
                    (b.Kind==CityBuildingKind.Market?19:0)-Math.Min(20,city.Field.WaterDistanceAt(p)*.087);
                options.Add(new Renewal(lot,b,grade,corner,historic,vacant));
                if(!historic)outside++;
            }
        }
    }
}
