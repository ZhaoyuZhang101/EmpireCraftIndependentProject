// Standalone Unity player. Use -cityMode RoadClearance -earthWidth 256.
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using EC=EmpireCraft.Core;

namespace Orbis.Flat
{
    public sealed partial class TownMapRoad
    {
        internal Renderer TestRoadStrip=>renderer;

        internal (Vector3 left,Vector3 centre,Vector3 right) RoadSection(float t)
        {
            double distance=t*length;
            int i=1;
            while(i<rows.Length-1 && rows[i].Distance<distance)i++;
            var a=rows[i-1];var b=rows[i];
            float k=(float)((distance-a.Distance)/Math.Max(1e-12,b.Distance-a.Distance));
            if(!renderer.enabled || stripMask[i]==0)
                throw new InvalidOperationException($"missing road at {t} strip={i} mask={stripMask[i]}");
            Vector3 Point(int index)=>root.transform.TransformPoint(Vector3.Lerp(vertices[index-3],vertices[index],k));
            return (Point(3*i),Point(3*i+1),Point(3*i+2));
        }
    }

    internal sealed partial class LivingCitySurface
    {
        // Reuse this departure and its real clearance constraints with a trunk
        // instead of the village lane. Test both ends without changing a link.
        internal double TrunkSignClearance(WorldData world,TownRoadNetwork.Link link,bool reverse)
        {
            bool first=link.A.Key==site.Key;
            var other=first?link.B:link.A;
            var access=first?link.AccessA:link.AccessB;
            var origin=link.Road.At(first?0:1);
            float t=(float)(60*site.Scale/link.Road.TotalLength);
            var end=link.Road.At(first?t:1-t);
            var path=reverse?new[]{end,origin}:new[]{origin,end};
            float tile=2*Mathf.PI/world.Width;
            double half=access.HalfWidth(StreetClass.Trunk);
            using var probe=new TownMapRoad(null,world,path,tile,(float)(half*site.Scale/tile));
            probe.PrintAs(StreetClass.Trunk);
            var candidate=new TownRoadNetwork.Link{A=reverse?other:site,B=reverse?site:other,Road=probe,
                AccessA=reverse?null:access,AccessB=reverse?access:null};
            int n=signPlan.Count;
            DestinationPost(candidate,other,access);
            if(n==signPlan.Count)throw new InvalidOperationException("missing trunk road sign");
            var sign=signPlan[n].Point;
            signPlan.RemoveAt(n);
            Vector2 offset=new Vector2((float)sign.X,(float)sign.Y)-site.LocalMetres(origin);
            var dir=(site.LocalMetres(end)-site.LocalMetres(origin)).normalized;
            return Math.Abs(Vector2.Dot(offset,Vector2.Perpendicular(dir)))-half;
        }

        internal bool TryRoadBoard(TownRoadNetwork.Link link,out Vector2 point)
        {
            foreach(var s in roadSigns)
                if(s.Link==link)
                {
                    point=new Vector2((float)s.Point.X,(float)s.Point.Y);
                    return true;
                }
            point=default;
            return false;
        }
    }

    public static partial class LivingCityPlayProbe
    {
        // Re-render a frozen frame without one object. Transform coordinates
        // alone miss both buried wheels and depth fighting at the road edge.
        static bool[] VisiblePixels(Renderer model,int w)
        {
            Check(model && model.enabled && !model.forceRenderingOff,"renderer unavailable");
            var image=new Texture2D(w,w,TextureFormat.RGBA32,false);
            var active=RenderTexture.active;
            Color32[] Read()
            {
                cam.Render();
                RenderTexture.active=view;
                image.ReadPixels(new Rect((view.width-w)/2,(view.height-w)/2,w,w),0,0,false);
                return image.GetPixels32();
            }
            try
            {
                var on=Read();
                model.forceRenderingOff=true;
                var off=Read();
                var changed=new bool[on.Length];
                for(int i=0;i<on.Length;i++)
                    changed[i]=Math.Abs(on[i].r-off[i].r)+Math.Abs(on[i].g-off[i].g)+Math.Abs(on[i].b-off[i].b)>30;
                return changed;
            }
            finally
            {
                model.forceRenderingOff=false;
                RenderTexture.active=active;
                UnityEngine.Object.Destroy(image);
            }
        }

        static void CheckRoadEdges(TownMapRoad road,float t,bool start,float ppm)
        {
            int w=Math.Min(view.height,(int)(ppm*13));
            var roadPixels=VisiblePixels(road.TestRoadStrip,w);
            int missing=0,total=0;
            // Sample the open stretch ahead of the cart on both sides,
            // leaving the outermost antialiased pixels out of the test.
            for(int j=0;j<60;j++)
            {
                float s=t+(float)((start?1:-1)*(3.5+j*.045)*site.Scale/road.TotalLength);
                var section=road.RoadSection(s);
                for(int i=-9;i<=9;i++)
                {
                    var p=Vector3.Lerp(section.centre,i<0?section.left:section.right,Mathf.Abs(i)*.1f);
                    var pixel=cam.WorldToScreenPoint(p);
                    int x=(int)pixel.x-(view.width-w)/2,y=(int)pixel.y-(view.height-w)/2;
                    if((uint)x>=w || (uint)y>=w)continue;
                    total++;
                    if(!roadPixels[y*w+x])missing++;
                }
            }
            Report($"PAVEMENT missing={missing}/{total}");
            Check(total>=900 && missing<total*.01,"terrain cutting through the road");
        }

