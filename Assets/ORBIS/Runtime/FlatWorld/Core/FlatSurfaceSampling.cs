using System;
using System.Threading;
using System.Threading.Tasks;

namespace Orbis.Flat
{
    /// <summary>Presentation-only reconstruction. Never writes authoring heights or drainage.</summary>
    public static class FlatSurfaceSampling
    {
        // The last DEM sample is at the middle of its latitude cell.
        public static double PolarRingWeight(double latitudeUV,int rows)
        { return Math.Max(0,Math.Min(1,2*rows*Math.Min(latitudeUV,1-latitudeUV))); }

        static float Minmod(float a,float b)
        { return a*b<=0?0:Math.Sign(a)*Math.Min(Math.Abs(a),Math.Abs(b)); }

        // Uniform-grid Hermite interpolation with minmod tangents. Interpolatory,
        // bounded on each interval, and C1 across tile centres. Same formula in HLSL.
        public static float Cubic(float p0,float p1,float p2,float p3,float t)
        {
            float m1=Minmod(p1-p0,p2-p1),m2=Minmod(p2-p1,p3-p2),t2=t*t,t3=t2*t;
            return (2*t3-3*t2+1)*p1+(t3-2*t2+t)*m1+(-2*t3+3*t2)*p2+(t3-t2)*m2;
        }
        public static float Sample(float[] values,int width,int height,float x,float y)
        {
            int bx=(int)Math.Floor(x-.5f),by=(int)Math.Floor(y-.5f);
            float tx=x-.5f-bx,ty=y-.5f-by;
            float a=Row(values,width,height,bx,by-1,tx),b=Row(values,width,height,bx,by,tx);
            float c=Row(values,width,height,bx,by+1,tx),d=Row(values,width,height,bx,by+2,tx);
            return Cubic(a,b,c,d,ty);
        }
        public static float ShoreDetail(float x,float y,int width,int height)
        {
            float fx=x-(float)Math.Floor(x)-.5f,fy=y-(float)Math.Floor(y)-.5f;
            float anchor=FMath.Clamp((fx*fx+fy*fy)/.08f,0,1);anchor=anchor*anchor*(3-2*anchor);
            double longitude=(x/width-.5)*Math.PI*2,latitude=(y/height-.5)*Math.PI;
            double px=Math.Sin(longitude)*Math.Cos(latitude),py=Math.Sin(latitude),pz=Math.Cos(longitude)*Math.Cos(latitude);
            double detail=.50*Math.Sin(px*157+pz*93+Math.Sin(py*83))+.30*Math.Sin(px*311-pz*193+py*137)+.20*Math.Sin(px*643+py*419-pz*521);
            return (float)detail*.045f*anchor;
        }
        public static float SampleShore(WorldData world,float x,float y)
        { return SampleShore(world,world.Facts,x,y); }
        internal static float SampleShore(WorldData world,FlatTerrainFacts facts,float x,float y)
        {
            return SampleShore(facts.ShoreDistance,world.Width,world.Height,x,y);
        }
        // Road workers keep a reference to the published height survey.
        // Never look up a replacement world half way through a bridge fit.
        public static float SampleShore(float[] survey,int width,int height,float x,float y)
        {
            return RefineShore(width,height,x,y,Sample(survey,width,height,x,y));
        }
        internal static float RefineShore(WorldData world,float x,float y,float distance)
            => RefineShore(world.Width,world.Height,x,y,distance);
        static float RefineShore(int width,int height,float x,float y,float distance)
        {
            float fade=FMath.Clamp((Math.Abs(distance)-.2f)/.7f,0,1);fade=fade*fade*(3-2*fade);
            if(fade==1f)return distance;
            return distance+ShoreDetail(x,y,width,height)*(1-fade);
        }
        static float Row(float[] values,int w,int h,int x,int y,float t)
        {
            int row=FMath.Clamp(y,0,h-1)*w;
            return Cubic(values[row+FMath.Wrap(x-1,w)],values[row+FMath.Wrap(x,w)],
                         values[row+FMath.Wrap(x+1,w)],values[row+FMath.Wrap(x+2,w)],t);
        }

