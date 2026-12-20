using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    // The observer owns these switches. They never modify the city ledger.
    internal sealed partial class TownDemoHud
    {
        LivingCitySurface observedStreets;
        VisualElement streetControls, floorRow, interiorReadout;
        VisualElement[] streetPanels;
        Vector2 streetOffset;
        Label storey, roomPurpose, roomProcess, recoveryBill;
        Button roofFull, roofAuto, roofManual, floorUp, floorDown, visitReconstruction,visitJoinery;
        int shownFloor=-1, shownFloors=-1, shownMode=-1;
        float nextStreetText;
        CityBuilding shownRoom;

        void BuildStreetControls()
        {
            streetControls=Box(Root,"town-street-tools");
            streetControls.name="townStreetTools";
            // The empire HUD is a sibling drawn over the entire map viewport.
            // Keep both its draggable cards and the underlying street tools usable.
            var empire=Root.parent?.parent?.Q("ecHud");
            if(empire!=null)
            {
                streetPanels=new[] { empire.Q("ecFeed"),empire.Q("ecPill_feed"),
                    empire.Q("ecInfo"),empire.Q("ecPill_info"),empire.Q("ecLegend"),empire.Q("ecPill_legend"),
                    empire.Q("ecDesk"),empire.Q("ecRailList"),empire.Q("ecBrush") };
                streetControls.RegisterCallback<GeometryChangedEvent>(_=>PlaceStreetControls());
            }
            var modes=Box(streetControls,"town-street-modes");
            Button Control(string key,string title,string help,int mode)
            {
                var b=Action(modes,title,()=>observedStreets?.SetInteriorMode(mode));
                b.name=key;
                b.tooltip=help;
                b.AddToClassList("town-street-switch");
                return b;
            }
            roofFull=Control("townRoofFull","完整屋顶","合上屋顶，靠近或点选建筑也不透视。",1);
            roofManual=Control("townRoofManual","半墙剖切","查看镜头中央的房屋，也可以点选其他建筑。",2);
            roofAuto=Control("townRoofAuto","随镜头","允许在拉近时自动查看室内，拉远时合上。",0);
            interiorReadout=Box(streetControls,"town-street-reading");
            floorRow=Box(interiorReadout,"town-street-floors");
            floorDown=Action(floorRow,"下层",()=>observedStreets?.SelectInteriorFloor(shownFloor-1));
            floorDown.name="townFloorDown";
            storey=Text(floorRow,"town-street-level");
            floorUp=Action(floorRow,"上层",()=>observedStreets?.SelectInteriorFloor(shownFloor+1));
            floorUp.name="townFloorUp";
            roomPurpose=Text(interiorReadout,"town-street-purpose");
            roomProcess=Text(interiorReadout,"town-street-process");
            recoveryBill=Text(streetControls,"town-street-repair");
            var repairRow=new VisualElement();
            repairRow.style.flexDirection=FlexDirection.Row;
            streetControls.Add(repairRow);
            visitReconstruction=Action(repairRow,"查看重建现场",()=>wbOwner?.VisitReconstruction());
            visitReconstruction.name="townVisitReconstruction";
            visitReconstruction.tooltip="定位本次工单对应的房屋或城墙，悬停查看损毁及施工进度。";
            visitReconstruction.style.marginTop=3;
            visitReconstruction.style.flexGrow=1;
            Visible(visitReconstruction,false);
            visitJoinery=Action(repairRow,"查看木作坊",()=>wbOwner?.VisitJoinery());
            visitJoinery.name="townVisitJoinery";
            visitJoinery.tooltip="查看承接这份工单的木作坊及在制、待运、已送出的木料。";
            visitJoinery.style.marginTop=3;
            visitJoinery.style.flexGrow=1;
            Visible(visitJoinery,false);
        }

        void PlaceStreetControls()
        {
            if(streetPanels==null || streetControls.panel==null)return;
            // layout is the unshifted USS position. Translate a measured block,
            // so opening a room or adding a repair bill never compounds the offset.
            var anchor=streetControls.layout;
            if(!(anchor.width>0 && anchor.height>0))return;
            bool Fits(Rect start,bool below,out Rect box)
            {
                box=start;
                if(box.xMax>Root.layout.width-8 || box.yMax>Root.layout.height-8)return false;
                for(int i=0;i<streetPanels.Length;i++)
                {
                    var panel=streetPanels[i];
                    if(panel==null || panel.resolvedStyle.display==DisplayStyle.None || !panel.visible)continue;
                    var card=Root.WorldToLocal(panel.worldBound);
                    if(!box.Overlaps(card))continue;
                    if(below)box.y=card.yMax+8;
                    else box.x=card.xMax+8;
                    if(box.xMax>Root.layout.width-8 || box.yMax>Root.layout.height-8)return false;
                    i=-1; // A dragged card can now precede the previous one.
                }
                return true;
            }
            // Prefer the left column. If selection fills it, use the space
            // alongside the cards under the top bar. Never move the cards.
            if(!Fits(anchor,true,out var placed) && !Fits(anchor,false,out placed))
            {
                // Narrow screens and staggered floating panels may need
                // both axes. Try the clear column to the right of each card.
                bool found=false;
                foreach(var panel in streetPanels)
                {
                    if(panel==null || panel.resolvedStyle.display==DisplayStyle.None || !panel.visible)continue;
                    var column=anchor;
                    column.x=Mathf.Max(anchor.x,Root.WorldToLocal(panel.worldBound).xMax+8);
                    if(!Fits(column,true,out placed))continue;
                    found=true;
                    break;
                }
                if(!found)return;
            }
            var offset=placed.position-anchor.position;
            if(offset==streetOffset)return;
            streetOffset=offset;
            streetControls.style.translate=new Translate(offset.x,offset.y);
        }

        internal void ShowStreetControls(LivingCitySurface view)
        {
            if(view==null)
            {
                observedStreets=null;
                shownRoom=null;
                if(streetControls!=null)Visible(streetControls,false);
                return;
            }
            if(streetControls==null)BuildStreetControls();
            bool refresh=observedStreets!=view || shownRoom!=view.OpenRoom;
            observedStreets=view;
            shownRoom=view.OpenRoom;
            Visible(streetControls,true);
            PlaceStreetControls();
            if(shownMode!=view.InteriorMode)
            {
                shownMode=view.InteriorMode;
                roofFull.EnableInClassList("town-street-active",shownMode==1);
                roofManual.EnableInClassList("town-street-active",shownMode==2);
                roofAuto.EnableInClassList("town-street-active",shownMode==0);
                Visible(interiorReadout,shownMode!=1);
                refresh=true;
            }
            if(shownFloor!=view.InteriorFloor || shownFloors!=view.InteriorFloors)
            {
                shownFloor=view.InteriorFloor;
                shownFloors=view.InteriorFloors;
                Visible(floorRow,shownFloors>1);
                floorDown.SetEnabled(shownFloor>1);
                floorUp.SetEnabled(shownFloor<shownFloors);
                if(shownFloor>0)storey.text=$"第 {shownFloor} 层  /  共 {shownFloors} 层";
                refresh=true;
            }
            if(!refresh && Time.unscaledTime<nextStreetText)return;
            nextStreetText=Time.unscaledTime+.2f;
            if(shownMode!=1)
            {
                roomPurpose.text=shownRoom==null ?
                    (shownMode==0 ? "拉近并将屋顶置于画面中央" : "拉近街道，点选一栋房屋") :
                    view.InteriorCaption+"  ·  "+view.InteriorActivity;
                string process=view.InteriorProcess;
                Visible(roomProcess,!string.IsNullOrEmpty(process));
                if(roomProcess.text!=process)roomProcess.text=process;
            }
            string repair=view.RecoveryLine;
            Visible(recoveryBill,!string.IsNullOrEmpty(repair));
            Visible(visitReconstruction,view.RepairTarget!=null && view.Town?.Recovery?.HasLoss==true);
            Visible(visitJoinery,view.RepairJoinery!=null);
            if(recoveryBill.text!=repair)recoveryBill.text=repair;
        }
    }
}
