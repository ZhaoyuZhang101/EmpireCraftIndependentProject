using System;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetPaving
    {
        // Use the same earth material and mesh as the roads. Depth remains
        // below the lane and house. UV1.y is an apron-only edge ramp in
        // [-21,-20], outside all kerb and carriageway distances for Earth.
        void Farmyard(CityBuilding home,CityFarmyard court,Color32 soil)
        {
            int n=court.Rim.Length;
            int centre=vertices.Count;
            void Add(CityPoint at,float y,float opacity) =>
                Vertex(V(at,y),Vector3.up,soil,UV(at,home.Axis),Surface.Earth,-20-opacity);
            Add(home.Centre,.026f,1);
            for(int i=0;i<n;i++)
            {
                var p=court.Rim[i];
                var inward=home.Centre-p;
                Add(p+inward.Normalized*Math.Min(.69,inward.Length*.25),.026f,1);
                Add(p,.026f,0);
            }
            for(int i=0;i<n;i++)
            {
                int current=centre+1+i*2;
                int next=centre+1+((i+1)%n)*2;
                Triangle(centre,current,next);
                Triangle(current,next,next+1);
                Triangle(current,next+1,current+1);
            }

            if(court.Lane==null)return;
            // Worn path widens a little at the threshold and the road.
            // The straight edges stay inside the surveyed free corridor.
            var axis=court.End-court.Start;
            var side=axis.Normalized.Perp*court.Radius;
            for(int j=0;j<4;j++)
            {
                var at=court.Start+axis*(j/3.0);
                double extent=j==1?.88:j==2?.91:1;
                int k=vertices.Count;
                Add(at-side*extent,.036f,0);
                Add(at-side*(extent-.35),.036f,1);
                Add(at+side*(extent-.35),.036f,1);
                Add(at+side*extent,.036f,0);
                if(j==0)continue;
                for(int i=k;i<k+3;i++)
                {
                    Triangle(i-4,i-3,i);
                    Triangle(i,i-3,i+1);
                }
            }
        }
    }
}
