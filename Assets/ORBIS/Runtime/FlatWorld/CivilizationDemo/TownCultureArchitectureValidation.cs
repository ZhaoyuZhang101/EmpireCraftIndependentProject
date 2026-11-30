#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Orbis.Flat;
using Orbis.Planet;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Orbis.Editor
{
    // Runtime assembly access lets the baker use the production tile address and footprint.
    public static class TownCultureArchitectureValidation
    {
        const string AtlasPath = "Assets/ORBIS/Resources/ORBIS/CivilizationDemo/RegionalRoofs.png";
        const string SheetPath = "ValidationOutput/TownCultureArchitecture/architecture.png";
        const string HouseSheetPath = "ValidationOutput/TownCultureArchitecture/houses.png";
        const int Tile = TownArchitecture.RegionalTilePixels;
        const int Width = Tile * TownArchitecture.RegionalColumns;
        const int Height = Tile * TownArchitecture.RegionalBankRows * 2;
        const int Label = 96, CellW = 128, CellH = 86, Header = 25, HouseW = 185, HouseH = 125;

        static string[] Families()
        {
            const string root = "Assets/EmpireCraft/Data/Locales/Cultures";
            return Directory.GetDirectories(root,"Culture_*").Where(d=>File.Exists(Path.Combine(d,"CultureRule.jsonc")))
                .Select(d=>Path.GetFileName(d).Substring(8)).OrderBy(s=>s,StringComparer.Ordinal)
                .Concat(new[]{"nomad_winter","Neutral"}).ToArray();
        }

        [MenuItem("Tools/ORBIS/Civilization/Rebake cultural roof atlas")]
        public static void Bake()
        {
            Inspect(true);
            AssetDatabase.ImportAsset(AtlasPath,ImportAssetOptions.ForceSynchronousImport);
            Run();
        }

        [MenuItem("Tools/ORBIS/Civilization/Validate cultural buildings")]
        public static void Run() => Inspect(false);

        static void Inspect(bool bake)
        {
            var holder = new GameObject("Culture building inspection") { hideFlags = HideFlags.HideAndDontSave };
            holder.SetActive(false);
            Texture2D saved = null;
            try
            {
                string[] families=Families();
                var kinds=(TownBuildingKind[])Enum.GetValues(typeof(TownBuildingKind));
                int sheetWidth=Label+CellW*kinds.Length, sheetHeight=Header+CellH*families.Length;
                var sheet=new Color32[sheetWidth*sheetHeight];
                int houseWidth=Label+HouseW*TownArchitecture.HouseForms, houseHeight=Header+HouseH*families.Length;
                var houseSheet=new Color32[houseWidth*houseHeight];
                var atlas=bake ? new Color32[Width*Height] : null;
                var addresses=new HashSet<int>();
                var plans=new HashSet<ulong>();
                var silhouettes=new HashSet<ulong>[kinds.Length];
                for(int k=0;k<kinds.Length;k++) silhouettes[k]=new HashSet<ulong>();
                Color32[] shipped=null;
                if (!bake)
                {
                    saved=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
                    if (!saved.LoadImage(File.ReadAllBytes(AtlasPath)) || saved.width!=Width || saved.height!=Height)
                        throw new InvalidDataException("Unexpected dimensions in "+AtlasPath);
                    shipped=saved.GetPixels32();
                }
                var background=new Color32(38,43,47,255);
                for(int i=0;i<sheet.Length;i++) sheet[i]=background;
                for(int i=0;i<houseSheet.Length;i++) houseSheet[i]=background;
                DrawName(sheet,sheetWidth,7,sheetHeight-16,"CULTURE");
                DrawName(houseSheet,houseWidth,7,houseHeight-16,"CULTURE");
                for(int h=0;h<TownArchitecture.HouseForms;h++)
                    DrawName(houseSheet,houseWidth,Label+h*HouseW+8,houseHeight-16,"COTTAGE "+(char)('A'+h));
                for(int k=0;k<kinds.Length;k++)
                    DrawName(sheet,sheetWidth,Label+k*CellW+8,sheetHeight-16,kinds[k].ToString());

                for(int f=0;f<families.Length;f++)
                {
                    string family=families[f]; int bottom=sheetHeight-Header-(f+1)*CellH;
                    int houseBottom=houseHeight-Header-(f+1)*HouseH;
                    var previousCoverage=new Color32[TownArchitecture.HouseForms][];
                    var previousHeights=new Color32[TownArchitecture.HouseForms][];
                    Color32 row=(f&1)==0 ? new Color32(55,60,62,255) : new Color32(48,53,56,255);
                    for(int i=bottom*sheetWidth;i<(bottom+CellH-1)*sheetWidth;i++)
                        sheet[i]=row;
                    for(int i=houseBottom*houseWidth;i<(houseBottom+HouseH-1)*houseWidth;i++) houseSheet[i]=row;
                    DrawName(sheet,sheetWidth,7,bottom+CellH/2-3,family);
                    DrawName(houseSheet,houseWidth,7,houseBottom+HouseH/2-3,family);
                    for(int column=0;column<kinds.Length+TownArchitecture.HouseForms-1;column++)
                    {
                        int variant=Mathf.Max(0,column-kinds.Length+1);
                        var kind=variant==0 ? kinds[column] : TownBuildingKind.Cottage;
                        int k=(int)kind;
                        int tile=TownArchitecture.RegionalTileIndex(kind,family,variant);
                        if (tile<0 || tile>=TownArchitecture.RegionalColumns*TownArchitecture.RegionalBankRows || !addresses.Add(tile))
                            throw new Exception("Invalid or repeated culture tile: "+family+" "+kind+" "+variant);
                        int tileX=tile%TownArchitecture.RegionalColumns*Tile, tileY=tile/TownArchitecture.RegionalColumns*Tile;
                        GameObject near=TownArchitecture.Building(holder.transform,kind,false,family,variant);
                        GameObject far=TownArchitecture.Building(holder.transform,kind,true,family,variant);
                        try
                        {
                            Mesh close=near.GetComponent<MeshFilter>().sharedMesh, compact=far.GetComponent<MeshFilter>().sharedMesh;
                            VerifyMesh(close); VerifyMesh(compact);
                            if (close.vertexCount<=compact.vertexCount || !silhouettes[k].Add(GeometryHash(compact)))
                                throw new Exception("Missing geometric variation or close detail: "+close.name);
                            if (near.GetComponent<Renderer>().shadowCastingMode != ShadowCastingMode.On ||
                                !near.GetComponent<Renderer>().receiveShadows || near.GetComponent<Renderer>().sharedMaterial != far.GetComponent<Renderer>().sharedMaterial)
                                throw new Exception("Town lighting/material mismatch: "+close.name);
                            Raster top=Raster.Plan(compact,Tile,4);
                            BakeTile(top,out var albedo,out var normal);
                            if (kind==TownBuildingKind.Cottage)
                            {
                                VerifyHouseBounds(close); VerifyHouseBounds(compact);
                                for(int h=0;h<variant;h++)
                                    VerifyHouseDifference(family,h,variant,previousCoverage[h],previousHeights[h],albedo,normal);
                                previousCoverage[variant]=albedo; previousHeights[variant]=normal;
                                if (!bake)
                                {
                                    var repeat=variant==0 ? TownArchitecture.Building(holder.transform,kind,true,family) :
                                        TownArchitecture.Building(holder.transform,kind,true,family,variant);
                                    try
                                    {
                                        if (repeat.GetComponent<MeshFilter>().sharedMesh!=compact)
                                            throw new Exception("Unshared cottage mesh: "+compact.name);
                                    }
                                    finally { Object.DestroyImmediate(repeat); }
                                    Raster.Portrait(close,HouseW-8,HouseH-8,2).DrawPortrait(houseSheet,houseWidth,Label+variant*HouseW+4,houseBottom+4);
                                }
                            }
                            ulong plan=14695981039346656037UL;
                            for(int pixel=0;pixel<albedo.Length;pixel++)
                                plan=unchecked((plan^(uint)(albedo[pixel].a | normal[pixel].a<<8))*1099511628211UL);
                            if (!plans.Add(plan)) throw new Exception("Repeated regional silhouette and height: "+compact.name);
                            int painted=0,differences=0;
                            for (int y=0;y<Tile;y++)
                                for (int x=0;x<Tile;x++)
                                {
                                    int src=y*Tile+x, dst=(tileY+y)*Width+tileX+x, upper=dst+Width*Height/2;
                                    if (albedo[src].a>0) painted++;
                                    if (bake) { atlas[dst]=albedo[src]; atlas[upper]=normal[src]; }
                                    else if (!Matches(shipped[dst],albedo[src]) || !Matches(shipped[upper],normal[src]))
                                        differences++;
                                }
                            if (painted<24 || differences>Tile*Tile*.013f)
                                throw new Exception($"Stale roof tile {tile} for {compact.name}, coverage={painted} differing pixels={differences}");
                            if (!bake && variant==0)
                                Raster.Portrait(close,CellW-6,CellH-6,2).DrawPortrait(sheet,sheetWidth,Label+k*CellW+3,bottom+3);
                            if (!bake && SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null)
                            {
                                var roof=TownArchitecture.RegionalRoof(holder.transform,kind,new PlanetLocation(.13,.22),family,variant);
                                if (!roof) throw new Exception("Missing regional shader or atlas: "+compact.name);
                                var uv=roof.GetComponent<MeshFilter>().sharedMesh.uv;
                                var block=new MaterialPropertyBlock(); roof.GetComponent<Renderer>().GetPropertyBlock(block);
                                if (Mathf.Abs(uv[0].x-tileX/(float)Width)>.00001f || Mathf.Abs(uv[0].y-tileY/(float)Height)>.00001f ||
                                    block.GetVector("_RoofRadial").w+.001f<compact.bounds.max.y)
                                    throw new Exception("Invalid regional coordinates or shadow ceiling: "+compact.name);
                                Object.DestroyImmediate(roof);
                            }
                        }
                        finally { Object.DestroyImmediate(near); Object.DestroyImmediate(far); }
                    }
                }
                if (bake) Save(AtlasPath,Width,Height,atlas);
                else
                {
                    CheckAlias("persia","Persepolis"); CheckAlias("yurt","Youmu"); CheckAlias("nomad","Youmu");
                    CheckAlias("woodland","Ojibwe"); CheckAlias("Nvzhen","Manzhou"); CheckAlias("Culture_华夏","Huaxia");
                    CheckAlias(null,"Neutral"); CheckAlias("unlisted-family","Neutral"); CheckAlias("Huaxia"," HUAXIA ");
                    VerifyHouseAssignments();
                    Save(SheetPath,sheetWidth,sheetHeight,sheet);
                    Save(HouseSheetPath,houseWidth,houseHeight,houseSheet);
                    Debug.Log($"Cultural buildings PASS | {families.Length} styles, {families.Length*TownArchitecture.HouseForms} houses, {addresses.Count*2} model meshes, {addresses.Count} verified roof tiles | {Path.GetFullPath(SheetPath)} | {Path.GetFullPath(HouseSheetPath)}");
                }
            }
            finally { if (saved) Object.DestroyImmediate(saved); Object.DestroyImmediate(holder); }
        }

        static void CheckAlias(string alias,string key)
        {
            if (TownArchitecture.RegionalTileIndex(TownBuildingKind.Hall,alias) != TownArchitecture.RegionalTileIndex(TownBuildingKind.Hall,key))
                throw new Exception("Unexpected architecture alias "+alias);
            for(int h=0;h<TownArchitecture.HouseForms;h++)
                if (TownArchitecture.RegionalTileIndex(TownBuildingKind.Cottage,alias,h)!=TownArchitecture.RegionalTileIndex(TownBuildingKind.Cottage,key,h))
                    throw new Exception("Unexpected house alias "+alias);
        }

        static void VerifyHouseAssignments()
        {
            var permutations=new HashSet<int>();
            for(int key=-32;key<=32;key++)
            {
                int a=TownArchitecture.HouseVariant(key,0), b=TownArchitecture.HouseVariant(key,1), c=TownArchitecture.HouseVariant(key,2);
                if (a==b || b==c || a==c || a!=TownArchitecture.HouseVariant(key,3)) throw new Exception("Repeated house at site "+key);
                permutations.Add(100*a+10*b+c);
            }
            if (permutations.Count!=6) throw new Exception("Missing cottage permutations");
            foreach (bool village in new[]{true,false})
            {
                int key=village ? -771 : 284;
                var town=new TownSettlement("House survey",Vector2.zero,true,village,key);
                for(byte plan=0;plan<=2;plan++)
                {
                    town.RestoreLayout(true,plan);
                    var assigned=new HashSet<int>(); int ordinal=0;
                    foreach(var lot in town.Lots)
                        if (lot.Kind==TownBuildingKind.Cottage && !assigned.Add(TownArchitecture.HouseVariant(key,ordinal++)))
                            throw new Exception("Duplicate dwelling in layout "+plan);
                    if (assigned.Count!=(village?2:3)) throw new Exception("Unsampled residential lot in layout "+plan);
                }
            }
        }

        static void VerifyHouseBounds(Mesh mesh)
        {
            var lot=new TownSettlement.Lot(TownBuildingKind.Cottage,"",0,0,1);
            Rect surveyed=TownAstarNavigation.Footprint(lot);
            Bounds bounds=mesh.bounds;
            if (bounds.max.y>3.75f || bounds.min.x<surveyed.xMin || bounds.max.x>surveyed.xMax ||
                bounds.min.z<surveyed.yMin || bounds.max.z>surveyed.yMax)
                throw new Exception("Cottage outside surveyed lot: "+mesh.name+" "+bounds);
            const float radius=.18f;
            foreach(var v in mesh.vertices)
                if (v.y<.85f && (v.x-radius<surveyed.xMin || v.x+radius>surveyed.xMax || v.z-radius<surveyed.yMin || v.z+radius>surveyed.yMax))
                    throw new Exception("Cottage intrudes into a walking lane: "+mesh.name+" "+v);
            for(int i=0;i<TownSettlement.MaxCrew;i++)
                if (TownSettlement.Door(lot,i).y+radius>bounds.min.z)
                    throw new Exception("Cottage intrudes into its door queue: "+mesh.name);
        }

        static void VerifyHouseDifference(string family,int first,int second,Color32[] coverA,Color32[] heightA,Color32[] coverB,Color32[] heightB)
        {
            int occupied=0, changed=0;
            for(int i=0;i<coverA.Length;i++)
            {
                if (coverA[i].a==0 && coverB[i].a==0) continue;
                occupied++;
                if (Mathf.Abs(coverA[i].a-coverB[i].a)>96 || Mathf.Abs(heightA[i].a-heightB[i].a)>14) changed++;
            }
            if (changed<occupied*.20f)
                throw new Exception($"Similar house masses in {family} {first}/{second}: {changed}/{occupied} roof pixels");
        }

        static bool Matches(Color32 a, Color32 b)
        {
            // The transparent gutter extends only pigment and normal RGB for mip filtering.
            if (a.a==0 && b.a==0) return true;
            return Mathf.Abs(a.a-b.a)<=3 && Mathf.Abs(a.r-b.r)<=4 && Mathf.Abs(a.g-b.g)<=4 && Mathf.Abs(a.b-b.b)<=4;
        }

        static void VerifyMesh(Mesh mesh)
        {
            var bounds=mesh.bounds;
            if (bounds.min.y < -.04f || bounds.max.y > TownArchitecture.RegionalHeightMetres ||
                Mathf.Max(Mathf.Abs(bounds.min.x),Mathf.Abs(bounds.max.x),Mathf.Abs(bounds.min.z),Mathf.Abs(bounds.max.z)) >= TownArchitecture.RegionalTileMetres*.5f ||
                mesh.subMeshCount!=1 || mesh.vertexCount!=mesh.colors32.Length || mesh.vertexCount!=mesh.normals.Length)
                throw new Exception("Invalid mesh bounds or streams: "+mesh.name+" "+bounds);
            Vector3[] vs=mesh.vertices; Vector2[] uv=mesh.uv;
            if (uv.Length!=vs.Length) throw new Exception("Missing build-progress stream: "+mesh.name);
            for (int i=0;i<vs.Length;i++)
            {
                float expected=.0005f+(vs[i].y-bounds.min.y)*.999f/bounds.size.y;
                if (float.IsNaN(vs[i].x+vs[i].y+vs[i].z) || Mathf.Abs(uv[i].x-expected)>.001f)
                    throw new Exception("Invalid construction height: "+mesh.name);
            }
        }

        static ulong GeometryHash(Mesh mesh)
        {
            ulong hash=14695981039346656037UL;
            foreach (Vector3 v in mesh.vertices)
                for(int j=0;j<3;j++) hash=unchecked((hash^(uint)Mathf.RoundToInt(v[j]*1000))*1099511628211UL);
            return hash;
        }

        static void Save(string path,int width,int height,Color32[] pixels)
        {
            var texture=new Texture2D(width,height,TextureFormat.RGBA32,false,true);
            try
            {
                texture.SetPixels32(pixels); texture.Apply(false);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path,texture.EncodeToPNG());
            }
            finally { Object.DestroyImmediate(texture); }
        }

        // A CPU rasterizer keeps the shipping atlas reproducible in batch mode. The
        // stored normals are object-space face normals and the height bank is coverage-weighted.
        sealed class Raster
        {
            public readonly int width,height,samples;
            public readonly Color32[] pigment;
            public readonly Vector3[] normal;
            public readonly float[] depth;

            Raster(Mesh mesh,int w,int h,int samples,Vector3 right,Vector3 up,Vector3 eye,Vector3 center,float scale)
            {
                this.samples=samples; width=w*samples; height=h*samples;
                pigment=new Color32[width*height]; normal=new Vector3[pigment.Length]; depth=new float[pigment.Length];
                for(int i=0;i<depth.Length;i++) depth[i]=float.NegativeInfinity;
                Vector3[] vertices=mesh.vertices,normals=mesh.normals; Color32[] colors=mesh.colors32;
                int[] triangles=mesh.triangles;
                for(int i=0;i<vertices.Length;i++)
                {
                    Vector3 v=vertices[i]-center;
                    vertices[i]=new Vector3(width*.5f+Vector3.Dot(v,right)*scale*samples,
                        height*.5f+Vector3.Dot(v,up)*scale*samples,Vector3.Dot(v,eye));
                }
                for(int i=0;i<triangles.Length;i+=3)
                {
                    int first=triangles[i];
                    if (Vector3.Dot(normals[first],eye)<.0001f) continue;
                    Vector3 a=vertices[first],b=vertices[triangles[i+1]],c=vertices[triangles[i+2]];
                    float ax=b.x-a.x, ay=b.y-a.y, bx=c.x-a.x, by=c.y-a.y, det=ax*by-ay*bx;
                    if (Mathf.Abs(det)<.00001f) continue;
                    int x0=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.x,Mathf.Min(b.x,c.x))));
                    int y0=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.y,Mathf.Min(b.y,c.y))));
                    int x1=Mathf.Min(width-1,Mathf.CeilToInt(Mathf.Max(a.x,Mathf.Max(b.x,c.x))));
                    int y1=Mathf.Min(height-1,Mathf.CeilToInt(Mathf.Max(a.y,Mathf.Max(b.y,c.y))));
                    for(int y=y0;y<=y1;y++)
                        for(int x=x0;x<=x1;x++)
                        {
                            float dx=x+.5f-a.x,dy=y+.5f-a.y;
                            float u=(dx*by-dy*bx)/det, v=(ax*dy-ay*dx)/det;
                            if (u<-.00001f || v<-.00001f || u+v>1.00001f) continue;
                            float z=a.z+u*(b.z-a.z)+v*(c.z-a.z); int idx=y*width+x;
                            if (z<=depth[idx]) continue;
                            depth[idx]=z; pigment[idx]=colors[first]; normal[idx]=normals[first];
                        }
                }
            }

            public static Raster Plan(Mesh mesh,int pixels,int samples) =>
                new Raster(mesh,pixels,pixels,samples,Vector3.right,Vector3.forward,Vector3.up,Vector3.zero,
                    pixels/TownArchitecture.RegionalTileMetres);

            public static Raster Portrait(Mesh mesh,int w,int h,int samples)
            {
                Vector3 eye=new Vector3(.62f,.65f,-1).normalized;
                Vector3 right=Vector3.Cross(Vector3.up,-eye).normalized;
                Vector3 up=Vector3.Cross(-eye,right).normalized;
                float minX=float.MaxValue,minY=float.MaxValue,maxX=float.MinValue,maxY=float.MinValue;
                foreach (Vector3 v in mesh.vertices)
                {
                    float x=Vector3.Dot(v,right),y=Vector3.Dot(v,up);
                    minX=Mathf.Min(minX,x); maxX=Mathf.Max(maxX,x); minY=Mathf.Min(minY,y); maxY=Mathf.Max(maxY,y);
                }
                float scale=Mathf.Min((w-8)/(maxX-minX),(h-8)/(maxY-minY));
                return new Raster(mesh,w,h,samples,right,up,eye,right*((minX+maxX)*.5f)+up*((minY+maxY)*.5f),scale);
            }

            public void DrawPortrait(Color32[] dest,int stride,int left,int bottom)
            {
                Vector3 sun=new Vector3(-.45f,.83f,-.58f).normalized;
                int count=samples*samples;
                for(int y=0;y<height/samples;y++)
                    for(int x=0;x<width/samples;x++)
                    {
                        int at=(bottom+y)*stride+left+x;
                        Color32 bg=dest[at]; float r=0,g=0,b=0;
                        for(int sy=0;sy<samples;sy++)
                            for(int sx=0;sx<samples;sx++)
                            {
                                int k=(y*samples+sy)*width+x*samples+sx;
                                if (pigment[k].a==0) { r+=bg.r; g+=bg.g; b+=bg.b; continue; }
                                float light=.57f+.43f*Mathf.Max(0,Vector3.Dot(normal[k],sun))+.07f*Mathf.Max(0,normal[k].y);
                                r+=pigment[k].r*light; g+=pigment[k].g*light; b+=pigment[k].b*light;
                            }
                        dest[at]=new Color32(Byte(r/count),Byte(g/count),Byte(b/count),255);
                    }
            }
        }

        static byte Byte(float value) => (byte)Mathf.Clamp(Mathf.RoundToInt(value),0,255);

        static void BakeTile(Raster raster,out Color32[] color,out Color32[] surface)
        {
            int n=raster.width/raster.samples,sub=raster.samples,total=sub*sub;
            color=new Color32[n*n]; surface=new Color32[n*n]; var edge=new Queue<int>();
            var seen=new bool[n*n];
            for (int y=0;y<n;y++)
                for (int x=0;x<n;x++)
                {
                    int hits=0,idx=y*n+x; Vector3 rgb=Vector3.zero,normal=Vector3.zero; float height=0;
                    for(int sy=0;sy<sub;sy++)
                        for(int sx=0;sx<sub;sx++)
                        {
                            int sample=(y*sub+sy)*raster.width+x*sub+sx;
                            Color32 c=raster.pigment[sample];
                            if (c.a==0) continue;
                            ++hits; rgb+=new Vector3(c.r,c.g,c.b);
                            normal+=raster.normal[sample]; height+=raster.depth[sample];
                        }
                    if (hits==0) continue;
                    rgb/=hits; normal=normal.normalized;
                    color[idx]=new Color32(Byte(rgb.x),Byte(rgb.y),Byte(rgb.z),Byte(255f*hits/total));
                    surface[idx]=new Color32(Byte((normal.x+1)*127.5f),Byte((normal.y+1)*127.5f),Byte((normal.z+1)*127.5f),
                        Byte(255*height/(TownArchitecture.RegionalHeightMetres*total)));
                    seen[idx]=true; edge.Enqueue(idx);
                }
            // Extend the edge pigment without altering coverage. This also protects lower mip levels.
            while (edge.Count>0)
            {
                int src=edge.Dequeue(),x=src%n,y=src/n;
                for(int side=0;side<4;side++)
                {
                    int nx=x+(side==0?-1:side==1?1:0),ny=y+(side==2?-1:side==3?1:0);
                    if ((uint)nx>=n || (uint)ny>=n) continue;
                    int dst=ny*n+nx;
                    if (seen[dst]) continue;
                    Color32 c=color[src],s=surface[src]; c.a=s.a=0;
                    color[dst]=c; surface[dst]=s; seen[dst]=true; edge.Enqueue(dst);
                }
            }
        }

        // Five by seven pixel labels remain readable in a tall image viewer without editor fonts.
        static readonly string[] Letters =
        {
            "0E11111F111111","1E11111E11111E","0E11101010110E","1E11111111111E","1F10101E10101F",
            "1F10101E101010","0E11101711110F","1111111F111111","0E04040404040E","0702020212120C",
            "11121418141211","1010101010101F","111B1515111111","11191915131311","0E11111111110E",
            "1E11111E101010","0E11111115120D","1E11111E141211","0F10100E01011E","1F040404040404",
            "1111111111110E","11111111110A04","1111111515150A","11110A040A1111","11110A04040404",
            "1F01020408101F"
        };

        static void DrawName(Color32[] pixels,int stride,int x,int bottom,string text)
        {
            foreach(char c in text.ToUpperInvariant())
            {
                for(int row=0;row<7;row++)
                {
                    int mask=c>='A' && c<='Z' ? Convert.ToInt32(Letters[c-'A'].Substring(row*2,2),16) : c=='_' && row==6 ? 31 : 0;
                    for(int col=0;col<5;col++)
                        if ((mask&(16>>col))!=0) pixels[(bottom+6-row)*stride+x+col]=new Color32(224,220,203,255);
                }
                x+=6;
            }
        }
    }
}
#endif
