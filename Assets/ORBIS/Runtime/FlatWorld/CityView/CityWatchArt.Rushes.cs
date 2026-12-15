using UnityEngine;
using static Orbis.Flat.CityStreetCraft;

namespace Orbis.Flat
{
    internal static partial class CityWatchArt
    {
        // Folded leaf fans with different inclinations in three dimensions.
        // Each tuft is one small instanced mesh with a pivot at water level.
        static void RiverRushes(CityStreetCraft b,int seed)
        {
            for(int n=0;n<14;n++)
            {
                float a=n*2.39996f+.417f*seed;
                var dir=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                var across=new Vector3(-dir.z,0,dir.x);
                float s=(n*5+seed)%7/6f;
                var root=dir*(.037f+s*.174f);
                var hip=root+Vector3.up*(.27f+s*.109f)+dir*.086f;
                var tip=hip+dir*(.111f+s*.143f)+Vector3.up*(.47f-s*.409f);
                var side=across*(.024f+.017f*s);
                var crease=hip+dir*.031f;
                int col=(n%3==0?0x658338:n%3==1?0x416538:0x869643)|Leaves;
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var edge=hip+sign*side;
                    b.Face(root,crease,edge,edge,col);
                    b.Face(root,edge,crease,crease,col);
                    b.Face(crease,tip,edge,edge,col);
                    b.Face(crease,edge,tip,tip,col);
                }
            }
            for(int n=0;n<=seed;n++)
            {
                var p=new Vector3(.139f*n-.07f,0,.06f-.105f*n);
                var tip=p+new Vector3(n*.075f-.07f,.87f+n*.11f,.046f);
                b.Beam(p,tip,.027f,.027f,0x728242);
                b.Beam(tip-Vector3.up*.19f,tip,.066f,.069f,0x73462e);
            }
        }
    }

    internal sealed partial class LivingCitySurface
    {
        void DrawRushes(CityWatchCanal.Bank bank,int index)
        {
            float t=WatchTime;
            var gust=SmokeWind(t);
            for(int end=0;end<2;end++)
            {
                if(end==0?!bank.Start:!bank.End)continue;
                for(int i=0;i<3;i++)
                {
                    double d=(.39+.227*i)*bank.Nose;
                    var p=P(bank.Shore(end==0?d:1-d,i==2?.81:.18),.081f);
                    if(!frame.Visible(p,1.45f))continue;
                    float phase=index*.835f+end*2.681f+i*1.96f;
                    var up=Vector3.up+gust*(.103f+.056f*Mathf.Sin(t*2.48f+phase));
                    var orientation=Quaternion.FromToRotation(Vector3.up,up)*Quaternion.Euler(0,phase*101,0);
                    float size=.65f+.109f*((index+i*3+end)%5);
                    Enqueue(WatchModel(WatchPiece.Rushes,(index+i+end)%3),Matrix4x4.TRS(p,orientation,Vector3.one*size));
                    ++CanalTufts;
                }
            }
        }
    }
}
