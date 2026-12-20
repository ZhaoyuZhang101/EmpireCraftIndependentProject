using UnityEngine;

namespace Orbis.Flat
{
    internal static partial class CityModernModels
    {
        static Mesh sleepers,trackBars,platformForms;
        internal static Mesh SleeperPanel()
        {
            if(sleepers)return sleepers;
            var b=new Builder();
            for(int i=0;i<8;i++)b.Box((i-3.5f)*.75f,0,0,.23f,.083f,2.64f,YardTimber,CutWood);
            return sleepers=b.Build("Railway sleeper panel");
        }

        internal static Mesh TrackBars()
        {
            if(trackBars)return trackBars;
            var b=new Builder();
            for(int i=-1;i<=1;i+=2)b.Box(0,0,.72f*i,1,.096f,.135f,Iron,Steel);
            return trackBars=b.Build("Rails awaiting acceptance");
        }

        internal static Mesh PlatformForms()
        {
            if(platformForms)return platformForms;
            var b=new Builder();
            b.Box(0,0,0,1,.25f,2.62f,Stone,Concrete);
            for(int side=-1;side<=1;side+=2)
                b.Box(0,.25f,side*1.26f,1,.08f,.12f,YardTimber,CutWood);
            return platformForms=b.Build("Platform shuttering");
        }
    }

    internal sealed partial class LivingCitySurface
    {
        // The construction sheet owns no timetable, active signal or
        // boarding point. Those come from the accepted rail graph only.
        void DrawRailWorks()
        {
            var layout=plan.Layout;
            var roads=layout.UpgradeRoads;
            for(int i=0;i<roads.Count;i++)
            {
                var road=roads[i];
                if(road.Kind!=StreetClass.Rail || road.Progress<34)continue;
                var segment=road.GradedEnd-road.A;
                float length=(float)segment.Length;
                if(length<.15f || !frame.Visible(P(road.A+segment*.5),length*.5f+3))continue;
                var along=segment.Normalized;
                var rotation=Alignment(along);
                float deck=road.Bridge?.31f:.045f;
                int panels=Mathf.Max(1,Mathf.RoundToInt(length/6));
                float span=length/panels;
                for(int k=0;k<panels;k++)
                {
                    var at=P(road.A+along*((k+.5)*span),deck);
                    if(frame.Visible(at,span+2))
                        PlaceStructure(CityModernModels.SleeperPanel(),at,rotation,new Vector3(span/6,1,1));
                }
                if(road.Progress<67)continue;
                float laid=length*road.SteelFraction;
                PlaceStructure(CityModernModels.TrackBars(),P(road.A+along*(laid*.5),deck+.083f),
                    rotation,new Vector3(laid,1,1));
            }

            var job=layout.UpgradeStation;
            var stop=layout.UpgradeTerminal;
            if(job==null || stop==null || !frame.Visible(P(job.Centre),32))return;
            // Fit the same plank and deck used by the crew assignment to
            // the reserved headhouse, shelter or underground stair opening.
            var mesh=WorkModel(job,frame.PixelsPerMetre>=2.65f);
            var box=mesh.bounds;
            var scale=new Vector3((float)job.Width/box.size.x,1,(float)job.Depth/box.size.z);
            var turn=Alignment(job.Axis);
            var foot=new Vector3(box.center.x,box.min.y,box.center.z);
            PlaceStructure(mesh,P(job.Centre,.10f)-turn*Vector3.Scale(foot,scale),turn,scale);
            if(!stop.Hall || stop.Covered || !layout.UpgradePlatform)return;
            float width=job.Construction==1?10:job.Construction==2?23:35;
            PlaceStructure(CityModernModels.PlatformForms(),P(stop.Stop-stop.Outward*3.09,.05f),
                Alignment(stop.Axis),new Vector3(width,1,1));
        }
    }
}
