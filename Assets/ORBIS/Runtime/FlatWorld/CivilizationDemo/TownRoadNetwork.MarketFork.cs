using System;
using System.Collections.Generic;
using Orbis.Planet;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetAccess
    {
        // A crossing or the crop at the edge of a neighbouring sheet
        // is not the end of a lane. Only use an actual village doorstep.
        internal bool VillageLaneEnd(TownSite village,PlanetLocation at,out Entry lane)
        {
            lane=default;
            if(!village.Village || !OpenVillage || RoadEra<4 || Pioneer || Railway!=null)return false;
            var pos=village.LocalMetres(at);
            var p=new CityPoint(pos.x,pos.y);
            foreach(var e in roads)
            {
                if(e.Kind!=StreetClass.Lane)continue;
                if(e.TipA && !e.ClippedA && (p-e.A).Length<.03)
                    lane=new Entry(e.A,(e.A-e.B).Normalized,e.Kind);
                else if(e.TipB && !e.ClippedB && (p-e.B).Length<.03)
                    lane=new Entry(e.B,(e.B-e.A).Normalized,e.Kind);
                else continue;
                return true;
            }
            return false;
        }
    }

    internal sealed partial class TownRoadNetwork
    {
        // A village link can start at either end of its construction order.
        // Require the same market and the same paid approach tiles. Only a
        // longer itinerary can leave a shorter one, so late map publication
        // cannot create a cycle of mutually invalidated projects.
        static int CommonMarketTiles(Link main,Link branch)
        {
            if(main.Plan!=null || branch.Plan!=null || main.Construction==null || branch.Construction==null ||
               main.A.Village==main.B.Village || branch.A.Village==branch.B.Village)return 0;
            var hub=main.A.Village?main.B:main.A;
            if(hub.District==null || hub.Key!=(branch.A.Village?branch.B:branch.A).Key)return 0;
            var a=main.Construction.Tiles;var b=branch.Construction.Tiles;
            if(a.Length>=b.Length)return 0;
            int i=0;
            while(i<a.Length && a[main.A.Village?a.Length-1-i:i]==b[branch.A.Village?b.Length-1-i:i])i++;
            return i;
        }

        void RefreshMarketBranches(Link main)
        {
            if(main.Construction==null || main.AccessA==null || main.AccessB==null ||
               main.AccessA.Era<4 || main.AccessB.Era<4)return;
            foreach(var other in links)
                if(other.AccessA?.Era>=4 && other.AccessB?.Era>=4 && CommonMarketTiles(main,other)>=3)
                    other.RevisitFork=true;
        }

        void FitVillageArrival(Link link,CityStreetAccess left,CityStreetAccess right,ref PlanetLocation[] path,
            float width,ref float start,ref float end)
        {
            if(link.Plan!=null || link.Construction==null || link.Construction.UsesMountainPass ||
               link.A.Village==link.B.Village || link.A.City==null || link.A.City!=link.B.City || path.Length<2)return;
            bool first=link.A.Village;
            var village=first?link.A:link.B;
            var access=first?left:right;
            if(village.District==null || village.Scale<=0 ||
               !access.VillageLaneEnd(village,path[first?0:path.Length-1],out var lane))return;
            float lip=(float)(access.HalfWidth(lane.Kind)*village.Scale/angle);
            if(first)start=Math.Min(start,lip);else end=Math.Min(end,lip);
            var tiles=link.Construction.Tiles;
            path=link.Road.RoundVillageLane(path,first,village,access,lane,tiles[first?0:tiles.Length-1],
                width,start,end,corridor);
        }

        PlanetLocation[] FitMarketFork(Link link,PlanetLocation[] points,float width,float start,float end)
        {
            if(points.Length<5 || link.Construction==null || link.Plan!=null)return points;
            int shared=2;
            PlanetLocation[] result=points;
            foreach(var peer in links)
            {
                if(peer.AccessA==null || peer.AccessB==null || peer.AccessA.Era<4 || peer.AccessB.Era<4 ||
                   peer.RejectedA!=null || peer.RejectedB!=null || peer.Road.FarmMouth!=null)continue;
                int n=CommonMarketTiles(peer,link);
                if(n<=shared)continue;
                var fork=link.Road.FollowMarketRoad(points,link.A.Village,peer.Road,peer.A.Village,
                    peer.Construction.Tiles,n,width,start,end,corridor);
                if(fork==null)continue;
                result=fork;shared=n;
            }
            return result;
        }
    }

    public sealed partial class TownMapRoad
    {
        // Leave a public trunk on its tangent, turn inside the same dry
        // village tile, then meet the first unmodified A* waypoint.
        internal PlanetLocation[] VillageFieldBend(PlanetLocation[] path,bool first,TownSite village,
            CityStreetAccess access,float width,float start,float end,
            List<(TownSite site,CityStreetAccess access)> neighbours)
        {
            int tile=village.Tile;
            if(approachMetre<=0 || (uint)tile>=(uint)world.Water.Length || world.Water[tile]!=WaterKind.Land ||
                world.Buildings[tile]==Structure.Bridge)return null;
            var next=path[first?1:path.Length-2];
            var target=Local(village,next);
            double half=tileAngle*Math.Max(width,Math.Max(start,end));
            double best=double.PositiveInfinity;
            PlanetLocation[] result=null;
            foreach(var tip in access.Ends)
            {
                if(tip.Kind!=StreetClass.Trunk || tip.Point.Length<1)continue;
                var mouth=tip.World(village);
                if(TileAt(mouth)!=tile)continue;
                for(double lead=48;lead<=108;lead+=30)
                {
                    var corner=tip.Point+tip.Out*lead;
                    var leg=target-corner;
                    double turn=Math.Atan2(CityPoint.Cross(tip.Out,leg),CityPoint.Dot(tip.Out,leg));
                    double sweep=Math.Abs(turn);
                    if(sweep<.05 || sweep>2.1)continue;
                    double tan=Math.Tan(sweep*.5);
                    double radius=Math.Min(44,Math.Min(lead-8,leg.Length*.4)/tan);
                    if(radius<24)continue;
                    double trim=radius*tan;
                    double cost=lead+leg.Length-2*trim+radius*sweep;
                    if(cost>=best)continue;
                    var entry=corner-tip.Out*trim;
                    var pivot=entry+tip.Out.Perp*(Math.Sign(turn)*radius);
                    int count=Math.Max(2,(int)Math.Ceiling(sweep/(Math.PI/20)));
                    var trial=new List<PlanetLocation>(path.Length+count+1){mouth};
                    for(int i=0;i<=count;i++)
                    {
                        var p=pivot+(entry-pivot).Rotate(turn*i/count);
                        var q=village.Offset(new UnityEngine.Vector2((float)p.X,(float)p.Y));
                        if(!ClearSpan(new Leg(trial[trial.Count-1],q,0),tile,half))break;
                        trial.Add(q);
                    }
                    if(trial.Count!=count+2 || !ClearSpan(new Leg(trial[trial.Count-1],next,0),-1,half))continue;
                    if(first)trial.AddRange(new ArraySegment<PlanetLocation>(path,1,path.Length-1));
                    else
                    {
                        trial.Reverse();
                        trial.InsertRange(0,new ArraySegment<PlanetLocation>(path,0,path.Length-1));
                    }
                    var fitted=PreparePath(trial,half);
                    if(fitted.Length==0 || !DryStreet(BuildRows(fitted,tileAngle,width,start,end),neighbours))continue;
                    best=cost;
                    result=trial.ToArray();
                    break;
                }
            }
            return result;
        }

        // Two equal and opposite circular arcs leave the lane on its
        // bearing and meet the existing straight again at full tangency.
        // The lateral displacements cancel when 2 cos(beta)=1+cos(turn).
        // Keep the distant approach and the common market fork unchanged.
        internal PlanetLocation[] RoundVillageLane(PlanetLocation[] path,bool first,TownSite village,
            CityStreetAccess access,CityStreetAccess.Entry lane,int tile,float width,float start,float end,
            List<(TownSite site,CityStreetAccess access)> neighbours)
        {
            int tip=first?0:path.Length-1;
            var mouth=path[tip];var next=path[tip+(first?1:-1)];
            if(approachMetre<=0 || tile<0 || TileAt(mouth)!=tile ||
               world.Water[tile]!=WaterKind.Land || world.Buildings[tile]==Structure.Bridge)return path;
            var leg=new Leg(mouth,next,0);
            var axis=(Local(village,next)-lane.Point).Normalized;
            double cos=CityPoint.Dot(lane.Out,axis);
            if(cos>Math.Cos(10*Math.PI/180) || cos<.5)return path;
            double turn=Math.Acos(cos),beta=Math.Acos(.5*(1+cos));
            int sense=Math.Sign(CityPoint.Cross(axis,lane.Out));
            double half=tileAngle*width;
            for(double radius=64;radius>=44;radius-=10)
            {
                double run=radius*(Math.Sin(turn)+2*Math.Sin(beta));
                if(run*village.Scale>.22*leg.Angle)continue;
                int count=(int)Math.Ceiling(radius*(turn+beta)/5.8);
                int back=(int)Math.Ceiling(radius*beta/5.8);
                var turnCentre=lane.Point-lane.Out.Perp*(sense*radius);
                var endPoint=lane.Point+axis*run;
                var backCentre=endPoint+axis.Perp*(sense*radius);
                var bend=new PlanetLocation[count+back];
                var prev=mouth;
                bool clear=true;
                for(int i=1;i<=bend.Length;i++)
                {
                    var p=i<=count
                        ?turnCentre+(lane.Point-turnCentre).Rotate(-sense*(turn+beta)*i/count)
                        :backCentre+(endPoint-backCentre).Rotate(-sense*beta*(bend.Length-i)/back);
                    var q=bend[i-1]=i==bend.Length?leg.At(run*village.Scale/leg.Angle)
                        :village.Offset(new UnityEngine.Vector2((float)p.X,(float)p.Y));
                    var from=new CityStreetAccess.Entry(Local(village,prev),default,lane.Kind);
                    if(!ClearSpan(new Leg(prev,q,0),tile,half) || !access.EmptyApron(village,from,q))
                    {clear=false;break;}
                    prev=q;
                }
                if(!clear)continue;
                if(!first)Array.Reverse(bend);
                var trial=new List<PlanetLocation>(path);
                trial.InsertRange(first?1:tip,bend);
                var fitted=PreparePath(trial,half);
                if(fitted.Length>0 && DryStreet(BuildRows(fitted,tileAngle,width,start,end),neighbours))
                    return trial.ToArray();
            }
            return path;
        }

        // Rounding two itineraries independently at the last common waypoint
        // moves the split hundreds of metres back along the straight. Follow
        // the through road a little farther, then turn off and rejoin the
        // original outgoing tangent, all within the very same land tile.
        internal PlanetLocation[] FollowMarketRoad(PlanetLocation[] path,bool reverse,TownMapRoad main,
            bool invert,int[] tiles,int common,float width,float start,float end,
            List<(TownSite site,CityStreetAccess access)> neighbours)
        {
            if(approachMetre<=0 || !main.HasPath)return null;
            int step=reverse?-1:1;
            int index=reverse?path.Length-1:0;
            if(new Leg(path[index],main.At(invert?1:0),0).Angle>.08*approachMetre)return null;
            for(int i=path.Length-3;i>=2;i--)
            {
                int k=index+step*i;
                var pivot=path[k];
                int tile=TileAt(pivot);
                int pos=Array.IndexOf(tiles,tile);
                if(tile<0 || pos<0 || (invert?tiles.Length-pos-1:pos)>=common ||
                   world.Water[tile]!=WaterKind.Land || world.Buildings[tile]==Structure.Bridge)continue;
                var prev=path[k-step];var next=path[k+step];
                foreach(var line in main.legs)
                {
                    var head=invert?line.B:line.A;
                    var tail=invert?line.A:line.B;
                    if(new Leg(head,pivot,0).Angle>.04*approachMetre)continue;
                    var normal=PlanetCoordinateSystem.SurfaceNormal(pivot);
                    PlanetVector Side(PlanetLocation p)=>Unit(Cross(normal,PlanetCoordinateSystem.SurfaceNormal(p)));
                    var through=Side(tail);
                    if(PlanetVector.Dot(through,Side(prev))>-.99)continue;
                    double alpha=Math.Acos(Math.Clamp(PlanetVector.Dot(through,Side(next)),-1,1));
                    if(alpha<12*Math.PI/180 || alpha>34*Math.PI/180)continue;
                    var direct=new Leg(pivot,tail,0);var away=new Leg(pivot,next,0);
                    // The triangle's other two angles are 180 - beta and
                    // beta - alpha. The two guides lie on the old tangents.
                    const double beta=63*Math.PI/180;
                    double ratio=Math.Sin(beta)/Math.Sin(beta-alpha);
                    double advance=Math.Min(Math.Min(.27*tileAngle,.47*direct.Angle),
                        Math.Min(.4*tileAngle,.6*away.Angle)/ratio);
                    var fork=direct.At(advance/direct.Angle);
                    var back=away.At(advance*ratio/away.Angle);
                    double half=tileAngle*Math.Max(width,Math.Max(start,end));
                    if(!ClearSpan(new Leg(pivot,fork,0),tile,half) ||
                       !ClearSpan(new Leg(fork,back,0),tile,half))continue;
                    var trial=new List<PlanetLocation>(path);
                    int at=reverse?k:k+1;
                    trial.Insert(at,reverse?back:fork);
                    trial.Insert(at+1,reverse?fork:back);
                    var fitted=PreparePath(trial,half);
                    // A blocked curve falls back to a hard corner in the
                    // ordinary survey. A new turnout must fit both curves.
                    bool smooth=true;
                    for(int j=1;j<fitted.Length;j++)
                    {
                        var p=fitted[j].A;
                        if(TileAt(p)!=tile)continue;
                        var a=PlanetCoordinateSystem.SurfaceNormal(fitted[j-1].A);
                        var b=PlanetCoordinateSystem.SurfaceNormal(p);
                        var c=PlanetCoordinateSystem.SurfaceNormal(fitted[j].B);
                        double dot=PlanetVector.Dot(Unit(Cross(a,b)),Unit(Cross(b,c)));
                        if(dot<Math.Cos(12*Math.PI/180) || dot<1 && new Leg(fitted[j-1].A,fitted[j].B,0).Angle<
                            2*40*approachMetre*Math.Sqrt(1-dot*dot))
                        {smooth=false;break;}
                    }
                    if(!smooth || fitted.Length<2 || !DryStreet(BuildRows(fitted,tileAngle,width,start,end),neighbours))continue;
                    return trial.ToArray();
                }
            }
            return null;
        }
    }
}
