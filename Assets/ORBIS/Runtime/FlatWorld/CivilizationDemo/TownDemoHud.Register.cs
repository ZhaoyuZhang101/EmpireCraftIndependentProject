using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    internal sealed partial class TownDemoHud
    {
        const int PersonsPerPage = 8;
        readonly List<Person> roster=new List<Person>();
        VisualElement registerRows, registerNav, relativeLinks;
        Label registerTitle, registerPageNumber, recordSummary, recordHistory;
        Button rosterPrev, rosterNext, backInRegister, findSite, visitResident, toggleHistory;
        int rosterPage, rosterRevision, rosterMonth, rosterLife, recordMonth, recordRevision, recordId=-1;
        City rosterCity;
        bool showingHistory, hasFamilyLinks, followingRecord;
        long recordShipment;
        bool recordReturning;

        void InitializeCityRegister(VisualElement body)
        {
            var page=wbTabPages[4]=new VisualElement { pickingMode=PickingMode.Ignore };
            body.Add(page);
            var list=MakeSection(page,"本城人物",out _);
            registerTitle=Text(list,"town-profile-note");
            registerRows=Box(list,"town-register-rows");
            registerRows.name="townRegisterRows";
            registerNav=Box(list,"town-row");
            rosterPrev=Action(registerNav,"上一页",()=>{ if (rosterPage>0){ rosterPage--; ShowRosterPage(); } });
            registerPageNumber=Text(registerNav,"town-summary");
            rosterNext=Action(registerNav,"下一页",()=>{ if ((rosterPage+1)*PersonsPerPage<roster.Count) { rosterPage++; ShowRosterPage(); } });
        }

        void RefreshCityRegister(TownSite site)
        {
            var city=site.Village ? null : site.City;
            int month=city?.World.Month??-1;
            int revision=city?.World.Residents.Revision(city)??-1;
            int records=city?.World.Lives.Revision??-1;
            if (rosterCity==city && rosterMonth==month && rosterRevision==revision && rosterLife==records) return;
            if (city!=rosterCity) rosterPage=0;
            rosterCity=city;
            rosterMonth=month;
            rosterRevision=revision;
            rosterLife=records;
            PersonRegister.Collect(city?.World,city,roster);
            registerTitle.text=roster.Count==0 ? "此地暂无在册人物" :
                $"{roster.Count} 人居于此地　·　选择姓名查看生平及亲属";
            ShowRosterPage();
        }

        void ShowRosterPage()
        {
            int pages=System.Math.Max(1,(roster.Count+PersonsPerPage-1)/PersonsPerPage);
            rosterPage=System.Math.Min(rosterPage,pages-1);
            registerRows.Clear();
            for (int i=rosterPage*PersonsPerPage;i<roster.Count && i<(rosterPage+1)*PersonsPerPage;i++)
            {
                var p=roster[i];
                var world=rosterCity.World;
                string role=PersonHousehold.Standing(world,p,out _);
                var row=Action(registerRows,$"{p.Name}　·　{role}　·　{world.AgeOf(p)} 岁",()=>profileOwner.InspectRecord(p.Id,true));
                row.name="townRegisterPerson"+p.Id;
                row.AddToClassList("town-register-person");
            }
            Visible(registerNav,pages>1);
            rosterPrev.SetEnabled(rosterPage>0);
            rosterNext.SetEnabled(rosterPage+1<pages);
            registerPageNumber.text=$"{rosterPage+1} / {pages}";
        }

        void SetupRecord(VisualElement body)
        {
            recordSummary=Text(body,"town-profile-note");
            recordSummary.name="townPersonResidence";
            var locations=Box(body,"town-row");
            findSite=Action(locations,"定位居城",profileOwner.LocateRecord);
            visitResident=Action(locations,"街上寻访",profileOwner.VisitPerson);
            visitResident.name="townVisitResident";
            findSite.name="townPersonLocate";
        }

        void SetupHistory(VisualElement body)
        {
            toggleHistory=Action(body,"生平行迹",()=>
            {
                showingHistory=!showingHistory;
                ShowHistory();
            });
            toggleHistory.name="townPersonBiography";
            recordHistory=Text(body,"town-profile-note");
            recordHistory.name="townPersonHistory";
        }

        void ShowHistory()
        {
            toggleHistory.text=showingHistory?"收起行迹":"生平行迹";
            Visible(recordHistory,showingHistory && !string.IsNullOrEmpty(recordHistory.text));
        }

        VisualElement themeBar;
        float previousInset;

        void PlaceProfile()
        {
            if (Root.panel==null) return;
            if (themeBar?.panel!=Root.panel) themeBar=Root.panel.visualTree.Q("ecMapViewBar");
            float inset=16;
            if (themeBar!=null && themeBar.resolvedStyle.display!=DisplayStyle.None && themeBar.worldBound.width>1)
            {
                float edge=Root.WorldToLocal(themeBar.worldBound.min).x;
                if (edge>Root.layout.width*.43f) inset=UnityEngine.Mathf.Max(inset,Root.layout.width-edge+12);
            }
            if (UnityEngine.Mathf.Abs(inset-previousInset)<.5f) return;
            previousInset=inset;
            profileWindow.style.right=inset;
        }

        // The map toolbar and register can leave less than half of a narrow
        // screen clear. Aim inside the free part without assuming a UI scale.
        internal float VisitShift(float width)
        {
            if (Root.panel==null || Root.contentRect.width<1 || profileWindow.worldBound.width<1) return 0;
            float edge=Root.WorldToLocal(profileWindow.worldBound.min).x/Root.contentRect.width;
            return width*UnityEngine.Mathf.Clamp(.5f-.715f*edge,0,.148f);
        }

        void RefreshRecord(TownPersonProfile profile)
        {
            var world=profileOwner.Empire;
            var p=profile.Record;
            PlaceProfile();
            Visible(backInRegister,profileOwner.HasRegisterParent);
            bool alive=p==null || p.Alive;
            Visible(healthText,alive); Visible(healthBar.parent,alive);
            Visible(satietyText,alive); Visible(satietyBar.parent,alive);
            var life=world?.Lives.For(p);
            Visible(toggleHistory,life!=null);
            bool visit=profileOwner.MayVisitPerson(p,out bool palace);
            Visible(visitResident,visit);
            if (visit) visitResident.text=palace?"入宫觐见":"街上寻访";
            if (p==null)
            {
                hasFamilyLinks=false;
                Visible(recordHistory,false); Visible(recordSummary,false);
                Visible(relativeLinks,false); Visible(findSite,false);
                return;
            }
            bool following=profileOwner.FollowsRecord(p.Id);
            var duty=world.Lives.FreightDuty(p);
            long consignment=duty?.Id??0;
            bool returning=duty?.Returning==true;
            if (recordId==p.Id && recordMonth==world.Month && recordRevision==world.Lives.Revision &&
                following==followingRecord && recordShipment==consignment && recordReturning==returning) return;
            followingRecord=following;
            recordShipment=consignment; recordReturning=returning;
            recordId=p.Id; recordMonth=world.Month; recordRevision=world.Lives.Revision;
            var place=PersonRegister.Where(world,p);
            string origin=life==null?"":(life.Remembered&LifeRole.Adventurer)!=0?"曾为无地冒险者":
                (life.Remembered&LifeRole.Commoner)!=0?"平民出身":"";
            if (life?.Wandering==true) origin="";
            if (place==profile.Activity) place="";
            recordSummary.text=place+(place!="" && origin!=""?"　":"")+origin;
            Visible(recordSummary,recordSummary.text.Length!=0);
            bool locate=p.City!=null && world.Lives.IsPresent(p,p.City) && profileOwner.FindSiteForCity(p.City.Id)!=null;
            var destination=life?.OnRoad==true && p.Alive ? world.CityByKey(life.Destination) : null;
            Visible(findSite,locate || destination!=null || duty!=null);
            if (duty!=null) findSite.text=(following ? "停止跟随 · 赴" : "跟随车队 · 赴")+duty.Destination;
            else if (destination!=null) findSite.text=(following ? "停止跟随 · 赴" : "跟随行旅 · 赴")+destination.Name;
            else if (locate) findSite.text="定位 · "+p.City.Name;
            recordHistory.text=PersonRegister.History(world,p);
            ShowHistory();
            ShowRelations(world,p,life);
        }

        void ShowRelations(EmpireWorld world,Person p,NotableLife life)
        {
            relativeLinks.Clear();
            var known=new HashSet<int> {p.Id};
            void Relative(Person q,string relation)
            {
                if (q==null || !known.Add(q.Id)) return;
                string tag=!q.Alive?"（已故）":life?.OnRoad==true && life.Guide==q.Id && relation!="同行领队"?" · 领队":"";
                var button=Action(relativeLinks,relation+"　"+q.Name+tag,()=>profileOwner.InspectRecord(q.Id));
                button.name="townRelation"+q.Id;
                button.tooltip=PersonRegister.Where(world,q);
                button.AddToClassList("town-kin");
            }
            Relative(p.Spouse,"配偶");
            Relative(p.Father,"父亲");
            Relative(p.Mother,"母亲");
            foreach (var child in p.Children) Relative(child,child?.Sex==Sex.Female?"女儿":"儿子");
            void Siblings(Person parent)
            {
                if (parent==null) return;
                foreach (var sibling in parent.Children) Relative(sibling,sibling?.Sex==Sex.Female?"姐妹":"兄弟");
            }
            Siblings(p.Father); Siblings(p.Mother);
            foreach (var seat in world.AW3.Court.HaremSeats)
            {
                if (seat==null || !seat.Active) continue;
                int other=seat.RulerPersonId==p.Id ? seat.ConsortPersonId : seat.ConsortPersonId==p.Id ? seat.RulerPersonId : -1;
                Relative(world.PersonByKey(other),"伴侣");
            }
            if (life!=null)
            {
                if (life.OnRoad) Relative(world.PersonByKey(life.Guide),"同行领队");
                for (int i=life.Events.Count-1;i>=0;i--)
                {
                    var e=life.Events[i];
                    if (e.Kind==LifeMoment.Widowed && (uint)e.Other<world.People.Count) Relative(world.People[e.Other],"故侣");
                }
                if (life.Rapport>=3) Relative(world.PersonByKey(life.Friend),"挚友");
            }
            hasFamilyLinks=known.Count>1;
            Visible(relativeLinks,hasFamilyLinks);
        }
    }
}
