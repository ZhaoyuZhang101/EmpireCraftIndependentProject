using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    internal sealed partial class TownBattlefieldView
    {
        // RG = ground compression and soot. This atlas belongs to the active
        // view only. One upload for the whole army, at most six per game second.
        const int WearWidth=240, WearHeight=160;
        Texture2D wear;
        Color32[] wearPixels;
        Mesh wearPatch;
        Material wearMaterial;
        float wearX, wearZ, nextPress;
        bool recording, dirty;

        void PrepareWear()
        {
            var shader=Resources.Load<Shader>("ORBIS/CivilizationDemo/TownBattleTrails");
            if(!shader)return;
            wear=new Texture2D(WearWidth,WearHeight,TextureFormat.RGBA32,true,true)
            {
                name="战地足迹与焦土", wrapMode=TextureWrapMode.Clamp,
                filterMode=FilterMode.Trilinear,hideFlags=HideFlags.DontSave
            };
            wearPixels=new Color32[WearWidth*WearHeight];
            dirty=true;
            wearX=Sim.ArenaHalfX+8f;
            wearZ=Sim.ArenaHalfZ+7f;
            wearMaterial=new Material(shader){ name="战地草甸",hideFlags=HideFlags.DontSave };
            wearMaterial.SetTexture("_Wear",wear);
            wearMaterial.SetVector("_Patch",new Vector4(wearX,wearZ,(Encounter.Key&0xff)*.53f,0f));
            wearPatch=new Mesh {name="战地步迹",hideFlags=HideFlags.DontSave};
            wearPatch.vertices=new[] {new Vector3(-wearX,.012f,-wearZ),new Vector3(-wearX,.012f,wearZ),
                new Vector3(wearX,.012f,wearZ),new Vector3(wearX,.012f,-wearZ)};
            wearPatch.uv=new[] {Vector2.zero,Vector2.up,Vector2.one,Vector2.right};
            wearPatch.triangles=new[] {0,1,2,0,2,3};
            var go=TownDemoView.Child(groundGo.transform,"战地足迹").gameObject;
            go.AddComponent<MeshFilter>().sharedMesh=wearPatch;
            var display=go.AddComponent<MeshRenderer>();
            display.sharedMaterial=wearMaterial;
            display.shadowCastingMode=ShadowCastingMode.Off;
            display.receiveShadows=false;
        }

        void StartWear()
        {
            recording=wear && Sim.Elapsed>=nextPress;
            if(!recording)return;
            nextPress=Sim.Elapsed+.16f;
        }

        void StampWear(Vector2 at,float radius,float pressure,bool impact=false,bool scorch=false)
        {
            if(wearPixels==null || !recording && !impact)return;
            float x=(at.x/ (2*wearX)+.5f)*WearWidth-.5f;
            float y=(at.y/ (2*wearZ)+.5f)*WearHeight-.5f;
            float rx=radius*WearWidth/(2*wearX), ry=radius*WearHeight/(2*wearZ);
            int right=Mathf.Min(WearWidth-1,(int)(x+rx)),top=Mathf.Min(WearHeight-1,(int)(y+ry));
            for(int row=Mathf.Max(0,(int)(y-ry));row<=top;row++)
            for(int col=Mathf.Max(0,(int)(x-rx));col<=right;col++)
            {
                float dx=(x-col)/rx, dy=(y-row)/ry;
                float k=1-dx*dx-dy*dy;
                if(k<=0)continue;
                int index=row*WearWidth+col;
                var c=wearPixels[index];
                int amount=Mathf.RoundToInt(pressure*k*k);
                if(impact)
                {
                    c.r=(byte)Mathf.Min(255,c.r+Mathf.RoundToInt(pressure*k));
                    if(scorch)c.g=(byte)Mathf.Min(255,c.g+amount);
                }
                else c.r=(byte)Mathf.Min(255,c.r+amount);
                wearPixels[index]=c;
                dirty=true;
            }
        }

        void UploadWear()
        {
            if(!dirty || !wear)return;
            wear.SetPixels32(wearPixels);
            wear.Apply(true,false);
            dirty=false;
        }
    }
}
