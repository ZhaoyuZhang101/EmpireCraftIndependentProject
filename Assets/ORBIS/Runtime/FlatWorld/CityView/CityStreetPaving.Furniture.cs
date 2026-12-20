using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetPaving
    {
        // Tangency points belong to the clipped pavement, not to a graph
        // node. Survey them on the paving worker and publish the same index
        // to lamps, shelters and sign writers. No scan of distant corners.
        internal sealed class FurnitureClearance
        {
            const double Setback=1.5;
            readonly Dictionary<(int,int),List<CityPoint>> bins=new();
            internal int Count { get; private set; }
            static int Cell(double d)=>(int)Math.Floor(d/16);

            internal void Reserve(CityPoint q)
            {
                var key=(Cell(q.X),Cell(q.Y));
                if(!bins.TryGetValue(key,out var bin))bins.Add(key,bin=new List<CityPoint>(4));
                foreach(var prev in bin)
                    if(CityPoint.Distance(prev,q)<.001)return;
                bin.Add(q);
                Count++;
            }

            internal bool Blocked(CityPoint a,CityPoint b,double radius)
            {
                double pad=Setback+radius;
                int left=Cell(Math.Min(a.X,b.X)-pad),right=Cell(Math.Max(a.X,b.X)+pad);
                int bottom=Cell(Math.Min(a.Y,b.Y)-pad),top=Cell(Math.Max(a.Y,b.Y)+pad);
                for(int i=left;i<=right;i++)
                for(int j=bottom;j<=top;j++)
                {
                    if(!bins.TryGetValue((i,j),out var list))continue;
                    foreach(var q in list)
                        if(CityGeometry.SegmentDistance(q,a,b,out _)<pad)return true;
                }
                return false;
            }
        }

        internal FurnitureClearance Clearances { get; private set; }
        void KeepClear(CityPoint q)=>(Clearances??=new FurnitureClearance()).Reserve(q);
    }
}
