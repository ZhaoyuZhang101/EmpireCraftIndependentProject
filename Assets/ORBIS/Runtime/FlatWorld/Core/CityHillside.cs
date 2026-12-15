using System;

namespace Orbis.Flat
{
    // An elevation difference between a seat and a district is not a
    // slope. A single sample on a 512-wide globe spans about 78 km.
    public static class CityHillside
    {
        const double Circumference=40030228.884;
        // Allow the original 340 m of vertical relief for a town on a
        // hillside. Beyond it, reserve the steeper uplands for open land.
        const double HillsideRelief=340, DistrictGrade=.025, CliffGrade=.22;

        public static bool Steep(WorldData world,int centre,int tile,double x,double y)
        {
            if(tile==centre || (uint)centre>=(uint)world.Count)return false;
            bool Land(int k)=>world.Water[k] is WaterKind.Land or WaterKind.River;
            // The caller has already checked the precise shoreline. A dry
            // strip in an offshore cell inherits the neighbouring dry slope,
            // never a fictitious ascent from the floor of the ocean.
            int level=Land(tile)?world.Elevation[tile]:Land(centre)?world.Elevation[centre]:0;
            int baseLevel=Land(centre)?world.Elevation[centre]:level;
            int rise=Math.Abs(level-baseLevel);
            if(level>=WorldData.HabitableCeilingMeters && level>baseLevel)return true;
            double north=Circumference*.5/world.Height;
            double east=Circumference/world.Width*Math.Cos((y/world.Height-.5)*Math.PI);
            if(rise<=HillsideRelief && Math.Min(east,north)*CliffGrade>=HillsideRelief &&
                (world.Facts?.Gradient[tile]??double.MaxValue)<=HillsideRelief)return false;

            // Gradient of the bilinear land surface. A deep sea bed or
            // reservoir beside a quay cannot make a dry pad into a cliff.
            double col=Math.Floor(x-.5),row=Math.Floor(y-.5);
            int a=(int)col;
            if(a<0)a+=world.Width;
            if(a>=world.Width)a-=world.Width;
            int b=a+1==world.Width?0:a+1;
            int i=Math.Clamp((int)row,0,world.Height-1)*world.Width;
            int j=Math.Clamp((int)row+1,0,world.Height-1)*world.Width;
            int Bed(int k)=>Land(k)?world.Elevation[k]:level;
            int sw=Bed(i+a),se=Bed(i+b),nw=Bed(j+a),ne=Bed(j+b);
            double u=x-.5-col,v=y-.5-row;
            double dx=((se-sw)*(1-v)+(ne-nw)*v)/Math.Max(1,east);
            double dy=((nw-sw)*(1-u)+(ne-se)*u)/Math.Max(1,north);
            double max=rise<=HillsideRelief ? CliffGrade : DistrictGrade;
            return dx*dx+dy*dy>max*max;
        }
    }
}
