using System;
namespace Orbis.Flat
{
    public static class FlatWaterGeometry
    {
        public const int CurveSteps=8;
        internal const float BankBlend = .025f;
        // Invert smoothstep(-BankBlend, BankBlend, signedDistance) at the
        // first 8% of visible water. The same positive margin applies to
        // an inward shore distance and an outward river distance.
        public static readonly float SurveyBank=(float)(2*BankBlend*Math.Sin(Math.Asin(1-2*.08)/3));
        // Roads, abutments and settlement lots all use mean-stage water.
        // SampleMapAtDay is deliberately reserved for the live surface.
        public static bool SurveyedRiver(FlatRiverCurves curves,float x,float y) =>
            curves!=null && curves.SegmentCount>0 && !curves.CanExcludeBank(x,y,SurveyBank) &&
            curves.SampleMap(x,y).Distance<=SurveyBank;

        static float Smooth(float a,float b,float x) { float t=FMath.Clamp((x-a)/(b-a),0,1);return t*t*(3-2*t); }
        static void Edge(int direction,out float x,out float y)
        {x=direction==0?0:direction==1?1:.5f;y=direction==2?0:direction==3?1:.5f;}
        static void RiverEdge(WorldData w,int i,int direction,out float x,out float y)
        {
            Edge(direction,out x,out y);
            int neighbor=w.Neighbor(i,direction);
            float meanMeander=(w.Facts.Meander[i]+w.Facts.Meander[neighbor>=0?neighbor:i])*.5f;
            float maxWidth=Math.Max(w.Facts.HalfWidth[i],w.Facts.HalfWidth[neighbor>=0?neighbor:i]);
            float maxBend=Math.Max(Math.Abs(w.Facts.Meander[i]),Math.Abs(w.Facts.Meander[neighbor>=0?neighbor:i]));
            // The S-bend envelope is below .60; leave .055 for a filtered bank.
            float limit=Math.Max(0,Math.Min(.24f,.5f-.055f-maxWidth-maxBend*.60f));
            // Both sides use the same pair of channel offsets. The full reach
            // follows the drainage phase instead of returning to a preset face.
            float cross=.5f+FMath.Clamp(meanMeander*8,-limit,limit);
            if(direction<2)y=cross;else x=cross;
        }
        static float EdgeWidth(WorldData w,int i,int direction)
        {
            int n=w.Neighbor(i,direction);float r=w.Facts.HalfWidth[i];
            return n>=0&&w.Facts.HalfWidth[n]>.01f?(r+w.Facts.HalfWidth[n])*.5f:r;
        }
        // Distance to eight short chords of a quadratic Bezier. The convex control
        // polygon stays inside the same authoritative tile: no spline cutting hills.
        public static float BezierDistance(float x,float y,float ax,float ay,float bx,float by,
                                           float cx,float cy,float ra,float rb,float rc,float bend=0)
        {
            float distance=8,previousX=ax,previousY=ay,previousRadius=ra;
            float length=(float)Math.Sqrt((bx-ax)*(bx-ax)+(by-ay)*(by-ay));
            float nx=length>1e-8f?-(by-ay)/length:0,ny=length>1e-8f?(bx-ax)/length:0;
            for(int k=1;k<=CurveSteps;k++)
            {
                float t=k/(float)CurveSteps,s=1-t;
                float qx=s*s*ax+2*s*t*cx+t*t*bx,qy=s*s*ay+2*s*t*cy+t*t*by;
                // Bounded S-bend with zero displacement and derivative at shared faces.
                float meander=bend*32*t*t*s*s*(2*t-1);qx+=nx*meander;qy+=ny*meander;
                float radius=s*s*ra+2*s*t*rc+t*t*rb;
                float dx=qx-previousX,dy=qy-previousY,den=dx*dx+dy*dy;
                float along=den>1e-10f?FMath.Clamp(((x-previousX)*dx+(y-previousY)*dy)/den,0,1):0;
                float ex=x-previousX-along*dx,ey=y-previousY-along*dy;
                distance=Math.Min(distance,(float)Math.Sqrt(ex*ex+ey*ey)-FMath.Lerp(previousRadius,radius,along));
                previousX=qx;previousY=qy;previousRadius=radius;
            }
            return distance;
        }
        public static float RiverDistance(WorldData w,int i,float x,float y) => RiverDistance(w,i,x,y,w.Day);
        internal static float RiverDistance(WorldData w,int i,float x,float y,double riverDay)
        {
            var f=w.Facts;if(f==null)return 8;
            if(f.RiverCurves!=null&&f.RiverCurves.SegmentCount>0)
                return f.RiverCurves.SampleMapAtDay(i%w.Width+x,i/w.Width+y,riverDay).Distance;
            return LegacyRiver(w,i,x,y,out _);
        }
        static float SegmentDistance(float x,float y,float ax,float ay,float bx,float by,float ra,float rb,out float t)
        {
            float dx=bx-ax,dy=by-ay;
            t=FMath.Clamp(((x-ax)*dx+(y-ay)*dy)/Math.Max(.000001f,dx*dx+dy*dy),0,1);
            float ex=x-ax-dx*t,ey=y-ay-dy*t;
            return (float)Math.Sqrt(ex*ex+ey*ey)-FMath.Lerp(ra,rb,t);
        }
        static float LegacyRiver(WorldData w,int i,float x,float y,out float depth)
        {
            var f=w.Facts;int mask=f.Connections[i],ix=i%w.Width,iy=i/w.Width;
            float radius=f.HalfWidth[i],result=8;depth=f.Depth[i];
            if(radius>=.01f&&mask>=16)
            {
                // A mixed junction joins every incoming half-reach to the
                // same centre, including branches arriving through a corner.
                for(int d=0;d<8;d++)
                {
                    if((mask&(1<<d))==0)continue;
                    int n;float bx,by;
                    if(d<4){n=w.Neighbor(i,d);RiverEdge(w,i,d,out bx,out by);}
                    else
                    {
                        int dx=(d&1)==0?-1:1,dy=d<6?-1:1;
                        n=w.Index(ix+dx,iy+dy);bx=.5f+dx*.5f;by=.5f+dy*.5f;
                        if(n>=0&&FlatTerrainAnalysis.AreaWater(w.Water[n]))
                        {
                            float reach=SegmentDistance(x,y,.5f,.5f,.5f+dx,.5f+dy,radius,radius,out _);
                            if(reach<result){result=reach;depth=f.Depth[i];}
                            continue;
                        }
                    }
                    bool connected=n>=0&&f.HalfWidth[n]>=.01f;
                    float rb=connected?(radius+f.HalfWidth[n])*.5f:radius;
                    float distance=SegmentDistance(x,y,.5f,.5f,bx,by,radius,rb,out float t);
                    if(d<4)
                    {
                        float face=d==0?x:d==1?1-x:d==2?y:1-y;
                        float cross=d<2?Math.Abs(y-by):Math.Abs(x-bx);
                        distance=FMath.Lerp(cross-rb,distance,Smooth(0,.10f,face));
                    }
                    if(distance<result)
                    {
                        result=distance;
                        depth=connected?FMath.Lerp(f.Depth[i],(f.Depth[i]+f.Depth[n])*.5f,t):f.Depth[i];
                    }
                }
            }
            else if(radius>=.01f)result=FaceRiverDistance(w,i,x,y);

            int sx=x>=.5f?1:-1,sy=y>=.5f?1:-1;
            if(radius<.01f&&(mask&(1<<FlatTerrainAnalysis.DiagonalDirection(sx,sy)))==0)return result;
            if(Math.Abs(x-(sx+1)*.5f)+Math.Abs(y-(sy+1)*.5f)>.68f)return result;
            int a=w.Index(ix+sx,iy),b=w.Index(ix,iy+sy);
            if(b<0)return result;
            int link=FlatTerrainAnalysis.DiagonalDirection(-sx,sy);
            bool aRiver=f.HalfWidth[a]>=.01f,bRiver=f.HalfWidth[b]>=.01f;
            if(!aRiver&&!bRiver)return result;
            int linkedRiver=aRiver?a:b;
            if((f.Connections[linkedRiver]&(1<<(aRiver?link:FlatTerrainAnalysis.DiagonalDirection(sx,-sy))))==0)return result;
            if(!aRiver&&!FlatTerrainAnalysis.AreaWater(w.Water[a])||!bRiver&&!FlatTerrainAnalysis.AreaWater(w.Water[b]))return result;
            // Either bank cell samples the same centre-to-centre ribbon as
            // both river cells. The shared corner therefore has four wet sides.
            float bank=SegmentDistance(x,y,.5f+sx,.5f,.5f,.5f+sy,aRiver?f.HalfWidth[a]:f.HalfWidth[b],bRiver?f.HalfWidth[b]:f.HalfWidth[a],out float along);
            if(bank<result){result=bank;depth=aRiver&&bRiver?FMath.Lerp(f.Depth[a],f.Depth[b],along):f.Depth[linkedRiver];}
            return result;
        }
        static float FaceRiverDistance(WorldData w,int i,float x,float y)
        {
            var f=w.Facts;
            if(f.HalfWidth[i]<.01f)return 8;
            int mask=f.Connections[i],count=0,outlet=-1;float best=-2;
            for(int d=0;d<4;d++)
            {
                if((mask&(1<<d))==0)continue;count++;
                float alignment=d==0?-f.FlowX[i]:d==1?f.FlowX[i]:d==2?-f.FlowY[i]:f.FlowY[i];
                if(alignment>best){best=alignment;outlet=d;}
            }
            float r=f.HalfWidth[i];
            if(count==0)return (float)Math.Sqrt((x-.5f)*(x-.5f)+(y-.5f)*(y-.5f))-r;
            float bx,by;RiverEdge(w,i,outlet,out bx,out by);float rb=EdgeWidth(w,i,outlet);
            float bend=f.Meander[i];
            float sourceRadius=Math.Max(.003f,r*.18f);
            float result=count==1?BezierDistance(x,y,.5f,.5f,bx,by,(.5f+bx)*.5f,(.5f+by)*.5f,sourceRadius,rb,(sourceRadius+rb)*.5f,bend*.35f):8;
            if(count>1)for(int d=0;d<4;d++)
            {
                if(d==outlet||(mask&(1<<d))==0)continue;
                float ax,ay;RiverEdge(w,i,d,out ax,out ay);bool straight=(d^1)==outlet;
                result=Math.Min(result,BezierDistance(x,y,ax,ay,bx,by,straight?(ax+bx)*.5f:.5f,straight?(ay+by)*.5f:.5f,EdgeWidth(w,i,d),rb,r,bend*(straight?1:.35f)));
            }
            // Enforce the SAME cross-section at a shared tile face. A varying-width
            // capsule can otherwise bulge from only one side of a clipped curve.
            float closest=.10f,section=0;
            for(int d=0;d<4;d++)if((mask&(1<<d))!=0)
            {
                float face=d==0?x:d==1?1-x:d==2?y:1-y;
                float ex,ey;RiverEdge(w,i,d,out ex,out ey);float cross=Math.Abs((d<2?y:x)-(d<2?ey:ex));
                if(face<closest){closest=face;section=cross-EdgeWidth(w,i,d);}
            }
            if(closest<.10f)result=FMath.Lerp(section,result,Smooth(0,.10f,closest));
            return result;
        }
        public static float MouthDistance(WorldData w,int i,float x,float y)
        {
            if(w.Facts.RiverCurves!=null&&w.Facts.RiverCurves.SegmentCount>0)
                return w.Facts.RiverCurves.SampleMapAtDay(i%w.Width+x,i/w.Width+y,w.Day).Distance;
            if(w.Facts.ShoreDistance[i]<=0)return 8;
            float result=8;
            for(int dy=-1;dy<=1;dy+=2)for(int dx=-1;dx<=1;dx+=2)
            {
                int n=w.Index(i%w.Width+dx,i/w.Width+dy);
                int opposite=FlatTerrainAnalysis.DiagonalDirection(-dx,-dy);
                if(n<0||w.Facts.HalfWidth[n]<.01f||(w.Facts.Connections[n]&(1<<opposite))==0)continue;
                float r=w.Facts.HalfWidth[n];
                result=Math.Min(result,SegmentDistance(x,y,.5f+dx,.5f+dy,.5f,.5f,r,r,out _));
            }
            for(int d=0;d<4;d++)
            {
                int n=w.Neighbor(i,d),opposite=d^1;
                if(n<0||w.Facts.HalfWidth[n]<.01f||(w.Facts.Connections[n]&(1<<opposite))==0)continue;
                float ax,ay;RiverEdge(w,i,d,out ax,out ay);float dx=.5f-ax,dy=.5f-ay;
                float t=FMath.Clamp(((x-ax)*dx+(y-ay)*dy)/(dx*dx+dy*dy),0,1);
                float radius=FMath.Lerp(w.Facts.HalfWidth[n],Math.Min(.24f,w.Facts.HalfWidth[n]*1.18f),t);
                float ex=x-ax-dx*t,ey=y-ay-dy*t;
                float distance=(float)Math.Sqrt(ex*ex+ey*ey)-radius;
                float face=d==0?x:d==1?1-x:d==2?y:1-y,cross=Math.Abs((d<2?y:x)-(d<2?ay:ax));
                if(face<.10f)distance=FMath.Lerp(cross-w.Facts.HalfWidth[n],distance,Smooth(0,.10f,face));
                result=Math.Min(result,distance);
            }
            return result;
        }
        // Identical signed field, interpolation and Bezier chords to the rendering shader.
        // Outside both river banks the full coverage field consists only of the shore.
        public static bool TryAreaOnlyCoverage(WorldData w,float x,float y,out float coverage)
        {
            var curves=w.Facts?.RiverCurves;
            coverage=0;
            if(curves==null || !curves.CanExcludeBank(x,y,BankBlend))return false;
            coverage=Smooth(-BankBlend,BankBlend,FlatSurfaceSampling.SampleShore(w,x,y));
            return true;
        }
        public static float Coverage(WorldData w,float x,float y,out float depth)
        {
            depth=0;if(w.Facts==null||y<0||y>=w.Height)return 0;
            int ix=(int)Math.Floor(x),iy=(int)Math.Floor(y),i=w.Index(ix,iy);if(i<0)return 0;
            return PatchCoverage(w,i,x,y,FlatSurfaceSampling.SampleShore(w,x,y),false,out depth);
        }

