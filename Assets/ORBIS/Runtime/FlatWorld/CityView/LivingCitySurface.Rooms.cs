using System;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // One exposed ground floor. The mesh is shared with the building window,
        // while the street, sun, shadows and people stay on the gameplay camera.
        internal CityBuilding OpenRoom { get; private set; }
        internal Vector3 RoomScale { get; private set; }
        internal TownCrowdResident RoomResident { get; private set; }
        internal int Indoors => (RoomResident?.Drawn==true ? 1 : 0)+CourtAttendance;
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
        BuildingInteriorKind roomKind;
        bool audience;

        Mesh lowNeighbour;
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
            if (!lowNeighbour) lowNeighbour=TownArchitecture.CutawayFoundation();
            var size=new Vector3((float)b.Width,.34f,(float)b.Depth);
            Enqueue(lowNeighbour,Matrix4x4.TRS(at,orientation,size));
            lotsInFront.Add(new LotHit(b,at,orientation,size));
            ForegroundRoofs++;
        }

        static string Title(CityBuilding b) => b.Kind switch
        {
            CityBuildingKind.House or CityBuildingKind.Villa or CityBuildingKind.Rowhouse => "民居",
            CityBuildingKind.Hut or CityBuildingKind.Longhouse => "居所",
            CityBuildingKind.Workshop or CityBuildingKind.TimberYard => "工坊",
            CityBuildingKind.Market or CityBuildingKind.TradeMarket => "市集",
            CityBuildingKind.Granary or CityBuildingKind.FarmGranary => "粮仓",
            CityBuildingKind.Hall or CityBuildingKind.TownCentre => "议事厅",
            CityBuildingKind.Palace => "宫殿",
            CityBuildingKind.Academy => "书院",
            _ => null
        };
        internal bool RoomAt(Vector2 pixel,out CityBuilding building)
        {
            building=null;
            if (!Visible || frame.PixelsPerMetre<7 || !frame.Viewport.Contains(pixel)) return false;
            var b=HouseAt(pixel,out _);
            if (b==null || Title(b)==null || b.Construction>0 || b.Facility?.Construction>0) return false;
            building=b;
            return true;
        }

        internal string RoomTip(CityBuilding b) => Title(b)+(b==OpenRoom ? " · 点击合上屋顶" : " · 点击查看室内");
        internal string Activity(TownCrowdResident who) => who!=null && who==Keeper ?
            (who.Assignment==LabourCycle.Fodder?"牧场 · 整理草料":who.Assignment==LabourCycle.Water?
                "牧场 · 照料饮水槽":"牧场 · 巡视围栏") : who?.AtWork!=null ?
            (who.Motion==TownStreetMotion.Walk ? (who.Carrying?"施工 · 运送木料":"施工 · 返回取材") :
                who.Assignment==LabourCycle.Build?"施工 · 加固梁架":"施工 · 整理木料") :
            who?.AtCourt==true ? "在王宫参加朝会" : who!=null && who==RoomResident && OpenRoom!=null
            ? Title(OpenRoom)+"室内 · "+(audience ? "接见来访者" :
                roomKind==BuildingInteriorKind.Workshop ? "手工作业" : Town.IsNight ? "歇息" : "料理日常事务")
            : who?.Activity;

        internal void CloseRoom()
        {
            if (RoomResident!=null) RoomResident.Drawn=false;
            RoomResident=null;
            ClearCourt();
            OpenRoom=null;
            if(courtYard)
            {
                groups.Remove(courtYard);
                UnityEngine.Object.Destroy(courtYard);
                courtYard=null;
            }
            hallOffset=0;
            roomMesh=null;
            audience=false;
        }

        internal void ToggleRoom(CityBuilding b)
        {
            bool same=b==OpenRoom;
            CloseRoom();
            if (same || b==null) return;
            OpenRoom=b;
            var civ=AW3SchoolCatalog.ResolveCivCircle(site.Family)??AW3CivCircle.Huaxia;
            var style=TownArchitecture.ResolveAcademyStyle(family,civ);
            roomKind=b.Kind switch
            {
                CityBuildingKind.Workshop or CityBuildingKind.TimberYard => BuildingInteriorKind.Workshop,
                CityBuildingKind.Granary or CityBuildingKind.FarmGranary => BuildingInteriorKind.Granary,
                CityBuildingKind.Market or CityBuildingKind.TradeMarket => BuildingInteriorKind.Market,
                CityBuildingKind.Palace or CityBuildingKind.Hall or CityBuildingKind.TownCentre
                    or CityBuildingKind.Academy => BuildingInteriorKind.Hall,
                _ => BuildingInteriorKind.Cottage
            };
            audience=b.Kind==CityBuildingKind.Palace && !site.Village && site.City!=null && site.City.Realm?.Capital==site.City;
            roomMesh=b.Kind switch
            {
                CityBuildingKind.Palace => TownArchitecture.RoyalCourtHallMesh(style,true),
                CityBuildingKind.Academy => TownArchitecture.AcademyInteriorHallMesh(style,b.Facility?.Tier??1),
                _ => TownArchitecture.BuildingInteriorHallMesh(roomKind,style)
            };

            // Pick a cut side once on opening. Do not flip the furniture as the user pans.
            var along=P(b.Axis);
            var normal=P(b.Axis.Perp);
            bool across=Mathf.Abs(Vector3.Dot(along,frame.Forward))>Mathf.Abs(Vector3.Dot(normal,frame.Forward));
            var back=across?along:normal;
            roomRotation=Quaternion.LookRotation(Vector3.Dot(back,frame.Forward)<0 ? -back : back,Vector3.up);
            var bounds=roomMesh.bounds;
            float width=(float)(across?b.Depth:b.Width),depth=(float)(across?b.Width:b.Depth);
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
            var bounds=roomMesh.bounds;
            Vector3 foot=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            var origin=pos+roomRotation*(Vector3.forward*hallOffset-Vector3.Scale(foot,RoomScale));
            if(courtYard) Enqueue(courtYard,Matrix4x4.TRS(pos,roomRotation,Vector3.one));
            Enqueue(roomMesh,Matrix4x4.TRS(origin,roomRotation,RoomScale));
            lotsInFront.Add(new LotHit(b,pos,roomRotation,lotSize));
            var task=roomKind switch
            {
                BuildingInteriorKind.Workshop=>InteriorStationKind.CarpenterBench,
                BuildingInteriorKind.Market=>InteriorStationKind.ShopCounter,
                BuildingInteriorKind.Granary=>InteriorStationKind.GrainSacks,
                BuildingInteriorKind.Hall=>InteriorStationKind.MagistrateDesk,
                _=>InteriorStationKind.DiningTable
            };
            var pose=TownArchitecture.BuildingStationPose(roomKind,task,0);
            var point=b.Kind==CityBuildingKind.Palace ? new Vector3(0,.68f,2.1f) :
                b.Kind==CityBuildingKind.Academy ? new Vector3(1.45f,.08f,-.75f) :
                // The existing dining station is on a stool in the dialogue stage.
                // A standing Han character needs the clear aisle beside that stool.
                roomKind==BuildingInteriorKind.Cottage ? new Vector3(-1.70f,.046f,-.78f) : pose.pos;
            station=origin+roomRotation*Vector3.Scale(point,RoomScale);
            chamberOrigin=origin;
            stationAngle=audience ? 180 : pose.yawDeg;
            if(Town!=null && Town.IsNight)AddLantern(origin+Vector3.up*2,5.2f);
        }

        void ClearCourt()
        {
            for(int i=0;i<courtCount;i++){court[i].AtCourt=false;court[i]=null;}
            courtCount=CourtAttendance=0;
        }

        void ReserveIndoorRoles()
        {
            ClearCourt();
            if (OpenRoom==null || Town==null || Town.IsNight) return;
            if (audience)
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
            else if (roomKind==BuildingInteriorKind.Hall && RoomResident==null)
            {
                foreach (var r in residents)
                {
                    if (r.Record==null || r.Companion!=null || r.AgeClass!=0 ||
                        !(OpenRoom.Kind==CityBuildingKind.Academy ? r.IsScholar : r.IsOfficial)) continue;
                    RoomResident=r;
                    break;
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
                actors.Add(r,0,Matrix4x4.TRS(at,Quaternion.LookRotation(to),Vector3.one),streetTime+3.2f,
                    i==speaking && r.AgeClass==0 ? LabourCycle.Converse : LabourCycle.None);
                CourtAttendance++;
            }
        }

        void DrawInside()
        {
            if (OpenRoom==null || actors==null || residents.Count==0 || Town==null) return;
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
            else
            {
                if (RoomResident?.Record!=null && !Eligible(RoomResident.Record,site.City))RoomResident=null;
                if (RoomResident==null)
                {
                    int start=(int)(CityRng.Hash(plan.City.Site.Seed,(long)OpenRoom.Centre.X,(long)OpenRoom.Centre.Y)%(ulong)residents.Count);
                    for(int i=0;i<residents.Count;i++)
                    {
                        var r=residents[(i+start)%residents.Count];
                        if (r.Drawn || r.Carrying || r.Companion!=null || r.AgeClass!=0 || r.Record!=null && !Eligible(r.Record,site.City)) continue;
                        RoomResident=r;
                        break;
                    }
                }
            }
            var resident=RoomResident;
            if (resident==null) return;
            resident.Drawn=frame.Visible(station,2) && WalkersDrawn<actors.Limit;
            if (!resident.Drawn) return;
            resident.Feet=station;
            resident.Head=station+Vector3.up*(resident.IsRoyal?1.83f:1.68f);
            resident.Motion=roomKind==BuildingInteriorKind.Workshop && !Town.IsNight ? TownStreetMotion.Work : TownStreetMotion.Idle;
            float turn=audience && courtCount>0 ? Mathf.Sin(streetTime*.63f)*14 : 0;
            actors.Add(resident,0,Matrix4x4.TRS(station,roomRotation*Quaternion.Euler(0,stationAngle+turn,0),Vector3.one),streetTime,
                audience && CourtAttendance>0 && resident.AgeClass==0 ? LabourCycle.Converse : LabourCycle.None);
        }
    }
}
