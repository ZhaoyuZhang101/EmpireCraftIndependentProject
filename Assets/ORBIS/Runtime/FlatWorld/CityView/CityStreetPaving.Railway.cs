using System;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetPaving
    {
        // The operating station already carries a gate 3.35 metres from
        // the track and a painted bar .811 metres behind it. Other grade
        // crossings use the same sight line projected onto the approach.
        static double RailStop(CityStreetGraph graph,Road road,bool fromB)
        {
            if(road.Kind!=StreetClass.Arterial || road.Bridge || road.Join ||
               (fromB?road.OpenEnd:road.OpenStart))return 0;
            var edge=graph.Edges[road.Id];
            int node=fromB?edge.B:edge.A;
            var forward=fromB?road.U*-1:road.U;
            double stop=0;
            foreach(int id in graph.Nodes[node].Edges)
            {
                var track=graph.Edges[id];
                if(!track.Alive || track.Bridge || track.Class!=StreetClass.Rail)continue;
                var axis=(graph.PB(track)-graph.PA(track)).Normalized;
                double sine=CityPoint.Cross(forward,axis);
                if(Math.Abs(sine)<.001)continue;
                double tilt=-CityPoint.Cross(forward.Perp,axis)/sine;
                double line=(CityStreetRail.StopLine+.811)/Math.Abs(sine);
                stop=Math.Max(stop,line+Math.Max(0,tilt)*(road.Half-road.Walk));
            }
            return stop;
        }

        static double RailBuffer(double stop)=>stop>0?stop+5.8:0;
        static bool OutsideRailBuffer(Road r,double d,bool fromB)
        {
            if(r.RailA==0 && r.RailB==0)return true;
            double a=fromB?r.Length-d:d;
            return (r.RailA<=0 || a>=RailBuffer(r.RailA)+2.8) &&
                   (r.RailB<=0 || r.Length-a>=RailBuffer(r.RailB)+2.8);
        }

        void MarkRailBuffer(Road road,bool fromB,double stop)
        {
            if(stop==0)return;
            var origin=fromB?road.B:road.A;
            var along=fromB?road.U*-1:road.U;
            var right=along.Perp;
            double width=road.Half-road.Walk;
            double length=Math.Min(road.Length,RailBuffer(stop));
            int first=vertices.Count;
            void Bed(double d,int side)
            {
                var p=origin+along*d+right*(side*width);
                Vertex(V(p,RoadY+.004f),Vector3.up,road.Stone,new Vector2((float)d,(float)(side*width)),
                    road.Finish,0);
            }
            // A fresh asphalt apron masks through arrows, median paint
            // and cycle stripes but sits below the rails and barrier arms.
            Bed(0,-1);Bed(0,1);Bed(length,1);Bed(length,-1);Fan(first);
            if(stop+.16>=length)return;
            var white=C(242,239,223);
            var p=origin+along*stop;
            Beam(p+right*.20,right,width-.43,.27,RoadY+.004f,RoadY+.015f,white,white);
            if(stop+5.4>=length)return;
            // One white saltire per incoming motor lane. The outer 1.55 m
            // strip on a full-width avenue remains available for cycles.
            double drive=width-.18-(width>=8.5 && width<10?1.55:0);
            int count=Math.Max(1,(int)Math.Floor(drive/2.91));
            for(int i=0;i<count;i++)
            {
                var middle=p+along*3.18+right*(drive*(i+.5)/count);
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var arm=along*1.84+right*(sign*.88);
                    Beam(middle-arm,arm.Normalized,2*arm.Length,.20,RoadY+.004f,RoadY+.014f,white,white);
                }
            }
        }
    }
}