        static async Task CheckRoadClearance()
        {
            app.SetFieldSaveTestPause(true);
            double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=noon-Math.Floor(noon);
            CityMapLayer.PreviewEra=2;
            float unit=(float)(2*Math.PI/app.World.Width/site.Scale);
            await CentreOn(site.Location,unit*5f);
            await Wait(()=>demo.InStreets && demo.Streets.Paved && demo.Streets.StreetOpacity>.999f &&
                demo.Streets.HousesDrawn>0 && !nav.UsingShaderPreview,"ready street",100);
            await Frames(60);
            var street=demo.Streets;
            var link=demo.Roads.Links.Where(l=>(l.A.Key==site.Key || l.B.Key==site.Key) &&
                l.Road!=null && l.Road.SurveyRows>=2 && l.Road.IsPrinted && !demo.Roads.LinkUsesModernVehicles(l))
                .OrderByDescending(l=>l.Open).ThenByDescending(l=>l.Road.TotalLength).First();
            bool start=link.A.Key==site.Key;
            if(!link.Open && link.Plan==null)
            {
                link.Construction.Tick(app.World,100000,false);
                await Frames(32);
            }
            Check(link.Open,"no completed approach to test");
            float t=(float)Math.Min(.42,19*site.Scale/link.Road.TotalLength);
            if(!start)t=1-t;
            double prefix=link.DriveA?.Length>0?link.DriveA[link.DriveA.Length-1].End:0;
            var at=link.Road.At(t);
            Report($"LINK {link.A.Key}/{link.B.Key} length={link.Road.TotalLength/site.Scale:F2}m");
            // A test trip only, never written to world stocks or saves.
            var trip=new EC.OverlandDispatch{Id=9000048,PartySize=48,Kind=EC.OverlandDispatchKind.SuburbanMigration,
                FromName=link.A.Name,ToName=link.B.Name,FromSiteKey=link.A.Key,ToSiteKey=link.B.Key,UsesWagon=true};
            link.Dispatches.Add(trip);
            try
            {
                trip.Progress=(float)((prefix+t*link.Road.TotalLength)/link.TripLength);
                foreach(float ppm in new[]{6f,24f,48f,68f})
                {
                    nav.BeginTownView(at,ppm*unit,app.CalendarDay);
                    await Wait(()=>Mathf.Abs(nav.PixelsPerTile/unit-ppm)<.001f,"settle street zoom",5);
                    await Frames(15);
                    Shot($"wagon-{ppm}");
                    Check(link.DispatchActors.TryGetValue(trip.Id,out var model) && model && model.gameObject.activeInHierarchy,"migration model absent");
                    var centre=link.Road.RoadSection(t).centre;
                    Check(nav.TryTownSurface(at,out var ground,out var q),"ground absent");
                    var drift=Vector2.Distance(cam.WorldToScreenPoint(centre),cam.WorldToScreenPoint(ground));
                    float height=Vector3.Dot(centre-ground,q*Vector3.up)/site.Scale;
                    int count=VisiblePixels(model.GetComponentInChildren<MeshRenderer>(),(int)(ppm*5)).Count(b=>b);
                    Report($"CONTACT {ppm}ppm drift={drift:F3}px height={height:F4}m "+
                        $"visible={count} area={count/(ppm*ppm):F3} far={cam.farClipPlane}");
                    Check(drift<1.5f,"road strip floats above migration party");
                    Check(count>2*ppm*ppm,"pavement hides the handcart or driver");
                    if(ppm>=24)CheckRoadEdges(link.Road,t,start,ppm);
                    Check(nav.StreetCover.Covers(at,0),"grass exclusion missing on road");
                    Check(street.TryRoadBoard(link,out var sign),"missing destination post");
                    Check(!nav.StreetCover.Covers(site.Offset(sign),.22*nav.GroundMetre),"signpost in carriageway");
                }
                app.World.Day+=.5;
                await Frames(30);
                Shot("wagon-night");
                foreach(bool reverse in new[]{false,true})
                {
                    var clearance=street.TrunkSignClearance(app.World,link,reverse);
                    Report($"TRUNK reverse={reverse} clearance={clearance:F3}m");
                    Check(clearance>=.22,"post base overlaps trunk road");
                }
            }
            finally {link.Dispatches.Remove(trip);CityMapLayer.PreviewEra=-1;}
        }
    }
}
#endif
