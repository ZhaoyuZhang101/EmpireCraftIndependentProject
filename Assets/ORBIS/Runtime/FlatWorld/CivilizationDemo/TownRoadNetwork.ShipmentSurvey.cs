using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;

namespace Orbis.Flat
{
    internal sealed partial class TownRoadNetwork
    {
        // The permanent road book has no meshes, and rural lanes only have
        // their stamped road tiles. Keep exactly one surveyed path while the
        // player follows a shipment outside the projected road window.
        sealed class ShipmentSurvey
        {
            readonly List<TownMapRoad.Leg> spans=new();
            readonly List<int> ruralTiles=new();
            readonly List<int> prior=new();
            int width,height;
            (int,int) pair;
            RoadNetwork.RoadPlan plan;
            int terrain,roads,ownership,villages;
            internal double Length=>spans.Count>0 ? spans[spans.Count-1].End : 0;
            internal object Stamp { get;private set; }

            internal bool Survey(TownRoadNetwork network,(int,int) key)
            {
                var map=network.map;
                var world=network.boundWorld;
                if(world==null || world!=EmpireWorld.Current || world.Map!=map || key.Item2<0)return false;
                if(key.Item1>=0)
                {
                    var published=RoadNetwork.PlanOf(key);
                    if(published==null || published.tiles.Count<2 || RoadBuildingSystem.Get(key)?.grade is not >0)return false;
                    if(plan==published && pair==key)return Length>0;
                    plan=published;
                    pair=key;
                    Build(map,plan.tiles);
                }
                else
                {
                    if(key.Item1==int.MinValue)return false;
                    if(pair==key && terrain==map.EffectiveTerrainRevision && roads==map.TileRevision &&
                        ownership==world.TerritoryRevision && villages==RuralSettlementSystem.Revision)return Length>0;
                    var rural=RuralSettlementSystem.ById(-key.Item1);
                    var city=world.CityByKey(key.Item2);
                    if(rural==null || rural.fort || rural.ruined_at>=0 || city==null ||
                        RuralSettlementSystem.CityOf(rural)!=city)return false;
                    plan=null;
                    pair=key;
                    terrain=map.EffectiveTerrainRevision;
                    roads=map.TileRevision;
                    ownership=world.TerritoryRevision;
                    villages=RuralSettlementSystem.Revision;
                    network.freight.TraceLane(world,rural,city,ruralTiles);
                    Build(map,ruralTiles);
                }
                return Length>0;
            }

            // Distance is cumulative spherical arc, not tile count. Short
            // high-latitude spans take correspondingly less time. A seam
            // crossing always takes the short arc, in either travel direction.
            internal void Build(WorldData map,IReadOnlyList<int> cells)
            {
                if(cells!=null && cells.Count==prior.Count && width==map.Width && height==map.Height)
                {
                    int i=0;
                    while(i<prior.Count && prior[i]==cells[i])i++;
                    if(i==prior.Count)return;
                }
                spans.Clear();
                prior.Clear();
                width=map.Width;
                height=map.Height;
                Stamp=new object();
                if(cells==null || cells.Count<2)return;
                PlanetLocation before=default;
                for(int i=0;i<cells.Count;i++)
                {
                    int tile=cells[i];
                    if((uint)tile>=map.Count){spans.Clear();prior.Clear();return;}
                    prior.Add(tile);
                    var next=PlanetCoordinateSystem.FromMapUV((tile%map.Width+.5)/map.Width,(tile/map.Width+.5)/map.Height);
                    if(i>0)
                    {
                        var span=new TownMapRoad.Leg(before,next,Length);
                        if(span.Angle>1e-12)spans.Add(span);
                    }
                    before=next;
                }
            }

            internal PlanetLocation At(double fraction)
            {
                if(Length<=0)return default;
                double distance=Math.Min(1,Math.Max(0,fraction))*Length;
                int lo=0,hi=spans.Count-1;
                while(lo<hi)
                {
                    int mid=(lo+hi)/2;
                    if(spans[mid].End<distance)lo=mid+1;
                    else hi=mid;
                }
                var span=spans[lo];
                return span.At((distance-span.Start)/span.Angle);
            }
        }

        ShipmentSurvey followerSurvey;

        bool LocateDistantShipment(OverlandDispatch trip,out PlanetLocation location,out object survey)
        {
            location=default;
            survey=null;
            var key=Pair(trip.FromSiteKey,trip.ToSiteKey);
            followerSurvey??=new ShipmentSurvey();
            if(!followerSurvey.Survey(this,key))return false;
            location=followerSurvey.At(trip.FromSiteKey==key.Item1 ? trip.RoadProgress : 1d-trip.RoadProgress);
            survey=followerSurvey.Stamp;
            return true;
        }
    }

    // Ease only the camera between the remote survey and the detailed A*
    // carrier. The cart, goods, timetable and wheel travel remain authoritative.
    internal struct FreightFocus
    {
        long id;
        object source;
        PlanetLocation anchor,shown;
        double t;
        internal PlanetLocation Follow(long nextId,object nextSource,PlanetLocation target,double dt)
        {
            if(nextId!=id)
            {
                id=nextId;
                source=nextSource;
                t=1;
            }
            else if(!ReferenceEquals(source,nextSource))
            {
                source=nextSource;
                anchor=shown;
                t=0;
            }
            if(t>=1)return shown=target;
            t=Math.Min(1,t+Math.Max(0,Math.Min(.05,dt))/.36);
            return shown=new TownMapRoad.Leg(anchor,target,0).At(t*t*(3-2*t));
        }
    }
}