        internal static float PatchCoverage(WorldData w,int i,float x,float y,float sd,bool skipDryDepth,out float depth)
            => PatchCoverage(w,i,x,y,sd,skipDryDepth,out depth,out _);

        internal static float PatchCoverage(WorldData w,int i,float x,float y,float sd,bool skipDryDepth,out float depth,out float meanDistance)
            => PatchCoverage(w,i,x,y,sd,skipDryDepth,w.Day,out depth,out meanDistance);

        internal static float PatchCoverage(WorldData w,int i,float x,float y,float sd,bool skipDryDepth,double riverDay,out float depth,out float meanDistance)
        {
            meanDistance=8f;
            float area=Smooth(-BankBlend,BankBlend,sd);
            var curves=w.Facts.RiverCurves;
            bool cached=curves!=null&&curves.SegmentCount>0;
            if(skipDryDepth && cached && area<=.50f && curves.TileSegmentCount(i)==0)
            {
                depth=0;
                return area;
            }
            var sample=cached?curves.SampleMapAtDay(x,y,riverDay,out meanDistance):default;
            float legacyDepth=0,distance=sample.Distance;
            if(!cached)
            {
                float fx=x-(int)Math.Floor(x),fy=y-(int)Math.Floor(y);
                distance=LegacyRiver(w,i,fx,fy,out legacyDepth);
                meanDistance=distance;
                if(sd<=1.25f)distance=Math.Min(distance,MouthDistance(w,i,fx,fy));
            }
            float river=1-Smooth(-BankBlend,BankBlend,distance);
            // A dry, unsurveyed patch cell needs only the channel test.
            if(skipDryDepth && area<=.50f && river<=.50f){depth=0;return Math.Max(area,river);}
            depth=river>area?(cached?sample.Depth:legacyDepth):Math.Max(.15f,FlatSurfaceSampling.Sample(w.Facts.Depth,w.Width,w.Height,x,y));
            if(area>.01f)depth*=FMath.Lerp(.05f,1,Smooth(0,1.5f,sd));
            return Math.Max(area,river);
        }
    }
}
