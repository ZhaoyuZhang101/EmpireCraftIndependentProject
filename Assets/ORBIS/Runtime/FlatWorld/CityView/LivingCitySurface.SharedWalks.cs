using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // The one active A* window may straddle a municipal boundary. Reuse
        // only drawn, clipped pavements: no paths through the unprojected town
        // centre, no second population and no extra pathfinder per neighbour.
        const double WalkApron=118;
        readonly List<(LivingCitySurface sheet,object source)> walkSheets=new(4);
        List<(CityPoint a,CityPoint b,float room)> ownWalks, combinedWalks;
        List<(CityPoint a,CityPoint b)> ownStripes, combinedStripes;

        void ResetWalkSheets()
        {
            walkSheets.Clear();
            ownWalks=null;
            ownStripes=null;
            combinedWalks?.Clear();
            combinedStripes?.Clear();
        }

        bool CanShareWalk(LivingCitySurface peer)
        {
            if(!peer.drawing || peer.ownWalks==null || peer.plan.Era<4 ||
                site.City?.Realm==null || site.City.Realm!=peer.site.City?.Realm ||
                Town?.UnderSiegeBlockade==true || Roads?.SettlementOf?.Invoke(peer.site)?.UnderSiegeBlockade==true)
                return false;
            foreach(var link in surveyed)
                if(link.Other(site.Key)==peer.site.Key && Array.IndexOf(peer.surveyed,link)>=0)
                    return true;
            return false;
        }

        void JoinFootways()
        {
            if(ownWalks==null || plan.Era<4 || frame.PixelsPerMetre<2.8f)return;
            int count=0;
            bool changed=false;
            if(surveyed.Length>0)
            {
                foreach(var peer in adjoining)
                {
                    if(!CanShareWalk(peer))continue;
                    if(count==walkSheets.Count)
                    {
                        walkSheets.Add((peer,peer.ownWalks));
                        changed=true;
                    }
                    else if(walkSheets[count].sheet!=peer || walkSheets[count].source!=peer.ownWalks)
                    {
                        walkSheets[count]=(peer,peer.ownWalks);
                        changed=true;
                    }
                    count++;
                }
            }
            if(count<walkSheets.Count)
            {
                walkSheets.RemoveRange(count,walkSheets.Count-count);
                changed=true;
            }
            if(!changed)return;
            if(routes!=null)ReleaseRoutes();
            if(transit!=null)ClearTransit();
            if(count==0)
            {
                footways=ownWalks;
                crossings=ownStripes;
                return;
            }
            combinedWalks??=new(ownWalks.Count+256);
            combinedStripes??=new(ownStripes.Count+32);
            combinedWalks.Clear(); combinedStripes.Clear();
            combinedWalks.AddRange(ownWalks);
            combinedStripes.AddRange(ownStripes);
            foreach(var (sheet,_) in walkSheets)AppendWalks(sheet);
            footways=combinedWalks;
            crossings=combinedStripes;
        }

        void AppendWalks(LivingCitySurface peer)
        {
            var other=peer.site.Key;
            foreach(var (p,q,room) in peer.ownWalks)
            {
                var a=WalkProjection(other,p,out double da);
                var b=WalkProjection(other,q,out double db);
                if(Math.Min(da,db)>WalkApron)continue;
                combinedWalks.Add((a.Apply(p),b.Apply(q),room*(float)Math.Min(a.Scale,b.Scale)));
            }
            foreach(var (p,q) in peer.ownStripes)
            {
                var a=WalkProjection(other,p,out double da);
                var b=WalkProjection(other,q,out double db);
                if(Math.Min(da,db)<=WalkApron)combinedStripes.Add((a.Apply(p),b.Apply(q)));
            }
        }

        // A frontage can have several entrances. Transform a given endpoint
        // by its closest surveyed connection on every occurrence, including
        // its zebra link. That keeps A*'s millimetre node keys identical.
        CityStreetJoin.Transform WalkProjection(int other,CityPoint point,out double distance)
        {
            CityStreetJoin.Transform basis=default;
            distance=double.PositiveInfinity;
            foreach(var link in surveyed)
            {
                if(link.Other(site.Key)!=other)continue;
                var path=link.Path(other);
                var anchor=path[link.A==other ? 0 : path.Length-1];
                double d=CityPoint.Distance(anchor,point);
                if(d>=distance)continue;
                distance=d;
                basis=link.Into(site.Key);
            }
            return basis;
        }
    }
}
