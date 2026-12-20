using System;
using System.Collections.Generic;
using UnityEngine;
using Fitting=Orbis.Flat.CityStreetFurniture.Kind;
using Spot=Orbis.Flat.CityStreetFurniture.Spot;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // The lamp survey has already paid for a walk over this neighbourhood.
        // Index the exact crossings, signal poles and gardens in bounded slices,
        // then use its stations to lay out the amenities on the same street.
        readonly CityStreetFurniture verge=new();
        readonly CityStreetFurniture changingFronts=new();
        List<(Vector3 at,Quaternion turn,Fitting item)> visibleVerge=new(),incomingVerge=new();
        int vergeCursor,vergeSigns=-1,vergeStops=-1,vergeGates;
        CityStreetAccess vergeAccess;
        List<(CityPoint a,CityPoint b)> vergeStripes;
        Mesh[] vergeModels;
        internal int StreetBenches { get; private set; }
        internal int StreetBins { get; private set; }
        internal int ModernLampFittings { get; private set; }
        internal Vector3 FirstStreetBench { get; private set; }
        internal Vector3 FirstStreetBin { get; private set; }

        void ReleaseVerge()
        {
            if(vergeModels!=null)
                foreach(var mesh in vergeModels)if(mesh)ReleaseModel(mesh);
            vergeModels=null;
            verge.Clear();changingFronts.Clear();
            visibleVerge.Clear();incomingVerge.Clear();
            vergeAccess=null;vergeStripes=null;
            vergeStops=vergeSigns=-1;
            StreetBenches=StreetBins=ModernLampFittings=0;
            FirstStreetBench=FirstStreetBin=default;
        }

        void BeginVergeSurvey(CityStreetAccess access)
        {
            if(vergeAccess!=access || vergeStripes!=ownStripes || lightingRail!=lightRail || vergeGates!=closedSides)
            {
                visibleVerge.Clear();
                visibleLights.Clear();
            }
            vergeAccess=access;vergeStripes=ownStripes;vergeGates=closedSides;
            incomingVerge.Clear();
            verge.Clear();vergeCursor=0;
        }

        bool ReserveFrontage()
        {
            double reach=lightingReach+5;
            void Nearby(CityPoint p,double radius)
            {
                if(Math.Abs(p.X-lightingCentre.x)<=reach && Math.Abs(p.Y-lightingCentre.z)<=reach)
                    verge.Reserve(p,radius);
            }
            int stripes=ownStripes?.Count??0;
            int gardenEnd=stripes+(yards?.Count??0);
            int end=gardenEnd+(StreetSignals?.Arms.Count??0);
            int limit=Math.Min(end,vergeCursor+512);
            for(;vergeCursor<limit;vergeCursor++)
            {
                if(vergeCursor<stripes)
                {
                    var (a,b)=ownStripes[vergeCursor];
                    Nearby(a,1.66);Nearby(b,1.66);
                }
                else if(vergeCursor<gardenEnd)
                {
                    var yard=yards[vergeCursor-stripes];
                    Nearby(yard.Centre,yard.Radius*1.415);
                }
                else
                {
                    var arm=StreetSignals.Arms[vergeCursor-gardenEnd];
                    Nearby(new CityPoint(arm.Pole.x,arm.Pole.y),.67);
                    if(arm.HasCrossing)Nearby(new CityPoint(arm.OppositePole.x,arm.OppositePole.y),.67);
                }
            }
            return vergeCursor>=end;
        }

        // Transit and direction plates are published separately. A new bus
        // line takes precedence even while the next street survey is pending.
        void RefreshFrontage()
        {
            if(vergeSigns==SignRevision && vergeStops==platformRevision)return;
            vergeSigns=SignRevision;vergeStops=platformRevision;
            changingFronts.Clear();
            foreach(var sign in roadSigns)
                changingFronts.Reserve(sign.Point,CityStreetSignArt.Width(sign.Kind,sign.Text)*.5+.16);
            foreach(var stop in platforms)
            {
                if(stop.Mast)changingFronts.Reserve(new CityPoint(stop.Flag.x,stop.Flag.z),.61);
                if(stop.Shelter)changingFronts.Reserve(new CityPoint(stop.Back.x,stop.Back.z),1.98);
                var p=stop.Stop.Kerb;
                changingFronts.Reserve(new CityPoint(p.x,p.y),3.08);
            }
            if(roadSigns.Count==0 && platforms.Count==0)return;
            Trim(visibleVerge);Trim(incomingVerge);
            Cull(visibleLights);Cull(incomingLights);
            void Trim(List<(Vector3 at,Quaternion turn,Fitting item)> list)
            {
                for(int i=list.Count-1;i>=0;i--)
                {
                    var spot=list[i];
                    if(!changingFronts.ClearAt(new CityPoint(spot.at.x,spot.at.z),spot.item))list.RemoveAt(i);
                }
            }
            void Cull(List<WatchPost> posts)
            {
                for(int i=posts.Count-1;i>=0;i--)
                {
                    var at=posts[i].Pole;
                    if(!changingFronts.ClearAt(new CityPoint(at.x,at.z),Fitting.Lamp))posts.RemoveAt(i);
                }
            }
        }

        void SurveyVerge(CityStreetAccess access,StreetEdge edge,CityPoint a,CityPoint along,
            double length,double station,int index)
        {
            var graph=plan.City.Graph;
            if(length<18 || edge.Class is StreetClass.Lane or StreetClass.Expressway ||
                graph.IsSlipArm(edge,edge.A) || graph.IsSlipArm(edge,edge.B))return;
            for(int trial=0;trial<4;trial++)
            {
                if(!verge.TrySpot(graph,edge,a,along,length,station,index,trial,out var spot))continue;
                var p=spot.Centre;
                var at=P(p,.017f);
                if((at-lightingCentre).sqrMagnitude>lightingReach*lightingReach ||
                    !changingFronts.ClearAt(p,spot.Item))continue;
                var l=spot.A;var r=spot.B;
                if(access.Parcels.Blocked(l,r,.51) || access.Curtains?.Blocked(l,r,.51)==true ||
                    access.Crops?.Blocked(l,r,.51)==true ||
                    plan.Layout.HeritageObstructs(p,CityStreetFurniture.Radius(spot.Item)) ||
                    furnitureClearance?.Blocked(l,r,.47)==true ||
                    lightRail?.Occupied(l,r,.55)==true || graph.Blocked(p.X,p.Y) ||
                    !CityStreetFurniture.OffRoad(graph,edge,spot) ||
                    NearGateHouse(p,spot.HalfLength+.52) || SealedByWall(l,r) || IntersectsApproach(l,r) ||
                    !Town.IsUrbanDrySegment(new Vector2((float)l.X,(float)l.Y),new Vector2((float)r.X,(float)r.Y)))continue;
                verge.Reserve(p,CityStreetFurniture.Radius(spot.Item),spot.Item);
                incomingVerge.Add((at,Quaternion.LookRotation(P(spot.Front),Vector3.up),spot.Item));
                break;
            }
        }

        bool IntersectsApproach(CityPoint a,CityPoint b)
        {
            foreach(var join in surveyed)
            {
                var line=join.Path(site.Key);
                double half=join.A==site.Key?join.HalfA:join.HalfB;
                for(int i=1;i<line.Length;i++)
                    if(CityStreetFurniture.Overlaps(a,b,line[i-1],line[i],half+.49))return true;
                var peer=join.A==site.Key?join.Right:join.Left;
                var into=join.Into(join.Other(site.Key));
                if(peer.Parcels.Blocked(into.Apply(a),into.Apply(b),.51*into.Scale))return true;
            }
            return false;
        }

        void DrawVerge()
        {
            if(frame.PixelsPerMetre<2.65f || visibleVerge.Count==0)return;
            bool modern=plan.Era>=5,detail=frame.PixelsPerMetre>=9;
            vergeModels??=new Mesh[8];
            foreach(var spot in visibleVerge)
            {
                if(!frame.Visible(spot.at,1.38f))continue;
                bool seat=spot.item==Fitting.Bench;
                int key=(seat?4:0)+(modern?2:0)+(detail?1:0);
                if(!vergeModels[key])
                {
                    BuiltModel();
                    vergeModels[key]=CityStreetFurnitureArt.Build(seat,modern,detail);
                }
                Enqueue(vergeModels[key],Matrix4x4.TRS(spot.at,spot.turn,Vector3.one));
                if(seat)
                {
                    if(StreetBenches++==0)FirstStreetBench=spot.at;
                }
                else if(StreetBins++==0)FirstStreetBin=spot.at;
            }
        }
    }
}
