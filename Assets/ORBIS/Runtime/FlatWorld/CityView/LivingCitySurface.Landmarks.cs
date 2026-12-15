using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        readonly Dictionary<CityBuilding,byte> skylineCorners=new();
        int skylineDetailFrame=-1;
        bool skylineNear;
        static readonly int dialId=Shader.PropertyToID("_CityDialHands");
        static readonly int skylineEyeId=Shader.PropertyToID("_CityLandmarkEye");
        int dialMinute=-1;

        void UpdateLandmarkView()
        {
            var owner=districtOwner??this;
            if (!owner.surface)return;
            owner.surface.SetVector(skylineEyeId,-owner.frame.Forward);
            int minute=owner.LocalMinute();
            if(minute==owner.dialMinute)return;
            owner.dialMinute=minute;
            float h=minute*(Mathf.PI/360f),m=minute*(Mathf.PI/30f);
            owner.surface.SetVector(dialId,new Vector4(Mathf.Sin(h),Mathf.Cos(h),Mathf.Sin(m),Mathf.Cos(m)));
        }
        CityModernModels.ModernStyle? skylineStyle;

        bool IsSkyline(CityBuilding b) => CityLandmarkSpec.Fits(b,plan.Era);
        float SkylineHeight(CityBuilding b) => IsSkyline(b) ?
            CityLandmarkSpec.HeightBound(b.Landmark,b.Storeys) : Mathf.Max(10,b.Storeys*3.5f);

        float skylineRise,skylineFooting;
        CityBuilding stationAnnex;
        CityMetroService metro;
        bool purposeBuiltMetro;
        bool MetroAnnex(CityBuilding b)=>metro!=null ? metro.Serves(b) :
            ServingRail && !purposeBuiltMetro && b!=null && b==stationAnnex;
        bool MetroEntrance(CityBuilding b)=>plan.Era>=5 && b.Landmark==CityLandmarkKind.None &&
            (metro!=null ? metro.Serves(b) : ServingRail && (b==stationAnnex || b.Kind==CityBuildingKind.Highrise)) &&
            ProgramOf(b,1)==CityInteriorUse.Metro;

        internal MetroCall MetroAt(CityBuilding b)
        {
            if(metro==null)return default;
            var hours=CityInteriorProgram.Describe(CityInteriorUse.Metro);
            int minute=LocalMinute();
            return metro.At(b,(districtOwner??this).streetTime,minute>=hours.Open && minute<hours.Close);
        }

        // On the industrial fringe most station approaches have no towers.
        // Put one transfer hall on the ground floor nearest the terminal, and
        // only in an ordinary residential podium. Retain homes above it and
        // every existing shop, office, landmark or school. This piggybacks
        // the single lot-index pass, never the per-frame / per-floor lookup.
        void ConsiderStation(CityBuilding b)
        {
            if(purposeBuiltMetro || plan.Era<5 ||
                b.Landmark!=CityLandmarkKind.None || b.Storeys<3 || b.Width<9.2 || b.Depth<7 ||
                b.Kind is not (CityBuildingKind.Slab or CityBuildingKind.Midrise or CityBuildingKind.Highrise) ||
                CityLandmarkPlanner.AdaptedShop(b))return;
            var use=CityInteriorProgram.Choose(b.Kind,plan.Era,RoomKey(b),1);
            if(plan.City.Chronicle.Transit.Count>0)
            {
                metro??=new CityMetroService(plan.City);
                if(use is CityInteriorUse.Metro or CityInteriorUse.Residence && !plan.City.IsHistoric(b.Centre))
                    metro.Offer(b);
                return;
            }
            if(plan.City.Station is not CityPoint terminal)return;
            double d=(b.Centre-terminal).Length;
            if(d>185)return;
            if(use==CityInteriorUse.Metro)
            {
                purposeBuiltMetro=true;
                stationAnnex=null;
                return;
            }
            if(use!=CityInteriorUse.Residence)return;
            if(stationAnnex==null || d<(stationAnnex.Centre-terminal).Length)stationAnnex=b;
        }

        void IndexSkyline(CityBuilding b)
        {
            if(!IsSkyline(b))return;
            ConsiderStation(b);
            skylineRise=Mathf.Max(skylineRise,CityLandmarkSpec.HeightBound(b.Landmark,b.Storeys));
            skylineFooting=Mathf.Max(skylineFooting,.5f*(float)Math.Sqrt(b.Width*b.Width+b.Depth*b.Depth));
        }

        float SkylineRadius()
        {
            if(skylineRise>0)(districtOwner??this).StreamSkyline();
            float down=Mathf.Max(.45f,Mathf.Abs(frame.Forward.y));
            float shift=skylineRise*Mathf.Sqrt(Mathf.Max(0,1-down*down))/down;
            return frame.Radius+Mathf.Max(160,shift+skylineFooting+2);
        }

        // Test the projected oriented box, including the full roof height.
        // A 240 m tower can enter from outside the old 160 m search margin.
        // Conversely its height must not add 240 m to the horizontal span.
        internal static bool SkylineInView(in CityStreetFrame view,CityBuilding b,Vector3 foot,float height)
        {
            var axis=P(b.Axis);
            var across=P(b.Axis.Perp);
            var centre=foot+Vector3.up*(.5f*height)-view.Centre;
            float width=(float)b.Width,depth=(float)b.Depth;
            static bool Inside(Vector3 n,float screen,Vector3 c,Vector3 x,Vector3 z,float w,float d,float h)
            {
                float span=Mathf.Abs(Vector3.Dot(n,x))*w+Mathf.Abs(Vector3.Dot(n,z))*d+Mathf.Abs(n.y)*h;
                return Mathf.Abs(Vector3.Dot(n,c))*2<=screen+span+2.5f;
            }
            return Inside(view.Right,view.Viewport.width/view.PixelsPerMetre,centre,axis,across,width,depth,height) &&
                Inside(view.Up,view.Viewport.height/view.PixelsPerMetre,centre,axis,across,width,depth,height);
        }

        bool CastOffscreenSkyline(CityBuilding b,Vector3 pos,float height,int variant)
        {
            if(!IsSkyline(b) || SkylineInView(frame,b,pos,height))return false;
            // Preserve off-screen silhouettes on the street shadow target.
            // A distant caster needs no shop attachments, pick box or glazing detail.
            var owner=districtOwner??this;
            if(!owner.useStreetShadows && owner.fade>=.999f)return true;
            var mesh=CitySkylineModel(b,variant,true);
            if(!mesh)return true;
            var bounds=mesh.bounds;
            var scale=new Vector3((float)b.Width/bounds.size.x,1,(float)b.Depth/bounds.size.z);
            var rotation=Alignment(b.Axis);
            var foot=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            Enqueue(mesh,Matrix4x4.TRS(pos-rotation*Vector3.Scale(foot,scale),rotation,scale));
            return true;
        }

        // Match the real intersection to the signs of the local street axes.
        // A dead end, a bend, or a railway crossing is not a retail corner.
        int FrontCorner(CityBuilding b)
        {
            if(skylineCorners.TryGetValue(b,out var known))return known;
            var graph=plan.City.Graph;
            double best=double.MaxValue;
            byte picked=0;
            for(byte i=1;i<=4;i++)
            {
                var corner=b.Centre+b.Axis*(b.Width*.5*(i==1 || i==4 ? 1:-1))+
                    b.Axis.Perp*(b.Depth*.5*(i<=2 ? -1:1));
                var j=graph.FindNode(corner,20);
                if(j<0 || graph.Degree(j)<3)continue;
                int active=0;
                foreach(int e in graph.Nodes[j].Edges)
                {
                    var edge=graph.Edges[e];
                    if(edge.Alive && edge.Class is not (StreetClass.Rail or StreetClass.Expressway))active++;
                }
                if(active<3)continue;
                double distance=(graph.P(j)-corner).Length;
                if(distance>=best)continue;
                best=distance;
                picked=i;
            }
            skylineCorners[b]=picked;
            return picked;
        }

        Mesh CitySkylineModel(CityBuilding b,int variant,bool casterOnly=false)
        {
            if(!IsSkyline(b))return null;
            skylineStyle??=CityModernModels.StyleOf(family);
            if(skylineDetailFrame!=Time.frameCount)
            {
                skylineDetailFrame=Time.frameCount;
                skylineNear=frame.PixelsPerMetre>(skylineNear?6.35f:7.64f);
            }
            uint seed=RoomKey(b);
            int look=(variant+6*(int)((seed>>13)&1))%12;
            int corner=b.Landmark==CityLandmarkKind.CornerScreen ||
                b.Landmark==CityLandmarkKind.None && b.Kind!=CityBuildingKind.Highrise ? FrontCorner(b) : 0;
            int level=casterOnly ? 0:skylineNear?2:finest?1:0;
            bool entry=MetroEntrance(b);
            int line=entry?metro?.For(b)?.Route.Number??0:0;
            var spec=new CityLandmarkSpec(b,look,corner,level,skylineStyle.Value,plan.Era==4,entry,line);
            return (districtOwner??this).RequestModel(spec);
        }

        void ReleaseSkyline()
        {
            ClearSkylineCache();
            stationAnnex=null;
            metro=null;
            purposeBuiltMetro=false;
            skylineRise=skylineFooting=0;
            skylineCorners.Clear();
            dialMinute=-1;
            skylineStyle=null;
            skylineNear=false;
            skylineDetailFrame=-1;
        }
    }
}
