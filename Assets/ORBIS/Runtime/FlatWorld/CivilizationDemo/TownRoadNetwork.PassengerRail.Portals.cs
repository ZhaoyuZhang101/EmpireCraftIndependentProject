using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class TownMapRoad
    {
        internal readonly List<(float position,float facing)> PassengerPortals=new();
        internal float PassengerCoachLimit {get;private set;}=float.MaxValue;
        static readonly int PassengerTunnelId=Shader.PropertyToID("_PassengerTunnel");

        // Pin both portals to the ends of the same repeating pattern. At
        // the next scale each existing mark stays put and gains a neighbour
        // halfway to the next one. Panning never changes this cadence.
        void RefreshTunnelInk(float pixelsPerTile)
        {
            float pixels=(float)(length/tileAngle)*pixelsPerTile;
            int repeats=Mathf.NextPowerOfTwo(Math.Max(1,Mathf.CeilToInt(pixels/18f)));
            material.SetFloat(PassengerTunnelId,repeats);
        }

        // A tunnel has map ink but owns no surface or tree clearance. Its
        // centreline is taken from the same arc-length rows as the moving train.
        void PrintRailTunnels(List<TownMapRoad> current)
        {
            foreach(var previous in current)previous.Dispose();
            current.Clear();
            if(!PassengerLandConnected || PassengerUnderpasses==0)return;
            for(int i=1;i<rows.Length;i++)
            {
                if(dryJoin[i])continue;
                int first=i-1;
                while(i+1<rows.Length && !dryJoin[i+1])i++;
                if(rows[i].Distance-rows[first].Distance<RailUnit*.05)continue;
                var path=new PlanetLocation[i-first+1];
                for(int j=0;j<path.Length;j++)path[j]=rows[first+j].Center;
                var ink=new TownMapRoad(root.transform,world,path,(float)tileAngle,null,null,
                    .034f*RegionalPassengerService.RailScale(world),alignment:Alignment.TunnelGuide);
                if(!ink.HasPath){ink.Dispose();continue;}
                ink.SetSurfaceStyle(SurfaceStyle.Railway);
                ink.SetRenderQueueOffset(1);
                ink.PrintAs(StreetClass.Rail);
                ink.material.SetFloat(MapHalfPixelId,2.4f);
                current.Add(ink);
            }
        }

        void PassengerTunnelSurvey()
        {
            PassengerPortals.Clear();
            PassengerCoachLimit=float.MaxValue;
            if(PassengerUnderpasses==0)return;
            // Do not expose a tiny stretch between two neighbouring houses.
            // A combined cut-and-cover box has a portal only at either end.
            // A physical approach needs room to rise to the surface and
            // descend again between cuts. Two nine-metre transitions at
            // the survey's maximum 10.5% grade plus a short open section
            // take about two of the station's straight leads.
            double daylight=Math.Max(.97*RailUnit,2*CityRailTerminal.StraightLead*approachMetre);
            CloseShortGaps();
            // A single shed can otherwise produce a tunnel shorter than
            // the two grade transitions. Move the portals out along this
            // same dry track. Keep the full straight at each platform,
            // and never extend a cutting onto a bridge or a missing link.
            if(approachMetre>0 && PassengerLandConnected && crossings.Count==0 && length>=2*daylight)
            {
                double lead=CityRailTerminal.StraightLead*approachMetre;
                int before=PassengerUnderpasses;
                for(int i=1;i<rows.Length;i++)
                {
                    if(dryJoin[i])continue;
                    int a=i-1;
                    while(i+1<rows.Length && !dryJoin[i+1])i++;
                    if(a==0 || i+1==rows.Length)continue;
                    double start=rows[a].Distance,end=rows[i].Distance;
                    while(rows[i].Distance-rows[a].Distance<daylight)
                    {
                        bool left=a>1 && dryJoin[a] && rows[a-1].Distance>=lead;
                        bool right=i+1<rows.Length && dryJoin[i+1] && length-rows[i+1].Distance>=lead;
                        if(!left && !right)break;
                        if(!right || left && start-rows[a].Distance<=rows[i].Distance-end)
                            dryJoin[a--]=false;
                        else dryJoin[++i]=false;
                        PassengerUnderpasses++;
                    }
                }
                if(before!=PassengerUnderpasses)CloseShortGaps();
            }

            void CloseShortGaps()
            {
                int start=-1;
                for(int i=1;i<rows.Length;i++)
                {
                    if(!railOpenGround[i]){start=-1;continue;}
                    if(dryJoin[i])continue;
                    if(start>0 && i>start+1 && rows[i-1].Distance-rows[start].Distance<daylight)
                        for(int j=start+1;j<i;j++){dryJoin[j]=false;PassengerUnderpasses++;}
                    start=i;
                }
            }
            // A regional symbol can otherwise be longer than the whole
            // open platform lead, so even its locomotive never emerges.
            // Fit two vehicles between an open station and its first cut.
            // Keep underground stations hidden and the timetable unaltered.
            if(approachMetre>0)
            {
                double clear=length;
                int first=Array.IndexOf(dryJoin,false,1);
                int last=Array.LastIndexOf(dryJoin,false);
                if(first>1)clear=Math.Min(clear,rows[first-1].Distance);
                if(last>0 && last<rows.Length-1)clear=Math.Min(clear,length-rows[last].Distance);
                PassengerCoachLimit=(float)Math.Max(.018*tileAngle,clear*.42/2.72);
            }
            const double apron=.096;
            for(int i=1;i<rows.Length;i++)
            {
                if(!railOpenGround[i] || dryJoin[i])continue;
                bool enters=i>1 && dryJoin[i-1];
                bool exits=i+1<rows.Length && dryJoin[i+1];
                if(enters)Add(rows[i-1].Distance-apron*RailUnit,1);
                if(exits)Add(rows[i].Distance+apron*RailUnit,-1);
            }
            void Add(double d,float face)
            {
                // No gate on an abutment, over open water, or at a platform.
                if(d<RailUnit*.38 || length-d<RailUnit*.38)return;
                foreach(var span in crossings)
                    if(d>tileAngle*span.from-RailUnit*.12 && d<tileAngle*span.to+RailUnit*.12)return;
                float position=(float)(d/length);
                if(PassengerAboveGround(position,(float)(RailUnit*.091/length)))
                    PassengerPortals.Add((position,face));
            }
        }
    }

    internal sealed partial class TownRoadNetwork
    {
        const int PortalBudget=28;
        readonly List<GameObject> railMouths=new();
        readonly (PlanetLocation point,PlanetVector axis)[] railPortalLocations=
            new (PlanetLocation,PlanetVector)[PortalBudget];
        internal int RailPortals {get;private set;}

        // A symmetric chord keeps the leading truck and trailing truck
        // pointing along the same bend, irrespective of the length of a line.
        static bool PosePassenger(Transform model,FlatScrollNavigator nav,TownMapRoad track,
            float progress,float face,float scale,float lateral)
        {
            var at=track.At(progress);
            if(!TownDemoView.Place(model,nav,at,scale))return false;
            float span=(float)Math.Min(.1,1.19*scale/track.TotalLength);
            var front=PlanetCoordinateSystem.SurfaceNormal(track.At(Mathf.Clamp01(progress+span)));
            var back=PlanetCoordinateSystem.SurfaceNormal(track.At(Mathf.Clamp01(progress-span)));
            var frame=PlanetCoordinateSystem.LocalFrame(at,default,1);
            var d=frame.DirectionToLocal((front-back)*face);
            model.rotation*=Quaternion.Euler(0,(float)Math.Atan2(d.X,d.Y)*Mathf.Rad2Deg,0);
            if(lateral>0)model.position+=model.right*lateral;
            return true;
        }

        void DrawPassengerPortals(TownMapRoad track,FlatScrollNavigator nav,PlanetLocation centre,float radius)
        {
            if(nav.PixelsPerTile<34)return;
            foreach(var mouth in track.PassengerPortals)
            {
                if(RailPortals>=PortalBudget)break;
                var at=track.At(mouth.position);
                if(Separation(centre,at)>radius+angle*.25f)continue;
                // Two timetable entries can share a single physical portal.
                // Coincident endpoints alone do not establish the facing.
                float span=(float)Math.Min(.075,.11*angle*PassengerScale/track.TotalLength);
                var axis=(PlanetCoordinateSystem.SurfaceNormal(track.At(Mathf.Clamp01(mouth.position+span)))-
                    PlanetCoordinateSystem.SurfaceNormal(track.At(Mathf.Clamp01(mouth.position-span))))*mouth.facing;
                bool occupied=false;
                for(int i=0;i<RailPortals;i++)
                {
                    var other=railPortalLocations[i];
                    if(Separation(other.point,at)>angle*.19*PassengerScale)continue;
                    double dot=PlanetVector.Dot(other.axis,axis);
                    if(dot>0 && dot*dot>PlanetVector.Dot(axis,axis)*PlanetVector.Dot(other.axis,other.axis)*.91)
                    {occupied=true;break;}
                }
                if(occupied)continue;
                if(RailPortals==railMouths.Count)railMouths.Add(TownArchitecture.PassengerPortal(root));
                if(PosePassenger(railMouths[RailPortals].transform,nav,track,mouth.position,
                    mouth.facing,angle*.046f*PassengerScale,0))railPortalLocations[RailPortals++]=(at,axis);
            }
        }

        void ReleaseRailMouths(bool clear)
        {
            for(int i=clear?0:RailPortals;i<railMouths.Count;i++)
            {
                var go=railMouths[i];
                if(!go)continue;
                if(clear)UnityEngine.Object.Destroy(go);
                else if(go.activeSelf)go.SetActive(false);
            }
            if(clear)railMouths.Clear();
        }
    }

    public static partial class TownArchitecture
    {
        static Mesh passengerPortal;
        internal static GameObject PassengerPortal(Transform parent)
        {
            if(!passengerPortal)
            {
                var a=new Form(false);
                // The surveyed line approaches along +Z. A dark interior
                // and a masonry lintel make each covered segment legible.
                a.Box(0,.025f,.532f,2.78f,2.41f,1.53f,0x272f39);
                for(int side=-1;side<=1;side+=2)
                {
                    a.Box(side*1.314f,0,.09f,.285f,2.45f,2.402f,0x8d928a);
                    a.Box(side*1.32f,.03f,-1.15f,.349f,2.43f,.28f,0xccc6b4);
                    a.Box(side*1.32f,.01f,-1.154f,.353f,.53f,.318f,0x555c61);
                    a.Box(side*1.19f,1.85f,-1.169f,.093f,.21f,.25f,0xf3d285);
                }
                // A recessed slate cap between limestone coping stones reads
                // as an open U towards the oncoming train from the atlas.
                // Keep the same footprint and mesh at street scale.
                a.Box(0,2.36f,0,3.02f,.286f,2.83f,0x414e55);
                a.Box(0,2.64f,0,2.97f,.12f,2.81f,0x293d4a);
                a.Box(0,2.75f,1.138f,3.06f,.14f,.59f,0xe7decb);
                for(int side=-1;side<=1;side+=2)
                    a.Box(side*1.27f,2.75f,-.29f,.53f,.14f,2.27f,0xe7decb);
                a.Box(0,2.756f,-1.23f,1.98f,.052f,.29f,0x1e2d3c);
                passengerPortal=a.Finish("Railway · masonry portal");
            }
            return Instance(parent,"铁路隧道口",passengerPortal);
        }
    }
}
