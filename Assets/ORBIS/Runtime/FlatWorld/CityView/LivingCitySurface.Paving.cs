using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        readonly Material paving;
        Mesh streetBed, bridgeCasters, openGround;
#if UNITY_EDITOR
        internal bool SkipOpenGround;
#endif
        List<(CityPoint a, CityPoint b, float room)> footways;
        List<(CityPoint a, CityPoint b)> crossings;
        Vector3 bedOrigin, bakingAt;
        float bedCoverage, bakingCoverage;
        Task<CityStreetPaving> baking;
        CityStreetPaving.StagingPool streetBuffers;
        readonly List<CityStreetJoin> connected=new();
        CityStreetJoin[] surveyed=Array.Empty<CityStreetJoin>(), inFlight;
        internal int JoinedSpans {get; private set;}
        bool pavingFailed,wholePlan;
        int accessWait;

        // Joined streets arrive as the map survey publishes each frontage.
        // Wait at most two displayed frames, and only where the old complete
        // pavement is usable. Closing a link or replacing it is urgent.
        bool OnlyAddedAccess()
        {
            if(connected.Count<=surveyed.Length)return false;
            foreach(var link in surveyed)
                if(!connected.Contains(link))return false;
            return true;
        }

        bool Matches(CityStreetJoin[] links)
        {
            if(links==null || connected.Count!=links.Length)return false;
            for(int i=0;i<links.Length;i++)
                if(links[i]!=connected[i])return false;
            return true;
        }
        internal int DeckCount {get;private set;}
        internal bool Paved => streetBed && streetBed.vertexCount > 0;

        // A owns the actual strip. Both sheets can have the same join in
        // their survey, but B only cuts a recess. Keep the regional stroke
        // until A's mesh has been uploaded and the paper has faded out.
        internal bool CoversConnection(CityStreetJoin join)
        {
            if(!Visible || !StreetsOpaque || join==null)return false;
            LivingCitySurface owner=site.Key==join.A ? this : null;
            if(owner==null)foreach(var peer in adjoining)
                if(peer.drawing && peer.site.Key==join.A){owner=peer;break;}
            if(owner==null || !owner.Paved || Array.IndexOf(owner.surveyed,join)<0)return false;
            if(owner.wholePlan)return true;
            var centre=owner.bedOrigin;
            foreach(var p in join.PathA)
                if(Math.Max(Math.Abs(p.X-centre.x),Math.Abs(p.Y-centre.z))>owner.bedCoverage-join.HalfA)return false;
            return true;
        }

        // Reuse the walls already drawn on this sheet. A retained paper
        // plan alone must never trigger a 3D survey as the camera zooms out.
        internal IReadOnlyList<CityStreetWallPlan> StreetWalls(int key,CityViewResult published)
        {
            if(!Visible || published==null)return null;
            if(site.Key==key && ReferenceEquals(plan,published))return rings;
            foreach(var peer in adjoining)
                if(peer.site.Key==key && ReferenceEquals(peer.plan,published))return peer.rings;
            return null;
        }

        // Only detached layout data reaches the worker. The old mesh stays in the command
        // stream until its successor is uploaded, including while panning across a district.
        void PrepareStreets()
        {
            connected.Clear();
            (districtOwner??this).Roads?.StreetConnections(site.Key,connected);
            PrepareStreetBed();
        }

        void PrepareStreetBed()
        {
            if (baking != null && baking.IsCompleted)
            {
                if (baking.IsCompletedSuccessfully && Matches(inFlight))
                {
                    var replacement = baking.Result.CreateMesh();
                    JoinedSpans=baking.Result.JoinedSpans;
                    if(districtOwner==null && plan.Era>=4)
                        waitForPeer=routes!=null && OnlyAddedAccess() ? 2 : 0;
                    surveyed=inFlight;
                    if (bridgeCasters) UnityEngine.Object.Destroy(bridgeCasters);
                    bridgeCasters=baking.Result.BridgeCasters();
                    DeckCount=baking.Result.BuiltBridges;
                    yards=baking.Result.Yards;
                    yardGeo=null;
                    ownWalks=baking.Result.Footways;
                    ownStripes=baking.Result.Crossings;
                    tramSupports=baking.Result.RailFeet;
                    StreetSignals=baking.Result.Signals;
                    if(districtOwner!=null || plan.Era<4)
                    {
                        footways=ownWalks;
                        crossings=ownStripes;
                    }
                    else
                    {
                        localWalksChanged=true;
                        if(transit!=null && !transit.UpdateFootways(ownWalks))ClearTransit();
                    }
                    replacement.hideFlags = HideFlags.DontSave;
                    replacement.UploadMeshData(true);
                    if (streetBed) UnityEngine.Object.Destroy(streetBed);
                    streetBed = replacement;
                    bedOrigin = bakingAt;
                    bedCoverage = bakingCoverage;
                    wholePlan = baking.Result.WholePlan;
                }
                else if(!baking.IsCompletedSuccessfully)
                {
                    pavingFailed = true;
                    Debug.LogWarning("City street surface unavailable: " + baking.Exception?.GetBaseException().Message);
                }
                if(baking.IsCompletedSuccessfully)baking.Result.ReturnStaging();
                baking = null;
                inFlight = null;
            }
            if (baking != null || pavingFailed) return;
            var offset = frame.Centre - bedOrigin;
            float reach = Mathf.Min(frame.Radius,plan.Era < 4 ? 1600f : 1120f);
            float required = Mathf.Max(Mathf.Abs(offset.x), Mathf.Abs(offset.z)) + reach;
            bool same=Matches(surveyed);
            if (streetBed && (wholePlan || required <= bedCoverage-64f))
            {
                if(same){accessWait=0;return;}
                if(accessWait<2 && OnlyAddedAccess()){accessWait++;return;}
            }
            accessWait=0;
            bakingAt = frame.Centre;
            bakingCoverage = Mathf.Max(510, reach + 240);
            // A wheel-out crosses the rest of street LOD in just a few frames.
            // Cover it with one survey. Do not enlarge a normal close pan.
            if(streetBed && reach>bedCoverage-64f)
            {
                float outer=frame.Radius*frame.PixelsPerMetre/StartPpm;
                bakingCoverage=Mathf.Max(bakingCoverage,Mathf.Min(outer,plan.Era<4?1600f:1120f)+96f);
            }
            var centre = new CityPoint(bakingAt.x,bakingAt.z);
            float extent = bakingCoverage;
            var snapshot = plan;
            int key=site.Key;
            var joins=inFlight=same?surveyed:connected.ToArray();
            var storage=(districtOwner??this).streetBuffers??=new CityStreetPaving.StagingPool();
            var parcels=snapshot.Era>=5 ? (districtOwner??this).Roads?.StreetMaps?.Access(key)?.Parcels : null;
            baking = Task.Run(()=>CityStreetPaving.Bake(snapshot.City,snapshot.Layout,centre,extent,joins,key,storage,parcels));
        }

        void DrawStreets(FlatScrollNavigator nav)
        {
            if (!streetBed || !paving) return;
            FlatSkyRenderer.CopySurfaceLighting(nav.SurfaceMaterial,paving);
            paving.SetMatrix(ClipId,frame.Clip);
            paving.SetFloat("_CityPixelsPerMetre",frame.PixelsPerMetre);
            paving.SetVector(RadialId,frame.Radial);
            foreach(var n in adjoining)
            {
                if (!n.drawing || !n.streetBed) continue;
                commands.DrawMesh(n.streetBed,n.placement,paving,0,0);
                Batches++;
            }
            commands.DrawMesh(streetBed,Matrix4x4.identity,paving,0,0);
            Batches++;
        }

        // Roads already receive shadows. The uncovered terrain belongs to
        // another depth target, so use the bridge receiver's transparent
        // material only where the street pass left depth untouched. It does
        // not paint a base colour and is never submitted as a caster.
        internal bool ReceivesStreetShadows => attached && useStreetShadows && paving && streetBed
