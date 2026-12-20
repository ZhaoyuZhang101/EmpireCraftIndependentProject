using System;
using System.Collections.Generic;
using UnityEngine;
using Region=Orbis.Flat.CityStreetHouses.Region;
using Span=Orbis.Flat.CityStreetWallPlan.Span;

namespace Orbis.Flat
{
    // Continuous courses for short returns, bends and gate jambs. The source
    // cross sections also drive the far ribbon. The street surface itself is
    // level, so the footing extends just under its varying paving strata.
    internal sealed class CityWallSweep
    {
        readonly CityStreetCraft mesh;
        readonly int stone,baseStone,cap;
        readonly bool wood,detail;
        readonly float height,depth;
        Span span;
        List<Span> run;
        int index;
        Vector3 across,along;
        int steps,count;
        bool capA,capB;

        internal CityWallSweep(int tier,Region region,bool detail,CityStreetCraft scratch=null)
        {
            mesh=scratch??new CityStreetCraft();
            scratch?.Clear();
            (stone,baseStone,cap)=CityStreetRampartArt.Palette(region);
            height=CityStreetRampartArt.Height(tier);
            depth=CityStreetRampartArt.Width(tier);
            wood=tier==1;
            this.detail=detail;
        }

        static Vector3 V(CityPoint point,float y=0)=>new((float)point.X,y,(float)point.Y);

        void Face(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 direction,int colour)
        {
            if(Vector3.Dot(Vector3.Cross(b-a,c-a),direction)<0)mesh.Face(a,d,c,b,colour);
            else mesh.Face(a,b,c,d,colour);
        }

        // A stake belongs to the span containing its centre. Its corners
        // may fall on the next span, even across a culling cell boundary.
        // Looking them up by arc length keeps one point on each stake.
        CityPoint Trace(double t,double z)
        {
            if(t>=0 && t<=1)return span.Trace(t,z);
            int step=t<0?-1:1, n=run.Count, i=index;
            double remaining=(t<0?-t:t-1)*span.Length;
            for(int j=0;j<n;j++)
            {
                int next=(i+step+n)%n;
                var piece=run[next];
                if(piece.Gate>=0)break;
                i=next;
                if(remaining<=piece.Length)
                {
                    double u=remaining/piece.Length;
                    return piece.Trace(step<0?1-u:u,z);
                }
                remaining-=piece.Length;
            }
            return run[i].Trace(step<0?0:1,z);
        }

        // A horizontal layer can taper independently in depth and length.
        // Use the shared endpoint section at t=0 and t=1 even across batches.
        void Course(float bottom,float top,double z,double half,int colour,
            double upper=-1,double start=0,double end=1,double taper=0,bool underside=false)
        {
            if(upper<0)upper=half;
            int n=wood && (start!=0 || end!=1) ? 1 : Math.Max(1,(int)Math.Ceiling((end-start)*steps));
            var a=V(Trace(start,z-half),bottom);
            var b=V(Trace(start,z+half),bottom);
            bool vertical=taper==0 && upper==half;
            var c=vertical?new Vector3(b.x,top,b.z):V(Trace(start+taper,z+upper),top);
            var d=vertical?new Vector3(a.x,top,a.z):V(Trace(start+taper,z-upper),top);
            if(start!=0 || capA)Face(a,b,c,d,-along,colour);
            for(int i=1;i<=n;i++)
            {
                double t=i==n?end:start+(end-start)*i/n;
                double u=t+taper*(1-2.0*i/n);
                var e=V(Trace(t,z-half),bottom);
                var f=V(Trace(t,z+half),bottom);
                var g=vertical?new Vector3(f.x,top,f.z):V(Trace(u,z+upper),top);
                var h=vertical?new Vector3(e.x,top,e.z):V(Trace(u,z-upper),top);
                Face(a,e,h,d,-across,colour);
                Face(b,c,g,f,across,colour);
                Face(d,h,g,c,Vector3.up,colour);
                if(underside)Face(a,b,f,e,Vector3.down,colour);
                a=e;b=f;c=g;d=h;
            }
            if(end!=1 || capB)Face(a,b,c,d,along,colour);
        }

        internal void Add(List<Span> pieces,int at,bool closeStart,bool closeEnd)
        {
            count++;
            run=pieces;
            index=at;
            var piece=pieces[at];
            span=piece;
            capA=closeStart;capB=closeEnd;
            across=V(piece.Outside);
            along=V((piece.B-piece.A).Normalized);
            steps=piece.SurfaceSteps(wood?1.30:depth*.5+.205,detail);
            if(wood)Timber();
            else Masonry();
        }

