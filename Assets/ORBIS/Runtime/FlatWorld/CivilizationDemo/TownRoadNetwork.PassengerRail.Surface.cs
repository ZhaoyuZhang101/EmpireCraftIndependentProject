using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class TownMapRoad
    {
        bool[] railOpenGround;
        internal int PassengerUnderpasses {get;private set;}
        internal int PassengerConflicts {get;private set;}
        internal bool PassengerLandConnected {get;private set;}

        // Preserve a real railway alignment while hiding the subsurface
        // portion under built parcels. This mask belongs only to the rail
        // print; it never alters a public road, building lot or its owner.
        internal void BuryUrbanRail(List<(TownSite site,CityStreetAccess access)> surroundings,int origin,int destination,
            List<TownMapRoad> tunnels)
        {
            bool changed=!sampledLand || terrainRevision!=world.EffectiveTerrainRevision ||
                tileRevision!=world.TileRevision || groundSurvey!=world.GeographicSurface || groundFacts!=world.Facts;
            RefreshGroundMask();
            if(railOpenGround==null || changed)railOpenGround=(bool[])dryJoin.Clone();
            else Array.Copy(railOpenGround,dryJoin,dryJoin.Length);
            // Never publish one fragment on each coast of a missing bridge.
            // A through rail service must have continuous authorised ground.
            PassengerLandConnected=Array.IndexOf(railOpenGround,false,1)<0;
            projectedChart=null;
            PassengerUnderpasses=PassengerConflicts=0;
            foreach(var (site,access) in surroundings)
            {
                if(site.Scale<=0 || access==null)continue;
                int before=PassengerUnderpasses;
                double radius=access.ObstacleRadius;
                if(radius<=0)continue;
                double reach=site.Scale*(radius+5)+tileAngle*.2;
                for(int i=1;i<rows.Length;i++)
                {
                    if(!dryJoin[i] || TownRoadNetwork.Separation(site.Location,rows[i].Center)>reach+
                        rows[i].Distance-rows[i-1].Distance)continue;
                    var from=site.LocalMetres(rows[i-1].Center);
                    var to=site.LocalMetres(rows[i].Center);
                    var a=new CityPoint(from.x,from.y);var b=new CityPoint(to.x,to.y);
                    bool end=site.Key==origin || site.Key==destination;
                    double width=end?.0354:.066;
                    double clearance=Math.Max(width,Math.Max(rows[i-1].HalfTiles,rows[i].HalfTiles))*tileAngle/site.Scale+.13;
                    if(access.Parcels.Blocked(a,b,clearance) || access.Curtains?.Blocked(a,b,clearance)==true ||
                        access.Crops?.Blocked(a,b,clearance+CityLayout.FieldVerge)==true)
                    {
                        dryJoin[i]=false;
                        PassengerUnderpasses++;
                    }
                }
                if(PassengerUnderpasses>before && site.Key!=origin && site.Key!=destination)
                    PassengerConflicts=unchecked(PassengerConflicts*397^(site.Key+1));
            }
            PassengerTunnelSurvey();
            PrintRailTunnels(tunnels);
            foreach(var (town,access) in surroundings)
            {
                if(access?.Station==null)continue;
                if(town.Key==origin)
                    for(int i=1;i<rows.Length && rows[i-1].Distance<tileAngle*.16;i++)dryJoin[i]=false;
                if(town.Key==destination)
                    for(int i=rows.Length-1;i>0 && length-rows[i].Distance<tileAngle*.16;i--)dryJoin[i]=false;
            }
        }

        // Cull a whole coach as its leading edge reaches a covered section.
        // Never leave a detached cart or cab visible through a roof.
        internal bool PassengerAboveGround(float progress,float halfLength)
        {
            if(rows.Length<2)return false;
            double start=length*Math.Max(0,progress-halfLength);
            double end=length*Math.Min(1,progress+halfLength);
            int left=1,right=rows.Length-1;
            while(left<right)
            {
                int k=(left+right)>>1;
                if(rows[k].Distance<start)left=k+1;
                else right=k;
            }
            for(int j=left;j<rows.Length && rows[j-1].Distance<=end;j++)
                if(!dryJoin[j])return false;
            return true;
        }
    }

    public static partial class TownArchitecture
    {
        static readonly Mesh[] historicalExpress=new Mesh[2];
        static readonly Mesh[] expressRoof=new Mesh[2];

        // The regional camera sees the roof. Side stripes alone leave a
        // featureless light line that disappears on a pale road crossing.
        static Mesh MapExpress(int kind)
        {
            if(expressRoof[kind])return expressRoof[kind];
            var a=new Form(false);
            if(kind==0)Locomotive(a);else Carriage(a);
            for(int side=-1;side<=1;side+=2)
                a.Box(side*.302f,1.02f,-.064f,.126f,.042f,2.37f,0x1a5086);
            if(kind==0)
            {
                a.Box(0,1.025f,.702f,.56f,.054f,.632f,0x24548e);
                a.Box(0,1.043f,.551f,.418f,.064f,.191f,0x7ebad5);
                a.Box(0,1.032f,1.042f,.517f,.051f,.118f,0xe48939);
                a.Box(0,1.017f,-.867f,.405f,.064f,.386f,0x7f98a8);
            }
            else
            {
                for(int i=-1;i<=1;i+=2)a.Box(0,1.041f,.79f*i,.445f,.06f,.402f,0x64839e);
                a.Box(0,1.042f,0,.494f,.026f,.891f,0xf7faf8);
            }
            return expressRoof[kind]=a.Finish(kind==0?"Railway · blue express":"Railway · express saloon");
        }

        // Four shared instanced prototypes, pooled by the nearest visible
        // trains. Industrial previews should never show an electric nose.
        internal static GameObject MapPassengerCar(Transform parent,int kind)
        {
            if(kind<2)return Instance(parent,kind==0?"城际动车":"动车客厢",MapExpress(kind));
            int style=kind-2;
            if(!historicalExpress[style])
            {
                var body=new Form(false);
                body.Box(0,.135f,0,.68f,.14f,2.59f,0x353a42);
                for(int sign=-1;sign<=1;sign+=2)
                {
                    body.Box(0,.009f,sign*.823f,.59f,.224f,.628f,0x252a33);
                    body.Box(0,.157f,sign*1.31f,.21f,.131f,.16f,0x493e39);
                }
                if(style==0)
                {
                    body.Box(0,.265f,.414f,.585f,.506f,1.642f,0x35414a);
                    body.Box(0,.648f,.414f,.442f,.176f,1.634f,0x43505b);
                    body.Box(0,.278f,-.794f,.695f,.724f,.773f,0x5b3833);
                    body.Box(0,.677f,-.794f,.703f,.223f,.53f,0x88a7b0);
                    body.Box(0,.958f,-.794f,.771f,.115f,.908f,0x29343d);
                    for(int i=0;i<3;i++)body.Box(0,.349f,-.223f+i*.428f,.61f,.484f,.053f,0xb69861);
                    body.Box(0,.795f,.939f,.219f,.417f,.216f,0x293541);
                    body.Box(0,1.142f,.939f,.315f,.106f,.316f,0x76543c);
                    body.Box(0,.53f,1.247f,.17f,.163f,.08f,0xffdd97);
                    body.Box(0,.198f,1.29f,.747f,.151f,.123f,0xaa4836);
                }
                else
                {
                    body.Box(0,.254f,0,.704f,.699f,2.493f,0x2d6558);
                    body.Box(0,.862f,0,.737f,.141f,2.564f,0xb49e76);
                    body.Box(0,.954f,0,.525f,.099f,2.504f,0xd9c6a1);
                    body.Box(0,.407f,0,.726f,.048f,2.435f,0xe8c487);
                    for(int j=-3;j<=3;j++)body.Box(0,.555f,j*.311f,.724f,.226f,.221f,0x89a7b0);
                }
                historicalExpress[style]=body.Finish(style==0?"Railway · steam":"Railway · brass carriage");
            }
            return Instance(parent,style==0?"蒸汽机车":"木厢客车",historicalExpress[style]);
        }
    }
}
