using UnityEngine;

namespace Orbis.Flat
{
    internal enum WorkPlot { Furrows, OpenBed, Shoots, Ripe, Stone, Gold, Iron, Chips, OrePannier, SeedMeasure, Hurdle }

    public static partial class TownArchitecture
    {
        static readonly Mesh[] plots=new Mesh[(int)WorkPlot.Hurdle+1];
        internal static Mesh Plot(WorkPlot kind)
        {
            if(plots[(int)kind])return plots[(int)kind];
            var f=new Form(false);
            const uint reed=0xd2a765, grain=0xe7bd64, stem=0xa4863f, leaf=0x78a446, tie=0x67402e;
            switch(kind)
            {
                case WorkPlot.OpenBed:
                case WorkPlot.Furrows:
                    // Small raised rows leave the actual soil visible between
                    // ridges. No opaque field-sized ground quad.
                    for(int row=-2;row<=2;row++)
                    {
                        float z=.287f*row;
                        float dx=Mathf.Cos(row*4)*.039f;
                        for(int k=0;k<3;k++)
                        {
                            float x=(k-1)*.551f+dx;
                            f.Round(x,0,z,.357f,.133f,.081f+.022f*Mathf.Sin(k*17+row),.701f,
                                Shade(0x885830,(k+row)*4),7);
                        }
                    }
                    if(kind==WorkPlot.OpenBed)break;
                    for(int s=-1;s<=1;s+=2)
                    {
                        f.Box(.954f*s,-.017f,.64f,.065f,.39f,.066f,tie);
                        f.Box(.954f*s,.23f,.64f,.076f,.049f,.079f,reed);
                    }
                    f.Beam(P(-.963f,.242f,.64f),P(0,.171f,.64f),.017f,.016f,reed);
                    f.Beam(P(0,.171f,.64f),P(.96f,.242f,.64f),.017f,.016f,reed);
                    break;
                case WorkPlot.Shoots:
                case WorkPlot.Ripe:
                    bool ready=kind==WorkPlot.Ripe;
                    for(int row=0;row<5;row++)
                    for(int col=0;col<9;col++)
                    {
                        int k=row*9+col;
                        float j=Mathf.Sin(k*7.58f), p=Mathf.Cos(k*41.92f);
                        float x=(col-4)*.197f+.046f*j, z=(row-2)*.287f+.042f*p;
                        var baseAt=P(x,0,z);
                        var tip=baseAt+P(.081f*p,.692f+.092f*j,.047f*j);
                        uint stalk=Shade(ready?stem:leaf,(int)(p*15));
                        f.Beam(baseAt,tip,.021f,.019f,stalk);
                        for(int side=-1;side<=1;side+=2)
                        {
                            var from=Vector3.Lerp(baseAt,tip,.482f+side*.109f);
                            var to=from+P(side*.134f,.201f,.088f*j);
                            f.Tri(from-P(0,0,.021f),from+P(0,0,.021f),to,Vector3.up,stalk);
                            f.Tri(from-P(0,0,.021f),to,from+P(0,0,.021f),Vector3.down,stalk);
                        }
                        if(!ready)continue;
                        var spike=tip+P(.047f*p,.143f,-.048f);
                        f.Beam(tip,spike,.056f,.063f,Shade(grain,(int)(22*j)));
                        f.Beam(spike,spike+P(.017f,.052f,-.022f),.022f,.024f,0xffdf93);
                    }
                    break;
                case WorkPlot.Stone:
                case WorkPlot.Gold:
                case WorkPlot.Iron:
                    bool quarry=kind==WorkPlot.Stone;
                    uint ore=kind==WorkPlot.Gold?0xdfb051u:quarry?0xc3bdb2u:0xa95131u;
                    for(int i=0;i<11;i++)
                    {
                        float angle=i*2.4f;
                        float radius=.217f*Mathf.Sqrt(i);
                        float x=Mathf.Cos(angle)*radius,z=Mathf.Sin(angle)*radius;
                        float h=.208f+.57f*Mathf.Pow(1-i*.093f,2);
                        uint tint=Shade(quarry?0x999086u:0x676568u,(i*8)%35-17);
                        f.Round(x,0,z,.352f,.364f,h,.61f,tint,5+i%3);
                        f.Beam(P(x-.12f,h+.002f,z),P(x+.069f,h+.017f,z+.098f),.049f,.043f,ore);
                        f.Beam(P(x+.069f,h+.017f,z+.098f),P(x+.166f,h*.772f,z+.201f),.033f,.033f,ore);
                    }
                    break;
                case WorkPlot.Chips:
                    for(int i=0;i<9;i++)
                    {
                        float angle=i*2.3999f;
                        float d=.13f+.046f*i;
                        var c=P(d*Mathf.Cos(angle),.017f,d*Mathf.Sin(angle));
                        f.Beam(c,c+P(.071f,.012f,.052f*Mathf.Sin(i*4)),.031f,.022f,i%3==2?tie:reed);
                    }
                    break;
                case WorkPlot.OrePannier:
                case WorkPlot.SeedMeasure:
                    f.Round(0,0,0,.18f,.16f,.273f,1.27f,0x996135,9);
                    for(int n=0;n<4;n++)
                        f.Round(0,.019f+.079f*n,0,.201f+.011f*n,.183f+.01f*n,.02f,1,n==3?tie:reed,9);
                    for(int n=0;n<7;n++)
                        f.Round(.129f*Mathf.Sin(n*2.4f),.272f,.134f*Mathf.Cos(n*2.4f),.061f,.06f,.066f,
                            .62f,kind==WorkPlot.OrePannier?0x69676au:grain,5);
                    break;
                case WorkPlot.Hurdle:
                    for(int i=-1;i<=1;i+=2)
                    {
                        f.Beam(P(i*.559f,0,-.217f),P(i*.559f,.847f,.071f),.066f,.073f,tie);
                        f.Beam(P(i*.559f,0,.217f),P(i*.559f,.847f,-.071f),.066f,.073f,tie);
                    }
                    for(int i=0;i<3;i++)f.Box(0,.831f+.069f*i,.021f,1.51f,.066f,.179f,Shade(reed,i*7));
                    break;
            }
            var mesh=f.Finish("Local production · "+kind);
            mesh.hideFlags=HideFlags.HideAndDontSave;
            return plots[(int)kind]=mesh;
        }
    }
}
