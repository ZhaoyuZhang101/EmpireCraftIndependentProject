using EmpireCraft.UI;
using UnityEngine;

namespace Orbis.Flat
{
    // Metres, local X in the direction of travel. The two faces have separate
    // lettering so a street is still legible from the other side of the post.
    internal static class CityStreetSignArt
    {
        internal enum Kind { Destination, Street, Crossing }

        internal static float Width(Kind kind,string name) => kind==Kind.Crossing ? .84f :
            Mathf.Clamp((kind==Kind.Destination ? .92f : .38f)+name.Length*.395f,1.66f,3.68f);

        internal static Bounds Board(Kind kind,int era,string name)
        {
            bool crossing=kind==Kind.Crossing;
            float h=crossing?.84f:kind==Kind.Destination?.72f:.61f;
            float y=crossing?2.43f:(era<4?1.81f:2.18f)+h*.5f;
            return new Bounds(Vector3.up*y,new Vector3(Width(kind,name),h,crossing?.14f:.15f+h*.45f));
        }

        internal static void PrepareNumbers()
        {
            const string common="中央轴东西南北路街一二三四五六七八九0123456789";
            var font=PixelFont.Definition?.fontAsset;
            if(!font)return;
            foreach(char c in common)
                if(!font.characterLookupTable.ContainsKey(c)){font.TryAddCharacters(common,false);break;}
        }

