using System;
using System.Collections.Generic;
using Orbis.Planet;

namespace Orbis.Flat
{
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
