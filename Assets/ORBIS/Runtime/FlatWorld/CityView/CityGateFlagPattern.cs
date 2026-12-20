using System;
using System.Collections.Generic;
using EmpireCraft.Core;

namespace Orbis.Flat
{
    // The chronicle's rectangular ensign, in top-down pixel order. Keep the
    // actual cut-outs (pennants, tails, fringe), excluding the UI drop shadow.
    // One solid patch can cover several rows and no more than one cloth fold.
    internal sealed class CityGateFlagPattern
    {
        internal const int Fold = 8;
        internal readonly struct Patch
        {
            internal readonly int Left, Right, Top, Bottom, Rgb;
            internal Patch(int left, int right, int top, int bottom, int rgb)
            { Left=left; Right=right; Top=top; Bottom=bottom; Rgb=rgb; }
        }

        internal readonly PolityFlags.Picture Source;
        internal readonly int Width, Height, Hoist;
        internal readonly List<Patch> Patches = new();

        internal CityGateFlagPattern(PolityFlags.Picture source, uint nation)
        {
            Source=source;
            Width=source?.Width ?? 120;
            Height=source?.Height ?? 86;
            Hoist=Width;
            // The nation panel also uses a plain field of the realm's colour
            // when the chronicle does not yet have a flag for this government.
            int Pixel(int x,int y)
            {
                if(source==null)return (int)(nation & 0xffffff);
                int i=(y*Width+x)*4;
                var px=source.Rgba;
                return px[i+3]<128 ? -1 : px[i]<<16 | px[i+1]<<8 | px[i+2];
            }
            var prior=new int[Width];
            for(int y=0;y<Height;y++)
            for(int x=0;x<Width;)
            {
                int rgb=Pixel(x,y), end=Math.Min(Width,x-x%Fold+Fold);
                int next=x+1;
                while(next<end && Pixel(next,y)==rgb)next++;
                if(rgb>=0)
                {
                    Hoist=Math.Min(Hoist,x);
                    int index=prior[x]-1;
                    var old=index<0?default:Patches[index];
                    if(index>=0 && old.Bottom==y && old.Right==next && old.Rgb==rgb)
                        Patches[index]=new Patch(x,next,old.Top,y+1,rgb);
                    else
                    {
                        Patches.Add(new Patch(x,next,y,y+1,rgb));
                        prior[x]=Patches.Count;
                    }
                }
                x=next;
            }
        }
    }
}
