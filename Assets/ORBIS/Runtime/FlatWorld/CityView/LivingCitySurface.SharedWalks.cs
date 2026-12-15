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
        readonly List<(CityStreetJoin join,LivingCitySurface peer,(int,ulong,ulong,ulong) walls,int closed,bool open)> trunkSources=new(2);
        readonly List<CityStreetPaths.TrunkWalk> trunkWalks=new(2);
        List<(CityPoint a,CityPoint b,float room)> ownWalks, combinedWalks;
        List<(CityPoint a,CityPoint b)> ownStripes, combinedStripes;

        bool localWalksChanged, refreshFootways;
        int waitForPeer;
        // Keep one spare buffer for comparison on a neighbouring upload.
        // A refreshed mesh can cut a far corner without moving a single
        // pavement, kerb width or zebra in this A* window.
        List<(CityPoint a,CityPoint b,float room)> spareWalks;
        List<(CityPoint a,CityPoint b)> spareStripes;

        static bool SameSegments<T>(List<T> a,List<T> b) where T:struct,IEquatable<T>
        {
            if(ReferenceEquals(a,b))return true;
            if(a==null || b==null || a.Count!=b.Count)return false;
            for(int i=0;i<a.Count;i++)
                if(!a[i].Equals(b[i]))return false;
            return true;
        }

        void ResetWalkSheets()
        {
            localWalksChanged=refreshFootways=false;
            waitForPeer=0;
            spareWalks?.Clear();
            spareStripes?.Clear();
            walkSheets.Clear();
            trunkSources.Clear();
            trunkWalks.Clear();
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

        // If the neighbour is already paving a newly joined mouth, keep the
        // previous walk graph until both sheets can be surveyed together.
        // Never hold a removed, blocked or out-of-window pavement.
        bool AwaitingNeighbour()
        {
            if(routes==null || !routes.HasCentre(frame.Centre))return false;
            foreach(var (peer,source) in walkSheets)
                if(!CanShareWalk(peer) || source!=peer.ownWalks)return false;
            foreach(var peer in adjoining)
            {
                if(peer.inFlight==null || peer.plan.Era<4 || site.City?.Realm==null ||
                    site.City.Realm!=peer.site.City?.Realm)continue;
                foreach(var link in surveyed)
                    if(link.Other(site.Key)==peer.site.Key && Array.IndexOf(peer.surveyed,link)<0 &&
                        Array.IndexOf(peer.inFlight,link)>=0)return true;
            }
            return false;
        }

        void JoinFootways()
        {
            if(plan.Era<4){JoinTrunks();return;}
            if(ownWalks==null || frame.PixelsPerMetre<2.8f)return;
            if(waitForPeer>0 && AwaitingNeighbour()){waitForPeer--;return;}
            waitForPeer=0;
            int count=0;
            bool changed=localWalksChanged;
            localWalksChanged=false;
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
            if(count!=0)
            {
                if(ReferenceEquals(footways,combinedWalks))
                {
                    (spareWalks,combinedWalks)=(combinedWalks,spareWalks);
                    (spareStripes,combinedStripes)=(combinedStripes,spareStripes);
                }
                combinedWalks??=new(ownWalks.Count+256);
                combinedStripes??=new(ownStripes.Count+32);
                combinedWalks.Clear(); combinedStripes.Clear();
                combinedWalks.AddRange(ownWalks);
                combinedStripes.AddRange(ownStripes);
                foreach(var (sheet,_) in walkSheets)AppendWalks(sheet);
            }
            var next=count==0 ? ownWalks : combinedWalks;
            var stripes=count==0 ? ownStripes : combinedStripes;
            if(routes!=null && (!SameSegments(footways,next) || !SameSegments(crossings,stripes)))refreshFootways=true;
            footways=next;
            crossings=stripes;
        }

        // A historic street has no raised pavement. Its mouth can already be
        // aligned while the funded link is unfinished. Pass through only once
        // both districts have uploaded the same survey and the road is open.
        void JoinTrunks()
        {
            bool changed=false;
            int n=0;
            foreach(var join in surveyed)
            {
                if(!join.TipA.HasValue || !join.TipB.HasValue)continue;
                LivingCitySurface peer=null;
                foreach(var other in adjoining)
                    if(other.drawing && other.site.Key==join.Other(site.Key) && other.plan.Era<4 &&
                        Array.IndexOf(other.surveyed,join)>=0){peer=other;break;}
                bool open=peer!=null && join.Passable && site.City?.Realm!=null && site.City.Realm==peer.site.City?.Realm &&
                    Town?.UnderSiegeBlockade!=true && Roads?.SettlementOf?.Invoke(peer.site)?.UnderSiegeBlockade!=true;
                var walls=peer==null?default:(peer.taken,peer.wallOpenings[0],peer.wallOpenings[1],peer.wallOpenings[2]);
                var state=(join,peer,walls,peer?.closedSides??0,open);
                if(n==trunkSources.Count)
                {
                    trunkSources.Add(state);
                    trunkWalks.Add(TrunkWalk(join,peer,open));
                    changed=true;
                }
                else if(!trunkSources[n].Equals(state))
                {
                    trunkSources[n]=state;
                    trunkWalks[n]=TrunkWalk(join,peer,open);
                    changed=true;
                }
                n++;
            }
            JoinTwinWalks(ref n,ref changed);
            if(n<trunkSources.Count)
            {
                trunkSources.RemoveRange(n,trunkSources.Count-n);
                trunkWalks.RemoveRange(n,trunkWalks.Count-n);
                changed=true;
            }
            if(changed && routes!=null)refreshFootways=true;
        }

        CityStreetPaths.TrunkWalk TrunkWalk(CityStreetJoin join,LivingCitySurface peer,bool open)
        {
            bool first=join.A==site.Key;
            var tip=(first?join.TipA:join.TipB).Value;
            var spine=join.Path(site.Key);
            float half=(float)(first?join.HalfA:join.HalfB);
            var line=new List<CityPoint>(spine.Length+4){first?spine[0]:spine[spine.Length-1]};
            if(open)
            {
                for(int i=1;i<spine.Length;i++)line.Add(first?spine[i]:spine[spine.Length-1-i]);
                var far=(first?join.TipB:join.TipA).Value;
                var projection=join.Into(site.Key);
                var from=join.Trim(peer.site.Key,far);
                foreach(var arm in (first?join.Right:join.Left).PublicRoads)
                {
                    if(arm.Kind!=StreetClass.Trunk)continue;
                    CityPoint to;
                    // The unique trunk at a compound's ring lane can
                    // have two lane neighbours. Follow that trunk too.
                    if(arm.A.Equals(far))to=arm.B;
                    else if(arm.B.Equals(far))to=arm.A;
                    else continue;
                    double length=CityPoint.Distance(from,to);
                    if(length<.1)break;
                    if(length>45)to=from+(to-from)*(45/length);
                    int count=(int)Math.Ceiling(CityPoint.Distance(from,to)/12);
                    var prev=from;
                    for(int i=1;i<=count;i++)
                    {
                        var p=CityPoint.Lerp(from,to,(double)i/count);
                        if(peer.SealedByWall(prev,p))break;
                        line.Add(projection.Apply(p));
                        prev=p;
                    }
                    break;
                }
            }
            return new CityStreetPaths.TrunkWalk(tip,line.ToArray(),half);
        }

        void AppendWalks(LivingCitySurface peer)
        {
            var other=peer.site.Key;
            foreach(var (p,q,room) in peer.ownWalks)
            {
                var a=WalkProjection(other,p,out double da);
                var b=WalkProjection(other,q,out double db);
                if(Math.Min(da,db)>WalkApron*WalkApron)continue;
                combinedWalks.Add((a.Apply(p),b.Apply(q),room*(float)Math.Min(a.Scale,b.Scale)));
            }
            foreach(var (p,q) in peer.ownStripes)
            {
                var a=WalkProjection(other,p,out double da);
                var b=WalkProjection(other,q,out double db);
                if(Math.Min(da,db)<=WalkApron*WalkApron)combinedStripes.Add((a.Apply(p),b.Apply(q)));
            }
        }

        // A frontage can have several entrances. Transform a given endpoint
        // by its closest surveyed connection on every occurrence, including
        // its zebra link. That keeps A*'s millimetre node keys identical.
        CityStreetJoin.Transform WalkProjection(int other,CityPoint point,out double distanceSquared)
        {
            CityStreetJoin.Transform basis=default;
            distanceSquared=double.PositiveInfinity;
            foreach(var link in surveyed)
            {
                if(link.Other(site.Key)!=other)continue;
                var path=link.Path(other);
                var anchor=path[link.A==other ? 0 : path.Length-1];
                var delta=anchor-point;
                double d=CityPoint.Dot(delta,delta);
                if(d>=distanceSquared)continue;
                distanceSquared=d;
                basis=link.Into(site.Key);
            }
            return basis;
        }
    }
}
