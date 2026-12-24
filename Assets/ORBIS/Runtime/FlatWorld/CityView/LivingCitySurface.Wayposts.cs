using System;
using System.Collections.Generic;
using UnityEngine;
using StreetPlate = Orbis.Flat.CityStreetSignArt.Kind;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // Only the active street sheet owns signs. Neighbour meshes may touch
        // this sheet, but an unfunded seam is not an extra intercity road.
        internal readonly struct RoadSign
        {
            internal readonly StreetPlate Kind;
            internal readonly CityPoint Point,Along;
            internal readonly string Text;
            internal readonly TownRoadNetwork.Link Link;
            internal readonly Matrix4x4 Matrix;
            internal RoadSign(StreetPlate kind,CityPoint at,CityPoint dir,string text,TownRoadNetwork.Link link)
            {
                Kind=kind; Point=at; Along=dir; Text=text; Link=link;
                Matrix=Matrix4x4.TRS(P(at),Alignment(dir),Vector3.one);
            }
        }

        const int SignLimit=72;
        readonly List<RoadSign> roadSigns=new(),signPlan=new();
        Mesh preparedSignBed;
        CityStreetAccess pendingSigns;
        CityViewTerrain.GroundRevision signGround;
        partial void PublishedBoards(bool reused);
        readonly List<(TownRoadNetwork.Link link,TownMapRoad road,TownSite other,CityStreetJoin path,bool open,string name)> signRoads=new();
        readonly Dictionary<(StreetPlate kind,string text,bool detail,float width),(Mesh mesh,int letters)> signArt=new();
        readonly List<int> visibleSigns=new(SignLimit);
        readonly List<(StreetPlate kind,string text,bool detail,float width)> retiredBoards=new();
        CityPoint signCentre;
        Mesh signBed;
        int signLinks,signGates,boardWarmup;
        float signScan;
        bool signBlockade;
        int signsDrawn=>visibleSigns.Count;
        internal int SignRevision {get;private set;}

        void ClearRoadSigns()
        {
            foreach(var art in signArt.Values)
            {
                groups.Remove(art.mesh);
                ReleaseModel(art.mesh);
            }
            signArt.Clear();
            signRoads.Clear();
            roadSigns.Clear(); SignRevision++;
            signBed=preparedSignBed=null;
            ForgetSignPlan();
            visibleSigns.Clear();
            retiredBoards.Clear();
            signLinks=boardWarmup=0;
            signScan=0;
        }

        bool PostOpen(TownRoadNetwork.Link link,TownSite other) =>
            link.Open && !link.Building && link.Road!=null && link.Road.TotalLength>0 &&
            link.Road.IsPrinted && link.Road.BuiltProgress>=.99999f && link.RejectedA==null && link.RejectedB==null &&
            Town?.UnderSiegeBlockade!=true && Roads.SettlementOf?.Invoke(other)?.UnderSiegeBlockade!=true;

        bool ReadApproaches(bool force)
        {
            // Inspect only incident links while the view is stationary. An
            // occasional reconciliation catches replacement at the same count.
            if(!force && signLinks==Roads.Links.Count && Time.unscaledTime<signScan)
            {
                foreach(var item in signRoads)
                    if(item.other.Name!=item.name || item.link.Road!=item.road || item.road?.StreetJoin!=item.path ||
                        PostOpen(item.link,item.other)!=item.open){ force=true;break; }
                if(!force)return false;
            }
            signScan=Time.unscaledTime+.55f;
            signLinks=Roads.Links.Count;
            int used=0;
            foreach(var link in Roads.Links)
            {
                var other=link.A.Key==site.Key ? link.B : link.B.Key==site.Key ? link.A : null;
                if(other==null)continue;
                var entry=(link,link.Road,other,link.Road?.StreetJoin,PostOpen(link,other),other.Name);
                if(used==signRoads.Count) { signRoads.Add(entry);force=true; }
                else if(!signRoads[used].Equals(entry)){signRoads[used]=entry;force=true;}
                used++;
            }
            if(used!=signRoads.Count){signRoads.RemoveRange(used,signRoads.Count-used);force=true;}
            return force;
        }

        void RetireUnusedBoards()
        {
            // A survey may move many times within the same city. Keep the
            // shared blank plates, but only retain lettering for this sheet.
            foreach(var key in signArt.Keys)
            {
                if(!key.detail)continue;
                bool found=false;
                foreach(var sign in roadSigns)
                    if(sign.Kind==key.kind && sign.Text==key.text){found=true;break;}
                if(!found)retiredBoards.Add(key);
            }
            foreach(var key in retiredBoards)
            {
                var mesh=signArt[key].mesh;
                signArt.Remove(key);
                groups.Remove(mesh);
                ReleaseModel(mesh);
            }
            retiredBoards.Clear();
        }

        internal bool SignAt(Vector2 pixel,out string text)
        {
            text=null;
            if(!Visible || visibleSigns.Count==0 || !frame.Viewport.Contains(pixel))return false;
            var ray=new Ray(frame.Ground(pixel,1024),frame.Forward);
            float nearest=float.MaxValue;
            int hit=-1;
            foreach(int index in visibleSigns)
            {
                var s=roadSigns[index];
                var dims=CityStreetSignArt.Board(s.Kind,plan.Era,s.Text);
                Vector3 mid=P(s.Point,dims.center.y);
                float reach=frame.PixelsPerMetre*(dims.extents.x+.64f);
                if((pixel-frame.Screen(mid)).sqrMagnitude>reach*reach)continue;
                var axis=P(s.Along);
                var normal=P(s.Along.Perp);
                Vector3 Local(Vector3 v)=>new(Vector3.Dot(v,axis),v.y,Vector3.Dot(v,normal));
                var localRay=new Ray(Local(ray.origin-P(s.Point)),Local(ray.direction));
                if(!dims.IntersectRay(localRay,out float d) || d>=nearest)continue;
                nearest=d; hit=index;
            }
            if(hit<0 || (HouseAt(pixel,out float roof)!=null && roof<nearest) ||
                (HitGate(pixel,out _,out float tower) && tower<nearest))return false;
            var sign=roadSigns[hit];
            text=sign.Kind==StreetPlate.Crossing?"人行横道":
                 sign.Kind==StreetPlate.Destination?"前往 "+sign.Text:sign.Text;
            return true;
        }

        Mesh StreetPlateModel(StreetPlate kind,string name,bool detail)
        {
            var key=(kind,detail?name:"",detail,CityStreetSignArt.Width(kind,name));
            if(!signArt.TryGetValue(key,out var art))
            {
                var mesh=CityStreetSignArt.Make(kind,plan.Era,name,detail,out int count);
                BuiltModel();
                signArt.Add(key,art=(mesh,count));
            }
            return art.mesh;
        }

        // Two shared silhouettes and the municipal lettering use separate
        // lead-in frames. No approach is surveyed, registered or pickable yet.
        void PreparePlate()
        {
            if(boardWarmup==0)StreetPlateModel(StreetPlate.Crossing,"",false);
            else if(boardWarmup==1)StreetPlateModel(StreetPlate.Street,"中央路",false);
            else CityStreetSignArt.PrepareNumbers();
            boardWarmup++;
        }

        void ForgetSignPlan()
        {
            signPlan.Clear();
            pendingSigns=null;
            signGround=default;
        }

        void SurveyBoards(CityStreetAccess access,CityPoint hub)
        {
            signPlan.Clear();
            signBed=streetBed;
            signCentre=hub;
            signGates=closedSides;
            signBlockade=Town.UnderSiegeBlockade;
            foreach(var item in signRoads)
                if(item.open)DestinationPost(item.link,item.other,access);
            if(plan.Era>=4)SurveyStreetNames(access);
        }

        // Use one approach frame per modern street mesh. Furniture, trees,
        // the hit test and light rail only see published posts at 3.6 px/m.
        void PrepareBoards()
        {
            if(preparedSignBed==streetBed || Town.TerrainProbeOverride!=null ||
                Town.UnderSiegeBlockade || martialLaw || Engaged)return;
            var access=Roads.StreetMaps?.Access(site.Key);
            if(access==null || access.Pioneer || access.Era!=plan.Era)return;
            preparedSignBed=streetBed;
            ReadApproaches(true);
            SurveyBoards(access,new CityPoint(frame.Centre.x,frame.Centre.z));
            pendingSigns=access;
            signGround=new CityViewTerrain.GroundRevision(Town);
        }

        bool UpdateBoards(CityPoint hub)
        {
            bool draft=pendingSigns!=null;
            // Rescan even a same-sized link replacement or renamed neighbour
            // before exposing the draft. A new tram surface clears signBed.
            if(draft)signScan=0;
            bool changed=ReadApproaches(signBed!=streetBed || signGates!=closedSides ||
                signBlockade!=Town.UnderSiegeBlockade || (signCentre-hub).Length>98);
            if(!changed && !draft)return true;
            var access=Roads.StreetMaps?.Access(site.Key);
            if(access==null || access.Pioneer || access.Era!=plan.Era)
            {
                if(roadSigns.Count>0){roadSigns.Clear();SignRevision++;}
                ForgetSignPlan();
                signBed=null;
                return false;
            }
            bool reuse=draft && !changed && access==pendingSigns && !martialLaw && !Engaged &&
                signGround.Matches(Town) && (signCentre-hub).Length<=6;
            if(!reuse)SurveyBoards(access,hub);
            roadSigns.Clear();
            roadSigns.AddRange(signPlan);
            SignRevision++;
            PublishedBoards(reuse);
            ForgetSignPlan();
            RetireUnusedBoards();
            return true;
        }

        void DrawRoadSigns()
        {
            visibleSigns.Clear();
            if(frame.PixelsPerMetre<3.6f || !streetBed || Roads==null || Town==null)
            {
                if(roadSigns.Count>0){roadSigns.Clear();SignRevision++;signBed=null;}
                if(plan.Era>=5 && streetBed && Roads!=null && Town!=null && frame.PixelsPerMetre>=2.2f)
                {
                    if(boardWarmup<3)PreparePlate();
                    else if(frame.PixelsPerMetre<2.65f)PrepareBoards();
                }
                return;
            }
            if(!UpdateBoards(new CityPoint(frame.Centre.x,frame.Centre.z)))return;
            for(int i=0;i<roadSigns.Count;i++)
            {
                var sign=roadSigns[i];
                if(!frame.Visible(P(sign.Point,2.5f),2.7f))continue;
                bool detail=frame.PixelsPerMetre>=(sign.Kind==StreetPlate.Crossing?14:20);
                Enqueue(StreetPlateModel(sign.Kind,sign.Text,detail),sign.Matrix);
                visibleSigns.Add(i);
            }
        }

        bool PlacePost(CityStreetAccess access,StreetPlate kind,CityPoint at,CityPoint along,
            string text,TownRoadNetwork.Link link=null)
        {
            if(signPlan.Count>=SignLimit || (at-signCentre).Length>405 || along.Length<.9)return false;
            double distance=kind==StreetPlate.Destination?8:kind==StreetPlate.Crossing?23:29;
            foreach(var s in signPlan)
                if(CityPoint.Distance(at,s.Point)<(s.Kind==StreetPlate.Destination?9:distance))return false;
            var g=plan.City.Graph;
            // Leave room for the whole 31 cm square foot, including its
            // corners. An adjacent regional ribbon can cross this verge.
            double foot=kind==StreetPlate.Destination?.22:.145;
            if(g.InPaving(at,foot) || g.Water(at.X,at.Y) || g.Blocked(at.X,at.Y) || SignalPostNear(at,2.25))return false;
            double reach=CityStreetSignArt.Width(kind,text)*.5+.08;
            if(kind==StreetPlate.Destination && NearGateHouse(at,reach))return false;
            var l=at-along*reach;
            var r=at+along*reach;
            if(access.Parcels.Blocked(l,r,.23) || SealedByWall(l,r) || lightRail?.Occupied(l,r,.23)==true ||
                furnitureClearance?.Blocked(l,r,.23)==true)return false;
            foreach(var join in surveyed)
            {
                var line=join.Path(site.Key);
                double half=join.A==site.Key?join.HalfA:join.HalfB;
                for(int i=1;i<line.Length;i++)
                    if(CityGeometry.SegmentDistance(at,line[i-1],line[i],out _)<half+foot)return false;
                var peer=join.A==site.Key?join.Right:join.Left;
                var xform=join.Into(join.Other(site.Key));
                if(peer.Parcels.Blocked(xform.Apply(l),xform.Apply(r),.23*xform.Scale))return false;
            }
            var xy=new Vector2((float)at.X,(float)at.Y);
            if(link!=null && link.Road.OnPaving(site.Offset(xy),foot*site.Scale))return false;
            if(!Town.IsUrbanDrySegment(xy,xy))return false;
            signPlan.Add(new RoadSign(kind,at,along,text,link));
            return true;
        }

        bool NearGateHouse(CityPoint at,double reach)
        {
            foreach(var ring in rings)
            {
                if(Fallen(ring))continue;
                foreach(var portal in ring.Portals)
                {
                    var delta=at-portal.Centre;
                    double half=portal.Width*.5+(ring.Timber?1.6:4.9);
                    if(Math.Abs(CityPoint.Dot(delta,portal.Along))<=half+reach &&
                        Math.Abs(CityPoint.Dot(delta,portal.Outside))<(ring.Timber?3.2:6.9)+reach)return true;
                    // At street tilt a name can be on dry ground beyond the
                    // tower but entirely hidden by its roof. Project the same
                    // volume used for gate picking onto board height. Reserve
                    // the swept footprint between the two camera limits.
                    var bearing=OnLot(SightAhead);
                    double h=CityStreetRampartArt.Height(Tier(ring))+(ring.Timber?2.4:5.55)+
                        plan.Layout.BridgeHeight(portal.Centre)-1.8;
                    var sweep=bearing*(h*.5);
                    var mid=delta-sweep;
                    bool Overlap(CityPoint axis)=>Math.Abs(CityPoint.Dot(mid,axis))<=
                        half*Math.Abs(CityPoint.Dot(portal.Along,axis))+
                        (ring.Timber?1.5:3)*Math.Abs(CityPoint.Dot(portal.Outside,axis))+
                        Math.Abs(CityPoint.Dot(sweep,axis))+reach;
                    if(Overlap(portal.Along) && Overlap(portal.Outside) && Overlap(bearing.Perp))return true;
                }
            }
            return false;
        }

        void DestinationPost(TownRoadNetwork.Link link,TownSite other,CityStreetAccess access)
        {
            if(string.IsNullOrWhiteSpace(other.Name))return;
            const double timberReach=33;
            bool first=link.A.Key==site.Key;
            var path=link.Road.StreetJoin;
            CityPoint mouth,axis;
            double length,half;
            if(path!=null)
            {
                if(Array.IndexOf(surveyed,path)<0)return;
                var line=path.Path(site.Key);
                int i=first?0:line.Length-1;
                mouth=line[i];
                var step=line[i+(first?1:-1)]-mouth;
                length=step.Length;
                half=first ? path.HalfA:path.HalfB;
                axis=step.Normalized;
            }
            else
            {
                // An open regional link may extend beyond the current pair
                // of sheets. Use its surveyed departure, never the line of
                // sight to the other town (which can point across water).
                if(!link.Road.IsPrinted || (first?link.AccessA:link.AccessB)!=access)return;
                var from=site.LocalMetres(link.Road.At(first?0:1));
                float t=Mathf.Min(.42f,(float)(13*site.Scale/link.Road.TotalLength));
                var delta=site.LocalMetres(link.Road.At(first?t:1-t))-from;
                mouth=new CityPoint(from.x,from.y);
                length=delta.magnitude;
                axis=new CityPoint(delta.x,delta.y).Normalized;
                half=link.Road.ApproachRadius(first,(plan.Era<4?timberReach:length)*site.Scale)/site.Scale;
            }
            if(plan.Era<4)
            {
                // Walk beyond the tower on the real bent route. A chord to the
                // other city may cut across a wall or point into a nearby house.
                double run=link.Road.TotalLength/site.Scale;
                CityPoint Along(double m)
                {
                    float t=(float)Math.Min(1,m/run);
                    var q=site.LocalMetres(link.Road.At(first?t:1-t));
                    return new CityPoint(q.x,q.y);
                }
                if(SealedByWall(mouth-axis*2.5,Along(Math.Min(5,run))))return;
                for(double d=10;d<=Math.Min(timberReach,run*.65);d+=2)
                {
                    var near=Along(d-1.7);
                    var far=Along(d+1.7);
                    if((far-near).Length<3.15)continue;
                    var dir=(far-near).Normalized;
                    for(int side=0;side<3;side++)
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        // Splay the two-sided board slightly on its own verge
                        // so approaching travellers see its face. Leave room
                        // for the inboard end, even on the longest name.
                        var board=(dir+dir.Perp*(sign/3d)).Normalized;
                        var at=Along(d)+dir.Perp*((half+.84+side*.55)*sign);
                        if(PlacePost(access,StreetPlate.Destination,at,board,other.Name,link))return;
                    }
                }
                // A bent gate-to-gate street has no safe straight fallback.
                if(path!=null)return;
            }
            if(length<1.5 || SealedByWall(mouth,mouth+axis*length))return;
            for(int pass=0;pass<4;pass++)
            {
                double d=Math.Min(length*.78,pass==0?6.7:pass==1?3.3:pass==2?10.8:1.45);
                for(int sign=-1;sign<=1;sign+=2)
                for(int side=0;side<4;side++)
                {
                    var at=mouth+axis*d+axis.Perp*((half+.38+side*.66)*sign);
                    if(PlacePost(access,StreetPlate.Destination,at,axis,other.Name,link))return;
                }
            }
        }

        // Use local east/north and the line's intercept to number parallel
        // streets. Adjacent halves of a split block retain the same name.
        static string Address(CityPoint p,CityPoint axis,StreetClass kind)
        {
            bool east=Math.Abs(axis.X)>=Math.Abs(axis.Y);
            double offset=east?p.Y-p.X*axis.Y/axis.X:p.X-p.Y*axis.X/axis.Y;
            int number=(int)Math.Round(Math.Abs(offset)/48);
            string side=number==0?(east?"中央":"中轴"):east?(offset>0?"北":"南"):(offset>0?"东":"西");
            string digit=number<10?(number==0?"":"〇一二三四五六七八九"[number].ToString()):number.ToString();
            return side+digit+(kind>=StreetClass.Arterial?"路":"街");
        }

        void SurveyStreetNames(CityStreetAccess access)
        {
            var g=plan.City.Graph;
            // Bounded to the active street window. Decorations never change
            // the road graph, parcel map, walkability or persisted city plan.
            foreach(int id in g.EdgesNear(signCentre,signCentre,400))
            {
                if(signPlan.Count>=SignLimit)return;
                var edge=g.Edges[id];
                if(!edge.Alive || edge.Bridge || edge.Class<StreetClass.Street || edge.Class>=StreetClass.Expressway)continue;
                End(edge.A,edge.B);
                End(edge.B,edge.A);
                void End(int node,int target)
                {
                    if(g.Degree(node)<3)return;
                    var p=g.P(node);
                    if((p-signCentre).Length>395)return;
                    var d=g.P(target)-p;
                    if(d.Length<13)return;
                    double half=g.PavedHalfWidth(edge.Class);
                    double across=0;
                    int widest=id;
                    foreach(int j in g.Nodes[node].Edges)
                    {
                        var road=g.Edges[j];
                        if(!road.Alive)continue;
                        if(road.Bridge || road.Class>=StreetClass.Expressway)return;
                        if(road.Class>g.Edges[widest].Class || road.Class==g.Edges[widest].Class && j<widest)widest=j;
                        if(j!=id)across=Math.Max(across,g.PavedHalfWidth(road.Class));
                    }
                    if(widest!=id)return;
                    var dir=d.Normalized;
                    string street=Address(p,dir,edge.Class);
                    for(int step=0;step<3;step++)
                    {
                        double station=across+2.25+step*2.6;
                        if(station+1.8>d.Length)return;
                        for(int side=-1;side<=1;side+=2)
                        {
                            var at=p+dir*station+dir.Perp*(side*(half+.36));
                            if(PlacePost(access,StreetPlate.Street,at,dir,street))return;
                        }
                    }
                }
            }
            if(plan.Era<5 || ownStripes==null)return;
            foreach(var (a,b) in ownStripes)
            {
                if(signPlan.Count>=SignLimit)return;
                var across=(a-b).Normalized;
                if((a-b).Length<4 || (a-signCentre).Length>395 ||
                    StreetSignals?.FindWalk(new Vector2((float)a.X,(float)a.Y),new Vector2((float)b.X,(float)b.Y))!=null)continue;
                for(int side=1;side>=-1;side-=2)
                {
                    var at=(side==1?a:b)+(across*.98-across.Perp*3.1)*side;
                    if(PlacePost(access,StreetPlate.Crossing,at,across,""))break;
                }
            }
        }
    }
}
