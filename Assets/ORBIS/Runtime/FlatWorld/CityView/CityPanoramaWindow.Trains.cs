using System;
using System.Collections.Generic;
using System.Text;
using EmpireCraft.Core;
using Orbis.Flat;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    internal sealed partial class CityPanoramaWindow
    {
        VisualElement railCard,trainOverlay;
        Label originName,serviceCount,stationTime;
        readonly Label[] trains=new Label[3];
        readonly List<IntercityRailRun> upcoming=new(3);
        readonly List<TownRoadNetwork.ChartTrain> activeTrains=new();
        readonly StringBuilder serviceText=new(164);
        int openedStation=-1;
        long boardMinute=long.MinValue;
        IntercityRailNetwork stationBook;
        double lastMotion=double.NaN;
        float nextMotion;
        internal int OpenedStation=>openedStation;
        internal IReadOnlyList<TownRoadNetwork.ChartTrain> TrainPositions=>activeTrains;

        void BuildStations()
        {
            trainOverlay=new VisualElement();
            Passive(trainOverlay);
            trainOverlay.style.left=trainOverlay.style.top=trainOverlay.style.right=trainOverlay.style.bottom=0;
            trainOverlay.generateVisualContent+=PaintTrains;
            layer.Insert(1,trainOverlay);

            railCard=new VisualElement{name="city-station"};
            var style=railCard.style;
            style.display=DisplayStyle.None;
            style.position=Position.Absolute;style.top=16;style.right=16;style.width=294;
            style.backgroundColor=Pigment(0xFBFCFE,250);
            style.paddingLeft=style.paddingRight=14;
            style.paddingTop=9;style.paddingBottom=12;
            Border(railCard,1,new Color32(155,177,191,190));Round(railCard,10);
            railCard.RegisterCallback<PointerDownEvent>(evt=>evt.StopPropagation());
            railCard.RegisterCallback<PointerUpEvent>(evt=>evt.StopPropagation());
            railCard.RegisterCallback<WheelEvent>(evt=>evt.StopPropagation());
            var head=Row();
            originName=Caption("",0x174F81,16,FontStyle.Bold);
            originName.name="city-station-title";
            originName.style.whiteSpace=WhiteSpace.Normal;originName.style.flexGrow=1;
            head.Add(originName);
            var close=new Button(HideStation){name="city-station-close",text="×",tooltip="关闭时刻表"};
            var cs=close.style;
            cs.width=cs.height=25;cs.flexShrink=0;
            cs.marginTop=cs.marginBottom=cs.marginRight=0;
            cs.paddingTop=cs.paddingBottom=cs.paddingLeft=cs.paddingRight=0;
            cs.fontSize=17;cs.color=Pigment(0x244B64);
            cs.backgroundImage=StyleKeyword.None;
            cs.backgroundColor=Pigment(0xE8EFF5);
            Border(close,0,Color.clear);Round(close,13);
            close.RegisterCallback<PointerEnterEvent>(_=>cs.backgroundColor=Pigment(0xCADFEF));
            close.RegisterCallback<PointerLeaveEvent>(_=>cs.backgroundColor=Pigment(0xE8EFF5));
            head.Add(close);
            railCard.Add(head);
            serviceCount=Caption("",0x5B6F7C,12);railCard.Add(serviceCount);
            stationTime=Caption("",0x254B5D,12,FontStyle.Bold);
            stationTime.style.marginTop=12;railCard.Add(stationTime);
            for(int i=0;i<trains.Length;i++)
            {
                var row=trains[i]=Caption("",0x304858,13);
                row.name="city-departure-"+i;
                row.style.whiteSpace=WhiteSpace.Normal;
                row.style.borderTopColor=Pigment(0xD9E1E6);row.style.borderTopWidth=1;
                row.style.marginTop=7;row.style.paddingTop=7;
                row.enableRichText=false;
                railCard.Add(row);
            }
            var footer=Caption("按各站当地时间显示  ·  客流为班次估算",0x607783,11);
            footer.style.marginTop=9;railCard.Add(footer);
            layer.Add(railCard);
        }

        void HideStation()
        {
            openedStation=-1;
            stationBook=null;
            if(railCard!=null)railCard.style.display=DisplayStyle.None;
            trainOverlay?.MarkDirtyRepaint();
        }

        bool TryStation(Vector2 local)
        {
            if(!IsCurrent || paper==null || shown.Era<4 || focusSite==null || demo==null)return false;
            var ground=plan.Ground(local.x,local.y);
            var sheetPoint=paper.View.Pixel(ground);
            int key=-1;
            foreach(var pin in paper.Labels)
            {
                if(pin.Role!=AtlasSymbol.Rail || pin.StationKey<0)continue;
                if(Math.Abs(pin.X-sheetPoint.X)>pin.Width*.5 || Math.Abs(pin.Y-sheetPoint.Y)>pin.Height*.5)continue;
                key=pin.StationKey;
                break;
            }
            if(key<0)
            {
                // Even when text is elided use the station that was printed,
                // rather than re-querying the latest mutable town catalogue.
                double best=13;
                foreach(var stop in paper.Stations)
                {
                    double d=(stop.Point-ground).Length*plan.Scale;
                    if(stop.Key<0 || d>best)continue;
                    key=stop.Key;best=d;
                }
            }
            if(key<0)return false;
            CloseInspector();
            openedStation=key;
            var s=railCard.style;
            PlaceStationCard(local);
            s.display=DisplayStyle.Flex;
            trainOverlay.MarkDirtyRepaint();
            boardMinute=long.MinValue;
            TickBoard();
            return true;
        }

        void PlaceStationCard(Vector2 cursor)
        {
            int best=int.MaxValue,corner=0;
            for(int i=0;i<4;i++)
            {
                bool left=(i&1)!=0,top=i<2;
                float height=263;
                var box=new Rect(left?16:plan.Width-310,top?16:plan.Height-height-52,294,height);
                int score=box.Contains(cursor)?20000:0;
                foreach(var stop in paper.Stations)
                {
                    var px=plan.Pixel(stop.Point);
                    if(box.Contains(new Vector2((float)px.X,(float)px.Y)))score+=stop.Key==openedStation?10000:500;
                }
                foreach(var pin in paper.Labels)
                {
                    var px=plan.Pixel(paper.View.Ground(pin.X,pin.Y));
                    double ratio=plan.Scale/paper.View.Scale;
                    double w=pin.Width*ratio,h=pin.Height*ratio;
                    if(px.X+w*.5<=box.xMin || px.X-w*.5>=box.xMax || px.Y+h*.5<=box.yMin || px.Y-h*.5>=box.yMax)continue;
                    score+=pin.Role==AtlasSymbol.Rail?300:pin.Role==AtlasSymbol.District?3:1;
                }
                if(score>=best)continue;
                best=score;corner=i;
            }
            var s=railCard.style;
            s.left=(corner&1)!=0?16:StyleKeyword.Auto;
            s.right=(corner&1)==0?16:StyleKeyword.Auto;
            s.top=corner<2?16:StyleKeyword.Auto;
            s.bottom=corner<2?StyleKeyword.Auto:52;
        }

        // A facility refresh can be pending while the current sheet is still
        // interactive. It must not blank a train or close a departure board.
        bool LiveRail=>shownKey==liveEra && shownKey==WantedKey && !showingPioneer &&
            !Scripted && shown?.City!=null && shown.Era>=4 && paper!=null && PlanVisible;

        void TickBoard()
        {
            if(openedStation<0)return;
            if(!LiveRail || demo?.FindSiteForCity(openedStation) is not TownSite origin)
            {HideStation();return;}
            double day=demo.PassengerDay;
            var book=printedTraffic?.Timetable;
            if(book==null || !book.TryStation(openedStation,out var here))
            {HideStation();return;}
            long minute=(long)Math.Floor(day*1440);
            if(book==stationBook && boardMinute==minute)return;
            stationBook=book;boardMinute=minute;
            string Clock(int key,double when)=>RegionalPassengerService.Clock(book,key,when,day);
            int pairs=0,international=0;
            foreach(var link in here.Services)
            {pairs+=link.DailyPairs;if(link.International)international++;}
            originName.text=origin.Name+(here.Hub?"枢纽站":"站");
            serviceCount.text=$"{here.Degree} 个方向  ·  每日 {pairs} 班"+
                (international>0?$"  ·  {international} 条国际线":"");
            stationTime.text="即将出发     "+Clock(openedStation,day);
            book.Departures(openedStation,day,upcoming,trains.Length);
            for(int i=0;i<trains.Length;i++)
            {
                var row=trains[i];
                row.style.display=i<upcoming.Count?DisplayStyle.Flex:DisplayStyle.None;
                if(i>=upcoming.Count)continue;
                var train=upcoming[i];
                var name=origin.City.World.Cities[train.To].Name;
                serviceText.Clear();
                serviceText.Append(Clock(train.From,train.DepartureDay)).Append("  →  ").Append(name)
                    .Append("  ").Append(Clock(train.To,train.ArrivalDay)).AppendLine();
                serviceText.Append(RegionalPassengerService.Number(train)).Append("    ")
                    .Append(RegionalPassengerService.Category(train)).Append("    ").Append(train.Passengers)
                    .Append('/').Append(train.Link.Capacity).Append(" 人");
                row.text=serviceText.ToString();
            }
        }

        // The UI draws moving symbols independently of the cached street sheet.
        // Only a real service can supply a train. A clock pause is an exact stop.
        void TickTrains()
        {
            TickBoard();
            if(!LiveRail || printedTraffic==null || demo==null || focusSite==null ||
                theme is not (CityTheme.Streets or CityTheme.Traffic))
            {
                if(activeTrains.Count>0){activeTrains.Clear();trainOverlay.MarkDirtyRepaint();}
                lastMotion=double.NaN;
                return;
            }
            double day=demo.PassengerDay;
            if(lastMotion==day || Time.unscaledTime<nextMotion)return;
            nextMotion=Time.unscaledTime+.033f;
            lastMotion=day;
            printedTraffic.Sample(focusSite,day,activeTrains);
            trainOverlay.MarkDirtyRepaint();
        }

        void PaintTrains(MeshGenerationContext context)
        {
            if(!PlanVisible || paper==null || (activeTrains.Count==0 && openedStation<0))return;
            var pen=context.painter2D;
            pen.lineCap=LineCap.Round;
            if(openedStation>=0)
                foreach(var stop in paper.Stations)
                {
                    if(stop.Key!=openedStation)continue;
                    var pt=plan.Pixel(stop.Point);
                    var centre=new Vector2((float)pt.X,(float)pt.Y);
                    pen.BeginPath();pen.Arc(centre,12,Angle.Degrees(0),Angle.Degrees(360));
                    pen.strokeColor=Pigment(0x1A659E,90);pen.lineWidth=6;pen.Stroke();
                    pen.BeginPath();pen.Arc(centre,11,Angle.Degrees(0),Angle.Degrees(360));
                    pen.strokeColor=Pigment(0x184D78);pen.lineWidth=1.5f;pen.Stroke();
                }
            foreach(var train in activeTrains)
            {
                var pt=plan.Pixel(train.At);
                if(pt.X<0 || pt.Y<0 || pt.X>plan.Width || pt.Y>plan.Height)continue;
                var z=new Vector2((float)pt.X,(float)pt.Y);
                var axis=new Vector2((float)train.Along.X,-(float)train.Along.Y);
                var tail=z-axis*5.4f;
                var nose=z+axis*5.4f;
                void Stroke(Vector2 a,Vector2 b,float width,Color colour)
                {
                    pen.lineWidth=width;pen.strokeColor=colour;
                    pen.BeginPath();pen.MoveTo(a);pen.LineTo(b);pen.Stroke();
                }
                Stroke(tail,nose,7.3f,Pigment(0xFFFFFF));
                Stroke(tail,nose,5.0f,Pigment(train.Underground?0x809AB6:0x0F4779));
                Stroke(nose-axis*1.2f,nose,2.8f,Pigment(0xFFE591));
            }
        }
    }
}
