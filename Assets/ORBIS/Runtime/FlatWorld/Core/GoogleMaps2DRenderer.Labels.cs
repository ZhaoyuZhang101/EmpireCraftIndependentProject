using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class GoogleMaps2DRenderer
    {
        readonly List<(string dir,CivicUse use,CityPoint centre,int size)> groups=new();

        string Compass(CityPoint at)
        {
            var d=at-city.Site.Centre;
            if(d.Length<52)return "中";
            if(Math.Abs(d.X)>2.25*Math.Abs(d.Y))return d.X<0?"西":"东";
            if(Math.Abs(d.Y)>2.25*Math.Abs(d.X))return d.Y<0?"南":"北";
            return (d.X<0?"西":"东")+(d.Y<0?"南":"北");
        }

        void SurveyDistricts()
        {
            var labels=new Dictionary<(string,CivicUse),(CityPoint sum,List<CityPoint> blocks)>();
            foreach(ref readonly var lot in audit.Parcels.AsSpan())
            {
                if(lot.Lot.Outline==null || !CityGeometry.Contains(lot.Lot.Outline,lot.Centre))continue;
                var use=lot.Use switch
                {
                    CivicUse.Towers or CivicUse.Flats=>CivicUse.Homes, CivicUse.Shops=>CivicUse.Commerce,_=>lot.Use
                };
                var key=(Compass(lot.Centre),use);
                labels.TryGetValue(key,out var cell);
                cell.blocks??=new List<CityPoint>();
                cell.blocks.Add(lot.Centre);
                labels[key]=(cell.sum+lot.Centre,cell.blocks);
            }
            foreach(var pair in labels)
            {
                var value=pair.Value;
                if(value.blocks.Count<4 && pair.Key.Item2!=CivicUse.Park)continue;
                // For a crescent around a harbour the arithmetic centre
                // is at sea. Anchor to a real lot of this neighbourhood.
                var centre=value.sum*(1.0/value.blocks.Count);
                CityPoint anchor=default;double best=double.MaxValue;
                foreach(var block in value.blocks)
                {
                    double d=(block-centre).Length;
                    if(d>=best)continue;
                    best=d;anchor=block;
                }
                groups.Add((pair.Key.Item1,pair.Key.Item2,anchor,value.blocks.Count));
            }
            groups.Sort((a,b)=>
            {
                int n=b.size.CompareTo(a.size);
                if(n==0)n=a.use.CompareTo(b.use);
                return n!=0?n:string.CompareOrdinal(a.dir,b.dir);
            });
        }

        sealed partial class Paper
        {
            // Captions live above the vector ink. They share the same ground
            // anchor on zoom and occupy measured boxes before any UI is made.
            readonly HashSet<string> printed=new HashSet<string>();
            readonly List<CityPoint> streetAnchors=new List<CityPoint>();
            // Reserve the entire line, including tunnel mouths. A label
            // overlapping a junction reads as a missing stretch of railway.
            bool CoversTrack(double x,double y,double w,double h)
            {
                double hx=w*.5+3*design,hy=h*.5+3*design;
                bool Cross(CityPoint start,CityPoint end)
                {
                    var a=view.Pixel(start);var b=view.Pixel(end);
                    if(Math.Min(a.X,b.X)>x+hx || Math.Max(a.X,b.X)<x-hx ||
                       Math.Min(a.Y,b.Y)>y+hy || Math.Max(a.Y,b.Y)<y-hy)return false;
                    var axis=b-a;
                    return Math.Abs(axis.X*(y-a.Y)-axis.Y*(x-a.X))<=Math.Abs(axis.X)*hy+Math.Abs(axis.Y)*hx;
                }
                foreach(var route in map.approaches)
                {
                    if(route.Points==null)continue;
                    for(int i=1;i<route.Points.Length;i++)
                        if(Cross(route.Points[i-1],route.Points[i]))return true;
                }
                if(map.city.PassengerTerminal is CityRailTerminal station)
                    return Cross(station.Stop-station.Axis*station.NegativeReach,station.Stop+station.Axis*station.PositiveReach);
                return false;
            }

            bool Place(CityPoint p,AtlasSymbol type,string name,int ink,bool once=false,int stationKey=-1)
            {
                if(string.IsNullOrEmpty(name) || once && printed.Contains(name))return false;
                var centre=view.Pixel(p);
                if(centre.X<0 || centre.Y<0 || centre.X>=width || centre.Y>=height)return false;
                bool district=type==AtlasSymbol.District;
                bool street=type==AtlasSymbol.Street;
                bool station=type is AtlasSymbol.Rail or AtlasSymbol.LightRail or AtlasSymbol.Metro;
                double font=district?16:street?11:12;
                double w=(font*name.Length+(district?18:street?12:23))*design;
                double h=(district?28:street?19:23)*design;
                int count=district || street?1:type==AtlasSymbol.Rail?42:4;
                for(int i=0;i<count;i++)
                {
                    double offset=(type==AtlasSymbol.Rail?11:station?7:5)*design;
                    double x=centre.X,y=centre.Y;
                    if(count>1)
                    {
                        if(i==0)x+=offset+w*.5;
                        if(i==1)x-=offset+w*.5;
                        if(i==2)y+=offset+h*.5;
                        if(i==3)y-=offset+h*.5;
                        if(i>=4 && i<12)
                        {
                            x+=((i&1)==0?1:-1)*(w*.5+offset*.48);
                            y+=((i&2)==0?1:-1)*(h*.5+offset*(i<8?.52:1.78));
                        }
                        // A busy approach can fill both sides of a station.
                        // Try a compact fan above/below it before hiding the
                        // name. Keep the anchor on the real platform.
                        if(i>=12)
                        {
                            int ring=(i-12)/6,side=(i-12)%6;
                            y+=((side&1)==0?-1:1)*(h*.5+(25+ring*12)*design);
                            x+=(side<2?0:side<4?1:-1)*w*.39;
                        }
                    }
                    if(x-w*.5<0 || x+w*.5>width || y-h*.5<0 || y+h*.5>height)continue;
                    if(CoversTrack(x,y,w,h))continue;
                    var candidate=new CityMapLabel(p,type,name,ink,x,y,w,h,stationKey);
                    bool clear=true;
                    foreach(var stop in sheet.Stations)
                    {
                        var q=view.Pixel(stop.Point);
                        if(Math.Abs(x-q.X)<w*.5+7*design && Math.Abs(y-q.Y)<h*.5+7*design)
                        {clear=false;break;}
                    }
                    if(!clear)continue;
                    foreach(var pin in sheet.Labels)
                    {
                        if(candidate.Overlaps(pin)){clear=false;break;}
                        // A caption must never cover a previously placed
                        // station, even when that station's name is offset.
                        if(pin.Role!=AtlasSymbol.Metro && pin.Role!=AtlasSymbol.LightRail)continue;
                        var q=view.Pixel(pin.Point);
                        if(Math.Abs(x-q.X)<w*.5+7*design && Math.Abs(y-q.Y)<h*.5+7*design)
                        {clear=false;break;}
                    }
                    if(!clear)continue;
                    if(type==AtlasSymbol.Rail)
                    {
                        double endX=Math.Clamp(centre.X,x-w*.5+8*design,x+w*.5-8*design);
                        double endY=Math.Clamp(centre.Y,y-h*.5+3*design,y+h*.5-3*design);
                        var end=view.Ground(endX,endY);
                        if((end-p).Length*scale>16*design)
                        {
                            Line(p,end,1.27*design,0xFFFFFF,.87);
                            Line(p,end,.59*design,ink,.85);
                        }
                    }
                    printed.Add(name);
                    sheet.Labels.Add(candidate);
                    if(!district && !street && !station)
                    {
                        Line(p,p,3.9*design,0xFFFFFF);
                        Line(p,p,2.64*design,ink);
                    }
                    return true;
                }
                return false;
            }

            void Names()
            {
                var city=map.city;
                NeighbourNames();
                var names=city.Chronicle;
                if(names.Port is CityPoint port)Place(port,AtlasSymbol.Ferry,"商港",0x156A93);
                if(names.Seat is CityPoint seat)Place(seat,AtlasSymbol.Landmark,"历史城心",0x986431);

                // Primary districts remain legible down to the regional zoom.
                Districts();
                if(LogicalScale<.19)return;
                if(map.trams!=null)
                    foreach(var line in map.trams.Lines)
                        for(int i=0;i<line.Stops.Count;i++)
                        {
                            var stop=line.Stops[i];
                            if(LogicalScale<.6 && stop.Interchange==0)continue;
                            var name=stop.Interchange>0?"轨交换乘":"轻轨 "+line.Number+"·"+(i+1);
                            Place(stop.Point,AtlasSymbol.LightRail,name,TramInk);
                        }
                if(LogicalScale>.38)
                    for(int i=0;i<names.Stops.Count;i++)
                    {
                        var stop=names.Stops[i];
                        MetroAxis(stop,out int ink);
                        Place(stop,AtlasSymbol.Metro,"地铁 "+(i+1),ink);
                    }
                foreach(var building in map.layout.Facilities)Poi(building);
                foreach(var lot in map.layout.Lots)
                    foreach(var building in lot.Buildings)
                        if(building.Landmark!=CityLandmarkKind.None || building.VillageWork!=CountryTrade.None ||
                           building.Kind==CityBuildingKind.Hall || building.Kind==CityBuildingKind.Palace)Poi(building);
                if(LogicalScale<.31)return;
                if(LogicalScale>.55)
                {
                    foreach(var gate in map.layout.PreservedGates)
                        Place(gate.Position,AtlasSymbol.Gate,Compass(gate.Position)+"门遗址",0x98613A,true);
                    foreach(var wall in map.walls)
                        foreach(var gate in wall.Portals)
                            Place(gate.Centre,AtlasSymbol.Gate,Compass(gate.Centre)+"门",0x98613A,true);
                    foreach(var lot in map.layout.Lots)
                        foreach(var building in lot.Buildings)
                            if(building.Landmark==CityLandmarkKind.None && building.VillageWork==CountryTrade.None)Poi(building);
                }
                RoadNames();
            }

            void Poi(CityBuilding building)
            {
                if(building.Construction>0 || building.Facility?.Construction>0 || !Visible(building.Centre,0))return;
                var p=building.Centre;
                string name=building.Landmark switch
                {
                    CityLandmarkKind.DecoTower=>"退台大厦",CityLandmarkKind.HelixTower=>"螺旋塔",
                    CityLandmarkKind.SkyBridge=>"双塔连廊",CityLandmarkKind.ForestTower=>"空中花园",
                    CityLandmarkKind.OperaHouse=>"大剧院",CityLandmarkKind.Stadium=>"体育场",
                    CityLandmarkKind.Observatory=>"观光塔",CityLandmarkKind.CornerScreen=>"商业广场",
                    CityLandmarkKind.RailHall=>"铁路站厅",_=>null
                };
                if(name!=null){Place(p,AtlasSymbol.Landmark,name,0x8A5F32,true);return;}
                name=building.VillageWork switch
                {
                    CountryTrade.Grain=>"粮仓",CountryTrade.Forest=>"木材场",CountryTrade.Mine=>"矿场",
                    CountryTrade.Pasture=>"牧场",CountryTrade.Fish=>"渔市",_=>null
                };
                if(name!=null){Place(p,AtlasSymbol.Work,name,0x80603B,true);return;}
                switch(building.Kind)
                {
                    case CityBuildingKind.Hall:case CityBuildingKind.TownCentre:
                        Place(p,AtlasSymbol.Landmark,"市政厅",0x7B5E9C,true);break;
                    case CityBuildingKind.Palace:Place(p,AtlasSymbol.Landmark,"宫城",0x975634,true);break;
                    case CityBuildingKind.Academy:Place(p,AtlasSymbol.Education,map.city.Era>=4?"学院":"书院",0x495DA5,true);break;
                    case CityBuildingKind.Market:case CityBuildingKind.TradeMarket:
                        Place(p,AtlasSymbol.Market,"集市",0xB7642E,true);break;
                    case CityBuildingKind.FishingDock:Place(p,AtlasSymbol.Ferry,"渔港",0x176E90,true);break;
                    case CityBuildingKind.FarmGranary:case CityBuildingKind.Granary:
                        Place(p,AtlasSymbol.Work,"粮仓",0x84643B,true);break;
                    case CityBuildingKind.Workshop:Place(p,AtlasSymbol.Work,"工坊",0x7C6053,true);break;
                    case CityBuildingKind.Factory:Place(p,AtlasSymbol.Work,"工厂",0x7C6053,true);break;
                    case CityBuildingKind.Watchtower:Place(p,AtlasSymbol.Landmark,"瞭望塔",0x8B5E3C,true);break;
                }
            }

            string Compass(CityPoint point)=>map.Compass(point);
            void Districts()
            {
                int max=Math.Max(2,(int)(width*height/(design*design*72000)));
                var placed=new List<CityPoint>();
                foreach(var g in map.groups)
                {
                    if(placed.Count>=max)break;
                    if((g.size<9 && LogicalScale<=.55 && g.use!=CivicUse.Park) || !Visible(g.centre,0))continue;
                    string tail=g.use switch
                    {
                        CivicUse.Homes=>"街区",CivicUse.Commerce=>"商圈",CivicUse.Farming=>"田园",
                        CivicUse.Industry=>"工业区",CivicUse.Office=>"商务区",CivicUse.Heritage=>"旧城",
                        CivicUse.Park=>"公园",_=>"市政区"
                    };
                    string name=g.dir=="中"?"中央"+tail:g.dir+tail;
                    bool free=true;
                    foreach(var pos in placed)
                        if((pos-g.centre).Length*LogicalScale<161){free=false;break;}
                    if(!free)continue;
                    int ink=g.use==CivicUse.Park || g.use==CivicUse.Farming?0x47785A:0x586975;
                    if(Place(g.centre,AtlasSymbol.District,name,ink,true))placed.Add(g.centre);
                }
            }

            void RoadNames()
            {
                // Deduplicate repeated pieces of a boulevard. Stable names
                // derive from the direction and role, never from zoom or time.
                var g=map.city.Graph;
                for(StreetClass type=StreetClass.Expressway;type>=StreetClass.Street;type--)
                {
                    if(type==StreetClass.Street && LogicalScale<1.35)continue;
                    foreach(var edge in g.Edges)
                    {
                        if(!edge.Alive || edge.Class!=type)continue;
                        if(map.layout.SurveyedOutlet(edge.Id,out var tip) && Pending(tip))continue;
                        var a=g.PA(edge);var b=g.PB(edge);
                        var d=b-a;var p=(a+b)*.5;
                        if(d.Length*LogicalScale<26 || !Visible(p,0))continue;
                        string tail=edge.Bridge?"桥":map.rings[edge.Id]?"环路":type switch
                        {
                            StreetClass.Expressway=>"快速路",StreetClass.Trunk=>"大道",
                            StreetClass.Arterial=>Math.Abs(d.X)>Math.Abs(d.Y)?"横街":"纵街",_=>"支路"
                        };
                        bool free=true;
                        foreach(var mark in streetAnchors)
                            if((mark-p).Length*LogicalScale<117){free=false;break;}
                        if(!free)continue;
                        if(Place(p,AtlasSymbol.Street,Compass(p)+tail,0x626974,true))streetAnchors.Add(p);
                    }
                }
            }
        }
    }
}
