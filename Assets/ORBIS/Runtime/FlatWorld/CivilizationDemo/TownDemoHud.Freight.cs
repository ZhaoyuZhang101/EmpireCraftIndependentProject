using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    internal sealed partial class TownDemoHud
    {
        readonly List<OverlandDispatch> manifests=new();
        readonly Button[] shipmentLines=new Button[4];
        Label shipmentCount,shipmentHelp;
        Button previousGoods,nextGoods;
        int shipmentPage,shipmentCity=int.MinValue,manifestHash;

        void BuildShipmentLedger(VisualElement inventory)
        {
            var container=MakeSection(inventory,"货运簿",out shipmentCount);
            container.name="townFreightLedger";
            shipmentHelp=Text(container,"town-profile-note");
            for(int i=0;i<shipmentLines.Length;i++)
            {
                int row=i;
                var button=Action(container,"",()=>
                {
                    int index=row+shipmentPage*shipmentLines.Length;
                    if(index<manifests.Count && !manifests[index].IsFinished)
                        wbOwner.FindShipment(manifests[index]);
                });
                button.name="townShipment"+row;
                button.style.unityTextAlign=TextAnchor.MiddleLeft;
                button.style.marginBottom=3;
                button.style.height=30;
                button.style.flexShrink=0;
                button.style.minWidth=0;
                button.style.alignSelf=Align.Stretch;
                shipmentLines[i]=button;
            }
            var nav=Box(container,"town-row");
            previousGoods=Action(nav,"上一页",()=>{shipmentPage=Math.Max(0,shipmentPage-1); ShowShipments();});
            nextGoods=Action(nav,"下一页",()=>{if((shipmentPage+1)*shipmentLines.Length<manifests.Count) shipmentPage++; ShowShipments();});
        }

        void UpdateShipmentLedger(TownSite site)
        {
            if(shipmentCity!=site.Key) {shipmentCity=site.Key; shipmentPage=0; manifestHash=-1;}
            manifests.Clear();
            int hash=17;
            foreach(var d in wbOwner.Empire.OverlandDispatches)
            {
                if(d.IsFinished || !d.IsFreight || d.ToSiteKey!=site.Key && d.FromSiteKey!=site.Key) continue;
                manifests.Add(d);
                unchecked
                {
                    hash=hash*31+d.Id.GetHashCode();
                    hash=hash*31+d.CaptainId;
                    hash=hash*31+(int)d.Stop*4+(int)d.Phase;
                    hash=hash*31+(int)(d.Progress*100);
                }
            }
            if(hash==manifestHash)return;
            manifestHash=hash;
            ShowShipments();
        }

        void ShowShipments()
        {
            int size=shipmentLines.Length, pages=Math.Max(1,(manifests.Count+size-1)/size);
            shipmentPage=Math.Min(shipmentPage,pages-1);
            shipmentCount.text=pages==1?$"{manifests.Count} 队":$"{manifests.Count} 队   {shipmentPage+1}/{pages}";
            shipmentHelp.text=manifests.Count==0?"当前没有在途货物。道路通车后，余货与缺口会促成交易。":"点选货单跟随车队，拖动地图退出。悬停查看详情。";
            Visible(previousGoods,pages>1); Visible(nextGoods,pages>1);
            previousGoods.SetEnabled(shipmentPage>0); nextGoods.SetEnabled(shipmentPage<pages-1);
            for(int i=0;i<size;i++)
            {
                var button=shipmentLines[i];
                int row=i+size*shipmentPage;
                bool visible=row<manifests.Count;
                Visible(button,visible);
                if(!visible)continue;
                var d=manifests[row];
                bool inbound=(d.Returning?d.FromSiteKey:d.ToSiteKey)==shipmentCity;
                string far=shipmentCity==d.FromSiteKey ? d.ToName : d.FromName;
                string state=d.Stop==FreightStop.Loading ? "装货" : d.Stop==FreightStop.Unloading ? "卸货" :
                    $"{(int)((d.Returning?1f-d.Progress:d.Progress)*100)}%";
                var type=d.PrincipalGood;
                string cargo=type==OverlandCargoType.None ? (d.Returning?"空车":"采购") :
                    $"{OverlandCargoBundle.NameOf(type)} {d.Payload.Get(type)}";
                if (d.Payload.TotalUnits>d.Payload.Get(type)) cargo+=" 等";
                string prefix=d.Kind==OverlandDispatchKind.ReconstructionAid?"重建援运 · ":"";
                button.text=$"{prefix}{(inbound?"来自":"发往")} {far}   ·   {cargo}   ·   {state}";
                button.tooltip=d.Manifest();
            }
        }
    }

    public sealed partial class TownCivilizationDemo
    {
        void UpdateTrackedShipment()
        {
            if(nav.MovingShipment==0)return;
            foreach(var d in empire.OverlandDispatches)
            {
                if(d.Id!=nav.MovingShipment)continue;
                if(roads.LocateShipment(d,out var loc))nav.MoveShipment(d.Id,loc);
                return;
            }
            nav.EndPartyTracking();
        }

        internal void FindShipment(OverlandDispatch d)
        {
            if(!nav || d==null || d.IsFinished || !empire.OverlandDispatches.Contains(d))return;
            if(!roads.LocateShipment(d,out var location))
            {
                if(!byKey.TryGetValue(d.FromSiteKey,out var fallback))return;
                location=fallback.Location;
            }
            CloseCityWindow();
            nav.TrackShipment(d.Id,location, Mathf.Clamp(nav.PixelsPerTile,190,990),host.CalendarDay);
            refreshIn=0;
        }
    }

    internal sealed partial class TownRoadNetwork
    {
        internal bool LocateShipment(OverlandDispatch d,out Orbis.Planet.PlanetLocation location)
        {
            location=default;
            if(d==null || d.IsFinished)return false;
            if(projected.TryGetValue(Pair(d.FromSiteKey,d.ToSiteKey),out var link))
            {
                var carrier=d.IsFreight?ProjectCarrier(link,d):null;
                location=carrier?.At(carrier.Station) ?? link.TravelAt(d.FromSiteKey==link.A.Key ? d.RoadProgress : 1f-d.RoadProgress);
                return true;
            }
            // A distant map may not have a mesh yet. Centre on the paid plan
            // so the normal visibility pass can publish the exact route.
            var key=Pair(d.FromSiteKey,d.ToSiteKey);
            var plan=RoadNetwork.PlanOf(key);
            if(plan==null || plan.tiles.Count<2)return false;
            float progress=d.FromSiteKey==key.Item1?d.RoadProgress:1f-d.RoadProgress;
            int tile=plan.tiles[Mathf.RoundToInt((plan.tiles.Count-1)*progress)];
            location=Orbis.Planet.PlanetCoordinateSystem.FromMapUV((tile%map.Width+.5)/map.Width,(tile/map.Width+.5)/map.Height);
            return true;
        }
    }
}