        // Squared Euclidean distance transform: lower envelope of parabolas.
        // Three horizontal copies give an exact longitude-periodic result;
        // latitude is not periodic. Finite sentinel also handles all-land/all-water.
        public static float[] DistanceSquared(bool[] seeds,int width,int height,CancellationToken cancel)
        {
            if(seeds==null||seeds.Length!=width*height||width<1||height<1)throw new ArgumentException("Invalid distance field.");
            var vertical=new float[seeds.Length];var result=new float[seeds.Length];
            var parallel=FlatWorkerPolicy.GenerationOptions(cancel);
            Parallel.For(0,width,parallel,
                ()=>(input:new double[height],output:new double[height],sites:new int[height],breaks:new double[height+1]),
                (x,_,buf)=>
                {
                    for(int y=0;y<height;y++)buf.input[y]=seeds[y*width+x]?0:1e12;
                    Transform1D(buf.input,buf.output,height,buf.sites,buf.breaks);
                    for(int y=0;y<height;y++)vertical[y*width+x]=(float)buf.output[y];
                    return buf;
                },
                _=>{});
            int w3=width*3;
            Parallel.For(0,height,parallel,
                ()=>(input:new double[w3],output:new double[w3],sites:new int[w3],breaks:new double[w3+1]),
                (y,_,buf)=>
                {
                    int row=y*width;
                    for(int x=0;x<w3;x++)buf.input[x]=vertical[row+x%width];
                    Transform1D(buf.input,buf.output,w3,buf.sites,buf.breaks);
                    for(int x=0;x<width;x++)result[row+x]=(float)buf.output[x+width];
                    return buf;
                },
                _=>{});
            return result;
        }
        static void Transform1D(double[] source,double[] target,int count,int[] sites,double[] breaks)
        {
            int k=0;sites[0]=0;breaks[0]=double.NegativeInfinity;breaks[1]=double.PositiveInfinity;
            for(int q=1;q<count;q++)
            {
                double intersection;
                while(true)
                {
                    int p=sites[k];
                    intersection=((source[q]+(double)q*q)-(source[p]+(double)p*p))/(2*(q-p));
                    if(intersection>breaks[k]||k==0)break;
                    k--;
                }
                k++;sites[k]=q;breaks[k]=intersection;breaks[k+1]=double.PositiveInfinity;
            }
            k=0;
            for(int q=0;q<count;q++)
            {
                while(breaks[k+1]<q)k++;
                double delta=q-sites[k];target[q]=delta*delta+source[sites[k]];
            }
        }
        internal static float RowLongitudeScale(int y, int height)
        {
            double lat = ((y + .5) / height - .5) * Math.PI;
            return (float)Math.Max(.08, Math.Cos(lat));
        }

        // Latitude-metric squared Euclidean distance transform: horizontal steps along row y
        // are weighted by cos(latitude)^2 so shoreline distances remain 1:1 isotropic on the sphere.
        internal static float[] MetricDistanceSquared(bool[] seeds, int width, int height, CancellationToken cancel)
        {
            if (seeds == null || seeds.Length != width * height || width < 1 || height < 1)
                throw new ArgumentException("Invalid distance field.");
            var vertical = new float[seeds.Length];
            var result = new float[seeds.Length];
            var parallel = FlatWorkerPolicy.GenerationOptions(cancel);
            Parallel.For(0, width, parallel,
                () => (input: new double[height], output: new double[height], sites: new int[height], breaks: new double[height + 1]),
                (x, _, buf) =>
                {
                    for (int y = 0; y < height; y++) buf.input[y] = seeds[y * width + x] ? 0 : 1e12;
                    Transform1D(buf.input, buf.output, height, buf.sites, buf.breaks);
                    for (int y = 0; y < height; y++) vertical[y * width + x] = (float)buf.output[y];
                    return buf;
                },
                _ => { });
            int w3 = width * 3;
            Parallel.For(0, height, parallel,
                () => (input: new double[w3], output: new double[w3], sites: new int[w3], breaks: new double[w3 + 1]),
                (y, _, buf) =>
                {
                    int row = y * width;
                    double s = RowLongitudeScale(y, height);
                    double weight = s * s;
                    for (int x = 0; x < w3; x++) buf.input[x] = vertical[row + x % width];
                    Transform1DScaled(buf.input, buf.output, w3, buf.sites, buf.breaks, weight);
                    for (int x = 0; x < width; x++) result[row + x] = (float)buf.output[x + width];
                    return buf;
                },
                _ => { });
            return result;
        }

