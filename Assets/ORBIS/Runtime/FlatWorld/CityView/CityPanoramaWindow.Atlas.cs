using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Orbis.Flat;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    internal sealed partial class CityPanoramaWindow
    {
        sealed class Edition
        {
            internal GoogleMaps2DRenderer Atlas;
            internal CityMapSheet Sheet;
            internal int Epoch,Observed,RailPaths,ChartRevision;
            internal TownRoadNetwork.ChartTraffic Traffic;
            internal double Hour;
        }

        CityTheme theme;
        CityMapViewport plan;
        CityMapSheet paper;
        GoogleMaps2DRenderer source;
        TownRoadNetwork.ChartTraffic sourceTraffic,printedTraffic;
        VisualElement layer,strip,legend,scaleBox;
        Label scaleName;
        readonly List<Label> captions=new();
        Image basemap;
        Texture2D pixels;
        float paperOpacity,earliestPrint,nextTraffic;
        Task<Edition> draw;
        int mapEpoch,observations,chartRevision;
        float nextRegionalCheck;
        bool requested;
        double clockHour;
        const double Density=1.18,Margin=1.34;
        Vector2Int ScreenSize=>new Vector2Int(
            Mathf.Max(40,float.IsNaN(stageHost.contentRect.width)?1070:Mathf.RoundToInt(stageHost.contentRect.width)),
            Mathf.Max(40,float.IsNaN(stageHost.contentRect.height)?560:Mathf.RoundToInt(stageHost.contentRect.height)));
        internal bool MapReady=>PlanVisible && paper!=null && paper.Theme==theme && paperOpacity>.995f &&
            !requested && draw==null && Math.Abs(plan.Scale*Density-paper.View.Scale)<.000001 &&
            (plan.Centre-paper.View.Centre).Length*plan.Scale<1;
        internal int RailPaths{get;private set;}
        internal CityMapSheet Sheet=>paper;
        internal CityMapViewport WindowView=>plan;
        internal bool SheetPrinting=>draw!=null;
        internal int Printed{get;private set;}

        static Color Pigment(int rgb,byte alpha=255)=>new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,alpha);

        static void Round(VisualElement element,float amount)
        {
            var s=element.style;
            s.borderBottomLeftRadius=s.borderBottomRightRadius=s.borderTopLeftRadius=s.borderTopRightRadius=amount;
        }

        static void Passive(VisualElement item)
        {
            item.pickingMode=PickingMode.Ignore;
            item.style.position=Position.Absolute;
        }

        void CreatePaper()
        {
            layer=new VisualElement{name="city-plan"};
            Passive(layer);
            layer.style.left=layer.style.top=layer.style.bottom=layer.style.right=0;
            layer.style.backgroundColor=Pigment(0xF4F3EF);
            layer.style.overflow=Overflow.Hidden;
            layer.style.display=DisplayStyle.None;
            strip=new VisualElement{usageHints=UsageHints.GroupTransform};
            Passive(strip);
            strip.style.transformOrigin=new TransformOrigin(0,0);
            strip.style.left=strip.style.top=0;
            basemap=new Image{scaleMode=ScaleMode.StretchToFill};
            Passive(basemap);
            basemap.style.left=basemap.style.top=0;
            basemap.style.width=basemap.style.height=Length.Percent(100);
            strip.Add(basemap);layer.Add(strip);

            legend=Row();
            Passive(legend);legend.style.left=12;legend.style.bottom=12;
            legend.style.paddingLeft=legend.style.paddingRight=11;
            legend.style.height=30;legend.style.backgroundColor=Pigment(0xFFFFFF,244);
            Round(legend,7);Border(legend,1,new Color32(181,186,190,140));
            layer.Add(legend);

            scaleBox=new VisualElement();Passive(scaleBox);
            scaleBox.style.bottom=14;scaleBox.style.right=16;
            scaleBox.style.backgroundColor=Pigment(0xFFFFFF,218);
            scaleBox.style.borderBottomWidth=2;scaleBox.style.borderBottomColor=Pigment(0x384D59);
            scaleName=new Label{pickingMode=PickingMode.Ignore};
            scaleName.style.fontSize=11;scaleName.style.color=Pigment(0x324858);
            scaleName.style.unityTextAlign=TextAnchor.MiddleCenter;
            scaleBox.Add(scaleName);layer.Add(scaleBox);
            stageHost.Add(layer);
        }

        double LimitScale(int width,int height,double scale,out double bound)
        {
            bound=site?.HalfExtent??CityViewTerrain.MapHalfExtent;
            // A pending facility refresh keeps the printed chart in use.
            // A small drag must not snap the camera back to the city while
            // the same timetable and its trains are still interactive.
            if(LiveRail && connectedBound>bound)bound=connectedBound;
            double min=Math.Max(.035,Math.Max(width,height)*.45/bound);
            return Math.Clamp(scale,Math.Min(min,9.0),9.0);
        }

        CityMapViewport Clamped(CityMapViewport proposed)
        {
            double scale=LimitScale(proposed.Width,proposed.Height,proposed.Scale,out double bound);
            var c=proposed.Centre;
            return new CityMapViewport(new CityPoint(Math.Clamp(c.X,-bound,bound),Math.Clamp(c.Y,-bound,bound)),
                proposed.Width,proposed.Height,scale);
        }

        // Keep the opening frame on the city. On a deliberate zoom out the
        // chart may also show a neighbouring platform already captured in
        // this exact edition. Distant services never enlarge the pan bounds.
        void RevealConnectingStations()
        {
            if(!LiveRail || focusSite==null || printedTraffic==null)return;
            int from=focusSite.Key;
            foreach(var station in paper.Stations)
            {
                int to=station.Key;
                if(to<0 || to==from || !printedTraffic.Lines.ContainsKey((Math.Min(from,to),Math.Max(from,to))))continue;
                double radius=station.Point.Length;
                if(radius>CityViewTerrain.MapHalfExtent*1.46)continue;
                connectedBound=Math.Max(connectedBound,1.25*radius);
            }
        }

        internal void MoveAtlas(Vector2 by)
        {
            if(!PlanVisible)return;
            plan=Clamped(plan.Panned(by.x,by.y));
            RequestPaper(false);
        }

        void ClearSheet()
        {
            ++mapEpoch;source=null;paper=null;requested=false;paperOpacity=0;
            sourceTraffic=printedTraffic=null;
            layer.style.display=DisplayStyle.None;
            CloseInspector();
        }

        void RequestPaper(bool urgent)
        {
            if(!PlanVisible || shown?.City==null)return;
            if(urgent)++mapEpoch;
            requested=true;
            // Existing ink follows the cursor at full frame rate. A new
            // viewport is painted only once the gesture settles.
            earliestPrint=Time.unscaledTime+(urgent?0:.115f);
            if(paper!=null)TransformPaper();
        }

        double LocalClock
        {
            get
            {
                if(!IsCurrent || focusSite==null || settlement==null)return 8.25;
                double turns=settlement.DevelopmentDay+focusSite.Location.Longitude/(Math.PI*2);
                return double.IsNaN(turns)?12:(turns-Math.Floor(turns))*24;
            }
        }

        void StartPaper()
        {
            if(draw!=null || !PlanVisible || !requested || shown?.Layout==null || shownKey!=WantedKey)return;
            var current=shown;
            var currentFields=shownFields;
            var atlas=source;
            int width=(int)Math.Ceiling(plan.Width*Margin*Density);
            int height=(int)Math.Ceiling(plan.Height*Margin*Density);
            var view=new CityMapViewport(plan.Centre,width,height,plan.Scale*Density);
            var themeNow=theme;
            int epoch=mapEpoch;
            int count=0;
            var hour=LocalClock;
            float[] pressure=theme==CityTheme.Traffic && IsCurrent && demo?.Streets!=null?
                demo.Streets.SampleTraffic(focusSite,current.City.Graph,out count):null;
            int revision=IsCurrent ? demo?.Roads?.ChartRevision??0 : chartRevision;
            bool updateContext=IsCurrent && (atlas==null || revision!=chartRevision);
            var chart=updateContext ? demo?.Roads?.CaptureChart(focusSite,current.Era>=4):null;
            int captured=chart?.Region.Rails.Count??(atlas==null?0:RailPaths);
            var traffic=updateContext || atlas==null?chart?.Traffic:sourceTraffic;
            requested=false;
            nextTraffic=Time.unscaledTime+4;
            if(paper==null)
            {
                busyLabel.text="正在绘制"+ThemeNames[(int)theme]+"地图……";
                busyLabel.style.display=DisplayStyle.Flex;
            }
            draw=Task.Run(()=>
            {
                if(atlas==null)atlas=new GoogleMaps2DRenderer(current.City,current.Layout,current.Assessment,currentFields,region:chart?.Project());
                else if(updateContext)atlas=atlas.WithRegion(chart?.Project());
                return new Edition{Atlas=atlas,Sheet=atlas.Draw(view,themeNow,hour,pressure,Density),Epoch=epoch,
                    Observed=count,Hour=hour,RailPaths=captured,ChartRevision=revision,Traffic=traffic};
            });
        }

        void TickPaper()
        {
            if(draw!=null && draw.IsCompleted)
            {
                var job=draw;draw=null;
                if(job.Status==TaskStatus.RanToCompletion)
                {
                    var item=job.Result;
                    if(item.Epoch==mapEpoch && item.Sheet.Theme==theme && PlanVisible && shownKey==WantedKey)
                    {
                        source=item.Atlas;sourceTraffic=item.Traffic;
                        RailPaths=item.RailPaths;chartRevision=item.ChartRevision;
                        // Allow a small movement during the print, but never
                        // flash an old station from the other end of town.
                        if(paper==null || (item.Sheet.View.Centre-plan.Centre).Length*plan.Scale<plan.Height*.28)
                            Mount(item);
                    }
                }
                else
                {
                    if(job.Exception!=null)Debug.LogException(job.Exception);
                    busyLabel.style.display=DisplayStyle.None;
                    factsLabel.text="地图未能加载，已切回立体街巷。";
                    SetPresentation(CityPresentation.Street);playing=false;
                }
            }
            if(PlanVisible)
            {
                var size=ScreenSize;
                if(size.x!=plan.Width || size.y!=plan.Height)
                {
                    plan=Clamped(new CityMapViewport(plan.Centre,size.x,size.y,plan.Scale));
                    RequestPaper(false);
                }
                if(IsCurrent && source!=null && draw==null && Time.unscaledTime>=nextRegionalCheck)
                {
                    nextRegionalCheck=Time.unscaledTime+.65f;
                    if(chartRevision!=(demo?.Roads?.ChartRevision??0))
                    {
                        // Keep the old sheet interactive until the related
                        // stations, street ends and their hit data are ready.
                        if(!requested)RequestPaper(true);
                    }
                }
                if(theme==CityTheme.Traffic && IsCurrent && draw==null && !requested && Time.unscaledTime>=nextTraffic)
                {
                    nextTraffic=Time.unscaledTime+1;
                    if(Math.Abs(LocalClock-clockHour)>.10 || demo?.InStreets==true || observations>0)RequestPaper(true);
                }
                if(requested && draw==null && (Time.unscaledTime>=earliestPrint || paper==null || PastMargin()))StartPaper();
            }
            float goal=PlanVisible && paper!=null?1:0;
            if(goal!=paperOpacity)
            {
                paperOpacity=Mathf.MoveTowards(paperOpacity,goal,Time.unscaledDeltaTime*5.5f);
                layer.style.opacity=paperOpacity;
                layer.style.display=paperOpacity>0?DisplayStyle.Flex:DisplayStyle.None;
            }
        }

        bool PastMargin()
        {
            var v=paper.View;
            var d=v.Centre-plan.Centre;
            return Math.Abs(d.X)+plan.Width*.5/plan.Scale>v.Width*.495/v.Scale ||
                Math.Abs(d.Y)+plan.Height*.5/plan.Scale>v.Height*.495/v.Scale;
        }

        void Mount(Edition item)
        {
            Printed++;
            paper=item.Sheet;observations=item.Observed;clockHour=item.Hour;
            var v=paper.View;
            if(!pixels || pixels.width!=v.Width || pixels.height!=v.Height)
            {
                if(pixels)CityViewStage.Free(pixels);
                pixels=new Texture2D(v.Width,v.Height,TextureFormat.RGBA32,false,false)
                {name="City street atlas",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear,hideFlags=HideFlags.DontSave};
                basemap.image=pixels;
            }
            pixels.LoadRawTextureData(paper.Pixels);
            pixels.Apply(false,false);
            basemap.MarkDirtyRepaint();
            strip.style.width=(float)(v.Width/Density);
            strip.style.height=(float)(v.Height/Density);
            int used=0;
            foreach(var caption in paper.Labels)
            {
                if(used==captions.Count)
                {
                    var title=new Label{enableRichText=false};
                    Passive(title);
                    title.style.unityTextAlign=TextAnchor.MiddleCenter;
                    title.style.paddingLeft=title.style.paddingRight=title.style.paddingTop=title.style.paddingBottom=0;
                    title.style.marginLeft=title.style.marginRight=title.style.marginTop=title.style.marginBottom=0;
                    title.style.whiteSpace=WhiteSpace.NoWrap;
                    strip.Add(title);captions.Add(title);
                }
                var label=captions[used++];
                var s=label.style;
                s.display=DisplayStyle.Flex;
                bool district=caption.Role==AtlasSymbol.District;
                bool street=caption.Role==AtlasSymbol.Street;
                bool stop=caption.Role==AtlasSymbol.Rail;
                label.text=caption.Text;
                bool timetable=stop && IsCurrent && focusSite!=null && caption.StationKey>=0;
                label.pickingMode=timetable?PickingMode.Position:PickingMode.Ignore;
                label.name=timetable?"atlas-platform-"+caption.StationKey:null;
                label.tooltip=timetable?"查看发车时间和目的地":"";
                s.left=(float)((caption.X-caption.Width*.5)/Density);
                s.top=(float)((caption.Y-caption.Height*.5+1.5)/Density);
                s.width=(float)(caption.Width/Density);
                s.height=(float)(caption.Height/Density)-3;
                s.fontSize=district?15:street?11:12;
                s.unityFontStyleAndWeight=district || stop?FontStyle.Bold:FontStyle.Normal;
                s.color=stop?Color.white:Pigment(street?0x354957:caption.Colour);
                s.backgroundColor=stop?Pigment(caption.Colour):district?Color.clear:Pigment(0xFFFFFF,(byte)(street?196:233));
                s.unityTextOutlineWidth=district?1.1f:0;
                s.unityTextOutlineColor=Pigment(0xFFFFFF,224);
                Round(label,stop?10:5);
            }
            for(int i=used;i<captions.Count;i++)
            {
                captions[i].name=null;
                captions[i].style.display=DisplayStyle.None;
            }
            if(pending==null && !waitingForRail)busyLabel.style.display=DisplayStyle.None;
            ClearLegend();
            if(printedTraffic!=item.Traffic)
            {
                printedTraffic=item.Traffic;
                lastMotion=double.NaN;nextMotion=0;
            }
            TransformPaper();
            Reassess();
        }

        void TransformPaper()
        {
            if(paper==null)return;
            var v=paper.View;
            var origin=plan.Pixel(v.Ground(0,0));
            float k=(float)(plan.Scale*Density/v.Scale);
            strip.style.translate=new Translate((float)origin.X,(float)origin.Y);
            strip.style.scale=new Scale(new Vector3(k,k,1));
            double goal=100/plan.Scale;
            double unit=Math.Pow(10,Math.Floor(Math.Log10(goal)));
            double value=unit*(goal>=unit*5?5:goal>=unit*2?2:1);
            scaleBox.style.width=(float)(value*plan.Scale);
            scaleName.text=value>=1000?$"{value/1000:0.#} 公里":$"{value:0} 米";
            UpdateSelection();
            if(activeTrains.Count>0 || openedStation>=0)trainOverlay.MarkDirtyRepaint();
        }

        void ReleaseAtlas()
        {
            if(pixels)CityViewStage.Free(pixels);
            pixels=null;source=null;paper=null;draw=null;
            sourceTraffic=printedTraffic=null;
        }
    }
}
