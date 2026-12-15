using System;
using System.Collections.Generic;
using System.Text;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    public sealed partial class TownCivilizationDemo
    {
        internal double PassengerDay=>nav?nav.PassengerDay:host?host.CalendarDay:empire?.Map?.Day??0;
    }

    internal sealed partial class TownDemoHud
    {
        VisualElement stationBoard;
        Label railTitle,railNext,railTransfer;
        DropdownField railDestination;
        Button railFocus;
        readonly List<int> destinations=new();
        readonly List<IntercityRailRun> platformBoard=new();
        IntercityRailNetwork timetable;
        int lastOrigin=-1,lastDestination=-1,boardMinute=int.MinValue;
        bool loadingBoard;
        readonly StringBuilder railText=new(220);

        void InitializeRailBoard(VisualElement section)
        {
            stationBoard=new VisualElement {name="townRailBoard"};
            stationBoard.style.backgroundColor=new Color(.104f,.15f,.133f);
            stationBoard.style.marginTop=5;
            stationBoard.style.marginBottom=6;
            stationBoard.style.paddingLeft=stationBoard.style.paddingRight=8;
            stationBoard.style.paddingTop=stationBoard.style.paddingBottom=6;
            stationBoard.style.flexShrink=0;
            section.Add(stationBoard);
            Visible(stationBoard,false);

            Label Row(string name,bool heading=false)
            {
                var label=Text(stationBoard,heading?"wb-sec-title":"wb-sec-count");
                label.name=name;
                label.style.whiteSpace=WhiteSpace.Normal;
                label.style.unityTextAlign=TextAnchor.MiddleLeft;
                label.style.marginBottom=4;
                if(!heading)label.style.color=new Color(.84f,.878f,.83f);
                return label;
            }
            railTitle=Row("townRailTitle",true);
            railNext=Row("townRailDepartures");
            var row=new VisualElement();
            row.style.flexDirection=FlexDirection.Row;
            row.style.alignItems=Align.Center;
            row.style.marginBottom=4;
            stationBoard.Add(row);
            var destination=Text(row,"wb-sec-title");
            destination.text="目的地";destination.style.marginRight=6;
            railDestination=new DropdownField { name="townRailDestination" };
            railDestination.style.flexGrow=1;
            railDestination.style.flexShrink=1;
            railDestination.style.minWidth=100;
            railDestination.style.height=25;
            railDestination.style.fontSize=12;
            railDestination.RegisterValueChangedCallback(_=>
            {
                if(loadingBoard || wbOwner?.CityWindowSite==null)return;
                int pick=railDestination.index;
                lastDestination=(uint)pick<(uint)destinations.Count?destinations[pick]:-1;
                boardMinute=int.MinValue;
                RefreshRailBoard(wbOwner.CityWindowSite);
            });
            row.Add(railDestination);
            railFocus=Action(row,"查看目的地",()=>
            {
                var target=wbOwner?.FindSiteForCity(lastDestination);
                if(target!=null)wbOwner.OpenCityWindow(target,1);
            });
            railFocus.name="townRailInspectDestination";
            railFocus.style.flexShrink=0;
            railFocus.style.height=25;
            railTransfer=Row("townRailJourney");
            stationBoard.tooltip="车次依照各站当地时间显示。停站、换乘和跨境限制均与地图同步。客流为班次估算，不扣减居民。";
        }

        void PopulateDestinations(IntercityRailNetwork book,IntercityRailStation station,EmpireWorld world)
        {
            // The route chooser is a breadth-first directory. No full all-pairs
            // pathfinding on open or on the calendar tick. The selected journey
            // alone runs the earliest-arrival and passenger-rights checks.
            loadingBoard=true;
            try
            {
                if(lastOrigin!=station.CityId)lastDestination=-1;
                lastOrigin=station.CityId;timetable=book;boardMinute=int.MinValue;
                destinations.Clear();
                var reached=new HashSet<int>{station.CityId};
                var options=new List<string>();
                var queue=new Queue<(IntercityRailStation node,int depth)>();
                queue.Enqueue((station,0));
                while(queue.Count!=0)
                {
                    var (here,hops)=queue.Dequeue();
                    foreach(var line in here.Services)
                    {
                        int next=line.Other(here.CityId);
                        if(!reached.Add(next) || !book.TryStation(next,out var end))continue;
                        queue.Enqueue((end,hops+1));
                        var city=world.Cities[next];
                        string route=hops==0?"直达":"换乘";
                        string label=end.RealmId!=station.RealmId?city.Name+" · "+city.Realm.Name:city.Name;
                        destinations.Add(next);
                        options.Add($"{route}   {label}  [{next+1:00}]");
                    }
                }
                railDestination.choices=options;
                int index=Math.Max(0,destinations.IndexOf(lastDestination));
                lastDestination=destinations.Count==0?-1:destinations[index];
                railDestination.SetValueWithoutNotify(options.Count==0?"":options[index]);
            }
            finally {loadingBoard=false;}
        }

        void RefreshRailBoard(TownSite site)
        {
            if(stationBoard==null)return;
            var world=site?.City?.World;
            if(world==null || site.Village ||
                !RegionalPassengerService.Query(world,out var book) || !book.TryStation(site.Key,out var origin))
            {
                Visible(stationBoard,false);
                timetable=null;
                return;
            }
            Visible(stationBoard,true);
            if(book!=timetable || lastOrigin!=site.Key)PopulateDestinations(book,origin,world);
            double day=wbOwner.PassengerDay;
            int minute=(int)Math.Floor(day*1440);
            if(boardMinute==minute)return;
            boardMinute=minute;
            int pairs=0,exports=0;
            foreach(var line in origin.Services)
            {
                pairs+=line.DailyPairs;
                if(line.International)exports++;
            }
            string title=origin.Hub?"枢纽站":"车站";
            string international=exports>0?$"  ·  {exports} 条国际线":"";
            railTitle.text=$"{site.Name}{title}   {origin.Degree} 个方向  ·  每日 {pairs} 班{international}";
            string City(int id)=>world.Cities[id].Name;
            string Local(int id,double at)=>RegionalPassengerService.Clock(book,id,at,day);
            railText.Clear();
            if(book.CallAt(site.Key,day,out var visit))
            {
                string kind=visit.Alighting?"抵达":"检票";
                railText.AppendLine($"{kind}  {RegionalPassengerService.Number(visit.Run)}   "+
                    $"{City(visit.Run.From)} → {City(visit.Run.To)}   {visit.Run.Passengers} 人");
            }
            book.Departures(site.Key,day,platformBoard,2);
            foreach(var train in platformBoard)
                railText.AppendLine($"{Local(site.Key,train.DepartureDay)}    {RegionalPassengerService.Number(train)}   "+
                    $"开往 {City(train.To)}　{train.Passengers}/{train.Link.Capacity} 人");
            railNext.text=railText.ToString().TrimEnd();
            var journey=book.Journey(site.Key,lastDestination,day);
            railFocus.SetEnabled(journey!=null && wbOwner.FindSiteForCity(lastDestination)!=null);
            if(journey==null){railTransfer.text="当前通行政策下无可用行程";return;}
            int elapsed=(int)Math.Round((journey.ArrivalDay-journey.DepartureDay)*1440);
            railText.Clear();
            string transfers=journey.Transfers==0?"直达":$"换乘 {journey.Transfers} 次";
            railText.AppendLine($"{transfers}   {journey.Kilometres:N0} km   用时 {elapsed/60} 时 {elapsed%60} 分   各站当地时间");
            for(int i=0;i<journey.Legs.Count;i++)
            {
                var leg=journey.Legs[i];
                if(i!=0)
                {
                    int wait=(int)Math.Round((leg.DepartureDay-journey.Legs[i-1].ArrivalDay)*1440);
                    railText.AppendLine($"    {City(leg.From)}站换乘，候车 {wait} 分钟");
                }
                railText.AppendLine($"{RegionalPassengerService.Number(leg)}   {City(leg.From)} {Local(leg.From,leg.DepartureDay)}"+
                    $" → {City(leg.To)} {Local(leg.To,leg.ArrivalDay)}");
            }
            railTransfer.text=railText.ToString().TrimEnd();
        }
    }
}