        internal static void Transform1DScaled(double[] source, double[] target, int count, int[] sites, double[] breaks, double weight)
        {
            if (weight >= 0.999999) { Transform1D(source, target, count, sites, breaks); return; }
            double invWeight = 1.0 / weight;
            int k = 0; sites[0] = 0; breaks[0] = double.NegativeInfinity; breaks[1] = double.PositiveInfinity;
            for (int q = 1; q < count; q++)
            {
                double intersection;
                while (true)
                {
                    int p = sites[k];
                    intersection = ((source[q] - source[p]) * invWeight + (double)q * q - (double)p * p) / (2.0 * (q - p));
                    if (intersection > breaks[k] || k == 0) break;
                    k--;
                }
                k++; sites[k] = q; breaks[k] = intersection; breaks[k + 1] = double.PositiveInfinity;
            }
            k = 0;
            for (int q = 0; q < count; q++)
            {
                while (breaks[k + 1] < q) k++;
                double delta = q - sites[k];
                target[q] = delta * delta * weight + source[sites[k]];
            }
        }

        internal static void HorizontalShoreKernel(float cosLat, float[] weights, out int radius)
        {
            if (cosLat >= 0.90f)
            {
                radius = 2;
                weights[0] = 1f / 16f; weights[1] = 4f / 16f; weights[2] = 6f / 16f; weights[3] = 4f / 16f; weights[4] = 1f / 16f;
                return;
            }
            float sigma = 1.0f / cosLat;
            radius = FMath.Clamp((int)Math.Ceiling(2.2f * sigma), 2, 16);
            double inv2Sig2 = 0.5 / (sigma * sigma);
            double sum = 0;
            for (int k = -radius; k <= radius; k++)
            {
                double v = Math.Exp(-k * k * inv2Sig2);
                weights[k + radius] = (float)v;
                sum += v;
            }
            float invSum = (float)(1.0 / sum);
            for (int k = 0; k <= radius * 2; k++) weights[k] *= invSum;
        }

        public static float[] SmoothShoreMetric(float[] raw, bool[] wet, int width, int height)
        {
            var horiz = new float[raw.Length];
            var result = new float[raw.Length];
            var parallel = FlatWorkerPolicy.GenerationOptions(default);
            // Separable isotropic filter: horizontal Gaussian width scales by 1/cos(lat)
            // while vertical uses the equivalent 2-pass [1 4 6 4 1]/16 kernel (sigma = 1 eq-tile).
            Parallel.For(0, height, parallel, () => new float[33], (y, _, kernel) =>
            {
                float cosLat = RowLongitudeScale(y, height);
                HorizontalShoreKernel(cosLat, kernel, out int radius);
                int row = y * width;
                for (int x = 0; x < width; x++)
                {
                    float acc = 0;
                    for (int k = -radius; k <= radius; k++)
                        acc += raw[row + FMath.Wrap(x + k, width)] * kernel[k + radius];
                    horiz[row + x] = acc;
                }
                return kernel;
            }, _ => { });
            Parallel.For(0, height, parallel, y =>
            {
                float minMag = SmoothShoreFloor(RowLongitudeScale(y, height));
                int y0 = FMath.Clamp(y - 2, 0, height - 1) * width;
                int y1 = FMath.Clamp(y - 1, 0, height - 1) * width;
                int y2 = y * width;
                int y3 = FMath.Clamp(y + 1, 0, height - 1) * width;
                int y4 = FMath.Clamp(y + 2, 0, height - 1) * width;
                for (int x = 0; x < width; x++)
                {
                    float v = (horiz[y0 + x] + 4f * horiz[y1 + x] + 6f * horiz[y2 + x] + 4f * horiz[y3 + x] + horiz[y4 + x]) * (1f / 16f);
                    int i = y2 + x;
                    result[i] = wet[i] ? Math.Max(minMag, v) : Math.Min(-minMag, v);
                }
            });
            return result;
        }

        internal static float SmoothShoreFloor(float cosLat)
        {
            return Math.Max(.025f, .15f * cosLat * cosLat);
        }

