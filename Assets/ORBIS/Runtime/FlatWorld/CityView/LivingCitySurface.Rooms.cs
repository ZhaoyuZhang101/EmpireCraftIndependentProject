using System;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // The selected storey shares the street camera, shadows and named
        // population. The ruler and visiting officials keep the court stage.
        internal CityBuilding OpenRoom { get; private set; }
        internal Vector3 RoomScale { get; private set; }
        internal TownCrowdResident RoomResident { get; private set; }
        internal int Indoors => (RoomResident?.Drawn==true ? 1 : 0)+CourtAttendance+staffVisible;
        internal int CourtAttendance {get; private set;}
        readonly TownCrowdResident[] court=new TownCrowdResident[4];
        int courtCount;
        Vector3 chamberOrigin;
        Mesh roomMesh,courtYard;
        internal bool HasCourtYard=>courtYard;
        float hallOffset;
        Vector3 lotSize;
        Quaternion roomRotation;
        Vector3 station;
        float stationAngle;
        bool audience;

        Mesh lowNeighbour;
        readonly Mesh[] foldedRoofs=new Mesh[5];
        internal int ForegroundRoofs {get;private set;}

        // Orthographic projection of a building onto the open floor. Test the
        // swept footprint on both sets of axes and on the perpendicular to
        // the view. This is only active while looking into a specific room.
        internal bool MasksFloor(Vector3 pos,float height,float width,float depth,CityPoint axis)
        {
            if(OpenRoom==null || height<.1f)return false;
            var x=OpenRoom.Axis;
            var y=x.Perp;
            var f=frame.Forward;
            var sweep=new CityPoint(f.x,f.z)*(height/Mathf.Max(.1f,-f.y));
            var centre=new CityPoint(pos.x,pos.z)-OpenRoom.Centre+sweep*.5;
            if(Math.Abs(centre.X)+Math.Abs(centre.Y) >
                OpenRoom.Width+OpenRoom.Depth+width+depth+sweep.Length*1.5+3) return false;
            bool Overlaps(CityPoint n)
            {
                double extent=Math.Abs(CityPoint.Dot(x,n))*Math.Max(.3,OpenRoom.Width-.75)+
                    Math.Abs(CityPoint.Dot(y,n))*Math.Max(.3,OpenRoom.Depth-.75)+
                    Math.Abs(CityPoint.Dot(axis,n))*width+Math.Abs(CityPoint.Dot(axis.Perp,n))*depth+
                    Math.Abs(CityPoint.Dot(sweep,n));
                return 2*Math.Abs(CityPoint.Dot(centre,n))<extent;
            }
            return Overlaps(x) && Overlaps(y) && Overlaps(axis) && Overlaps(axis.Perp) &&
                (sweep.Length<.001 || Overlaps(sweep.Perp));
        }

        void LowerForeground(CityBuilding b, Vector3 at, Quaternion orientation)
        {
            // Use a real low wall section, with a matching picking volume.
            // Never make a pedestrian selectable through an unchanged roof.
            int variant=b.Kind switch
            {
                CityBuildingKind.Pen or CityBuildingKind.FishingBoat=>5,
                CityBuildingKind.Factory or CityBuildingKind.Workshop or CityBuildingKind.Warehouse=>3,
                CityBuildingKind.Palace or CityBuildingKind.TownCentre or CityBuildingKind.Hall=>4,
                _=>(int)(RoomKey(b)%3)
            };
            ref Mesh cap=ref (variant==0?ref lowNeighbour:ref foldedRoofs[variant-1]);
            if(!cap)cap=CityInteriorArt.FoldedRoof(region,plan.Era,variant);
            var size=new Vector3((float)b.Width,.34f,(float)b.Depth);
            Enqueue(cap,Matrix4x4.TRS(at,orientation,new Vector3(size.x/10,1,size.z/8)));
            lotsInFront.Add(new LotHit(b,at,orientation,size));
            ForegroundRoofs++;
        }

        static bool HasInterior(CityBuilding b) => b!=null && b.Width>=3.15 && b.Depth>=3.15 &&
            b.Kind is not (CityBuildingKind.Totem or CityBuildingKind.FishingBoat or
                CityBuildingKind.PocketPark or CityBuildingKind.PublicToilet or CityBuildingKind.Recreation);

        string Title(CityBuilding b) => !HasInterior(b) ? "" :
            CityInteriorProgram.Describe(ProgramOf(b,b==OpenRoom ? roomLevel : 1)).Name;
        internal bool TryAmenityTip(Vector2 pixel,out string text)
        {
            text=null;
            if(!Visible || frame.PixelsPerMetre<3.2f || !frame.Viewport.Contains(pixel))return false;
            var b=HouseAt(pixel,out _);
            if(b==null || !b.Infill || IsSiteWork(b) || ruins.ContainsKey(b))return false;
            int capacity=CityAmenities.Residents(b);
            if(capacity>0)
            {
                string building=b.Kind switch
                {
                    CityBuildingKind.House=>"庭院民宅",CityBuildingKind.Rowhouse=>"联排住宅",
                    CityBuildingKind.Villa=>"花园住宅",_=>"居民楼"
                };
                text=$"{building} · {b.Storeys} 层 · 可住 {capacity} 人";
                if(CityAmenities.GroundShop(b))text+=" · 一层"+CityInteriorProgram.Describe(ProgramOf(b,1)).Name;
            }
            else
            {
                int variant=CityAmenities.Variant(b);
                text=b.Kind switch
                {
                    CityBuildingKind.PocketPark=>variant==0?"街心花园 · 喷泉":"街心花园 · 凉亭",
                    CityBuildingKind.PublicToilet=>"公共厕所",
                    CityBuildingKind.Recreation=>variant==0?(plan.Era>=4?"社区球场":"街坊球场"):
                        variant==1?"儿童游乐场":"露天剧场",
                    CityBuildingKind.Eatery=>Title(b),
                    _=>null
                };
            }
            if(string.IsNullOrEmpty(text))return false;
            if(plan.Era!=Town.AcceptedEra || CityMapLayer.PreviewEra>=0)text+=" · 阶段推演";
            return true;
        }

        internal bool RoomAt(Vector2 pixel,out CityBuilding building)
        {
            building=null;
            if (InteriorMode==1 || !Visible || frame.PixelsPerMetre<7 || !frame.Viewport.Contains(pixel)) return false;
            if(DebrisHit(pixel,out _,out _))return false;
            var b=HouseAt(pixel,out _);
            if (!HasInterior(b)) return false;
            building=b;
            return true;
        }

        internal string RoomTip(CityBuilding b) => Title(b)+(b==OpenRoom ? " · 点击合上屋顶" : " · 点击查看室内");
        internal string Activity(TownCrowdResident who) => who!=null && who==Keeper ?
            (who.Assignment==LabourCycle.Fodder?"牧场 · 整理草料":who.Assignment==LabourCycle.Water?
                "牧场 · 照料饮水槽":"牧场 · 巡视围栏") : who?.AtWork!=null && who.AtWork==repairTarget ?
                RepairActivity(who) : who?.AtWork!=null ?
            (who.Motion==TownStreetMotion.Walk ? (who.Carrying?"施工 · 运送木料":"施工 · 返回取材") :
                who.Assignment==LabourCycle.Build?"施工 · 加固梁架":"施工 · 整理木料") :
            who!=null && (OpenRoom!=null || commuters) && (who==RoomResident || who.AtCourt) ?
                audience ? (who==RoomResident?"宫殿室内 · 接见来访者":"在王宫参加朝会") :
                StaffActivity(who)
            : PatronDuty(who);

        internal void CloseRoom()
        {
            if (OpenRoom==null) return;
            automaticRoom=false;
            if (RoomResident!=null) { RoomResident.Drawn=false; RoomResident.RainDoor(1); }
            RoomResident=null;
            ClearCourt();
            BeginRoofReturn();
            OpenRoom=null;
        }

        void ClearRoomArt()
        {
            if(courtYard)
            {
                groups.Remove(courtYard);
                ReleaseModel(courtYard);
                courtYard=null;
            }
            hallOffset=0;
            ClearInteriorBay();
            roomMesh=null;
            audience=false;
        }

        internal void ToggleRoom(CityBuilding b)
        {
            bool same=b==OpenRoom;
            automaticRoom=false;
            dismissedRoom=same ? b : null;
            CloseRoom();
            if (same || b==null) return;
            roomLevel=1;
            float oldReveal=b==closingRoom ? roomReveal : 0;
            ClearRoomArt();
            closingRoom=null;
            roomReveal=oldReveal;
            OpenRoom=b;
            var civ=AW3SchoolCatalog.ResolveCivCircle(site.Family)??AW3CivCircle.Huaxia;
            var style=TownArchitecture.ResolveAcademyStyle(family,civ);
            audience=b.Kind==CityBuildingKind.Palace && !site.Village && site.City!=null && site.City.Realm?.Capital==site.City;

            // The wall that retracts follows the camera. The floor, door and
            // inhabitants always share the building's own street orientation.
            if(b.Kind!=CityBuildingKind.Palace)
            {
                roomRotation=Alignment(b.Axis);
                BeginInterior(b,style,(float)b.Width,(float)b.Depth);
                return;
            }
            // Keep the audience facing the viewing side of the royal court.
            var along=P(b.Axis);
            var normal=P(b.Axis.Perp);
            bool across=Mathf.Abs(Vector3.Dot(along,frame.Forward))>Mathf.Abs(Vector3.Dot(normal,frame.Forward));
            var back=across?along:normal;
            roomRotation=Quaternion.LookRotation(Vector3.Dot(back,frame.Forward)<0 ? -back : back,Vector3.up);
            float width=(float)(across?b.Depth:b.Width),depth=(float)(across?b.Width:b.Depth);
            BeginInterior(b,style,width,depth);
            roomMesh=TownArchitecture.CityRoyalHallMesh(style,family,interiorKey);
            var bounds=roomMesh.bounds;
            lotSize=new Vector3(width,bounds.size.y,depth);
            RoomScale=new Vector3(width/bounds.size.x,1,depth/bounds.size.z);
            if(b.Kind==CityBuildingKind.Palace && Mathf.Max(RoomScale.x,RoomScale.z)>1.15f)
            {
                // The palace is a complex. Keep the chair, steps and guests on
                // one metre scale and give surplus space to the outer courts.
                float scale=Mathf.Min(1.15f,RoomScale.x,RoomScale.z);
                RoomScale=new Vector3(scale,1,scale);
                var size=Vector3.Scale(bounds.size,RoomScale);
                hallOffset=(depth-size.z)*.28f;
                courtYard=TownArchitecture.AudienceGarden(style,width,depth,size.x,size.z,hallOffset);
            }
        }

        void DrawRoom(CityBuilding b,Vector3 pos)
        {
            DrawSinkingRoof(b,pos);
            if(b.Kind!=CityBuildingKind.Palace)
            {
                DrawInteriorBay(b,pos);
                return;
            }
            var bounds=roomMesh.bounds;
            Vector3 foot=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            var origin=pos+roomRotation*(Vector3.forward*hallOffset-Vector3.Scale(foot,RoomScale));
            if(courtYard) Enqueue(courtYard,Matrix4x4.TRS(pos,roomRotation,Vector3.one));
            Enqueue(roomMesh,Matrix4x4.TRS(origin,roomRotation,RoomScale));
            lotsInFront.Add(new LotHit(b,pos,roomRotation,lotSize));
            var point=new Vector3(0,.68f,2.1f);
            station=origin+roomRotation*Vector3.Scale(point,RoomScale);
            chamberOrigin=origin;
            stationAngle=180;
            if(Town!=null && Town.IsNight)AddLantern(origin+Vector3.up*2,5.2f);
        }

        void ClearCourt()
        {
            ClearIndoorStaff();
            for(int i=0;i<courtCount;i++){court[i].AtCourt=false;court[i].RainDoor(1);court[i]=null;}
            courtCount=CourtAttendance=0;
        }

        void ReserveIndoorRoles()
        {
            if (OpenRoom==null || !audience) { ReserveIndoorStaff(); ReservePatrons(); return; }
            ClearCourt();
            if (Town!=null && !Town.IsNight)
            {
                var ruler=site.City?.Realm?.Ruler;
                if (ruler==null || !site.City.World.Lives.IsPresent(ruler,site.City)) return;
                foreach (var r in residents)
                {
                    if (r.Record==null || r.Companion!=null || (!r.IsRoyal && !r.IsOfficial && !r.IsScholar) ||
                        !Eligible(r.Record,site.City)) continue;
                    r.AtCourt=true;
                    court[courtCount++]=r;
                    if (courtCount==court.Length) break;
                }
            }
        }

        void DrawRetinue()
        {
            for(int i=0;i<courtCount && WalkersDrawn+CourtAttendance+1<actors.Limit;i++)
            {
                var r=court[i];
                float side=(i&1)==0?-1:1;
                Vector3 point=new Vector3(side*(1.14f+.24f*(i/2)),.082f,-.32f-(i/2)*1.05f);
                var at=chamberOrigin+roomRotation*Vector3.Scale(point,RoomScale);
                if(!frame.Visible(at,2)) continue;
                r.Feet=at;
                r.Head=at+Vector3.up*(r.AgeClass switch {1=>1.17f,2=>1.47f,3=>.94f,_=>1.68f});
                r.Motion=TownStreetMotion.Idle;
                r.AtNight=r.Carrying=false;
                r.Drawn=true;
                var to=station-at; to.y=0;
                int speaking=(int)(streetTime/6.4f)%courtCount;
                r.RainDoor(0);
                actors.Add(r,0,Matrix4x4.TRS(at,Quaternion.LookRotation(to),Vector3.one),streetTime+3.2f,
                    i==speaking && r.AgeClass==0 ? LabourCycle.Converse : LabourCycle.None,indoor:true);
                CourtAttendance++;
            }
        }

        void DrawInside()
        {
            BindInteriorRain();
            DrawInsideResidents();
            if(stagedInterior)DrawInteriorLife();
        }

        void DrawInsideResidents()
        {
            if (actors==null || residents.Count==0 || Town==null) return;
            if (OpenRoom==null || !audience)
            {
                DrawIndoorStaff();
                return;
            }
            // Reserve a member of the existing visual census. Never duplicate an
            // outdoor worker, create a new person, or write jobs to the simulation.
            if (audience)
            {
                var ruler=site.City?.Realm?.Ruler;
                if (ruler==null || !site.City.World.Lives.IsPresent(ruler,site.City) || site.City.Realm.Capital!=site.City)
                {
                    RoomResident=null;
                    return;
                }
                if (RoomResident?.Record!=ruler)
                    RoomResident=new TownCrowdResident(site,0,ruler,residents[0].Route,site.City.World.Lives.Appearance(ruler),true);
                DrawRetinue();
            }
            var resident=RoomResident;
            if (resident==null) return;
            resident.Drawn=frame.Visible(station,2) && WalkersDrawn<actors.Limit;
            if (!resident.Drawn) return;
            resident.Feet=station;
            resident.Head=station+Vector3.up*(resident.IsRoyal?1.83f:1.68f);
            resident.Motion=TownStreetMotion.Idle;
            float turn=audience && courtCount>0 ? Mathf.Sin(streetTime*.63f)*14 : 0;
            resident.RainDoor(0);
            actors.Add(resident,0,Matrix4x4.TRS(station,roomRotation*Quaternion.Euler(0,stationAngle+turn,0),Vector3.one),streetTime,
                audience && CourtAttendance>0 && resident.AgeClass==0 ? LabourCycle.Converse : LabourCycle.None,indoor:true);
        }
    }
}
