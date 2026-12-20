#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class TownMapRoad
    {
        // Follow the coach mask, independent of the final visibility of a
        // guide. Two services may share the same turnout, ink, or portal.
        internal string SurveyTunnelEntries(List<TownMapRoad> guides,
            List<(TownSite town,CityStreetAccess frontage)> towns,
            Func<PlanetLocation,PlanetVector,bool> shown,out int faults)
        {
            int open=0,hidden=0,through=0,covered=0,cuts=0,mouths=0,missing=0,exposed=0,wrong=0;
            double maxGap=0,maxApron=0,shortest=double.PositiveInfinity;
            int shortCuts=0;
            double metre=towns[0].town.Scale;
            bool Above(int i)=>(railRows[i]&Carriage)!=0;
            for(int i=1;i<rows.Length;i++)
            {
                if(!Above(i))
                {
                    hidden++;
                    if(stripMask[i]!=0)exposed++;
                    continue;
                }
                open++;
                foreach(var (town,frontage) in towns)
                {
                    var a=town.LocalMetres(rows[i-1].Center);
                    var b=town.LocalMetres(rows[i].Center);
                    double half=Math.Max(CityStreetGraph.RailHalfWidth,
                        Math.Max(rows[i].HalfTiles,rows[i-1].HalfTiles)*tileAngle/town.Scale);
                    if(frontage.Parcels.Blocked(new CityPoint(a.x,a.y),new CityPoint(b.x,b.y),half))
                        through++;
                }
            }
            for(int i=1;i<rows.Length;i++)
            {
                if(Above(i))continue;
                int first=i-1;
                while(i+1<rows.Length && !Above(i+1))i++;
                double start=rows[first].Distance,end=rows[i].Distance;
                if(end-start<RailUnit*.05)continue;
                if(first>0 && i+1<rows.Length && approachMetre>0 && crossings.Count==0)
                {
                    double span=(end-start)/metre;
                    shortest=Math.Min(shortest,span);
                    double transition=CityRailTerminal.StraightLead;
                    if(length/metre>=4*transition && span+.01<2*transition)shortCuts++;
                }
                if(cuts>=guides.Count){wrong++;continue;}
                var guide=guides[cuts++];
                double Gap(PlanetLocation a,PlanetLocation b)=>TownRoadNetwork.Separation(a,b)/metre;
                maxGap=Math.Max(maxGap,Math.Max(Gap(rows[first].Center,guide.At(0)),Gap(rows[i].Center,guide.At(1))));
                // The map guide must follow the same underground curve,
                // including intermediate control points on bowed sections.
                for(int j=first+1;j<=i;j++)
                {
                    maxGap=Math.Max(maxGap,Gap(rows[j].Center,
                        guide.At((float)((rows[j].Distance-start)/(end-start)))));
                    if(PassengerAboveGround((float)((rows[j-1].Distance+rows[j].Distance)*.5/length),0))
                        exposed++;
                    covered++;
                }
                if(first>0)Inspect(start,1);
                if(i<rows.Length-1)Inspect(end,-1);
                void Inspect(double threshold,int face)
                {
                    double expected=threshold-face*.096*RailUnit;
                    if(expected<RailUnit*.38 || length-expected<RailUnit*.38 ||
                        crossings.Any(c=>expected>tileAngle*c.from-RailUnit*.12 && expected<tileAngle*c.to+RailUnit*.12))return;
                    var matches=PassengerPortals.Where(p=>p.facing==face &&
                        Math.Abs(p.position*length-expected)<metre*.02).ToArray();
                    if(matches.Length!=1){missing++;return;}
                    var portal=matches[0];
                    mouths++;
                    var at=At(portal.position);
                    maxApron=Math.Max(maxApron,Math.Abs(portal.position*length-expected)/metre);
                    var along=PlanetCoordinateSystem.SurfaceNormal(At((float)(threshold/length)))-
                        PlanetCoordinateSystem.SurfaceNormal(at);
                    if(!shown(at,along))missing++;
                    if(!PassengerAboveGround(portal.position,(float)(.08*RailUnit/length)) ||
                        PassengerAboveGround(portal.position,(float)(.11*RailUnit/length)))
                        exposed++;
                }
            }
            faults=through+exposed+missing+wrong+shortCuts+(maxGap>.02?1:0)+
                (cuts!=guides.Count || mouths!=PassengerPortals.Count || open==0 || covered==0?1:0);
            return $"open={open} covered={covered}/{hidden} surface-clips={through} cuts={cuts}/{guides.Count} "+
                $"guide-gap={maxGap:F5}m portals={mouths}/{PassengerPortals.Count} apron-error={maxApron:F5}m "+
                $"missing={missing} exposed={exposed} min-cut={(double.IsInfinity(shortest)?"n/a":shortest.ToString("F2")+"m")} "+
                $"short={shortCuts} faults={faults}";
        }
    }

    internal sealed partial class TownRoadNetwork
    {
        internal string InspectPassengerEntries(int[] keys,out int faults)
        {
            var towns=keys.Select(k=>(railSites[k],StreetMaps.Access(k))).ToList();
            var lines=new List<string>();
            int bad=0;
            foreach(var pair in railDrawing)
            {
                if(!keys.Contains(pair.Key.Item1) || !keys.Contains(pair.Key.Item2))continue;
                var path=pair.Value;
                if(path.Frame!=railFrame || path.Track==null){bad++;continue;}
                string trace=path.Track.SurveyTunnelEntries(path.Tunnels,towns,Shown,out int issues);
                lines.Add($"{pair.Key} {trace}");
                bad+=issues;
            }
            faults=bad+(lines.Count==3?0:1);
            return string.Join("\n",lines);
            bool Shown(PlanetLocation at,PlanetVector facing)
            {
                // A second express may already have drawn this physical gate.
                for(int i=0;i<RailPortals;i++)
                {
                    var (point,axis)=railPortalLocations[i];
                    double dot=PlanetVector.Dot(axis,facing);
                    if(Separation(point,at)<=angle*.19*PassengerScale && dot>0 &&
                       dot*dot>PlanetVector.Dot(axis,axis)*PlanetVector.Dot(facing,facing)*.91 &&
                       railMouths[i].activeInHierarchy)return true;
                }
                return false;
            }
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static void CheckTunnelEntries(TownRoadNetwork roads,int[] keys)
        {
            Report("THROATS "+roads.InspectPassengerEntries(keys,out int faults));
            Check(faults==0,"tunnel guide, portal or vehicle mask detached at a rail entrance");
        }
    }
}
#endif
