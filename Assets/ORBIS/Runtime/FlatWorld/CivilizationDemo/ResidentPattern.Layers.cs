using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class ResidentPattern
    {
        // Piece numbers in the high bits of the regional profile. The outer
        // skirt shares 34's moving thigh envelope. The other pieces share 39
        // with the belt. No GameObjects, submeshes or per-resident materials.
        const int LayerMantle=1, LayerFacing=2, LayerInsert=3, LayerTurnback=4, LayerClasp=5, LayerPocket=6, LayerStud=7;

        void DressLayers()
        {
            Yoke();
            Front(LayerFacing,-1);
            Front(LayerFacing,1);
            Front(LayerInsert,0);
            Overlap();
            Cuff(-1);
            Cuff(1);
            Fastener();
            if(close)
            {
                Pouch();
                for(int i=0;i<4;i++)Stud(i);
            }
        }

        // The inside and outside lips turn back under the cloth. A short
        // stand, fur wrap, folded hood and long cape all use the same loops.
        void Yoke()
        {
            // Preserve the middle ring over the shoulder blades even at a
            // distance. Spend fewer vertices around the collar instead.
            int count=studio?32:close?16:8, steps=studio?6:close?5:4;
            int[] prev=null;
            for(int j=0;j<=steps;j++)
            {
                float t=j==0?0:j==1?.14f:j==steps?1:j==steps-1?.91f:
                    Mathf.Lerp(.14f,.91f,(j-1f)/(steps-2));
                int[] row=new int[count];
                for(int i=0;i<count;i++)
                {
                    float a=Tau*i/count,s=Mathf.Sin(a),c=Mathf.Cos(a);
                    var p=new Vector3(Centre+s*(.052f+.155f*t),1.442f-.137f*t,
                        -.007f+c*(.05f+.088f*t));
                    row[i]=Point(p,18,39,6,new Vector3(s,t,c),242,.14f*(1-t),LayerMantle);
                }
                if(prev!=null)Join(row,prev);
                prev=row;
            }
        }

        // Open seams on either side of a facing. Connecting the last column
        // to the first as for a tube would cut straight through the shirt.
        void SewRows(int[] lower,int[] upper)
        {
            for(int j=1;j<lower.Length;j++)
                Panel(lower[j-1],lower[j],upper[j],upper[j-1]);
        }

        // Two independent lapels cross the ribcage at different depths.
        // The centre insert can be a vest, long bib or knotted necktie.
        void Front(int piece,int side)
        {
            int columns=(close?4:2)*(side==0?2:1), steps=studio?9:close?6:4;
            int[] prev=null;
            for(int j=0;j<=steps;j++)
            {
                float t=(float)j/steps;
                float y=1.405f-.376f*t;
                int[] row=new int[columns+1];
                for(int i=0;i<=columns;i++)
                {
                    float u=i*2f/columns-1;
                    float x=side*(.071f-.055f*t)+u*(side==0?.085f:.023f);
                    var p=new Vector3(Centre+x,y,.122f-.023f*u*u);
                    row[i]=Point(p,19,39,6,new Vector3(u,t,side),18,Mathf.Clamp01((y-1.059f)*5),piece);
                }
                if(prev!=null)SewRows(row,prev);
                prev=row;
            }
        }

        // A second front panel with a free edge, using the same seam rows
        // as Coattails. The shader drapes both layers over the leading leg.
        void Overlap()
        {
            int columns=close?8:4,steps=close?6:4;
            int[] prev=null;
            for(int j=0;j<=steps;j++)
            {
                float t=j==0?0:.088f+.912f*(j-1)/(steps-1);
                int[] row=new int[columns+1];
                for(int i=0;i<=columns;i++)
                {
                    float u=i*2f/columns-1;
                    float s=u*.86f,c=Mathf.Sqrt(1-s*s);
                    var p=new Vector3(Centre+Mathf.Lerp(.155f,.234f,t)*Ease(s,.27f),1.022f-t*.543f,
                        Mathf.Lerp(-.006f,.095f,t)+Mathf.Lerp(.117f,.172f,t)*Ease(c,.27f));
                    row[i]=Point(p,20,34,6,new Vector3(u,t,c),piece:1);
                }
                if(prev!=null)SewRows(row,prev);
                prev=row;
            }
        }

        // Real folded cuffs. During fitting the circles slide up the arm
        // with sleeve length, including a change of joint at the elbow.
        void Cuff(int side)
        {
            int count=close?10:6, steps=close?4:2;
            int[] prev=null;
            for(int j=0;j<=steps;j++)
            {
                float t=j==0?0:j==steps?1:!close||j==2?.5f:j==1?.11f:.89f;
                int[] row=new int[count];
                for(int i=0;i<count;i++)
                {
                    float a=Tau*i/count,s=Mathf.Sin(a),c=Mathf.Cos(a);
                    var p=new Vector3((side<0?-.198f:.256f)+.064f*s,.932f+.062f*t,.06f*c);
                    row[i]=Point(p,side<0?25:30,39,6,new Vector3(s,t,c),piece:LayerTurnback);
                }
                if(prev!=null)Join(prev,row);
                prev=row;
            }
        }

        // Sine increases to the right, cosine points up. The bezel projects
        // forward in z and the inset stone has its own bevel and cap.
        void Fastener()
        {
            int count=close?8:6, steps=close?3:1;
            int[] prev=null;
            for(int j=0;j<=steps;j++)
            {
                float t=(float)j/steps;
                int[] row=new int[count];
                for(int i=0;i<count;i++)
                {
                    float a=Tau*i/count,s=Mathf.Sin(a),c=Mathf.Cos(a);
                    float r=j==steps?.016f:.032f;
                    var p=new Vector3(Centre+.049f+r*s,1.025f+r*c,.107f+.044f*t);
                    row[i]=Point(p,20,39,13,new Vector3(s,t,c),19,.83f,LayerClasp);
                }
                if(prev==null)Close(row,true);
                else Join(row,prev);
                prev=row;
            }
            Close(prev,false);
        }

        // A shallow bevel and front cap for each placket stud. The shader
        // positions these on a straight or offset placket or lower coat front.
        void Stud(int index)
        {
            int[] previous=null;
            for(int j=0;j<2;j++)
            {
                var row=new int[studio?8:5];
                float r=j==0?.0075f:.0055f;
                for(int i=0;i<row.Length;i++)
                {
                    float a=Tau*i/row.Length,s=Mathf.Sin(a),c=Mathf.Cos(a);
                    var p=new Vector3(Centre+r*s,1.32f-.081f*index+r*c,.122f+.006f*j);
                    row[i]=Point(p,19,39,13,new Vector3(s,c,index+j*.5f),piece:LayerStud);
                }
                if(previous==null)Close(row,true);else Join(row,previous);
                previous=row;
            }
            Close(previous,false);
        }

        // A small gusseted belt bag or folded ends of the sash. The outer
        // flap projects past the top of the bag instead of being printed.
        void Pouch()
        {
            int[] prev=null;
            for(int j=0;j<=4;j++)
            {
                float t=j==0?0:j==1?.12f:j==2?.61f:j==3?.72f:1;
                float w=j==0?.034f:j==4?.039f:.053f;
                float d=j==0?.017f:j==3?.049f:j==4?.02f:.037f;
                var row=new int[8];
                for(int i=0;i<row.Length;i++)
                {
                    float a=Tau*i/row.Length,s=Mathf.Sin(a),c=Mathf.Cos(a);
                    float x=Centre-.135f+w*Ease(s,.27f);
                    float z=.142f-.052f*t+d*Ease(c,.31f)+.022f*s;
                    var p=new Vector3(x,.872f+.164f*t,z);
                    row[i]=Point(p,20,39,6,new Vector3(s,t,c),19,.79f*Mathf.Clamp01(3*t-2),LayerPocket);
                }
                if(prev==null)Close(row,false);
                else Join(prev,row);
                prev=row;
            }
            Close(prev,true);
        }
    }
}
