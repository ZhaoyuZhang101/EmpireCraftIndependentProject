using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    public sealed partial class CityViewStage
    {
        // A film of a possible chapter is not a simulation tick. Only explicit
        // scripts on the same site, advancing in time, get a transition.
        public float ConstructionDuration {get;set;}=3.6f;
        public float ConstructionProgress {get;private set;}=1;
        public bool UnderConstruction=>ConstructionProgress<1;
        public int ConstructionSites {get;private set;}
        public int PreservedBuildings {get;private set;}
        public int LandmarkCount {get;private set;}
        public int HeritageCount {get;private set;}
        public int MetroCount {get;private set;}
        public CityPoint? WorkFocus {get;private set;}
        internal int ScaffoldsDrawn {get;private set;}
        internal int CranesDrawn {get;private set;}

        static readonly int plotCurve=Shader.PropertyToID("_PlotCurve");
        static readonly int chapterProgress=Shader.PropertyToID("_Chapter");
        readonly Plane[] planes=new Plane[6];
        Material panorama,archive,scaffold;
        Mesh siteKit;
        int frameOfProgress=-1;
        int lastStage;
        ulong lastSeed;
        CityPoint lastCentre;
        string lastFamily;
        MetropolitanStyle lastStyle;
        bool preview,transition;
        float focusScore;
        CityMetroService metro;
        CityStreetRail railway;
        readonly HashSet<Mesh> prominent=new();
        readonly Dictionary<ulong,Mesh> skylineKit=new();
        readonly Dictionary<(CityBuildingKind kind,int era,int variant),Mesh> cottages=new();
        Dictionary<long,Standing> earlier,buildings;

        // Freeze only numeric plot data. Growth may reuse and mutate the city
        // itself, including the old chapter's list of lots.
        readonly struct Standing
        {
            internal readonly CityPoint At,Axis;
            internal readonly CityBuildingKind Kind;
            internal readonly CityLandmarkKind Landmark;
            internal readonly int Storeys;
            internal readonly Vector3 Size;
            internal readonly Color32 Wall,Roof;
            internal readonly bool Gable,Metro;
            internal Standing(CityBuilding b,float height,Color32 wall,Color32 roof,bool gable,bool metro)
            {
                At=b.Centre;Axis=b.Axis;Kind=b.Kind;Landmark=b.Landmark;Storeys=b.Storeys;
                Size=new Vector3((float)b.Width,height,(float)b.Depth);
                Wall=wall;Roof=roof;Gable=gable;Metro=metro;
            }
            internal bool Same(in Standing q)=>Kind==q.Kind && Landmark==q.Landmark && Storeys==q.Storeys &&
                Metro==q.Metro && (Size-q.Size).sqrMagnitude<.01f &&
                (Axis-q.Axis).Length<.0005 && (At-q.At).Length<.01;
        }

        public void Focus(CityPoint point,float radius)
        {
            target=new Vector2((float)point.X,(float)point.Y);
            distance=Mathf.Clamp(radius*2.45f,55f,14000f);
            yaw=17;
            pitch=42;
        }

        void PreparePreviewMaterial()
        {
            var shader=Resources.Load<Shader>("ORBIS/CityViewEvolution");
            panorama=new Material(shader){hideFlags=HideFlags.DontSave,enableInstancing=true};
            panorama.SetVector("_TownChartCenter",Vector4.zero);
            shadowInk=new Material(Resources.Load<Shader>("ORBIS/CityViewShadows")){hideFlags=HideFlags.DontSave};
            archive=new Material(panorama){hideFlags=HideFlags.DontSave,enableInstancing=false};
            archive.SetFloat("_Archive",1);
            scaffold=new Material(panorama){hideFlags=HideFlags.DontSave,enableInstancing=true};
            scaffold.SetFloat("_Scaffold",1);
        }

        void ForgetPreview(bool keep)
        {
            if(!keep)buildings=null;
            earlier=null;
            transition=preview=false;
            ConstructionProgress=1;
            ConstructionSites=PreservedBuildings=0;
            HeritageCount=LandmarkCount=MetroCount=0;
            CranesDrawn=ScaffoldsDrawn=0;
            WorkFocus=null;
            frameOfProgress=-1;
            focusScore=0;
            metro=null;railway=null;
            prominent.Clear();skylineKit.Clear();cottages.Clear();
            siteKit=null;
            ClearCranes();
        }

        void StartPreview(CityGrowth city,CityLayout layout)
        {
            preview=city.Site.Style!=MetropolitanStyle.Auto && city.Contracts==null && !city.Site.UnwalledVillage;
            transition=preview && buildings!=null && city.Site.Style==lastStyle && city.Site.Seed==lastSeed &&
                city.Site.Centre.Equals(lastCentre) && family==lastFamily && city.Chronicle.Stage>lastStage;
            earlier=transition?buildings:null;
            buildings=preview?new Dictionary<long,Standing>():null;
            lastSeed=city.Site.Seed;
            lastCentre=city.Site.Centre;
            lastStyle=city.Site.Style;
            lastStage=city.Chronicle.Stage;
            lastFamily=family;
            if(transition)
            {
                siteKit=Workyard(city.Era);
                meshes.Add(siteKit);
            }
            if(city.Era<4)return;
            // Only parcels near the surveyed railway can conflict with this
            // train. Metro halls are selected on the same pedestrian network
            // and with the same protected ground-floor uses as the live view.
            CityParcelIndex index=city.Station.HasValue?new CityParcelIndex():null;
            if(city.Era>=5 && city.Chronicle.Transit.Count>0)metro=new CityMetroService(city);
            if(index==null && metro==null)return;
            foreach(var lot in layout.Lots)
            foreach(var b in lot.Buildings)
            {
                if(index!=null && (b.Centre-city.Station.Value).Length<860)index.Add(b.Footprint);
                if(metro==null || b.Landmark!=CityLandmarkKind.None || b.Storeys<3 || b.Width<9.2 || b.Depth<7 ||
                    b.Kind is not (CityBuildingKind.Midrise or CityBuildingKind.Slab or CityBuildingKind.Highrise) ||
                    !CityLandmarkSpec.Fits(b,city.Era) || city.IsHistoric(b.Centre))continue;
                var key=CityLandmarkPlanner.DoorKey(city.Site.Seed,b.Centre);
                var use=CityInteriorProgram.Choose(b.Kind,city.Era,key,1);
                if(use is CityInteriorUse.Residence or CityInteriorUse.Metro)metro.Offer(b);
            }
            if(index!=null)
            {
                foreach(var gate in layout.PreservedGates)index.Add(gate.Shape);
                railway=new CityStreetRail(city,index);
            }
        }

        static long PlotKey(CityPoint p)=>((long)Math.Round(p.X*100)<<32) ^ (uint)(int)Math.Round(p.Y*100);
        static Quaternion Along(CityPoint a)=>Quaternion.LookRotation(P(a.Perp,0),Vector3.up);

        float WorksFront(CityPoint centre)
        {
            var q=centre-lastCentre;
            float x=(float)q.X,z=(float)q.Y;
            // A local wave keeps the old district visible until the crew gets
            // there. Small radial delays separate neighbouring streets.
            return .135f*(1+Mathf.Sin(.0065f*x+.0048f*z))+.093f*Mathf.Clamp01((float)q.Length/1400);
        }

        Vector4 Programme(CityBuilding b,Bucket bucket,uint hash,in Standing now)
        {
            if(!preview || b.ContractIndex>=0)return default;
            long key=PlotKey(b.Centre);
            buildings[key]=now;
            if(!transition)return default;
            if(earlier.TryGetValue(key,out var old) && now.Same(old))
            {
                earlier.Remove(key);
                PreservedBuildings++;
                return default;
            }
            // No foundations under a dismantled house until every retiring
            // roof has gone. Work then spreads outwards along the old streets.
            float drift=Mathf.Clamp01((float)(b.Centre-lastCentre).Length/2250);
            float start=.183f+WorksFront(now.At)+.126f*((hash>>9)&255)/255f;
            float finish=Mathf.Min(.967f,start+.188f+.165f*Mathf.Clamp01(now.Size.y/52)+.106f*(hash&255)/255f);
            var curve=new Vector4(StageOrigin.y+.12f,now.Size.y+.06f,start,finish);
            ConstructionSites++;
            float priority=now.Size.y/(1+drift*1.5f);
            if(priority>focusScore){WorkFocus=b.Centre;focusScore=priority;}
            var rotation=Along(b.Axis);
            // The work fence fits inside the published lot even on a narrow
            // street. The deck, cross-bracing and lifting gear share its clock.
            AddModel(bucket,siteKit,P(b.Centre,.12f),rotation,new Vector3(now.Size.x,1,now.Size.z),curve);
            if(lastStage>=7 && now.Size.y>=21 && Mathf.Min(now.Size.x,now.Size.z)>8)
                PlanCrane(bucket,b.Centre,rotation,now.Size,curve);
            return curve;
        }

        void SealPreview()
        {
            if(!transition)return;
            // Keep the old skyline on its original bearings while dismantling.
            // The old plans never reserve lots or write back to the settlement.
            foreach(var item in earlier)
            {
                var prior=item.Value;
                var bucket=BucketAt(prior.At);
                var old=bucket.Retiring??=new LitBatch();
                int first=old.V.Count;
                old.Block(Matrix4x4.TRS(StageOrigin+P(prior.At,.12f),Along(prior.Axis),Vector3.one),
                    Vector3.zero,prior.Size*.966f,prior.Gable,prior.Wall,prior.Roof);
                float t=(item.Key&255)/255f;
                float wave=WorksFront(prior.At);
                var curve=new Vector4(StageOrigin.y+.12f,prior.Size.y+.05f,wave+.122f+t*.017f,wave+t*.043f);
                old.Stamp(first,curve);
                shade.Plot(P(prior.At,.12f),Along(prior.Axis),prior.Size,curve);
            }
            if(ConstructionSites>0 || earlier.Count>0)ConstructionProgress=0;
            earlier=null;
        }

        void AdvancePreview()
        {
            bool first=frameOfProgress<0;
            float elapsed=first || frameOfProgress==Time.frameCount?0:Mathf.Min(.09f,Time.unscaledDeltaTime);
            frameOfProgress=Time.frameCount;
            if(UnderConstruction)ConstructionProgress=Mathf.Min(1,ConstructionProgress+
                elapsed/Mathf.Max(.15f,ConstructionDuration));
            if(first || UnderConstruction || panorama.GetFloat(chapterProgress)<1)
            {
                panorama.SetFloat(chapterProgress,ConstructionProgress);
                archive.SetFloat(chapterProgress,ConstructionProgress);
                scaffold.SetFloat(chapterProgress,ConstructionProgress);
                shadowInk.SetFloat(chapterProgress,ConstructionProgress);
            }
            CranesDrawn=ScaffoldsDrawn=0;
            if(railway?.Active==true)railway.Advance(elapsed);
        }

        // One per-mesh time stream only where any individual model changes.
        // A zero record always means a permanent part of the survey.
        sealed class DrawGroup
        {
            internal readonly List<Matrix4x4> Instances=new();
            List<Vector4> curves;
            internal void Push(Matrix4x4 instance,Vector4 curve)
            {
                if(curve.y>0)
                {
                    curves??=new List<Vector4>();
                    while(curves.Count<Instances.Count)curves.Add(default);
                    curves.Add(curve);
                }
                Instances.Add(instance);
            }
            internal MaterialPropertyBlock Timing(int first,int count)
            {
                if(curves==null || first>=curves.Count)return null;
                var values=new Vector4[count];
                curves.CopyTo(first,values,0,Math.Min(count,curves.Count-first));
                var properties=new MaterialPropertyBlock();
                properties.SetVectorArray(plotCurve,values);
                return properties;
            }
        }

        void SealBucket(Bucket bucket)
        {
            if(bucket.Retiring!=null)
            {
                var past=bucket.Retiring.ToMesh("CityView_Retiring");
                meshes.Add(past);
                bucket.Past=past;
                bucket.Retiring=null;
            }
            foreach(var pair in bucket.Models)
            {
                var instances=pair.Value.Instances;
                for(int i=0;i<instances.Count;i+=1023)
                {
                    var chunk=new Matrix4x4[Math.Min(1023,instances.Count-i)];
                    instances.CopyTo(i,chunk,0,chunk.Length);
                    var timing=pair.Value.Timing(i,chunk.Length);
                    bucket.Draws.Add((pair.Key,chunk,timing,prominent.Contains(pair.Key)));
                    if(pair.Key!=siteKit)ModelCount+=chunk.Length;
                }
            }
            bucket.Models.Clear();
        }

        void LandscapePass(Bucket bucket,Vector3 eye,ref int detailed)
        {
            bool near=(bucket.Centre-eye).sqrMagnitude<DetailRange*DetailRange;
            if(bucket.Proxy && bucket.Proxy.activeSelf==near)bucket.Proxy.SetActive(!near);
            if(!GeometryUtility.TestPlanesAABB(planes,bucket.Survey))return;
            if(near)detailed++;
            if(ConstructionProgress<.503f && bucket.Past)
                Graphics.DrawMesh(bucket.Past,Matrix4x4.identity,archive,StageLayer,stageCam,0,null,
                    ShadowCastingMode.Off,false,null,LightProbeUsage.Off);
            if(UnderConstruction && ConstructionProgress>=.17f && bucket.Crane.HasValue)
                DrawCrane(bucket.Crane.Value,eye);
            foreach(var (mesh,matrices,timing,hero) in bucket.Draws)
            {
                bool kit=mesh==siteKit;
                if(kit)
                {
                    if(!UnderConstruction || ConstructionProgress<.147f)continue;
                    ScaffoldsDrawn+=matrices.Length;
                }
                else if(!near && !hero)continue;
                var visible=mesh;
                if(gateStandard!=null && mesh==gateStandard.CloseMesh)
                {
                    if(gateStandard.Pattern==null)continue;
                    visible=GateCloth(near);
                }
                Graphics.DrawMeshInstanced(visible,0,kit?scaffold:panorama,matrices,matrices.Length,
                    UnderConstruction?timing:null,ShadowCastingMode.Off,false,StageLayer,stageCam,LightProbeUsage.Off);
            }
        }
    }
}
