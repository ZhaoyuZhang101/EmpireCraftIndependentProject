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
        readonly bool detail;
        readonly int baseTier;
        bool wood;
        float height,depth;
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
            baseTier=tier;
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

        internal void Add(List<Span> pieces,int at,bool closeStart,bool closeEnd,CityWallWork work=default)
        {
            int tier=work.TierOf(baseTier);
            height=CityStreetRampartArt.Height(tier);
            depth=CityStreetRampartArt.Width(tier);
            wood=tier==1;
            count++;
            run=pieces;
            index=at;
            var piece=pieces[at];
            span=piece;
            capA=closeStart;capB=closeEnd;
            across=V(piece.Outside);
            along=V((piece.B-piece.A).Normalized);
            steps=piece.SurfaceSteps(wood?1.30:depth*.5+.205,detail);
            if(work.Unfinished)BuildCourse(work);
            else if(wood)Timber();
            else Masonry();
        }

        // Build actual courses on the measured offsets. Scaling the finished
        // wall would put battlements and arrow slits on top of the footings.
        void BuildCourse(CityWallWork work)
        {
            float rise=height*work.Height;
            double r=wood?.30:depth*.5;
            if(wood)
            {
                Course(-.08f,rise,0,r,0x845634);
                if(detail)
                {
                    int stakes=Math.Max(1,(int)Math.Round(span.Length/.54));
                    for(int i=0;i<stakes;i++)
                        Course(-.02f,rise+.13f+(i%3)*.088f,0,.336,i%2==0?0x916239:0xa77a4e,
                            start:(i+.04)/stakes,end:(i+.96)/stakes);
                }
            }
            else
            {
                Course(-.095f,Mathf.Min(1.075f,rise),0,r+.205,baseStone,r+.06);
                if(rise>1.07f)Course(1.02f,rise,0,r+.05,stone,r-.08);
                Course(rise-.08f,rise+.02f,0,r+.035,cap);
            }
            if(work.Order==null || span.Length<.5)return;
            double side=-(r+.58);
            float ledge=Mathf.Max(.24f,rise-.52f);
            Course(ledge-.12f,ledge,side,.425,0xa7794d,underside:true);
            Course(ledge+.76f,ledge+.86f,side-.34,.059,0x805335,underside:true);
            int props=Math.Max(2,(int)Math.Ceiling(span.Length/2.85));
            double radius=Math.Min(.16/props,.076/span.Length);
            for(int i=0;i<props;i++)
            {
                double t=(i+.5)/props;
                Course(-.05f,ledge+.97f,side-.34,.073,0x64452f,start:t-radius,end:t+radius);
                if(detail)
                {
                    Course(ledge-.24f,ledge-.135f,side,.51,0x895a36,start:t-radius,end:t+radius,underside:true);
                    if(i==0)continue;
                    var a=V(Trace(t-1d/props,side-.34),ledge+.04f);
                    var b=V(Trace(t,side-.34),ledge+.76f);
                    mesh.Beam(a,b,.08f,.08f,0x966b43);
                }
            }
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

        internal int VertexCapacity=>mesh.VertexCapacity;
        internal Mesh Finish()=>count==0?null:mesh.Finish("City · swept rampart");
    }

    internal sealed partial class LivingCitySurface
    {
        // One draw per visible stretch, independent of the number of turns,
        // merlons and timbers. Both LODs survive wheel reversals. A breach
        // invalidates only stretches containing the changed campaign sector.
        sealed class BendBatch
        {
            internal int Start,End,Tier,Ready,Pending;
            internal Vector3 Centre;
            internal float Radius;
            internal ulong Sectors,Damage,HiddenTwins;
            internal object WallEdition;
            internal CityWallSweep Draft;
            internal bool DrawnLow;
            internal readonly Mesh[] Models=new Mesh[2];
        }

        readonly Dictionary<CityStreetWallPlan,List<BendBatch>> wallJoins=new();
        CityStreetCraft wallScratch;
        // Count only speculative meshes not yet used in a real draw. Repeated
        // changes of direction cannot fill the cache with unseen districts.
        internal const int WallReserveLimit=16;
        int pendingWallModels;

        void ConsumeBend(BendBatch batch,int level)
        {
            int bit=1<<level;
            if((batch.Pending&bit)==0)return;
            batch.Pending&=~bit;
            pendingWallModels--;
        }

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
                ConsumeBend(batch,i);
                var model=batch.Models[i];
                if(!model)continue;
                groups.Remove(model);
                ReleaseModel(model);
                batch.Models[i]=null;
            }
            batch.Ready=0;
            batch.DrawnLow=false;
            batch.Draft=null;
        }

        // Keep the unpublished plan separate from live gates and collision
        // tests. The draw pass checks damage, wall ownership and tier again.
        bool PrepareEntranceWall()
        {
            if(Town?.Recovery!=null || Exercising)return false;
            if(entranceWalls==null)
            {
                entranceWalls=EntryWallSurvey();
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
                if(batch.Tier!=tier || batch.Damage!=damage || batch.HiddenTwins!=hiddenTwins ||
                    batch.WallEdition!=plan.Layout.WallEdition)
                {
                    FreeBends(batch);
                    batch.WallEdition=plan.Layout.WallEdition;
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
                    BuildBend(ring,batch,tier,attacks,buildLevel);
                    if(warming)return true;
                }
                if(!warming)
                {
                    if(level==0 && !batch.DrawnLow && batch.Models[0])
                    {
                        batch.DrawnLow=true;
                        if(wallEntrance!=null && wallEntrance.Drawn.Count<WallReserveLimit)
                            wallEntrance.Drawn.Add((rings.IndexOf(ring),batches.IndexOf(batch),batch));
                        TraceEntryBend("draw",batch.Models[0],0);
                    }
                    ConsumeBend(batch,level);
                    Enqueue(batch.Models[level],Matrix4x4.identity);
                }
            }
            return false;
        }

        static readonly Unity.Profiling.ProfilerMarker makeBend=new("ORBIS.Walls.BuildStretch");
        static readonly Unity.Profiling.ProfilerMarker reserveWall=new("ORBIS.Walls.Prepare");

        void BuildBend(CityStreetWallPlan ring,BendBatch batch,int tier,CitySiegeMarks attacks,int level)
        {
            using var timing=makeBend.Auto();
            var owner=districtOwner??this;
            var sweep=level==0 ? batch.Draft : null;
            if(sweep==null)
            {
                // Adjoining districts share scratch on the camera thread.
                sweep=new CityWallSweep(tier,region,level==1,owner.wallScratch??=new CityStreetCraft());
                SweepBend(ring,batch,tier,attacks,plan.Layout,sweep);
                if(owner.wallScratch.VertexCapacity>32768)owner.wallScratch=null;
            }
            batch.Models[level]=UploadBend(sweep);
            if(level==0 && batch.Draft!=null)
            {
                TraceEntryBend("finish",batch.Models[0],0);
                batch.Draft=null;
            }
            batch.Ready|=1<<level;
        }

        Mesh UploadBend(CityWallSweep sweep)
        {
            BuiltModel();
            ProfileStreetPhase("bend-built");
            return sweep.Finish();
        }

        void SweepBend(CityStreetWallPlan ring,BendBatch batch,int tier,CitySiegeMarks attacks,
            CityLayout layout,CityWallSweep sweep)
        {
            int n=ring.Spans.Count;
            bool Joined(Span s)=>s.Gate<0 && !SharedElsewhere(ring,s.Centre) && ring.SpanStage(s,attacks)==0;
            for(int i=batch.Start;i<batch.End;i++)
            {
                var s=ring.Spans[i];
                if(!Joined(s))continue;
                var course=layout.WallAt(s.Centre);
                bool Cap(Span other)
                {
                    if(!Joined(other))return true;
                    var adjacent=layout.WallAt(other.Centre);
                    return adjacent.TierOf(tier)!=course.TierOf(tier) || adjacent.Height<course.Height;
                }
                sweep.Add(ring.Spans,i,Cap(ring.Spans[(i+n-1)%n]),Cap(ring.Spans[(i+1)%n]),course);
            }
        }

        // Invert CityStreetFrame.Visible for this camera direction. Larger
        // scales enter the expanding viewport first. The actual draw pass
        // still checks the live centre, tilt, ownership and damage.
        float WallEntry(Vector3 centre,float radius,Vector3 right,Vector3 up)
        {
            var p=centre-frame.Centre;
            float x=Mathf.Abs(Vector3.Dot(p,right))-radius;
            float y=Mathf.Abs(Vector3.Dot(p,up))-radius;
            return Mathf.Min(x<=0 ? float.MaxValue : frame.Viewport.width*.5f/x,
                y<=0 ? float.MaxValue : frame.Viewport.height*.5f/y);
        }

        // An outward wheel can reveal a whole row of bends and banks in
        // one tick. Only the focus uses a spare upload, after live work.
        // Leave stationary cameras, sieges and already busy frames alone.
        void PrepareWiderWalls(FlatScrollNavigator nav,double started)
        {
            if(pendingWallModels>=WallReserveLimit ||
                modelFrame==Time.frameCount || detailFrame==Time.frameCount ||
                districtOwner!=null || hiddenTwins!=0 || marks!=null || Engaged ||
                Time.unscaledDeltaTime>1f/60 || Time.realtimeSinceStartupAsDouble-started>.004)return;
            float widening=nav.StreetZoomOutRatio;
            if(widening<=1.01f)return;
            using var timing=reserveWall.Auto();
            ProfileStreetPhase("detail");
            // Anticipate continued wheel motion but never scan beyond four
            // screen widths, nor below the map handoff or canal cut-off.
            float floor=Mathf.Max(StartPpm,frame.PixelsPerMetre/Mathf.Min(4f,1+3*(widening-1)));
            // The view rolls back toward north as we leave street scale.
            // Sample its basis once at each detail band, without changing
            // the live navigator or any of the draw pass visibility tests.
            bool rolls=floor<FlatScrollNavigator.TownLevelPpm;
            Vector3 edgeRight=default,edgeUp=default,farRight=default,farUp=default;
            if(rolls)
            {
                var east=frame.ChartEast;
                var north=Vector3.Cross(east,Vector3.up);
                FlatScrollNavigator.TownAxesAtScale(east,north,Vector3.up,nav.StreetTilt,DetailExitPpm,
                    out _,out edgeRight,out edgeUp);
                FlatScrollNavigator.TownAxesAtScale(east,north,Vector3.up,nav.StreetTilt,(StartPpm+CanalStartPpm)*.5f,
                    out _,out farRight,out farUp);
            }
            float Forecast(Vector3 centre,float radius)
            {
                float at=WallEntry(centre,radius,frame.Right,frame.Up);
                if(!rolls || at>FlatScrollNavigator.TownLevelPpm)return at;
                float near=WallEntry(centre,radius,edgeRight,edgeUp);
                return near>DetailExitPpm ? near : Mathf.Min(DetailExitPpm,WallEntry(centre,radius,farRight,farUp));
            }
            float first=floor;
            BendBatch bend=null;
            CityStreetWallPlan source=null;
            int level=0;
            foreach(var ring in rings)
            {
                if(Fallen(ring) || Damage(ring)!=null || !wallJoins.TryGetValue(ring,out var batches))continue;
                int tier=Tier(ring);
                foreach(var b in batches)
                {
                    if(b.Ready==3 || b.Damage!=0 || b.HiddenTwins!=0 ||
                        (b.Ready!=0 || b.Draft!=null) && (b.Tier!=tier || b.WallEdition!=plan.Layout.WallEdition))continue;
                    float at=Forecast(b.Centre,b.Radius);
                    bool fine=finest && at>DetailExitPpm && (b.Ready&2)==0;
                    if(!fine)
                    {
                        if((b.Ready&1)!=0)continue;
                        if(finest)at=Mathf.Min(at,DetailExitPpm);
                    }
                    if(at<=first || at>=frame.PixelsPerMetre)continue;
                    first=at;
                    source=ring;
                    bend=b;
                    level=fine?1:0;
                }
            }
            DitchGroup bank=null;
            if(groupedBanks && CityWatchPresentation.CanalBanks && frame.PixelsPerMetre>CanalStartPpm)
                foreach(var b in ditchGroups)
                {
                    if(b.Model)continue;
                    float at=Forecast(b.Centre,b.Radius);
                    if(at<CanalStartPpm || at<=first || at>=frame.PixelsPerMetre)continue;
                    first=at;
                    bank=b;
                }
            if(bank!=null)
            {
                bank.Model=BuildCanalGroup(bank);
                bank.Pending=true;
                pendingWallModels++;
                ProfileStreetPhase("bank-prepared");
            }
            else if(bend!=null)
            {
                bend.WallEdition=plan.Layout.WallEdition;
                bend.Tier=Tier(source);
                BuildBend(source,bend,bend.Tier,null,level);
                if(bend.Models[level])
                {
                    bend.Pending|=1<<level;
                    pendingWallModels++;
                }
                ProfileStreetPhase("bend-prepared");
            }
            ProfileStreetPhase("wall-reserve");
        }

        partial void ReleaseWallJoins()
        {
            if(plan!=null)KeepDrawnBends();
            foreach(var list in wallJoins.Values)foreach(var batch in list)FreeBends(batch);
            wallJoins.Clear();
        }
    }
}