#if UNITY_EDITOR
            && !SkipOpenGround
#endif
            ;

        void ReceiveOnTerrain()
        {
            if(!ReceivesStreetShadows)return;
            if(!openGround)
            {
                openGround=new Mesh{name="Street / open ground light",hideFlags=HideFlags.DontSave};
                openGround.vertices=new[]{new Vector3(-1,0,-1),new Vector3(1,0,-1),new Vector3(1,0,1),new Vector3(-1,0,1)};
                openGround.normals=new[]{Vector3.up,Vector3.up,Vector3.up,Vector3.up};
                openGround.colors32=new Color32[4];
                openGround.triangles=new[]{0,2,1,0,3,2};
                openGround.UploadMeshData(true);
            }
            float half=frame.Radius+4;
            var at=new Vector3(frame.Centre.x,-.014f,frame.Centre.z);
            commands.DrawMesh(openGround,Matrix4x4.TRS(at,Quaternion.identity,new Vector3(half,1,half)),paving,0,0);
            Batches++;
        }

        void ReleaseStreets()
        {
            if (streetBed) UnityEngine.Object.Destroy(streetBed);
            if (bridgeCasters) UnityEngine.Object.Destroy(bridgeCasters);
            streetBed = bridgeCasters = null;
            DeckCount=JoinedSpans=accessWait=0;
            surveyed=Array.Empty<CityStreetJoin>();
            inFlight=null;
            connected.Clear();
            yardGeo=null;
            yards=null;
            ReleaseSignals();
            ResetWalkSheets();
            footways = null;
            crossings = null;
            // Never block the camera or recycle a live job's streams.
            if(baking?.IsCompletedSuccessfully==true)baking.Result.ReturnStaging();
            baking = null;
            pavingFailed = wholePlan = false;
        }
    }
}