        internal static Mesh Make(Kind kind,int era,string name,bool detail,out int characters)
        {
            var art=new CityStreetCraft();
            bool timber=era<4, later=era>=5, guide=kind==Kind.Destination;
            var board=Board(kind,era,name);
            float width=board.size.x;
            const int enamel=0xeef1db,black=0x182935;
            int upright=timber?0x775035:later?0x818d90:0x314747;
            int band=timber?0x412f25:0x243539;
            float bottom=board.min.y;
            float h=board.size.y;
            int fill=timber?0x805333:!later?0x245258:guide?0x146853:0x195b90;
            int line=timber?0xf2d79e:enamel;
            if(timber)art.Box(0,0,0,.18f,bottom+.36f,.18f,upright,.14f,.14f);
            else art.Drum(0,0,0,.064f,bottom+.34f,.059f,upright,detail?8:5);
            if(detail)
            {
                art.Box(0,0,0,.31f,.16f,.31f,timber?0x86765c:0x999c93,.24f,.24f);
                art.Drum(0,.16f,0,.115f,.24f,.078f,band,6);
                art.Drum(0,bottom-.065f,0,.102f,.06f,.1f,band,6);
                if(later)
                    for(int i=0;i<2;i++)art.Drum(0,.48f+.18f*i,0,.07f,.065f,.07f,0xe4cc75,6);
            }

            int printed=0;
            if(kind==Kind.Crossing)
            {
                // A marked pedestrian crossing, not an instruction to turn.
                float y=board.center.y;
                art.Box(0,y-.42f,0,.84f,.84f,.078f,0x214b73);
                foreach(int side in new[]{1,-1})
                {
                    Vector3 V(float x,float b,float z)=>new Vector3(x*side,y+b,-side*z);
                    void Face(float x,float b,float w,float d,int c,float z)
                        =>art.Face(V(x,b,z),V(x,b+d,z),V(x+w,b+d,z),V(x+w,b,z),c);
                    Face(-.40f,-.40f,.8f,.8f,enamel,.045f);
                    Face(-.37f,-.37f,.74f,.74f,0x105eac,.051f);
                    art.Face(V(-.335f,-.25f,.057f),V(0,.317f,.057f),V(.335f,-.25f,.057f),V(.335f,-.25f,.057f),enamel);
                    if(!detail)continue;
                    for(int i=0;i<5;i++)Face(-.235f+i*.1f,-.227f,.067f,.036f,black,.064f);
                    Face(-.065f,.089f,.074f,.072f,black,.065f);
                    void Stroke(float a,float b,float c,float d)
                    {
                        var offset=new Vector2(d-b,a-c).normalized*.021f;
                        art.Face(V(a-offset.x,b-offset.y,.066f),V(a+offset.x,b+offset.y,.066f),
                            V(c+offset.x,d+offset.y,.066f),V(c-offset.x,d-offset.y,.066f),black);
                    }
                    Stroke(-.022f,.07f,.028f,-.038f);
                    Stroke(-.014f,.049f,-.118f,-.043f);
                    Stroke(-.014f,.049f,.111f,-.012f);
                    Stroke(.028f,-.038f,-.089f,-.174f);
                    Stroke(.028f,-.038f,.125f,-.16f);
                }
            }
            else
            {
                float x=width*.5f, cap=guide?.235f:0;
                // Two slightly pitched sign faces meet along a raised top lip.
                // All graphics are polygons on the sign itself, not a HUD layer.
                const float slope=.225f;
                float depth=.052f+h*slope;
                art.Box(-cap*.5f,bottom,0,width-cap,h,depth*2,band,width-cap,.104f);
                if(guide)
                {
                    art.Beam(new Vector3(x-cap,bottom,0),new Vector3(x,bottom+h*.5f,0),.052f,.075f,band);
                    art.Beam(new Vector3(x,bottom+h*.5f,0),new Vector3(x-cap,bottom+h,0),.052f,.075f,band);
                }
                var font=detail ? PixelFont.Definition?.fontAsset : null;
                if(font)
                {
                    for(int i=0;i<name.Length;i++)
                        if(!font.characterLookupTable.ContainsKey(name[i])){font.TryAddCharacters(name,false);break;}
                }
                for(int side=1;side>=-1;side-=2)
                {
                    Vector3 V(float xx,float yy,float lift)=>new(xx,bottom+yy,-side*(depth-slope*yy+lift));
                    void Quad(float left,float low,float right,float high,float lift,int colour)
                    {
                        var a=V(left,low,lift);var b=V(left,high,lift);var c=V(right,high,lift);var d=V(right,low,lift);
                        if(side>0)art.Face(a,b,c,d,colour);else art.Face(d,c,b,a,colour);
                    }
                    void Plate(float inset,float lift,int colour)
                    {
                        float end=x-cap-(guide ? inset*.48f:inset);
                        Quad(-x+inset,inset,end,h-inset,lift,colour);
                        if(!guide)return;
                        var a=V(end,inset,lift);var b=V(end,h-inset,lift);var c=V(x-inset*1.18f,h*.5f,lift);
                        if(side>0)art.Face(a,b,c,c,colour);else art.Face(b,a,c,c,colour);
                    }
                    Plate(.009f,.008f,line);
                    Plate(.044f,.014f,fill);
                    if(guide)
                    {
                        Quad(x-.67f,h*.5f-.04f,x-.37f,h*.5f+.04f,.022f,line);
                        var a=V(x-.41f,h*.5f-.143f,.022f);
                        var b=V(x-.41f,h*.5f+.143f,.022f);
                        var c=V(x-.195f,h*.5f,.022f);
                        if(side>0)art.Face(a,b,c,c,line);else art.Face(b,a,c,c,line);
                    }
                    if(!font || name.Length==0)continue;
                    float em=Mathf.Min((width-(guide?.86f:.25f))/name.Length,h*.69f);
                    float pitch=em/12f;
                    float start=(guide?-.284f:0)-side*em*name.Length*.5f;
                    // Read the project's existing Fusion Pixel bitmap. Merge
                    // horizontal ink runs once, no per-frame font work or texture.
                    for(int i=0;i<name.Length;i++)
                    {
                        if(!font.characterLookupTable.TryGetValue(name[i],out var ch))continue;
                        var glyph=ch.glyph;
                        var tex=font.atlasTextures[glyph.atlasIndex];
                        if(!tex || !tex.isReadable || tex.format!=TextureFormat.Alpha8)continue;
                        var data=tex.GetPixelData<byte>(0);
                        var rect=glyph.glyphRect;
                        float px=start+side*em*(i+.5f);
                        int runs=0;
                        for(int row=0;row<rect.height;row++)
                        {
                            int from=(row+rect.y)*tex.width+rect.x;
                            int k=0;
                            while(k<rect.width)
                            {
                                while(k<rect.width && data[from+k]<128)k++;
                                int left=k;
                                while(k<rect.width && data[from+k]>=128)k++;
                                if(k<=left)continue;
                                float a=px+side*(left-rect.width*.5f)*pitch;
                                float b=px+side*(k-rect.width*.5f)*pitch;
                                float low=h*.5f+(row-rect.height*.5f)*pitch;
                                Quad(Mathf.Min(a,b),low,Mathf.Max(a,b),low+pitch,.023f,line);
                                runs++;
                            }
                        }
                        if(runs>0 && side==1)printed++;
                    }
                }
            }
            characters=printed;
            return art.Finish("ORBIS / "+kind+" "+name);
        }
    }
}