        void Timber()
        {
            Course(-.06f,height-.23f,0,.24,0x795236);
            Course(height-.18f,height,-.54,.76,0xb88853,underside:true);
            Course(.6f,.77f,0,.39,0x4d3022,underside:true);
            Course(height-.4f,height-.23f,0,.39,0x57351f,underside:true);
            if(!detail)
            {
                Course(height-.29f,height+1.05f,0,.26,0x986238);
                return;
            }
            // Fixed pitch avoids stretching twenty stakes into a centimetre
            // at a gate or fanning their tips through the next wall piece.
            double length=span.Course(0,.50,out var at,out var pitch);
            if(pitch<.1 || length<1e-6)return;
            int last=(int)Math.Ceiling((at+length)/pitch-.5);
            for(int i=(int)Math.Ceiling(at/pitch-.5);i<last;i++)
            {
                double a=((i+.055)*pitch-at)/length;
                double b=((i+.945)*pitch-at)/length;
                if((capA || span.RowStarts) && a<0)a=0;
                if((capB || span.RowEnds) && b>1)b=1;
                if(b-a<1e-5)continue;
                float shoulder=height+.61f+(i*7%5)*.095f;
                Course(.035f,shoulder,0,.31,i%3==0?0x795033:0x976744,start:a,end:b);
                Course(shoulder,shoulder+.48f,0,.31,0xc49255,.06,a,b,(b-a)*.36);
            }
        }

        void Masonry()
        {
            double r=depth*.5;
            Course(-.09f,1.075f,0,r+.205,baseStone,r+.06);
            Course(1,height-.11f,0,r+.05,stone,r-.20);
            Course(height-.17f,height,0,r,cap,underside:true);
            for(int sign=-1;sign<=1;sign+=2)
            {
                double z=sign*(r-.25);
                Course(height-.84f,height-.64f,z,.275,baseStone,underside:true);
                Course(height,height+.63f,z,.24,stone);
                // The inside and outside parapets have different lengths.
                // Fit each row to its own pitch and keep the capstones apart.
                double length=span.Course(z,2,out var at,out var pitch);
                if(pitch<1 || length<1e-6)continue;
                double half=Math.Min(.56,pitch*.34)/length;
                double lip=Math.Min(.625,pitch*.395)/length;
                for(int i=(int)Math.Floor(at/pitch);i*pitch<at+length;i++)
                {
                    double t=((i+.5)*pitch-at)/length;
                    double a=Math.Max(0,t-half),b=Math.Min(1,t+half);
                    if(b-a>1e-5)Course(height+.58f,height+1.37f,z,.26,stone,start:a,end:b);
                    a=Math.Max(0,t-lip);b=Math.Min(1,t+lip);
                    if(detail && b-a>1e-5)Course(height+1.36f,height+1.47f,z,.30,cap,start:a,end:b,underside:true);
                }
                if(detail && length>7.5)
                    Course(.4f,height-.73f,sign*r,.205,baseStone,.095,.20,.20+.72/length,.13/length);
            }
        }

        internal Mesh Finish()=>count==0?null:mesh.Finish("City · swept rampart");
    }

    internal sealed partial class LivingCitySurface
    {
        // One draw per visible stretch, independent of the number of turns,
        // merlons and timbers. Both LODs survive wheel reversals. A breach
        // invalidates only stretches containing the changed campaign sector.
        sealed class BendBatch
        {
            internal int Start,End,Tier,Ready;
            internal Vector3 Centre;
            internal float Radius;
            internal ulong Sectors,Damage,HiddenTwins;
            internal readonly Mesh[] Models=new Mesh[2];
        }

        readonly Dictionary<CityStreetWallPlan,List<BendBatch>> wallJoins=new();
        CityStreetCraft wallScratch;

        partial void BentCurtain(Span span,ref bool handled)=>handled=span.Gate<0;
        partial void CompactGate(CityStreetWallPlan.Portal gate,ref bool compact)=>compact=gate.Compact;

