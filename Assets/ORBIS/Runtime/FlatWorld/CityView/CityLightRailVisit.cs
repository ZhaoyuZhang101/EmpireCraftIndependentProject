using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    internal sealed partial class TownDemoHud
    {
        Button visitLightRail;
        CityLightRail lastTramSurvey;
        Task<CityLightRail> directorySurvey;

        void InitializeLightRailVisit(VisualElement section)
        {
            visitLightRail=Action(section,"前往轻轨站",()=>wbOwner.VisitLightRail(wbOwner.CityWindowSite));
            visitLightRail.name="townVisitLightRail";
            visitLightRail.style.height=30;
            visitLightRail.style.marginTop=4;
            visitLightRail.style.flexShrink=0;
            visitLightRail.style.alignSelf=Align.Stretch;
            Visible(visitLightRail,false);
        }

        static Task<CityLightRail> ReadDirectory(CityViewResult view)=>
            Task.Run(()=>view.Layout.LightRail(view.City));

        void RefreshLightRailVisit(TownSite site)
        {
            var view=wbOwner.CityMaps?.StreetPlan(site.Key);
            if(directorySurvey?.IsCompleted==true)
            {
                if(directorySurvey.Exception!=null)Debug.LogException(directorySurvey.Exception.GetBaseException());
                directorySurvey=null;
            }
            var tram=view?.Layout.PublishedLightRail;
            if(tram==null && directorySurvey==null && view?.Era>=4 && view.City.Population>=9000 &&
                !view.City.Site.UnwalledVillage && view.City.Contracts==null)
                directorySurvey=ReadDirectory(view);
            bool available=tram?.Lines.Count>0;
            Visible(visitLightRail,available);
            if(!available)return;
            visitLightRail.SetEnabled(wbOwner.MayVisitStation);
            if(ReferenceEquals(lastTramSurvey,tram))return;
            lastTramSurvey=tram;
            int stops=0,transfer=0;
            foreach(var line in tram.Lines)
            foreach(var stop in line.Stops)
            {
                stops++;
                if(stop.Interchange>0)transfer++;
            }
            string title=tram.Lines[0].Elevated?"前往轻轨站":"前往电车站";
            visitLightRail.text=$"{title}　·　{tram.Lines.Count} 条线　{stops} 站";
            string links=transfer==0?"":$"其中 {transfer} 站可换乘地铁。";
            visitLightRail.tooltip=$"定位正在停靠或即将进站的列车。{links}悬停查看车速、乘客和下一站。";
        }
    }

    public sealed partial class TownCivilizationDemo
    {
        internal void VisitLightRail(TownSite target)
        {
            if(!MayVisitStation || target==null || target.Scale<=0)return;
            var plan=CityMaps?.StreetPlan(target.Key);
            var network=plan?.Layout.PublishedLightRail;
            if(network==null || network.Lines.Count==0)return;
            var stop=network.Lines[0].Stops[0];
            if(InStreets && streetView.Site.Key==target.Key && ReferenceEquals(streetView.Plan,plan))
            {
                double best=double.PositiveInfinity;
                var point=streetView.Frame.Centre;
                foreach(var train in streetView.StreetTrams)
                {
                    var call=train.Trip.Platform;
                    double distance=CityPoint.Distance(new CityPoint(point.x,point.z),call.Point);
                    double score=(train.Parked?100000:0)+train.Trip.SecondsToPlatform*120+distance;
                    if(score>=best)continue;
                    best=score;
                    stop=call;
                }
            }
            var focus=new Vector2((float)stop.Point.X,(float)stop.Point.Y);
            farmVisit=null;
            CancelPersonVisit();
            CloseCityWindow();
            nav.EndPartyTracking();
            if(nav.IsAtlas)nav.GoGlobe(host.CalendarDay);
            nav.BeginTownView(target.Offset(focus*CityViewTerrain.TownMetresPerCityMetre),
                tileAngle/(target.Scale*CityViewTerrain.TownMetresPerCityMetre)*16,host.CalendarDay);
            refreshIn=0;
        }
    }
}
