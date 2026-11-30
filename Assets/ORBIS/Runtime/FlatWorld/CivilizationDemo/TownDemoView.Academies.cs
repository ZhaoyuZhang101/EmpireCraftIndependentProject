using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownDemoView
    {
        sealed class AcademyVenue
        {
            internal Transform Root;
            internal GameObject Compact, Detailed;
            internal TownMapRoad Entrance;
            internal PlanetLocation Location;
            internal Vector3 Up;
            internal TownBuildingShadows.Caster Shadow;
            internal TownArchitecture.AcademyStyle Style;
            internal int Level;
            internal long AcademyId;
            internal AW3SchoolDebateRecord Debate;
            internal string Title, Subtitle;
            internal System.Action Open;
        }

        readonly List<AcademyVenue> venues = new();
        readonly List<AW3AcademyRecord> cityAcademies = new();
        int academyMonth = -1, academyCount = -1, debateCount = -1;
        float venueAngle;
        WorldData venueWorld;

        void RefreshAcademyPlot(FlatScrollNavigator nav, bool detailed, TownBuildingShadows shadows)
        {
            if (Site.Village) return;
            var world=Site.City?.World;
            var schools=world?.AW3?.Schools;
            if (!AW3Systems.Enabled || schools==null || Site.City.Alive!=true)
            {
                if (venues.Count>0) ReleaseAcademies();
                academyMonth=-1;
                return;
            }
            if (academyMonth!=world.Month || academyCount!=schools.Academies.Count || debateCount!=schools.Debates.Count)
            {
                academyMonth=world.Month; academyCount=schools.Academies.Count; debateCount=schools.Debates.Count;
                cityAcademies.Clear();
                foreach (var academy in schools.Academies)
                    if (academy!=null && academy.CityId==Site.Key && academy.FoundedMonth<=world.Month) cityAcademies.Add(academy);
                cityAcademies.Sort((a,b)=>a.AcademyId.CompareTo(b.AcademyId));
                var parcels=Town.AcademyParcels;
                int count=Mathf.Min(cityAcademies.Count,parcels.Length);
                for (int i=venues.Count-1;i>=count;i--) { RemoveVenue(venues[i]); venues.RemoveAt(i); }
                for (int i=0;i<count;i++)
                {
                    var academy=cityAcademies[i]; var parcel=parcels[i];
                    if (i==venues.Count)
                    {
                        var loc=Site.Offset(parcel.Center);
                        var path=new TownMapRoad(Root,venueWorld,new[]{Site.Offset(parcel.Street),Site.Offset(parcel.Door)},venueAngle,.32f*tilesPerMetre);
                        path.SetDistrict(TownDistrict.Education);
                        venues.Add(new AcademyVenue {Root=Child(Root,academy.Name),Location=loc,Up=GeographicUp(loc),Entrance=path});
                    }
                    var venue=venues[i];
                    var style=TownArchitecture.ResolveAcademyStyle(academy.ArchitectureFamily,academy.CivCircle);
                    int level=Mathf.Clamp(academy.Level,1,TownArchitecture.AcademyTierCount);
                    if (venue.Level!=level || venue.Style!=style)
                    {
                        Retire(venue.Detailed); Retire(venue.Compact); venue.Detailed=venue.Compact=null;
                    }
                    venue.Root.name=academy.Name; venue.Style=style; venue.Level=level; venue.AcademyId=academy.AcademyId;
                    venue.Debate=AW3SchoolAdapter.GetActiveAcademyDebate(world,Site.Key,academy.AcademyId);
                    if (venue.Debate!=null)
                    {
                        var d=venue.Debate;
                        venue.Title=d.TopicName+" · "+d.FirstSpeakerName+" × "+d.SecondSpeakerName;
                        venue.Subtitle=d.AcademyName+" · 点击入殿观辩";
                    }
                }
            }
            for (int i=0;i<venues.Count;i++)
            {
                var venue=venues[i];
                venue.Entrance.Refresh(nav);
                if (!Place(venue.Root,nav,venue.Location,Site.Scale)) continue;
                venue.Root.rotation*=Quaternion.Euler(0,Town.AcademyParcels[i].Yaw,0);
                if (detailed && !venue.Detailed) venue.Detailed=MakeVenue(venue,false);
                if (!detailed && !venue.Compact) venue.Compact=MakeVenue(venue,true);
                Show(venue.Detailed,detailed); Show(venue.Compact,!detailed);
                shadows.Draw(ref venue.Shadow,detailed?venue.Detailed:venue.Compact,venue.Up,1,1);
            }
        }

        static GameObject MakeVenue(AcademyVenue venue,bool simplified)
        {
            var go=TownArchitecture.Academy(venue.Root,venue.Style,venue.Level,simplified);
            var bounds=go.GetComponentInChildren<MeshFilter>().sharedMesh.bounds;
            float halfX=Mathf.Max(Mathf.Abs(bounds.min.x),Mathf.Abs(bounds.max.x)), halfZ=Mathf.Max(Mathf.Abs(bounds.min.z),Mathf.Abs(bounds.max.z));
            go.transform.localScale=Vector3.one*Mathf.Min(.85f,2.10f/halfX,1.58f/halfZ);
            TownArchitecture.SetBuildProgress(go,1,venue.Up);
            return go;
        }

        internal void PinAcademyDebates(Camera camera,TownDemoHud hud,FlatWorldApp host)
        {
            foreach (var venue in venues)
            {
                var debate=venue.Debate;
                if (debate==null || !TryRoof(venue,camera,out var screen)) continue;
                venue.Open ??= () =>
                    {
                        var current=venue.Debate;
                        if (current!=null && AW3SchoolAdapter.GetActiveAcademyDebate(Site.City.World,Site.Key,venue.AcademyId)==current)
                            host.OpenAcademyInterior(current);
                    };
                hud.PinDebateBubble(debate,venue.Title,venue.Subtitle,screen,venue.Open);
            }
        }

        static bool TryRoof(AcademyVenue venue,Camera camera,out Vector2 screen)
        {
            screen=default;
            var model=venue.Detailed && venue.Detailed.activeInHierarchy ? venue.Detailed : venue.Compact;
            if (!camera || !model || !model.activeInHierarchy) return false;
            var mesh=model.GetComponentInChildren<MeshFilter>();
            var roof=mesh.transform.TransformPoint(new Vector3(0,mesh.sharedMesh.bounds.max.y+.18f,0));
            var point=camera.WorldToScreenPoint(roof);
            screen=point;
            return point.z>0 && camera.pixelRect.Contains(screen);
        }

        internal bool TryGetAcademyLocation(long id,out PlanetLocation location)
        {
            foreach (var venue in venues) if (venue.AcademyId==id) { location=venue.Location; return true; }
            location=default; return false;
        }

        internal AW3SchoolDebateRecord HitAcademyDebate(Camera camera,Vector2 screen)
        {
            var ray=camera.ScreenPointToRay(screen);
            float nearest=float.PositiveInfinity; AW3SchoolDebateRecord selected=null;
            foreach (var venue in venues)
            {
                var model=InDetail ? venue.Detailed : venue.Compact;
                if (venue.Debate==null || !model || !model.activeInHierarchy) continue;
                var mesh=model.GetComponentInChildren<MeshFilter>();
                var frame=mesh.transform;
                var localRay=new Ray(frame.InverseTransformPoint(ray.origin),frame.InverseTransformVector(ray.direction).normalized);
                if (!mesh.sharedMesh.bounds.IntersectRay(localRay,out float entry)) continue;
                float distance=(frame.TransformPoint(localRay.GetPoint(entry))-ray.origin).sqrMagnitude;
                if (distance<nearest) { nearest=distance; selected=venue.Debate; }
            }
            return selected;
        }

        static void Retire(GameObject go) { if(go) { go.SetActive(false); Object.Destroy(go); } }
        static void RemoveVenue(AcademyVenue venue) { venue.Entrance.Dispose(); Retire(venue.Root.gameObject); }
        void ReleaseAcademies() { foreach(var venue in venues) RemoveVenue(venue); venues.Clear(); }
    }
}