        static List<BendBatch> IndexBends(CityStreetWallPlan ring)
        {
            var result=new List<BendBatch>();
            int i=0;
            while(i<ring.Spans.Count)
            {
                var first=ring.Spans[i];
                if(first.Gate>=0){i++;continue;}
                var batch=new BendBatch{ Start=i };
                var bounds=new Bounds(P(first.A),Vector3.zero);
                double reach=0;
                while(i<ring.Spans.Count && reach<128 && i-batch.Start<48)
                {
                    var s=ring.Spans[i++];
                    reach+=s.Length;
                    if(s.Gate>=0)continue;
                    bounds.Encapsulate(P(s.A));bounds.Encapsulate(P(s.B));
                    batch.Sectors|=3UL<<(s.Section*2);
                }
                batch.Centre=bounds.center+Vector3.up*4;
                batch.Radius=bounds.extents.magnitude+15;
                batch.End=i;
                // Both sides of a batch seam must refresh their end caps
                // if the adjacent section falls or is repaired.
                int n=ring.Spans.Count;
                batch.Sectors|=3UL<<(ring.Spans[(batch.Start+n-1)%n].Section*2);
                batch.Sectors|=3UL<<(ring.Spans[batch.End%n].Section*2);
                result.Add(batch);
            }
            return result;
        }

        void FreeBends(BendBatch batch)
        {
            for(int i=0;i<batch.Models.Length;i++)
            {
                var model=batch.Models[i];
                if(!model)continue;
                groups.Remove(model);
                ReleaseModel(model);
                batch.Models[i]=null;
            }
            batch.Ready=0;
        }

        // Keep the unpublished plan separate from live gates and collision
        // tests. The draw pass checks damage, wall ownership and tier again.
        bool PrepareEntranceWall()
        {
            if(entranceWalls==null)
            {
                entranceWalls=CityStreetWallPlan.Build(plan.City);
                return true;
            }
            foreach(var ring in entranceWalls)
            {
                UpdateTwinVisibility(ring);
                if(PrepareBends(ring,Tier(ring),null,true))return true;
            }
            return false;
        }

        partial void DrawWallJoins(CityStreetWallPlan ring,int tier,bool fallen,CitySiegeMarks attacks)
        {
            if(!fallen)PrepareBends(ring,tier,attacks,false);
        }

        bool PrepareBends(CityStreetWallPlan ring,int tier,CitySiegeMarks attacks,bool warming)
        {
            if(!wallJoins.TryGetValue(ring,out var batches))wallJoins.Add(ring,batches=IndexBends(ring));
            int level=!warming && finest?1:0;
            foreach(var batch in batches)
            {
                if(!frame.Visible(batch.Centre,batch.Radius))continue;
                ulong damage=(attacks?.Damage??0)&batch.Sectors;
                if(batch.Tier!=tier || batch.Damage!=damage || batch.HiddenTwins!=hiddenTwins)
                {
                    FreeBends(batch);
                    batch.Tier=tier;
                    batch.Damage=damage;
                    batch.HiddenTwins=hiddenTwins;
                }
                // Share the houses' single spare build per camera frame. A
                // missing visible model always wins. Warm the other detail
                // only after checking damage, tier and shared-wall ownership.
                int buildLevel=!warming && !finest && primeDetail && batch.Ready==1 &&
                    (districtOwner??this).modelFrame!=Time.frameCount ? 1 : level;
                if((batch.Ready&(1<<buildLevel))==0)
                {
                    BuiltModel();
                    // Adjoining districts upload sequentially on the camera
                    // thread. No mesh retains the previous batch's lists.
                    var owner=districtOwner??this;
                    var sweep=new CityWallSweep(tier,region,buildLevel==1,owner.wallScratch??=new CityStreetCraft());
                    int n=ring.Spans.Count;
                    bool Joined(Span s)=>s.Gate<0 && !SharedElsewhere(ring,s.Centre) && ring.SpanStage(s,attacks)==0;
                    for(int i=batch.Start;i<batch.End;i++)
                    {
                        var s=ring.Spans[i];
                        if(!Joined(s))continue;
                        sweep.Add(ring.Spans,i,!Joined(ring.Spans[(i+n-1)%n]),!Joined(ring.Spans[(i+1)%n]));
                    }
                    batch.Models[buildLevel]=sweep.Finish();
                    // Bound retained storage per camera to roughly one MiB.
                    if(owner.wallScratch.VertexCapacity>32768)owner.wallScratch=null;
                    batch.Ready|=1<<buildLevel;
                    if(warming)return true;
                }
                if(!warming)Enqueue(batch.Models[level],Matrix4x4.identity);
            }
            return false;
        }

        partial void ReleaseWallJoins()
        {
            foreach(var list in wallJoins.Values)foreach(var batch in list)FreeBends(batch);
            wallJoins.Clear();
        }
    }
}
