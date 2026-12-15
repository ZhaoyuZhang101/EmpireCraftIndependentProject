using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    // These two optional street performances can be switched off during
    // play. Neither switch writes to a save nor changes the route graph.
    public static class CityWatchPresentation
    {
        public static bool CanalBanks {get;set;}=true;
        public static bool MarketVisits {get;set;}=true;
    }

    internal sealed partial class LivingCitySurface
    {
        sealed class DitchGroup
        {
            public int First,Count;
            public Vector3 Centre;
            public float Radius;
            public Mesh Model;
        }

        readonly List<DitchGroup> ditchGroups=new(12);
        CityWatchCanal ditch;
        int ditchTier, watchNeighbours;
        CityParcelIndex farmGround;
        bool surveyedFarms, groupedBanks;
        internal int CanalBanksDrawn {get;private set;}
        internal bool CanalReady=>ditch?.Ready==true;

        bool WatchGround(CityPoint p,float radius) => gateFootprints?.Blocked(p,p,radius)==true ||
            lightRail?.Occupied(p,p,radius)==true ||
            CityWatchPresentation.CanalBanks && CanalReady && ditch.Mask.Blocked(p,p,radius);

        bool HarvestGround(CityPoint p,float radius)
        {
            if(!surveyedFarms)
            {
                surveyedFarms=true;
                foreach (var lot in plan.Layout.Lots)
                    if(lot.Zone==CityZone.Field && lot.Outline?.Count>=3)
                        (farmGround ??= new CityParcelIndex()).Add(lot.Outline.ToArray());
            }
            if(farmGround?.Blocked(p,p,radius)==true)return true;
            var xy=Plane(p);
            if(InFold(xy,radius) || rail?.InStation(xy,radius)==true)return true;
            foreach(var bed in plots)
                if(bed!=null && bed.Located && (xy-bed.Middle).sqrMagnitude<(radius+bed.Radius)*(radius+bed.Radius))return true;
            return false;
        }

        // Civil parcels have already been tested in the native city graph.
        // Work plots can arrive later and adjacent settlements have distinct
        // local projections, so reserve these independently.
        bool WatchReserved(CityPoint p,float radius)
        {
            if(HarvestGround(p,radius))return true;
            if(adjoining.Count==0)return false;
            var location=site.Offset(Plane(p)*CityViewTerrain.TownMetresPerCityMetre);
            foreach(var other in adjoining)
            {
                if(!other.drawing || other.site==null || other.plan==null)continue;
                var root=other.TreeRoot(location);
                float r=radius*frame.PixelsPerMetre/other.frame.PixelsPerMetre;
                if(other.Occupied(root,r) || other.HarvestGround(new CityPoint(root.x,root.z),r))return true;
            }
            return false;
        }

        int WatchNeighbours()
        {
            int code=0;
            foreach(var other in adjoining)
                if(other.drawing && other.plan!=null)code=unchecked(code*31+other.plan.GetHashCode());
            foreach(var bed in plots)
                if(bed!=null && bed.Located)code=unchecked(code*31+bed.Middle.GetHashCode());
            return code;
        }

        void ResetCanal()
        {
            if(CanalReady && ditch.Banks.Count>0)RootRevision++;
            foreach(var group in ditchGroups)
            {
                if(!group.Model)continue;
                groups.Remove(group.Model);
                ReleaseModel(group.Model);
            }
            ditchGroups.Clear();
            ditch=null;
            groupedBanks=false;
            ditchTier=CanalBanksDrawn=0;
        }

        void DrawCanal(CityStreetWallPlan ring,int tier,CitySiegeMarks attacks)
        {
            if(ring.Rank!=0 || districtOwner!=null)return;
            CanalBanksDrawn=0;
            if(!CityWatchPresentation.CanalBanks || tier<2 || plan.Era>=4 ||
                Town?.WallsAreCeremonial==true)
            {
                if(ditch!=null)ResetCanal();
                return;
            }
            if(frame.PixelsPerMetre<1.95f)return;
            int reservations=WatchNeighbours();
            if(ditch!=null && (watchNeighbours!=reservations || ditchTier!=tier))ResetCanal();
            if(ditch==null)
            {
                var parcels=Roads?.StreetMaps?.Access(site.Key)?.Parcels;
                if(parcels==null)return;
                watchNeighbours=reservations;
                ditchTier=tier;
                ditch=new CityWatchCanal(plan.City,parcels,ring,tier,WatchReserved);
            }
            if(!ditch.Ready)
            {
                ditch.Step(18);
                if(!ditch.Ready)return;
            }
            var banks=ditch.Banks;
            if(!groupedBanks)
            {
                groupedBanks=true;
                if(banks.Count>0)RootRevision++;
                for(int n=0;n<banks.Count;)
                {
                    var centre=P(banks[n].At(.5,.5));
                    var group=new DitchGroup{First=n,Centre=centre,Radius=22};
                    do
                    {
                        group.Count++;
                        bool cap=banks[n++].End;
                        if(cap || n>=banks.Count)break;
                    }
                    while(group.Count<12 && (P(banks[n].At(.5,.5))-centre).sqrMagnitude<54*54);
                    if(group.Count>1)group.Radius=76;
                    ditchGroups.Add(group);
                }
            }

            int builds=2;
            foreach(var group in ditchGroups)
            {
                if(!frame.Visible(group.Centre,group.Radius))continue;
                if(!group.Model)
                {
                    if(builds--<=0)continue;
                    BuiltModel();
                    group.Model=BuildCanalGroup(group);
                }
                Enqueue(group.Model,Matrix4x4.identity);
                CanalBanksDrawn+=group.Count;
                for(int i=group.First;i<group.First+group.Count;++i)
                {
                    var bank=banks[i];
                    var span=bank.Span;
                    if(frame.PixelsPerMetre>3)
                    {
                        var start=P(bank.At(0,.5));
                        var end=P(bank.At(1,.5));
                        Ripple((start+end)*.5f+Vector3.up*.095f,(end-start)*.51f,P(span.Outside)*2.11f);
                    }
                    if(!bank.Drain && CityStreetWallPlan.Stage(attacks,span.Section)!=3)continue;
                    var rot=Quaternion.LookRotation(-P(span.Outside));
                    if(bank.Drain)
                    {
                        var baseAt=P(bank.At(.5,1));
                        if(!frame.Visible(baseAt,6))continue;
                        Enqueue(WatchModel(WatchPiece.DrainArch),Matrix4x4.TRS(baseAt,rot,Vector3.one));
                        float opening=GateMotion(span.Section/5).Grille;
                        var grate=baseAt+Vector3.up*(.1f+opening*.96f);
                        Enqueue(WatchModel(WatchPiece.WaterGate),Matrix4x4.TRS(grate,rot,new Vector3(.36f,.56f,.75f)));
                        ++WaterGates;
                    }
                    if(ring.SpanStage(span,attacks)==3)
                    {
                        // The same open stretch as the campaign path. Never
                        // leave walkers wading through a decorative ditch.
                        var at=P(bank.At(.5,.5),.115f);
                        Enqueue(WatchModel(WatchPiece.SalvagePlanks),Matrix4x4.TRS(at,rot,Vector3.one));
                    }
                }
            }
        }

        Mesh BuildCanalGroup(DitchGroup group)
        {
            var craft=new CityStreetCraft();
            var (stone,baseStone,cap)=CityStreetRampartArt.Palette(region);
            void Surface(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 up,int colour)
            {
                if(Vector3.Dot(Vector3.Cross(b-a,c-a),up)<0)craft.Face(a,d,c,b,colour);
                else craft.Face(a,b,c,d,colour);
            }
            for(int i=group.First;i<group.First+group.Count;++i)
            {
                var bank=ditch.Banks[i];
                var normal=P(bank.Span.Outside);
                int count=bank.Span.Bends?3:1;
                Vector3 At(double t,double across,float y)=>P(bank.At(t,across),y);
                void Strip(double t,double u,double a,float y,double b,float h,Vector3 direction,int colour)
                    =>Surface(At(t,a,y),At(u,a,y),At(u,b,h),At(t,b,h),direction,colour);
                for(int n=0;n<count;++n)
                {
                    double t=(double)n/count,u=(double)(n+1)/count;
                    Strip(t,u,.06,.085f,.20,.085f,Vector3.up,CityStreetCraft.Water|0x527e78);
                    Strip(t,u,.20,.085f,.81,.085f,Vector3.up,CityStreetCraft.Water|0x3c706f);
                    Strip(t,u,.81,.085f,.94,.085f,Vector3.up,CityStreetCraft.Water|0x4b7c78);
                    Strip(t,u,0,.014f,0,.18f,-normal,baseStone);
                    Strip(t,u,0,.18f,.087,.18f,Vector3.up,baseStone);
                    Strip(t,u,.087,.18f,.115,.069f,normal,baseStone);
                    Strip(t,u,.885,.069f,.92,.161f,-normal,baseStone);
                    Strip(t,u,.92,.161f,1,.161f,Vector3.up,baseStone);
                    Strip(t,u,1,.161f,1,.014f,normal,baseStone);
                }
                // Follow the bank's surveyed bend rather than projecting a
                // brick grid in screen space. The cap joints recede with zoom.
                int caps=Math.Max(1,(int)Math.Round(bank.Span.Length/1.42));
                for(int n=0;n<caps;++n)
                {
                    double t=(n+.009)/caps,u=(n+.991)/caps;
                    Strip(t,u,.003,.187f,.084,.187f,Vector3.up,(n+i)%5==0?stone:cap);
                    Strip(t,u,.924,.168f,.997,.168f,Vector3.up,(n+3*i)%5==1?cap:stone);
                }
                for(int end=0;end<2;end++)
                {
                    if(end==0?!bank.Start:!bank.End)continue;
                    double p=end==0?0:1;
                    double q=end==0?.044:.956;
                    Strip(p,q,.02,.187f,.98,.187f,Vector3.up,stone);
                    var tangent=P((bank.Span.B-bank.Span.A).Normalized)*(end==0?-1:1);
                    Surface(At(p,.02,.021f),At(p,.98,.021f),At(p,.98,.187f),At(p,.02,.187f),tangent,baseStone);
                }
            }
            return craft.Finish("Town · revetted moat");
        }
    }
}
