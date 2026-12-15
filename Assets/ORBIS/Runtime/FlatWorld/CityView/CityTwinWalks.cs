using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        CityTwinJoin TwinThreshold(int key)
        {
            if(rings!=null)
                foreach(var ring in rings)
                    foreach(var link in ring.Wall.Twins)
                        if(link.OtherKey==key)return link;
            return null;
        }

        // There is no intercity road object between two sides of the same
        // door. Extend the active A* window onto the opposite town's actual
        // trunk, stopping at the first junction, curfew or active blockade.
        void JoinTwinWalks(ref int count,ref bool changed)
        {
            if(plan.City.Site.Twins.Length==0 || plan.Era>1 || rings==null)return;
            foreach(var ring in rings)
            foreach(var link in ring.Wall.Twins)
            foreach(var peer in adjoining)
            {
                if(!peer.drawing || peer.site.Key!=link.OtherKey || peer.rings==null ||
                   site.City?.Realm==null || peer.site.City?.Realm!=site.City.Realm ||
                   Town?.UnderSiegeBlockade==true || Roads?.SettlementOf?.Invoke(peer.site)?.UnderSiegeBlockade==true)continue;
                var far=peer.TwinThreshold(site.Key);
                if(far==null || SealedByWall(link.Approach,link.Centre+link.Across*2) ||
                   peer.SealedByWall(far.Approach,far.Centre+far.Across*2))continue;
                var walls=(peer.taken,peer.wallOpenings[0],peer.wallOpenings[1],peer.wallOpenings[2]);
                var state=((CityStreetJoin)null,peer,walls,peer.closedSides,true);
                int n=count++;
                if(n<trunkSources.Count && trunkSources[n].Equals(state))continue;
                var path=TwinWalk(link,peer,far);
                if(n==trunkSources.Count){trunkSources.Add(state);trunkWalks.Add(path);}
                else{trunkSources[n]=state;trunkWalks[n]=path;}
                changed=true;
            }
        }

        CityStreetPaths.TrunkWalk TwinWalk(CityTwinJoin link,LivingCitySurface peer,CityTwinJoin far)
        {
            var g=peer.plan.City.Graph;
            int prev=-1,node=g.FindNode(far.Centre,.06);
            var points=new List<CityPoint>{link.Centre};
            double left=54;
            while(node>=0 && left>.5 && (prev<0 || g.Degree(node)==2))
            {
                int next=-1;
                foreach(var id in g.Nodes[node].Edges)
                {
                    var e=g.Edges[id];
                    if(!e.Alive || e.Bridge || e.Class!=StreetClass.Trunk)continue;
                    int candidate=e.A==node ? e.B : e.A;
                    if(candidate!=prev){next=candidate;break;}
                }
                if(next<0)break;
                var a=g.P(node);var b=g.P(next);
                double length=Math.Min(left,(b-a).Length);
                b=a+(b-a).Normalized*length;
                if(peer.SealedByWall(a,b))break;
                int steps=(int)Math.Ceiling(length/12);
                for(int i=1;i<=steps;i++)
                {
                    var p=CityPoint.Lerp(a,b,(double)i/steps);
                    var q=site.LocalMetres(peer.site.Offset(new Vector2((float)p.X,(float)p.Y)));
                    points.Add(new CityPoint(q.x,q.y));
                }
                prev=node;node=next;left-=length;
            }
            return new CityStreetPaths.TrunkWalk(link.Centre,points.ToArray(),(float)g.RoadHalfWidth(StreetClass.Trunk));
        }
    }
}
