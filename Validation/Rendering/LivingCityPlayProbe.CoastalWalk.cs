#if UNITY_EDITOR
using System.IO;
using System.Linq;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        // This entrance is not a dead end. The footpath curves both ways
        // between the old gate and the bay in the archived crowd scenario.
        static void CheckCoastalWalk()
        {
            var view=demo.Streets;
            var plan=view.Plan;
            var g=plan.City.Graph;
            int gate=g.FindNode(new CityPoint(4.09,16.80),.12);
            int landing=g.FindNode(new CityPoint(5.99,24.61),.12);
            Check(view.Site.Key==55 && gate>=0 && landing>=0 &&
                g.Degree(gate)==3 && g.Degree(landing)==3 && g.Connected(gate,landing),
                "lost a walking junction on the seafront");
            var paths=g.Nodes[landing].Edges.Select(i=>g.Edges[i]).Where(e=>e.Alive).ToArray();
            int avenues=g.Nodes[gate].Edges.Count(i=>g.Edges[i].Alive && g.Edges[i].Class==StreetClass.Arterial);
            Report($"SEA WALK two-way {string.Join(",",paths.Select(e=>e.Id+"="+e.Class))} ring={avenues}");
            Check(paths.All(e=>e.Class==StreetClass.Lane && !e.Bridge) && avenues==2,
                "a full avenue stub still covers a seafront lane");
            const int size=640;
            var map=CityMapRaster.Render(plan.City,plan.Layout,size,51,true,windowCentre:g.P(gate));
            var t=new Texture2D(size,size,TextureFormat.RGBA32,false,false);
            try
            {
                t.LoadRawTextureData(map);t.Apply();
                File.WriteAllBytes(Path.Combine(Folder,"coastal-walk-map.png"),t.EncodeToPNG());
            }
            finally {Object.Destroy(t);}
        }
    }
}
#endif
