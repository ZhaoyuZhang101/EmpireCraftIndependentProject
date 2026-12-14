using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    // The view is derived from the same chart, camera tilt and pixel scale as CityMapLayer.
    // Keeping coordinates in city metres until projection avoids summing centimetres and a
    // planet radius in a float. The inverse below is also used for picking narrow gates.
    internal readonly struct CityStreetFrame
    {
        public readonly Matrix4x4 Clip;
        public readonly Vector3 Centre, Right, Up, Forward, ChartEast;
        public readonly Vector3 Radial;
        public readonly Rect Viewport;
        public readonly float PixelsPerMetre, Radius;
        public CityStreetFrame(FlatScrollNavigator nav, Camera camera, TownSite site, float ppm)
        {
            PixelsPerMetre = ppm;
            Viewport = camera.pixelRect;
            var offset = site.LocalMetres(nav.ChartCentre) / CityViewTerrain.TownMetresPerCityMetre;
            Centre = new Vector3(offset.x, 0, offset.y);
            var tangent = PlanetCoordinateSystem.LocalFrame(site.Location, default, 1);
            var east = tangent.East;
            var north = tangent.North;
            var chart = nav.LocalFrame;
            var normal = tangent.Up;
            Radial = new Vector3((float)normal.X, (float)normal.Y, (float)normal.Z);
            var eastAxis = new Vector3((float)PlanetVector.Dot(east, chart.East), 0,
                (float)PlanetVector.Dot(north, chart.East)).normalized;
            ChartEast=eastAxis;
            var northAxis = Vector3.Cross(eastAxis, Vector3.up);
            float tilt = nav.StreetTilt;
            Forward = ((northAxis * .92718385f - eastAxis * .3746066f) * Mathf.Sin(tilt)
                - Vector3.up * Mathf.Cos(tilt)).normalized;
            Right = Vector3.Cross(northAxis, Forward).normalized;
            Up = Vector3.Cross(Forward, Right);
            float h = Viewport.height * .5f / ppm, w = Viewport.width * .5f / ppm;
            Radius = Mathf.Sqrt(w*w + h*h) / Mathf.Max(.45f, -Forward.y);
            var view = Matrix4x4.identity;
            view.SetRow(0, Row(Right, Centre));
            view.SetRow(1, Row(Up, Centre));
            view.SetRow(2, Row(-Forward, Centre) - new Vector4(0,0,0,12000));
            Clip = GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(-w,w,-h,h,1,24000), true) * view;
        }

        static Vector4 Row(Vector3 d, Vector3 at) => new Vector4(d.x, d.y, d.z, -Vector3.Dot(d, at));
        public Vector2 Screen(Vector3 at) => Viewport.center + PixelsPerMetre *
            new Vector2(Vector3.Dot(at-Centre, Right), Vector3.Dot(at-Centre, Up));
        public Vector3 Ground(Vector2 pixel, float height = 0)
        {
            Vector2 p = (pixel - Viewport.center) / PixelsPerMetre;
            var v = Centre + Right*p.x + Up*p.y;
            return v + Forward * ((height - v.y) / Forward.y);
        }
        public bool Visible(Vector3 p, float radius)
        {
            Vector3 d = p - Centre;
            return Mathf.Abs(Vector3.Dot(d,Right)) <= Viewport.width * .5f / PixelsPerMetre + radius
                && Mathf.Abs(Vector3.Dot(d,Up)) <= Viewport.height * .5f / PixelsPerMetre + radius;
        }
    }
}
