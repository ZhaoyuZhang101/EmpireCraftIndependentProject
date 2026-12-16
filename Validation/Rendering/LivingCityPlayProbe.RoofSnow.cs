#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal float ProbeRoofSnow
        {
            get=>surface.GetFloat(RoofSnowId);
            set=>surface.SetFloat(RoofSnowId,value);
        }

        // The river ripples even between two immediate camera renders. Limit
        // observations to projected bounds of tagged faces actually submitted
        // by this winter village, including any adjoining district instances.
        internal bool[] ProbeRoofMask(int width,int height)
        {
            var mask=new bool[width*height];
            foreach(var group in groups)
            {
                var mesh=group.Key;
                if(group.Value.Count==0 || !mesh || !mesh.isReadable)continue;
                var uv=mesh.uv;
                bool Roof(Vector2 p)=>p.y is CityModernModels.RoofSurface or CityModernModels.ReedSurface;
                if(!uv.Any(Roof))continue;
                var points=mesh.vertices;
                var indices=mesh.triangles;
                foreach(var pose in group.Value)
                {
                    Vector2 Pixel(int i)=>frame.Screen(pose.MultiplyPoint3x4(points[indices[i]]));
                    for(int i=0;i<indices.Length;i+=3)
                    {
                        if(!Roof(uv[indices[i]]))continue;
                        var a=Pixel(i);var b=Pixel(i+1);var c=Pixel(i+2);
                        var lo=Vector2Int.FloorToInt(Vector2.Min(a,Vector2.Min(b,c)));
                        var hi=Vector2Int.CeilToInt(Vector2.Max(a,Vector2.Max(b,c)));
                        for(int y=Math.Max(0,lo.y-1);y<Math.Min(height,hi.y+1);y++)
                        for(int x=Math.Max(0,lo.x-1);x<Math.Min(width,hi.x+1);x++)mask[y*width+x]=true;
                    }
                }
            }
            return mask;
        }
    }

    public static partial class LivingCityPlayProbe
    {
        // Same frozen camera and command buffer, changing only the seasonal
        // roof uniform. Ground, sky, road, shadow casters and people stay put.
        static void CheckRoofSnow(LivingCitySurface city,Color32[] winter)
        {
            float saved=city.ProbeRoofSnow;
            FlatEcology.SampleSurfaceSeason(app.World,city.Site.Tile,app.World.Day,
                out _,out _,out float expected,out _);
            var roof=city.ProbeRoofMask(cam.pixelWidth,cam.pixelHeight);
            int changed=0,cooled=0,outside=0;
            try
            {
                city.ProbeRoofSnow=0;
                var dry=Shot("bend-thaw",true);
                for(int i=0;i<winter.Length;i++)
                {
                    if(winter[i].b-dry[i].b<=10)continue;
                    if(!roof[i]){outside++;continue;}
                    changed++;
                    if(winter[i].r-winter[i].b<dry[i].r-dry[i].b-10)cooled++;
                }
            }
            finally { city.ProbeRoofSnow=saved; }
            Report($"ROOF tile={city.Site.Tile} seasonal={expected:F4} material={saved:F4} blueGain={changed} cooled={cooled} outside={outside}");
            Check(Math.Abs(saved-expected)<.001f,"street cover disagrees with site season");
            Check(outside<winter.Length*.003,"unexpected snow outside exposed geometry");
            if(expected>.2f)
                Check(changed>1500 && cooled>1000 && changed<winter.Length/4,"season lost or whitened the street");

            bool Roof(Vector2 uv)=>uv.y is CityModernModels.RoofSurface or CityModernModels.ReedSurface;
            int variants=0,largest=0;
            foreach(string family in new[]{"Slavonic","Huaxia","Arab","Bantu"})
            for(int variant=0;variant<3;variant++)
            {
                var hut=CityModernModels.Hut(family,variant);
                var uv=hut.uv;
                var n=hut.normals;
                var ix=hut.triangles;
                Check(hut==CityModernModels.Hut(family,variant) && hut.subMeshCount==1 &&
                    hut.vertexCount<1200 && uv.Count(Roof)>=4,"uncached, oversized or bare hut "+hut.name);
                for(int i=0;i<ix.Length;i+=3)
                {
                    int a=ix[i],b=ix[i+1],c=ix[i+2];
                    Check(uv[a].y==uv[b].y && uv[a].y==uv[c].y && (!Roof(uv[a]) || n[a].y>.25f),
                        "wall or interpolated material token "+hut.name);
                }
                largest=Math.Max(largest,hut.vertexCount);variants++;
            }
            int homes=0;
            for(int era=1;era<=5;era++)
            foreach(bool near in new[]{false,true})
            {
                var house=CityStreetHouses.Build("Slavonic",era,CityBuildingKind.House,1,near);
                try
                {
                    var uv=house.uv;
                    Check(uv.Any(Roof) && uv.Any(p=>p.y<=-256),"missing roof or window key "+house.name);
                    homes++;
                }
                finally { UnityEngine.Object.Destroy(house); }
            }
            int controls=0;
            foreach(var part in new[]{RainPiece.Mantle,RainPiece.Hat,RainPiece.Umbrella,RainPiece.ClearCanopy})
            {
                var item=TownArchitecture.RainGear(part,RainCloth.Shell,5,true);
                try { Check(!item.uv.Any(Roof),"snow on "+part);controls++; }
                finally { UnityEngine.Object.Destroy(item); }
            }
            foreach(var other in new[]{CityModernModels.Hearth(),CityModernModels.Tree(1),CityModernModels.Kiln()})
            {
                Check(!other.uv.Any(Roof),"snow token on "+other.name);controls++;
            }
            Report($"ROOF styles=4 huts={variants} maxVertices={largest} homes={homes} isolated={controls}");
        }
    }
}
#endif