        internal static float BoundaryShoreFloor(float cosLat)
        {
            return Math.Max(.025f, .08f * cosLat);
        }

        internal static float PolarBoundaryBlend(float cosLat)
        {
            float t = FMath.Clamp((.88f - cosLat) / (.88f - .45f), 0f, 1f);
            return t * t * (3f - 2f * t) * .94f;
        }

        public static void BuildShore(WorldData world,FlatTerrainFacts facts,CancellationToken cancel)
        {
            var wet=new bool[world.Count];var dry=new bool[world.Count];
            for(int i=0;i<world.Count;i++){wet[i]=FlatTerrainAnalysis.AreaWater(world.Water[i]);dry[i]=!wet[i];}
            float[] toWet=MetricDistanceSquared(wet,world.Width,world.Height,cancel);
            float[] toDry=MetricDistanceSquared(dry,world.Width,world.Height,cancel);
            for(int y=0;y<world.Height;y++)
            {
                float halfStep=.5f*(float)Math.Sqrt(RowLongitudeScale(y,world.Height));
                int row=y*world.Width;
                for(int x=0;x<world.Width;x++)
                {
                    int i=row+x;
                    facts.ShoreDistance[i]=wet[i]
                        ?Math.Min(8,(float)Math.Sqrt(toDry[i])-halfStep)
                        :-Math.Min(8,(float)Math.Sqrt(toWet[i])-halfStep);
                }
            }
            // Isotropic spherical smoothing eliminates high-latitude vertical tile staircases
            // while preserving every tile centre's wet/dry classification.
            float[] filtered=SmoothShoreMetric(facts.ShoreDistance,wet,world.Width,world.Height);
            Array.Copy(filtered,facts.ShoreDistance,world.Count);
            for(int i=0;i<world.Count;i++)
            {
                if((i&4095)==0)cancel.ThrowIfCancellationRequested();
                float cosLat=RowLongitudeScale(i/world.Width,world.Height);
                float edge=1;bool boundary=false;
                for(int direction=0;direction<4;direction++)
                {
                    int next=world.Neighbor(i,direction);
                    if(next<0||wet[next]==wet[i])continue;
                    int water=wet[i]?i:next,land=wet[i]?next:i;
                    float depth=Math.Max(.25f,world.WaterLevel[water]-world.Elevation[water]);
                    float bank=Math.Max(1,world.Elevation[land]-world.WaterLevel[water]);
                    float crossing=FMath.Clamp(depth/(depth+bank),.10f,.90f);
                    float stepScale=direction<2?cosLat:1f;
                    edge=Math.Min(edge,(wet[i]?crossing:1-crossing)*stepScale);boundary=true;
                }
                if(boundary)
                {
                    float mag=Math.Max(BoundaryShoreFloor(cosLat),FMath.Lerp(edge,Math.Abs(filtered[i]),PolarBoundaryBlend(cosLat)));
                    facts.ShoreDistance[i]=wet[i]?mag:-mag;
                }
            }
        }
        public static float[] SmoothShore(float[] raw,bool[] wet,int width,int height)
        {
            var current=(float[])raw.Clone();var temp=new float[raw.Length];
            var parallel=FlatWorkerPolicy.GenerationOptions(default);
            for(int pass=0;pass<2;pass++)
            {
                var src=current;var dst=temp;
                Parallel.For(0,height,parallel,y=>
                {
                    int y0=FMath.Clamp(y-1,0,height-1)*width,y1=y*width,y2=FMath.Clamp(y+1,0,height-1)*width;
                    for(int x=0;x<width;x++)
                    {
                        int x0=x==0?width-1:x-1,x2=x+1==width?0:x+1;
                        float total=(src[y0+x0]+2f*src[y0+x]+src[y0+x2])
                                   +2f*(src[y1+x0]+2f*src[y1+x]+src[y1+x2])
                                   +(src[y2+x0]+2f*src[y2+x]+src[y2+x2]);
                        dst[y1+x]=total*(1f/16f);
                    }
                });
                var swap=current;current=temp;temp=swap;
            }
            for(int i=0;i<current.Length;i++)current[i]=wet[i]?Math.Max(.15f,current[i]):Math.Min(-.15f,current[i]);
            return current;
        }
    }
}
