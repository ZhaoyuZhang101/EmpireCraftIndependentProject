using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal TownGatheringMapLayer Gathering;
        internal int LabourersDrawn {get;private set;}

        void DrawLabour()
        {
            LabourersDrawn=0;
            if(Gathering==null || actors==null || frame.PixelsPerMetre<2.8f)return;
            foreach(var crew in Gathering.VisibleActors)
            {
                var relative=site.LocalMetres(crew.PreviousFooting);
                var local=new CityPoint(relative.x,relative.y);
                bool boat=crew.AtSea;
                var feet=new Vector3(relative.x,boat ? crew.Heave+.018f : .032f+(float)plan.Layout.BridgeHeight(local),relative.y);
                if(!frame.Visible(feet,boat?3.75f:2.2f))continue;
                if(!boat && Roads?.StreetMaps?.Access(site.Key)?.Parcels.Blocked(local,local,.20)==true)
                {
                    // Do not draw a legacy campaign marker through the new house
                    // while its asynchronous walking route is being prepared.
                    crew.OnStreetFrame=Time.frameCount;
                    crew.HoverRadius=0;
                    continue;
                }
                if(LabourersDrawn+DriversDrawn+PortersDrawn>=actors.Limit)break;
                var facing=Quaternion.Euler(0,crew.Heading,0)*crew.Roll;
                var model=Matrix4x4.TRS(feet,facing,Vector3.one);
                if(boat)Enqueue(crew.HullMesh,model);
                if(crew.Loading)Enqueue(crew.LoadMesh,model*Matrix4x4.TRS(crew.LoadAt,Quaternion.identity,crew.LoadScale));
                var member=crew.Representative;
                member.Motion=crew.Cycle!=LabourCycle.None?TownStreetMotion.Work:
                    crew.Walk>.04f?TownStreetMotion.Walk:TownStreetMotion.Idle;
                var deck=model*Matrix4x4.TRS(crew.DeckAt,crew.DeckRotation,Vector3.one);
                actors.Add(member,LabourersDrawn,deck,crew.Clock,crew.Cycle);
                crew.OnStreetFrame=Time.frameCount;
                crew.ScreenFoot=frame.Screen(deck.MultiplyPoint3x4(Vector3.zero));
                crew.ScreenHead=frame.Screen(deck.MultiplyPoint3x4(Vector3.up*1.75f));
                crew.HoverRadius=Mathf.Max(6f,frame.PixelsPerMetre*(boat?.98f:.43f));
                LabourersDrawn++;
            }
        }
    }
}
