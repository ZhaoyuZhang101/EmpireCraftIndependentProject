using System;
using System.Collections.Generic;
using Orbis.Flat;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    internal enum CityPresentation : byte { Auto, Plan, Street }

    internal sealed partial class CityPanoramaWindow
    {
        readonly TownCivilizationDemo demo;
        readonly TownSite focusSite;
        readonly Queue<int> scripts=new Queue<int>();
        int chapter,pendingKey,shownKey=int.MinValue;
        int WantedKey=>story==MetropolitanStyle.Auto?wantedEra:-((int)story*10+chapter);
        bool playing,waitingForRail,autoPlan;
        float dwell,overviewRadius;
        MetropolitanStyle story;
        CityPresentation presentation;
        Vector2 pressedAt;
        DropdownField stories;
        VisualElement[] modeButtons,themeButtons;
        VisualElement play,home;
        Label playTitle;
        static readonly string[] ThemeNames={"街道","区划","路况","地价","安防","污染","噪声","年代"};
        internal bool PlanVisible=>shown?.City!=null && (presentation==CityPresentation.Plan ||
            presentation==CityPresentation.Auto && autoPlan);
        internal bool Scripted=>story!=MetropolitanStyle.Auto;
        internal bool Playing=>playing;
        internal int Chapter=>Scripted && shownKey==WantedKey && pending==null?chapter:0;
        internal bool IsCurrent=>shownKey==liveEra && shownKey==WantedKey && pending==null && !waitingForRail && !showingPioneer;
        internal CityTheme Theme=>theme;

        void CacheResult(int key,CityViewResult result)
        {
            if(key<0 && !grown.ContainsKey(key))
            {
                while(scripts.Count>=2)grown.Remove(scripts.Dequeue());
                scripts.Enqueue(key);
            }
            grown[key]=result;
        }

        void BuildAtlas(VisualElement body)
        {
            var bar=Row();
            bar.style.height=32;bar.style.marginBottom=4;bar.style.flexShrink=0;
            var choices=new List<string>{"城市实况"};
            for(int i=1;i<=4;i++)choices.Add(CityChronicle.StyleName((MetropolitanStyle)i));
            stories=Choice(choices,147,"切换城市演进剧本。预演与当前世界分开，随时可回到实况。");
            stories.name="city-timeline";
            stories.RegisterValueChangedCallback(evt=>SelectStory((MetropolitanStyle)choices.IndexOf(evt.newValue),1));
            bar.Add(stories);
            play=Arc.Chip("播放",false,PlayStory);
            play.name="city-play";playTitle=play.Q<Label>();play.tooltip="从当前章节开始播放，等施工完成后进入下一章";
            bar.Add(play);Separator(bar);
            modeButtons=new VisualElement[3];
            string[] names={"自动","二维","三维"};
            for(int i=0;i<names.Length;i++)
            {
                int mode=i;
                var chip=Arc.Chip(names[i],i==(int)presentation,()=>SetPresentation((CityPresentation)mode));
                chip.name="city-mode-"+i;
                chip.tooltip=i==0?"缩远看平面图，拉近看立体建筑":i==1?"平面地图可拖动、缩放和查地块":"查看房屋与立体街巷";
                modeButtons[i]=chip;bar.Add(chip);
            }
            Separator(bar);
            themeButtons=new VisualElement[ThemeNames.Length];
            for(int i=0;i<themeButtons.Length;i++)
            {
                int index=i;
                var chip=Arc.Chip(ThemeNames[i],i==0,()=>SetTheme((CityTheme)index));
                chip.name="city-theme-"+i;
                chip.tooltip=i==1?"点选地块，查看功能和设置片区政策":i==2?"时段预测，近景有车时叠加实际慢行与排队":"切换到"+ThemeNames[i]+"地图";
                themeButtons[i]=chip;bar.Add(chip);
            }
            var spacer=new VisualElement();spacer.style.flexGrow=1;bar.Add(spacer);
            var smaller=Arc.Chip("缩小",false,()=>ZoomAtCentre(-1.5f));
            smaller.name="city-zoom-out";smaller.tooltip="以画面中心为准缩小";
            var closer=Arc.Chip("放大",false,()=>ZoomAtCentre(1.5f));
            closer.name="city-zoom-in";closer.tooltip="以画面中心为准放大";
            bar.Add(smaller);bar.Add(closer);
            home=Arc.Chip("全城",false,ResetCity);
            home.name="city-overview";home.tooltip="回到城市中心，重置相机";
            bar.Add(home);
            body.Add(bar);
            CreatePaper();
            CreateInspector();
            BuildStations();
        }

        static VisualElement Row()
        {
            var row=new VisualElement();
            row.style.flexDirection=FlexDirection.Row;row.style.alignItems=Align.Center;
            return row;
        }

        static DropdownField Choice(List<string> choices,int size,string hint)
        {
            var field=new DropdownField{choices=choices,tooltip=hint};
            field.SetValueWithoutNotify(choices[0]);
            field.style.width=size; field.style.minWidth=size;
            field.style.marginLeft=0;field.style.marginRight=5;
            // The global HUD pads popup fields for wide inspector rows. A
            // radius of 250 m must never be elided to a misleading "25".
            var input=field.Q(className:"unity-base-popup-field__input")??field.Q(className:"unity-base-field__input");
            if(input!=null)
            {
                input.style.paddingLeft=7;input.style.paddingRight=6;
                input.style.minWidth=0;input.style.marginLeft=0;
            }
            var text=field.Q<TextElement>();
            if(text!=null)
            {
                text.style.paddingLeft=text.style.paddingRight=0;
                text.style.marginLeft=text.style.marginRight=0;
                text.style.minWidth=0;text.style.flexGrow=1;
                text.style.fontSize=12;
            }
            return field;
        }

        static void Separator(VisualElement row)
        {
            var line=new VisualElement();
            line.style.width=1;line.style.height=15;line.style.backgroundColor=(Color)BorderMuted;
            line.style.marginLeft=line.style.marginRight=6;
            row.Add(line);
        }

        void UpdateToolbar()
        {
            stories.SetValueWithoutNotify(stories.choices[(int)story]);
            play.style.display=Scripted?DisplayStyle.Flex:DisplayStyle.None;
            playTitle.text=playing?"暂停":chapter==8?"重播":"播放";
            play.EnableInClassList("ec-on",playing);
            for(int i=0;i<modeButtons.Length;i++)
            {
                modeButtons[i].EnableInClassList("ec-on",i==(int)presentation);
                modeButtons[i].SetEnabled(!showingPioneer || i!=1);
            }
            for(int i=0;i<themeButtons.Length;i++)
            {
                themeButtons[i].EnableInClassList("ec-on",PlanVisible && i==(int)theme);
                themeButtons[i].SetEnabled(!showingPioneer);
            }
        }

        internal void SelectStory(MetropolitanStyle style,int stageNumber)
        {
            playing=false;
            if(style==MetropolitanStyle.Auto){Request(liveEra);return;}
            story=style;
            SeekChapter(stageNumber);
        }

        void SeekChapter(int stageNumber)
        {
            chapter=Math.Clamp(stageNumber,1,8);
            dwell=0;
            RequestView(CityChronicle.EraFor(chapter));
        }

        void AddChapters()
        {
            for(int i=1;i<=8;i++)
            {
                int step=i;
                var chip=Arc.Chip(i+"  "+CityChronicle.StageName(i),i==chapter,()=>SelectStory(story,step));
                chip.name="city-step-"+i;
                controls.Add(chip);
            }
        }

        internal void PlayStory()
        {
            if(!Scripted)return;
            playing=!playing;dwell=0;
            if(playing && chapter==8)SeekChapter(1);
            UpdateToolbar();
        }

        internal void SetPresentation(CityPresentation mode)
        {
            bool was=PlanVisible;
            presentation=mode;
            if(mode==CityPresentation.Auto)autoPlan=was?plan.Scale<.98:stage.Distance>1420;
            if(was && !PlanVisible)
            {
                stage.FromPlan(plan.Centre,plan.Height*.5/plan.Scale);
                CloseInspector();
            }
            if(!was && PlanVisible)UseFrame(AtOverview);
            if(!PlanVisible)theme=CityTheme.Streets;
            UpdateToolbar();
        }

        internal void SetTheme(CityTheme kind)
        {
            if(showingPioneer)return;
            if(!PlanVisible)SetPresentation(CityPresentation.Plan);
            if(theme!=kind)
            {
                theme=kind;
                RequestPaper(true);
            }
            ClearLegend();
            UpdateToolbar();
        }

        void ResetCity()
        {
            focused=null;
            stage.Frame(overviewRadius>0?overviewRadius:240);
            CloseInspector();
            if(presentation==CityPresentation.Auto)autoPlan=stage.Distance>1420;
            UseFrame(true);UpdateToolbar();
        }

        void ViewLoaded(bool keep)
        {
            if(!keep)
            {
                overviewRadius=stage.Distance/2.9f;
                autoPlan=stage.Distance>1420 && !Scripted;
                UseFrame(true);
            }
            else Reassess();
            source=null;
            RequestPaper(true);
            dwell=0;
        }

        bool AtOverview=>Math.Abs(stage.Distance-overviewRadius*2.9)<.6 && stage.PlanCentre.Length<.1;

        double connectedBound;
        void UseFrame(bool fit=false)
        {
            connectedBound=0;
            var size=ScreenSize;
            plan=Clamped(new CityMapViewport(stage.PlanCentre,size.x,size.y,size.y/(stage.PlanHalfHeight*2)));
            // Opening the chart from a whole-city frame may include the
            // contiguous suburbs. Normal wheel and drag gestures never snap.
            if(fit && PlanVisible && shown?.City!=null)FitDistrict();
            RequestPaper(true);
        }

        void FitDistrict()
        {
            var origin=shown.City.Site.Centre;
            double x0=origin.X-40,x1=origin.X+40,y0=origin.Y-40,y1=origin.Y+40;
            void Include(CityPoint p,double pad=0)
            {
                x0=Math.Min(x0,p.X-pad);x1=Math.Max(x1,p.X+pad);
                y0=Math.Min(y0,p.Y-pad);y1=Math.Max(y1,p.Y+pad);
            }
            foreach(var lot in shown.Layout.Lots)
                if(lot.Outline!=null)foreach(var p in lot.Outline)Include(p);
            foreach(var wall in shown.City.Walls)
                if(!wall.Demolished && wall.Outline!=null)foreach(var p in wall.Outline)Include(p);
            if(shown.City.Station is CityPoint stop)Include(stop,24);
            foreach(var span in shown.Layout.Bridges){Include(span.Start);Include(span.End);}
            if(IsCurrent && demo?.CityMaps!=null && focusSite?.Scale>0)
            {
                // Use occupied parcels rather than very long unfinished
                // approach roads when fitting a cluster of adjacent towns.
                double r=Math.Clamp(Math.Max(x1-x0,y1-y0)*.53,168,625);
                var nearby=new List<(TownSite site,CityStreetAccess access)>();
                demo.CityMaps.Surroundings(focusSite.Location,(r+90)*focusSite.Scale,nearby);
                foreach(var n in nearby)
                {
                    if(n.site.Key==focusSite.Key || n.access.Pioneer)continue;
                    var at=focusSite.LocalMetres(n.site.Location);
                    double pad=Math.Clamp(n.access.Parcels.Radius*n.site.Scale/focusSite.Scale,35,Math.Min(355,r*1.75));
                    if(at.magnitude>r+pad+180)continue;
                    Include(new CityPoint(at.x,at.y),pad*1.05);
                    if(n.access.Station.HasValue)
                    {
                        var q=n.access.Station.Value;
                        var pin=focusSite.LocalMetres(n.site.Offset(new Vector2((float)q.X,(float)q.Y)));
                        Include(new CityPoint(pin.x,pin.y),25);
                    }
                }
            }
            double scale=Math.Min((plan.Width-94)/(x1-x0),(plan.Height-95)/(y1-y0));
            plan=Clamped(new CityMapViewport(new CityPoint((x1+x0)*.5,(y1+y0)*.5),plan.Width,plan.Height,scale));
        }

        internal void ZoomCity(float steps,Vector2 anchor)
        {
            if(!PlanVisible)
            {
                stage.Zoom(steps);
                if(!showingPioneer && presentation==CityPresentation.Auto && steps<0 && stage.Distance>1420)
                {
                    autoPlan=true;UseFrame();UpdateToolbar();
                }
                return;
            }
            if(steps<0)RevealConnectingStations();
            // Clamp before anchoring. Clamping only the final viewport
            // pans the sheet every time the wheel hits a scale limit.
            double next=LimitScale(plan.Width,plan.Height,plan.Scale*Math.Pow(.88,-steps),out _);
            if(Math.Abs(next-plan.Scale)<1e-9)return;
            plan=Clamped(plan.ZoomAt(anchor.x,anchor.y,next/plan.Scale));
            if(presentation==CityPresentation.Auto && steps>0 && plan.Scale>.98)
            {
                autoPlan=false;
                stage.FromPlan(plan.Centre,plan.Height*.5/plan.Scale);
                CloseInspector();UpdateToolbar();
            }
            else RequestPaper(false);
        }

        void TickPresentation()
        {
            TickPaper();
            TickTrains();
            if(paperOpacity<.999f || !PlanVisible)stage.Tick();
            else stage.TickPlan();
            if(!playing || !Scripted || Chapter==0 || stage.UnderConstruction ||
                PlanVisible && !MapReady)return;
            dwell+=Mathf.Min(.12f,Time.unscaledDeltaTime);
            if(dwell<2.45f)return;
            if(chapter>=8){playing=false;UpdateToolbar();}
            else SeekChapter(chapter+1);
        }
    }
}
