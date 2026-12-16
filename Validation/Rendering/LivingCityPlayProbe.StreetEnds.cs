// The live island has more visible settlements than full street beds.
// Check the last rendered sheet on each side and sample the actual mouths,
// independent of which farm is the fourth retained plan after a camera move.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static void SurveyStreetEnds(TownSite[] sites,int level,Color32[] image)
        {
            var maps=demo.CityMaps;
            var visible=new Dictionary<int,TownSite>();
            int w=cam.pixelWidth,h=cam.pixelHeight,matched=0,mixed=0;
            var samples=new List<(Material ink,Vector4 ends,Vector2 at,Vector2 into,Vector2 back,string label)>();
            foreach(var owner in sites)
            {
                int id=owner.Key;
                float weight=maps.StreetFade(id,maps.Access(id));
                if(weight>=0)visible[id]=owner;
                Report($"SHEET {level} id={id} near={maps.NearSizeOf(id)} plan={maps.StreetPlan(id)!=null} fade={weight:F3}");
            }
            foreach(var line in demo.Roads.ValidationApproaches())
            {
                if(!visible.TryGetValue(line.a,out var a) || !visible.TryGetValue(line.b,out var b))continue;
                var strip=line.strip;
                var ink=strip.ValidationMapInk;
                if(!ink || !ink.enabled || !strip.IsPrinted || strip.WorksiteScale>0)continue;
                var mat=ink.sharedMaterial;
                if(mat.GetFloat("_RoadHasCrossings")>.5f ||
                    strip.Style is TownMapRoad.SurfaceStyle.Expressway or TownMapRoad.SurfaceStyle.LightRail or TownMapRoad.SurfaceStyle.Railway)
                    continue;
                var ends=mat.GetVector("_CityStreetEnds");
                float x=maps.StreetFade(line.a,maps.Access(line.a)),y=maps.StreetFade(line.b,maps.Access(line.b));
                Check(ends.z>0 && Mathf.Abs(x-ends.x)<.0001f && Mathf.Abs(y-ends.y)<.0001f,
                    $"incorrect street fades {line.a}/{line.b} {ends} expected {x:F3}/{y:F3}");
                matched++;
                if(Mathf.Abs(x-y)<.35f)continue;
                mixed++;
                var owner=x<y?a:b;
                if(!owner.Village || Mathf.Min(x,y)>.01f)continue;
                var mouth=strip.At(x<y?0:1);
                var local=owner.LocalMetres(mouth);
                foreach(var tip in maps.Access(owner.Key).Ends)
                {
                    if((local-new Vector2((float)tip.Point.X,(float)tip.Point.Y)).sqrMagnitude>.04f)continue;
                    if(!nav.TryProjectLocationToScreen(mouth,out var p) ||
                        !nav.TryProjectLocationToScreen(tip.World(owner,-2),out var into) ||
                        !nav.TryProjectLocationToScreen(strip.At(x<y?.09f:.91f),out var back) ||
                        p.x<6 || p.y<6 || p.x>w-6 || p.y>h-6)break;
                    samples.Add((mat,ends,p,into,back,$"{line.a}/{line.b} kind={tip.Kind} xy={p.x:F1},{h-p.y:F1}"));
                    break;
                }
            }
            // Same frame, same rain, cars and camera. Remove only the two-end
            // profile for the control and restore every binding before checks.
            var jumps=new List<float>();
            var controls=new List<float>();
            if(samples.Count>0)
            {
                Color32[] control;
                try
                {
                    foreach(var s in samples)s.ink.SetVector("_CityStreetEnds",Vector4.zero);
                    control=Shot(null,true);
                }
                finally
                {
                    foreach(var s in samples)s.ink.SetVector("_CityStreetEnds",s.ends);
                }
                foreach(var s in samples)
                {
                    float paper=Centre(image,s.at,s.into),ribbon=Centre(image,s.at,s.back);
                    float before=Mathf.Abs(Centre(control,s.at,s.into)-Centre(control,s.at,s.back));
                    float jump=Mathf.Abs(paper-ribbon);
                    controls.Add(before);
                    jumps.Add(jump);
                    Report($"MOUTH {level} {s.label} paper={paper:F1} road={ribbon:F1} control={before:F1} jump={jump:F1}");
                }
            }
            float median=Median(jumps),baseline=Median(controls);
            Report($"STREET-ENDS {level} matched={matched} mixed={mixed} measured={jumps.Count} control={baseline:F1} median={median:F1}");
            Check(matched>0,"no surveyed island street material checked");
            if(level==109)
                Check(mixed>0 && jumps.Count>0 && median<=15 && median<=baseline+1,
                    "missing or discoloured street-to-paper village entrance");

            static float Median(List<float> values)
            {
                if(values.Count==0)return 0;
                values.Sort();
                return (values[(values.Count-1)/2]+values[values.Count/2])*.5f;
            }

            // A three-pixel median rejects a passing drop or a painted kerb.
            float Centre(Color32[] pixels,Vector2 origin,Vector2 to)
            {
                var axis=(to-origin).normalized;
                var side=new Vector2(-axis.y,axis.x);
                float Sample(int n)
                {
                    var at=origin+axis*2.5f+side*n;
                    var c=pixels[Mathf.FloorToInt(at.y)*w+Mathf.FloorToInt(at.x)];
                    return c.r*.2126f+c.g*.7152f+c.b*.0722f;
                }
                float a=Sample(-1),b=Sample(0),c=Sample(1);
                return a+b+c-Mathf.Min(a,Mathf.Min(b,c))-Mathf.Max(a,Mathf.Max(b,c));
            }
        }
    }
}
#endif
