using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    internal sealed partial class TownDemoHud
    {
        Button farm;
        void BuildFarmButton(VisualElement inventory)
        {
            farm=Action(inventory,"",()=>wbOwner.VisitFarm(wbOwner.CityWindowSite));
            farm.name="townVisitFarm";
            farm.style.height=32;
            farm.style.flexShrink=0;
            farm.style.marginTop=4;
            farm.style.alignSelf=Align.Stretch;
            farm.tooltip="到实地查看。牲畜按月繁育，冬季会消耗余粮，成熟畜产送入本城仓库。";
        }

        void UpdateFarmButton(TownSite site)
        {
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

        internal void VisitFarm(TownSite target)
        {
            if(!MayVisitCity || target==null || target.Scale<=0 || target.Village)return;
            CloseCityWindow();
            nav.EndPartyTracking();
            CancelPersonVisit();
            farmVisit=target;
            visitTimeout=Time.unscaledTime+8;
            visitZoom=tileAngle/target.Scale*6;
            if(!ReadyForFarm(target))
            {
                if(nav.IsAtlas)nav.GoGlobe(host.CalendarDay);
                nav.BeginTownView(target.Location,visitZoom,host.CalendarDay);
            }
            refreshIn=0;
        }

        bool ReadyForFarm(TownSite target)
        {
            if(!InStreets || streetView.Site.Key!=target.Key ||
                !streetView.FarmTarget(CityLivestock.Head(target.City)>0,out var metres))return false;
            farmVisit=null;
            nav.BeginTownView(target.Offset(metres),tileAngle/target.Scale*56,host.CalendarDay);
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
