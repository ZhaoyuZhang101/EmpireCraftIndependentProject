using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // The UI and the map use a top-left origin. Textures use bottom-up
    // rows so Unity uploads them without a temporary copy or a GPU flip.
    public readonly struct CityMapViewport
    {
        public readonly CityPoint Centre;
        public readonly int Width,Height;
        public readonly double Scale;
        public CityMapViewport(CityPoint centre,int width,int height,double scale)
        {
            if(width<1 || height<1 || width>4096 || height>4096 || !(scale>0 && scale<=128) ||
               !(centre.Length<=1000000))throw new ArgumentOutOfRangeException(nameof(scale));
            Centre=centre;Width=width;Height=height;Scale=scale;
        }
        public CityPoint Pixel(CityPoint point)=>new CityPoint(Width*.5+(point.X-Centre.X)*Scale,
            Height*.5-(point.Y-Centre.Y)*Scale);
        public CityPoint Ground(double x,double y)=>new CityPoint(Centre.X+(x-Width*.5)/Scale,Centre.Y-(y-Height*.5)/Scale);
        public CityMapViewport Panned(double dx,double dy)=>new CityMapViewport(Ground(Width*.5-dx,Height*.5-dy),Width,Height,Scale);
        public CityMapViewport ZoomAt(double x,double y,double factor)
        {
            var p=Ground(x,y);double scale=Math.Clamp(Scale*factor,.035,16);
            var next=new CityMapViewport(Centre,Width,Height,scale);
            return new CityMapViewport(Centre+(p-next.Ground(x,y)),Width,Height,scale);
        }
    }

    public enum AtlasSymbol : byte { Rail,Metro,LightRail,Ferry,Gate,District,Street,Landmark,Green,Work,Education,Market,Field }

    public readonly struct CityMapLabel
    {
        public readonly CityPoint Point;
        public readonly AtlasSymbol Role;
        public readonly string Text;
        public readonly double X,Y,Width,Height;
        public readonly int Colour,StationKey;
        public CityMapLabel(CityPoint point,AtlasSymbol role,string text,int colour,
            double x,double y,double width,double height,int stationKey=-1)
        {Point=point;Role=role;Text=text;Colour=colour;X=x;Y=y;Width=width;Height=height;StationKey=stationKey;}
        public bool Overlaps(in CityMapLabel next)=>Math.Abs(X-next.X)<(Width+next.Width)*.5 &&
            Math.Abs(Y-next.Y)<(Height+next.Height)*.5;
    }

    public sealed class CityMapSheet
    {
        public readonly CityMapViewport View;
        public readonly CityTheme Theme;
        public readonly byte[] Pixels;
        public readonly List<CityMapLabel> Labels=new List<CityMapLabel>();
        // The symbol remains a target even in a crowded view where an
        // unobstructed caption cannot fit. IDs belong to this exact chart.
        public readonly List<(int Key,CityPoint Point)> Stations=new();
        internal CityMapSheet(CityMapViewport view,CityTheme theme)
        { View=view;Theme=theme;Pixels=new byte[checked(view.Width*view.Height*4)]; }
    }
}
