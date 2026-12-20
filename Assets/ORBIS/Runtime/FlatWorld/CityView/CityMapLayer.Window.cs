using System;
using System.Threading.Tasks;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityMapLayer
    {
        // A single moving map window. Its frame is in the same town metres as
        // the growth graph. It can never drift with a pan or expose unfinished
        // upload strips; the native town sheet remains visible around its edge.
        const int WindowSize = 2048;
        static readonly int WindowId=Shader.PropertyToID("_StreetWindow");
        static readonly int WindowRectId=Shader.PropertyToID("_StreetRect");
        Texture window;
        Entry windowEntry;
        CityMapTextureUpload windowUpload;
        Task<byte[]> windowTask;
        WindowKey displayed, pending, wanted;
        int stableFrames;
        float lastWindowPpm;
        bool windowFailed;
        internal int WindowTown => windowEntry?.Site.Key ?? int.MinValue;
        internal float WindowHalf => displayed.Half;

        readonly struct WindowKey
        {
            public readonly CityViewResult Plan;
            public readonly FarmSheet Fields;
            public readonly CityPoint[] Outlets;
            public readonly long Siege;
            public readonly CityPoint Centre;
            public readonly float Half;

            public WindowKey(Entry e,Vector2 p,float half)
            {
                Plan=e.Kept;Fields=e.ShownFields;Outlets=e.ShownOutlets;
                Siege=e.ShownSiege;
                float step=half*.20f;
                Centre=new CityPoint(Math.Round(p.x/step)*step,Math.Round(p.y/step)*step);
                Half=half;
            }
            public bool Matches(WindowKey other) => Plan==other.Plan && Siege==other.Siege && Fields==other.Fields && Outlets==other.Outlets &&
                Centre.Equals(other.Centre) && Half==other.Half;
            public bool Current(Entry e) => e!=null && e.Kept==Plan && Siege==e.ShownSiege && Fields==e.ShownFields && Outlets==e.ShownOutlets;
        }

        void ClearFocus()
        {
            if(windowEntry!=null && windowEntry.Mat)
            {
                windowEntry.Mat.SetVector(WindowRectId,Vector4.zero);
                windowEntry.Mat.SetTexture(WindowId,null);
            }
            windowEntry=null;
            displayed=default;
            if(window)UnityEngine.Object.Destroy(window);
            window=null;
        }

        void FocusWindow(FlatScrollNavigator nav,Entry e,float ppm,ref bool uploaded)
        {
            WindowKey next=default;
            if (e!=null && !windowFailed)
            {
                var location=PlanetCoordinateSystem.FromWorld(nav.LocalFrame.Up,default,1);
                Vector2 centre=e.Site.LocalMetres(location) / CityViewTerrain.TownMetresPerCityMetre;
                float target=Mathf.Clamp(nav.CityWindowPixels*.68f / ppm, 20, e.Half);
                // Half-octave zoom steps with a little overscan on all sides.
                float half=Mathf.Pow(2, Mathf.Round(2*Mathf.Log(target,2))*.5f);
                if(half<e.Half*.90f && Mathf.Max(Mathf.Abs(centre.x),Mathf.Abs(centre.y))<e.Half+half*.5f)
                    next=new WindowKey(e,centre,half);
            }
            // A moving wheel can spend many frames in the same half-octave.
            // Wait for the scale itself to settle before launching a new image.
            bool zooming=Mathf.Abs(ppm-lastWindowPpm)>.002f*Mathf.Max(ppm,lastWindowPpm);
            lastWindowPpm=ppm;
            if(zooming || !wanted.Matches(next)) { wanted=next; stableFrames=0; }
            else if(stableFrames<4) stableFrames++;
            if(windowEntry!=null && (next.Plan==null || !displayed.Current(e) ||
                (window is RenderTexture texture && !texture.IsCreated())))ClearFocus();

            if(windowTask!=null)
            {
                if(!windowTask.IsCompleted) return;
                byte[] windowPixels = null;
                try
                {
                    windowPixels=windowTask.GetAwaiter().GetResult();
                    if(pending.Matches(wanted) && pending.Current(e))
                    {
                        if(uploaded)return;
                        uploaded=true;
                        Texture ready;
                        if(CityMapTextureUpload.Supported)
                        {
                            windowUpload ??= new CityMapTextureUpload(WindowSize,"City street detail");
                            if(!windowUpload.Advance(windowPixels))return;
                            ready=windowUpload.Take();
                        }
                        else ready=Upload(null,windowPixels,WindowSize,"Street detail");
                        ClearFocus();
                        window=ready;
                        displayed=pending;
                        windowEntry=e;
                        float scale=e.Half/pending.Half;
                        e.Mat.SetTexture(WindowId,window);
                        e.Mat.SetVector(WindowRectId,new Vector4(
                            .5f - .5f*scale - .5f*(float)pending.Centre.X/pending.Half,
                            .5f - .5f*scale - .5f*(float)pending.Centre.Y/pending.Half,scale,1));
                    }
                }
                catch(Exception ex)
                {
                    windowFailed=true;
                    ClearFocus();
                    Debug.LogWarning("City detail unavailable: "+ex.GetBaseException().Message);
                }
                buffers.Return(windowPixels);
                windowUpload?.Dispose();
                windowUpload=null;
                windowTask=null;
                pending=default;
            }
            if(wanted.Plan==null || stableFrames<3 || workers.Count>=MaxTasks || displayed.Matches(wanted) || windowFailed)return;
            pending=wanted;
            windowTask=PaintWindow(pending,e.Marks,buffers);
            workers.Add(windowTask);
        }

        // Keep the worker closure off the per-frame path when the view is unchanged.
        static Task<byte[]> PaintWindow(WindowKey frame, CitySiegeMarks marks, RasterBuffers pixels) =>
            Task.Run(()=>Premultiply(CityMapRaster.Render(frame.Plan.City,frame.Plan.Layout,
                WindowSize,frame.Half,true,marks,windowCentre:frame.Centre,reuse:pixels.Take(WindowSize),fields:frame.Fields,
                openOutlets:frame.Outlets)));
    }
}
