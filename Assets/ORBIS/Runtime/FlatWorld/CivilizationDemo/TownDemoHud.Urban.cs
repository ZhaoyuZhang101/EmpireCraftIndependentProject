using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    // The observer owns these switches. They never modify the city ledger.
    internal sealed partial class TownDemoHud
    {
        LivingCitySurface observedStreets;
        VisualElement streetControls, floorRow, interiorReadout;
        Label storey, roomPurpose, roomProcess, recoveryBill;
        Button roofFull, roofAuto, roofManual, floorUp, floorDown, visitReconstruction,visitJoinery;
        int shownFloor=-1, shownFloors=-1, shownMode=-1;
        float nextStreetText;
        CityBuilding shownRoom;

        void BuildStreetControls()
        {
            streetControls=Box(Root,"town-street-tools");
            streetControls.name="townStreetTools";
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
