using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    internal sealed partial class TownRoadNetwork
    {
        // One atlas batch for all visible stations. Its anchors sit on the
        // real platform and its symbol is measured in display pixels. Baking
        // a fixed number of texels into a large atlas hid the smaller stations.
        readonly List<(int key,Vector2 screen,float radius)> passengerPins=new();
        readonly List<Vector3> pinPositions=new(32);
        readonly List<Vector4> pinCorners=new(32);
        readonly List<int> pinIndices=new(48);
        readonly List<IntercityRailRun> pinBoard=new(2);
        Mesh pinMesh;
        Material pinFace;
        GameObject pinRoot;

        void RefreshPassengerPins(FlatScrollNavigator nav)
        {
            passengerPins.Clear();
            pinPositions.Clear();
            pinCorners.Clear();
            pinIndices.Clear();
            if(published!=null && nav && nav.PixelsPerTile>14)
            {
                var inverse=root.worldToLocalMatrix;
                railStops.Clear();
                foreach(var pair in railArea)
                {
                    Add(pair.Line.A);
                    Add(pair.Line.B);
                }

                void Add(int id)
                {
                    if(!railStops.Add(id) || !railSites.TryGetValue(id,out var town))return;
                    var plan=StreetMaps.Access(id);
                    if(plan?.Railway==null || plan.Era<4)return;
                    float ppm=CityMapLayer.PixelsPerMetre(nav,town,angle);
                    // The street composite already attenuates the entire
                    // regional sheet. Let the icon stay legible until the
                    // last part of that transition, then retire its hit box.
                    float fade=Mathf.SmoothStep(0,1,Mathf.InverseLerp(14,28,nav.PixelsPerTile))*
                        Mathf.SmoothStep(1,0,Mathf.InverseLerp(1.86f,2.13f,ppm))*nav.ParchmentSceneryWeight;
                    if(fade<=.025f)return;
                    var location=Terminus(town,plan);
                    if(!nav.InPassengerWindow(location,out var screen) ||
                        !nav.TryDrapeCityVertex(PlanetCoordinateSystem.SurfaceNormal(location),.0016f*angle,out var at))return;
                    float radius=Mathf.Lerp(7,13,Mathf.InverseLerp(18,69,nav.PixelsPerTile));
                    foreach(var placed in passengerPins)
                    {
                        float keep=placed.radius+radius+1;
                        if((placed.screen-screen).sqrMagnitude<keep*keep)return;
                    }
                    int first=pinPositions.Count;
                    passengerPins.Add((id,screen,radius));
                    var point=inverse.MultiplyPoint3x4(at);
                    for(int i=0;i<4;i++)
                    {
                        pinPositions.Add(point);
                        pinCorners.Add(new Vector4((i&1)==0?-1:1,i<2?-1:1,plan.Railway.Covered?-radius:radius,fade));
                    }
                    pinIndices.Add(first);pinIndices.Add(first+2);pinIndices.Add(first+1);
                    pinIndices.Add(first+2);pinIndices.Add(first+3);pinIndices.Add(first+1);
                }
            }
            if(pinPositions.Count==0)
            {
                if(pinRoot && pinRoot.activeSelf)pinRoot.SetActive(false);
                return;
            }
            if(!pinRoot)
            {
                var shader=Resources.Load<Shader>("ORBIS/FlatWorld/TownRailStation");
                if(!shader || !shader.isSupported){passengerPins.Clear();return;}
                pinRoot=new GameObject("铁路客站",typeof(MeshFilter),typeof(MeshRenderer));
                pinRoot.transform.SetParent(root,false);
                pinRoot.layer=root.gameObject.layer;
                pinRoot.hideFlags=HideFlags.DontSave;
                pinFace=new Material(shader){hideFlags=HideFlags.DontSave};
                pinMesh=new Mesh{name="Intercity stations",hideFlags=HideFlags.DontSave};
                pinMesh.MarkDynamic();
                pinRoot.GetComponent<MeshFilter>().sharedMesh=pinMesh;
                var renderer=pinRoot.GetComponent<MeshRenderer>();
                renderer.sharedMaterial=pinFace;
                renderer.lightProbeUsage=LightProbeUsage.Off;
                renderer.shadowCastingMode=ShadowCastingMode.Off;
                renderer.receiveShadows=false;
            }
            if(!pinRoot.activeSelf)pinRoot.SetActive(true);
            pinMesh.Clear();
            pinMesh.SetVertices(pinPositions);
            pinMesh.SetUVs(0,pinCorners);
            pinMesh.SetTriangles(pinIndices,0,true);
        }

        internal bool InspectStation(Vector2 point,out string text)
        {
            text=null;
            if(published==null || !pinRoot || !pinRoot.activeInHierarchy)return false;
            foreach(var pin in passengerPins)
            {
                if((pin.screen-point).sqrMagnitude>pin.radius*pin.radius)continue;
                published.Departures(pin.key,railDay,pinBoard,2);
                text=railSites[pin.key].Name+"站";
                if(StreetMaps.Access(pin.key)?.Railway?.Covered==true)text+=" · 地下站口";
                if(pinBoard.Count!=0)
                {
                    var run=pinBoard[0];
                    text+="  ·  "+RegionalPassengerService.Number(run)+"  "+
                        RegionalPassengerService.Clock(published,pin.key,run.DepartureDay,railDay)+" 开往"+
                        (railSites.TryGetValue(run.To,out var end)?end.Name:run.To.ToString());
                }
                return true;
            }
            return false;
        }

        void ReleasePassengerPins()
        {
            if(pinMesh)UnityEngine.Object.Destroy(pinMesh);
            if(pinFace)UnityEngine.Object.Destroy(pinFace);
            if(pinRoot)UnityEngine.Object.Destroy(pinRoot);
            pinRoot=null;pinMesh=null;pinFace=null;
            pinBoard.Clear();passengerPins.Clear();
        }
    }
}
