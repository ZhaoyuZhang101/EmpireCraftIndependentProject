using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    internal sealed partial class TownDemoHud
    {
        Button farm,surveyedFarm;
        void BuildFarmButton(VisualElement inventory)
        {
            farm=Action(inventory,"",()=>wbOwner.VisitFarm(wbOwner.CityWindowSite));
            farm.name="townVisitFarm";
            farm.style.height=32;
            farm.style.flexShrink=0;
            farm.style.marginTop=4;
            farm.style.alignSelf=Align.Stretch;
            farm.tooltip="到实地查看。牲畜按月繁育，冬季会消耗余粮，成熟畜产送入本城仓库。";
            surveyedFarm=Action(inventory,"",()=>wbOwner.VisitFarm(wbOwner.CityWindowSite,true));
            surveyedFarm.name="townVisitFields";
            surveyedFarm.style.height=32;
            surveyedFarm.style.flexShrink=0;
            surveyedFarm.style.marginTop=4;
            surveyedFarm.style.alignSelf=Align.Stretch;
            surveyedFarm.tooltip="查看已划定的农田。采果、清树、除根后才翻土播种，运回仓库后才计入库存。";
        }

        void UpdateFarmButton(TownSite site,TownSettlement town)
        {
            var land=town.Cropland;
            bool ready=land?.Plots.Count>0;
            Visible(surveyedFarm,ready);
            if(ready)
            {
                int working=0,planted=0,readyForHarvest=0;
                foreach(var p in land.Plots)
                {
                    if(p.Worker>=0)working++;
                    if(!p.Planted)continue;
                    planted++;
                    if(p.Maturity(town.DevelopmentDay)>=1)readyForHarvest++;
                }
                string status=town.IsNight?"夜休":town.UnderSiegeBlockade?"停工":working>0?$"{working} 人出工":
                    readyForHarvest>0?$"待收 {readyForHarvest} 块":"生长中";
                surveyedFarm.text=$"已播 {planted}/{land.Plots.Count} 块　{status}　›　查看田间";
                surveyedFarm.SetEnabled(wbOwner.MayVisitCity);
            }
            int beds=0;
            var c=site.City;
            int head=site.Village?0:CityLivestock.Head(c);
            if(!site.Village && c!=null && FlatHarvestResources.TryGetExisting(c.World.Map,out var stock)
                && stock.GatheringFarms.TryGetValue(c.Id,out var field))
                foreach(double sown in field.Sown)if(!double.IsNaN(sown))beds++;
            Visible(farm,head+beds>0);
            if(head+beds==0)return;
            farm.SetEnabled(wbOwner.MayVisitCity);
            farm.text=head>0?$"牧群 {head:N0} 头    ·    在耕 {beds} 块    ›    查看牧场":$"在耕 {beds} 块    ›    查看农田";
        }
    }

    public sealed partial class TownCivilizationDemo
    {
        TownSite farmVisit;
        float visitTimeout,visitZoom;
        internal bool MayVisitCity=>nav && host.StreetViewEnabled && FlatCityMaps && activeBattle==null;

        bool visitingFields;
        // A regional camera may still be using the previous town's chart,
        // or none at all. Establish the destination's metre before TownZoom
        // clamps the request. StreetClose remains the physical zoom limit.
        float VisitScale(TownSite target,float pixelsPerMetre)
        {
            nav.SetStreetScale(target.Scale*CityViewTerrain.TownMetresPerCityMetre/tileAngle);
            return nav.CityMetresPerTile*Mathf.Min(pixelsPerMetre,nav.StreetClose);
        }

        internal void VisitFarm(TownSite target,bool fields=false)
        {
            if(!MayVisitCity || target==null || target.Scale<=0)return;
            visitingFields=fields || target.Village;
            if(visitingFields && (!states.TryGetValue(target.Key,out var owner) || !(owner.Cropland?.Plots.Count>0)))return;
            CloseCityWindow();
            nav.EndPartyTracking();
            CancelPersonVisit();
            farmVisit=target;
            visitTimeout=Time.unscaledTime+8;
            if(!ReadyForFarm(target))
            {
                if(nav.IsAtlas)nav.GoGlobe(host.CalendarDay);
                visitZoom=VisitScale(target,6);
                nav.BeginTownView(target.Location,visitZoom,host.CalendarDay);
            }
            refreshIn=0;
        }

        bool ReadyForFarm(TownSite target)
        {
            if(!InStreets || streetView.Site.Key!=target.Key)return false;
            Vector2 metres;
            float ppm=56;
            if(visitingFields)
            {
                if(!streetView.FieldCamera(out metres,out bool onDuty))return false;
                ppm=onDuty?46:12;
            }
            else if(!streetView.FarmTarget(CityLivestock.Head(target.City)>0,out metres))return false;
            farmVisit=null;
            nav.BeginTownView(target.Offset(metres*CityViewTerrain.TownMetresPerCityMetre),VisitScale(target,ppm),host.CalendarDay);
            return true;
        }

        void FinishFarmVisit()
        {
            if(farmVisit==null)return;
            // Wait for the normal asynchronous survey without taking control
            // back if the player has moved away in the meantime.
            if(!MayVisitCity || !nav.IsFlat || nav.IsAtlas || Time.unscaledTime>visitTimeout ||
                IsCityWindowOpen || farmVisit.City?.World!=empire ||
                Mathf.Abs(nav.PixelsPerTile-visitZoom)>1.5f ||
                farmVisit.LocalMetres(nav.ChartCentre).sqrMagnitude>9)
            { farmVisit=null; return; }
            ReadyForFarm(farmVisit);
        }
    }
}
