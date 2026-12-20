using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // Shared by the light survey and the verge seats and litter bins. A
    // cell holds one chain of indices, not a fresh list on each camera pan.
    internal sealed class CityStreetFurniture
    {
        internal enum Kind : byte { Obstacle, Lamp, Bench, Bin }

        internal readonly struct Spot
        {
            internal readonly CityPoint Centre,Along,Front;
            internal readonly Kind Item;
            internal double HalfLength=>Item==Kind.Bench?1.10:.51;
            internal CityPoint A=>Centre-Along*HalfLength;
            internal CityPoint B=>Centre+Along*HalfLength;
            internal Spot(CityPoint centre,CityPoint along,CityPoint front,Kind item)
            {
                Centre=centre; Along=along; Front=front; Item=item;
            }
        }

        readonly struct Marker
        {
            internal readonly CityPoint Point;
            internal readonly double Radius;
            internal readonly int Next;
            internal readonly Kind Item;
            internal Marker(CityPoint point,double radius,Kind item,int next)
            {
                Point=point; Radius=radius; Next=next; Item=item;
            }
        }

        const double CellWidth=16;
        readonly Dictionary<(int,int),int> cells=new();
        readonly List<Marker> markers=new();
        static int Cell(double x)=>(int)Math.Floor(x/CellWidth);

        internal void Clear()
        {
            markers.Clear();
            cells.Clear();
        }

        internal void Reserve(CityPoint at,double radius,Kind item=Kind.Obstacle)
        {
            var cell=(Cell(at.X),Cell(at.Y));
            cells.TryGetValue(cell,out int previous);
            markers.Add(new Marker(at,radius,item,previous));
            cells[cell]=markers.Count;
        }

        internal static double Radius(Kind item)=>item==Kind.Bench?1.21:item==Kind.Bin?.71:.33;
        static double Spacing(Kind item)=>item==Kind.Bench?24:item==Kind.Bin?16:11;

        // Trace the whole approach with the same garden, pole, stripe,
        // platform and chair reservations used for the street survey.
        internal bool BlocksWalk(CityPoint a,CityPoint b,CityPoint? seat)
        {
            const double pad=4;
            int left=Cell(Math.Min(a.X,b.X)-pad),right=Cell(Math.Max(a.X,b.X)+pad);
            int south=Cell(Math.Min(a.Y,b.Y)-pad),north=Cell(Math.Max(a.Y,b.Y)+pad);
            for(int y=south;y<=north;y++)
            for(int x=left;x<=right;x++)
            {
                if(!cells.TryGetValue((x,y),out int next))continue;
                while(next!=0)
                {
                    var mark=markers[next-1];
                    next=mark.Next;
                    if(seat.HasValue && mark.Item==Kind.Bench &&
                        CityPoint.Distance(seat.Value,mark.Point)<.005)continue;
                    if(CityGeometry.SegmentDistance(mark.Point,a,b,out _)<mark.Radius+.26)return true;
                }
            }
            return false;
        }

        internal bool ClearAt(CityPoint at,Kind item)
        {
            if(markers.Count==0)return true;
            double span=Spacing(item),radius=Radius(item);
            int x0=Cell(at.X-span),x1=Cell(at.X+span);
            int y0=Cell(at.Y-span),y1=Cell(at.Y+span);
            for(int y=y0;y<=y1;y++)
            for(int x=x0;x<=x1;x++)
            {
                if(!cells.TryGetValue((x,y),out int next))continue;
                while(next!=0)
                {
                    var mark=markers[next-1];
                    double limit=mark.Item==item?span:radius+mark.Radius+.28;
                    var d=mark.Point-at;
                    if(CityPoint.Dot(d,d)<limit*limit)return false;
                    next=mark.Next;
                }
            }
            return true;
        }

        // A shelter or its flag can occupy either side before a bus line
        // opens. Keep the full middle bay available from the first survey.
        internal static bool InBay(double station,double length,double halfLength)=>
            length>=28 && Math.Abs(station-length*.5)<4.65+halfLength;

        // Four deterministic alternatives use the two sides and offsets
        // about a lamp station. No seat on a motorway, slip road or alley.
        internal bool TrySpot(CityStreetGraph graph,StreetEdge edge,CityPoint a,CityPoint along,
            double length,double station,int index,int attempt,out Spot spot)
        {
            spot=default;
            if(edge.Bridge || length<18 || edge.Class is not (StreetClass.Street or
                StreetClass.Arterial or StreetClass.Trunk))return false;
            uint code=unchecked((uint)edge.Id*2654435761u+(uint)index*2246822519u);
            code^=code>>16;
            if(code%5==0)return false;
            var item=(code%5<3)?Kind.Bin:Kind.Bench;
            int side=((code>>4)&1)==0?1:-1;
            int sign=((code>>7)&1)==0?1:-1;
            if((attempt&1)!=0)side=-side;
            if((attempt&2)!=0)sign=-sign;
            double offset=length>=28?6.48:3.08;
            double d=station+sign*offset;
            double halfLength=item==Kind.Bench?1.1:.51;
            if(d<5.7+halfLength || d>length-5.7-halfLength || InBay(d,length,halfLength))return false;
            double half=graph.PavedHalfWidth(edge.Class);
            var outward=along.Perp*side;
            // This apron meets the surveyed outer edge. No part crosses the
            // centreline that is shared by the tactile tiles and pedestrian AI.
            var centre=a+along*d+outward*(half+.43);
            if(!ClearAt(centre,item))return false;
            spot=new Spot(centre,along,outward*-1,item);
            return true;
        }

        internal static bool OffRoad(CityStreetGraph graph,StreetEdge owner,Spot spot)
        {
            var a=spot.A;var b=spot.B;
            double pad=CityStreetGraph.HalfWidth(StreetClass.Expressway)+1;
            foreach(int id in graph.EdgesNear(a,b,pad))
            {
                if(id==owner.Id)continue;
                var edge=graph.Edges[id];
                var c=graph.PA(edge);var d=graph.PB(edge);
                if(Overlaps(a,b,c,d,graph.PavedHalfWidth(edge.Class)+.58))return false;
            }
            return true;
        }

        internal static bool Overlaps(CityPoint a,CityPoint b,CityPoint c,CityPoint d,double gap)=>
            CityGeometry.SegmentDistance(a,c,d,out _)<gap ||
            CityGeometry.SegmentDistance(b,c,d,out _)<gap ||
            CityGeometry.SegmentDistance(c,a,b,out _)<gap ||
            CityGeometry.SegmentDistance(d,a,b,out _)<gap ||
            CityGeometry.Intersect(a,b,c,d,out _,out _);
    }
}
