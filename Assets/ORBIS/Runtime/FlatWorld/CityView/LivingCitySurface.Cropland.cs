using System;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal int PlannedParcels { get; private set; }
        internal int PlantedParcels { get; private set; }
        internal int FieldPatchCount { get; private set; }

        // A field boundary is a work order. Only the survey pegs exist until
        // the crew has lifted the roots and worked the first furrow.
        void DrawParcels(TownSettlement town)
        {
            PlannedParcels=PlantedParcels=FieldPatchCount=0;
            var land=town?.Cropland;
            double day=town?.DevelopmentDay??0;
            if(plan.City.Stockade==null && !plan.City.Site.UnwalledVillage)return;
            foreach(var lot in plan.Layout.Lots)
            {
                if(lot.Zone!=CityZone.Field || lot.Outline.Count!=4)continue;
                var q=lot.Outline;
                var c=(q[0]+q[2])*.5;
                var u=q[1]-q[0];var v=q[3]-q[0];
                if(!frame.Visible(P(c),(float)(q[0]-c).Length+3))continue;
                PlannedParcels++;
                var plot=land?.Find(FarmPlot.KeyOf(q));
                var axis=u.Normalized;
                var orient=Quaternion.Euler(0,-Mathf.Rad2Deg*(float)u.Angle,0);
                float w=(float)u.Length,d=(float)v.Length;
                bool developed=plot?.Cleared==true;
                void Part(FieldPiece part,CityPoint at,float h,Quaternion turn,float x=1,float y=1,float z=1)
                {
                    Enqueue(TownArchitecture.FieldMesh(part),Matrix4x4.TRS(new Vector3((float)at.X,h,(float)at.Y),turn,new Vector3(x,y,z)));
                }
                for(int edge=0;edge<4;edge++)
                {
                    var a=q[edge];var b=q[(edge+1)%4];
                    if(!developed || edge==0)Part(FieldPiece.Stake,a,.048f,orient);
                    // The corners identify a reserved field even at district scale.
                    // A subpixel run of stakes or 3 cm cord otherwise becomes
                    // a dashed line which crawls through the field as we zoom.
                    if(developed || frame.PixelsPerMetre*.095f<1f)continue;
                    var dir=b-a;
                    var rotation=Quaternion.Euler(0,-(float)dir.Angle*Mathf.Rad2Deg,0);
                    int spans=Mathf.Max(1,Mathf.CeilToInt((float)dir.Length/12));
                    for(int i=0;i<spans;i++)
                    {
                        if(i>0)Part(FieldPiece.Stake,a+dir*((double)i/spans),.048f,rotation);
                        if(frame.PixelsPerMetre*.03f>=.9f)
                            Part(FieldPiece.Line,a+dir*((i+.5)/spans),.048f,rotation,(float)dir.Length/spans);
                    }
                }
                if(!developed)continue;
                float till=(float)plot.Coverage;
                float growth=(float)plot.Maturity(day);
                if(plot.Planted)PlantedParcels++;
                var colour=!plot.Planted?FieldPiece.Bare:growth<.17f?FieldPiece.New:growth<.81f?FieldPiece.Green:FieldPiece.Straw;
                if(till<=.0001f)continue;
                int direction=land.Direction(plot);
                Part(colour,c-v*(direction*(1-till)*.5),.038f,orient,w,1,d*till);
                if(plot.Phase==FarmPhase.Reaping && plot.Fraction>.0001)
                    Part(FieldPiece.Bare,c-v*(direction*(1-plot.Fraction)*.5),.054f,orient,w,1,d*(float)plot.Fraction);
                // Open the head ditch from the actual entry side. Nothing
                // extends into the unsurveyed part while work is in progress.
                float ppm=frame.PixelsPerMetre;
                if(till*d>.79f)
                {
                    var entry=c-v*(direction*.5)+axis.Perp*(direction*.36);
                    Part(FieldPiece.Ditch,entry,.046f,orient,w);
                    if(ppm>2.7f)
                    {
                        var turn=orient*Quaternion.Euler(0,90,0);
                        var edge=c-v*(direction*(1-till)*.5);
                        for(int side=-1;side<=1;side+=2)
                            Part(FieldPiece.Bank,edge+axis*(side*(w*.5f-.16f)),.047f,turn,d*till);
                        if(till>=.999f)
                            Part(FieldPiece.Bank,c+v*(direction*.5)-axis.Perp*(direction*.15),.047f,orient,w);
                    }
                }
                if(ppm<3.1f)continue;
                bool low=ppm<8.1f;
                int nx=Mathf.Max(1,Mathf.RoundToInt((w-.8f)/4.8f)),ny=Mathf.Max(1,Mathf.RoundToInt((d-1.4f)/4.8f));
                float dx=(w-.8f)/nx,dz=(d-1.4f)/ny;
                for(int row=0;row<ny;row++)
                {
                    float s=(row+.5f)/ny;
                    if(s>till)break;
                    for(int col=0;col<nx;col++)
                    {
                        int band=direction>0?row:ny-1-row;
                        var pos=q[0]+axis*(.4f+(col+.5f)*dx)+axis.Perp*(.93f+(band+.5f)*dz);
                        if(!frame.Visible(P(pos),4.9f))continue;
                        bool cut=plot.Phase==FarmPhase.Reaping && s<=plot.Fraction;
                        bool plants=plot.Planted && growth>.015f && !cut;
                        if(cut && col==0 && (row&1)==0)
                            Part(FieldPiece.Bundle,pos,.077f,orient);
                        var patch=!plants?FieldPiece.Seed:growth<.81f?
                            (low?FieldPiece.StemLow:FieldPiece.Stem):(low?FieldPiece.EarLow:FieldPiece.Ear);
                        float vertical=plants?.21f+Mathf.SmoothStep(0,.99f,growth):1;
                        uint patchSeed=FMath.Hash((uint)plot.Key^(uint)(row*65537+col));
                        if(plants)vertical*=.865f+.24f*((patchSeed&255)/255f);
                        var rotation=(patchSeed&512)!=0?orient*Quaternion.Euler(0,180,0):orient;
                        var model=Matrix4x4.TRS(P(pos)+Vector3.up*.058f,rotation,new Vector3(dx,vertical,dz));
                        if(plants)
                        {
                            float gust=.097f*growth*Mathf.Sin((float)(day%1)*218+(float)pos.X*.21f+(float)pos.Y*.096f);
                            model.m01+=gust;model.m21+=gust*.47f;
                        }
                        Enqueue(TownArchitecture.FieldMesh(patch),model);
                        FieldPatchCount++;
                    }
                }
            }
        }
    }
}
