using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // Ownership is camera-local. No cached entry contains a layout, person,
        // survey, active command buffer or world reference. A generation change
        // selects a different bank even when two towns have the same culture.
        sealed class ModelBank
        {
            internal readonly string Family;
            internal readonly int Era;
            internal readonly Mesh[] Houses=new Mesh[4*HousesPerLevel];
            internal Mesh[] Rural;
            internal readonly Dictionary<int,Mesh> Walls=new();
            internal readonly Dictionary<(CityBuildingDetails.Part,int,bool),Mesh> Details=new();
            internal readonly Dictionary<(CityBuildingKind,int,int,bool),Mesh> Amenities=new();
            internal readonly Dictionary<(CityYardKind,int,TownArchitecture.YardCraft,int,bool),Mesh> Yards=new();
            internal readonly Dictionary<(CityPlazaPart,int,int,bool),Mesh> Plaza=new();
            // Shared prototypes are borrowed from TownArchitecture.
            internal readonly Dictionary<(TownBuildingKind,string,int,bool,bool),Mesh> Shared=new();

            internal ModelBank(string family,int era) { Family=family; Era=era; }
            internal bool Matches(string family,int era)=>Family==family && Era==era;
        }

        ModelBank activeArt,recentArt,previousArt;

        // Only value data and a culture name reach the worker. Its draft
        // contains no GameObject, Mesh, camera, world, or navigation state.
        sealed partial class EntranceModel : IDisposable
        {
            readonly string family;
            readonly int era,variant,slot;
            readonly CityBuildingKind kind;
            readonly bool detail;
            CityStreetHouses.Draft home;
            CityStreetCraft service;
            readonly (CityPlazaPart part,int period,int dye,bool close)? plaza;
            internal bool House=>slot>=0;
            internal bool Plaza=>plaza.HasValue;

            internal EntranceModel(CityPlazaPart part,int period,int dye,bool close)
            {
                slot=-1;
                plaza=(part,period,dye,close);
            }

            internal EntranceModel(string family,CityBuildingKind kind,int era,int variant,bool detail,int slot)
            {
                this.family=family; this.kind=kind; this.era=era;
                this.variant=variant; this.detail=detail; this.slot=slot;
            }

            internal void Prepare()
            {
                if(Block!=null)Block.Generate();
                else if(Borrowed!=null)Borrowed.Prepare();
                else if(House)home=new CityStreetHouses.Draft(family,era,kind,variant,detail);
                else if(plaza is { } p)service=CityPlazaArt.Prepare(p.part,p.period,p.dye,p.close);
                else service=CityAmenityArt.Prepare(kind,variant,era,detail);
            }

            internal Mesh Publish(EntranceArt art)
            {
                var bank=art.Bank;
                if(Block!=null)return art.PublishBlock(Block);
                if(Borrowed!=null)
                {
                    var mesh=Borrowed.Upload();
                    if(!Borrowed.IsCourt)bank.Shared[(Borrowed.Kind,bank.Family,Borrowed.Variant,true,false)]=mesh;
                    return mesh;
                }
                if(House)return bank.Houses[slot]=home.Upload();
                if(plaza is { } p)return bank.Plaza[p]=CityPlazaArt.Upload(service,p.part);
                return bank.Amenities[(kind,era,variant,detail)]=CityAmenityArt.Upload(service,kind,variant,era,detail);
            }

            public void Dispose()=>home?.Dispose();
        }

        // Use the same two camera-local banks as a live street. Approaching
        // another town preserves the last actual visit and can replace only
        // the older bank. The normal release queue owns that retirement.
        ModelBank PreviewBank(string culture,int era)
        {
            if(recentArt?.Matches(culture,era)==true)return recentArt;
            if(previousArt?.Matches(culture,era)!=true)
            {
                RetireArt(previousArt);
                previousArt=new ModelBank(culture,era);
            }
            return previousArt;
        }

        sealed partial class EntranceArt
        {
            internal const int Limit=72;
            internal readonly CityStreetFrame View;
            internal readonly bool Regional;
            internal readonly ModelBank Bank;
            internal int Lot,Building,Count;
            internal bool Detail,Done;
            internal EntranceModel Draft;
            internal Task Work;

            internal EntranceArt(CityStreetFrame view,ModelBank bank,TownSite town,CityViewResult next)
            {
                View=view;
                Bank=bank;
                Regional=view.PixelsPerMetre<StartPpm;
                Detail=view.PixelsPerMetre>2.65f;
                if(!Regional && !Detail && next.Era>=4 && town?.City?.World!=null)
                    Sheet=new SkylineSheet(town,next,bank.Family);
            }

            internal Task Release()
            {
                if(Work==null)return null;
                var old=Draft;
                if(Work.IsCompleted)
                {
                    _=Work.Exception;
                    old.Dispose();
                    return null;
                }
                return Work.ContinueWith(task=>{_=task.Exception;old.Dispose();},TaskScheduler.Default);
            }

            // A direct zoom has an exact projected size. A regional scroll
            // may next show either the street overview or the close façades.
            // Bound both the number of addresses tested and the model count.
            internal EntranceModel Next(Approach job)
            {
                var next=job.Plan;
                var lots=next.Layout.Lots;
                for(int n=0;n<256;n++)
                {
                    if(Count>=Limit){Done=true;return null;}
                    if(Lot>=lots.Count)
                    {
                        if(!Regional)return NextPlaza(job,Math.Min(128,256-n));
                        if(Detail){Done=true;return null;}
                        Lot=Building=0;
                        Detail=true;
                        continue;
                    }
                    var buildings=lots[Lot].Buildings;
                    if(Building>=buildings.Count){++Lot;Building=0;continue;}
                    var b=buildings[Building++];
                    if(IsSiteWork(b) || b.VillageWork!=CountryTrade.None)continue;
                    bool civic=CityAmenities.Is(b.Kind);
                    if(!civic && (!StreetHouse(b,next.Era) || b.RuralEra>0 && b.RuralEra!=next.Era))
                    {
                        if(!Regional && !Detail && Overview(next,b) is { } model)return model;
                        continue;
                    }
                    float ppm=Regional ? Detail ? 5f : 2.35f : View.PixelsPerMetre;
                    float h=Mathf.Max(10,b.Storeys*3.5f);
                    var d=P(b.Centre,.10f+h*.5f)-View.Centre;
                    float r=((float)b.Width+(float)b.Depth+h)*.6f;
                    if(Mathf.Abs(Vector3.Dot(d,View.Right))>View.Viewport.width*.5f/ppm+r ||
                        Mathf.Abs(Vector3.Dot(d,View.Up))>View.Viewport.height*.5f/ppm+r)continue;
                    if(civic)
                    {
                        int style=CityAmenityArt.Style(next.Era),version=CityAmenities.Variant(b);
                        if(Bank.Amenities.TryGetValue((b.Kind,style,version,Detail),out var mesh) && mesh)continue;
                        return new EntranceModel(Bank.Family,b.Kind,style,version,Detail,-1);
                    }
                    int v=CityStreetHouses.Design(CityStreetHouses.Variant(b.Centre),
                        CityLandmarkPlanner.DoorKey(next.City.Site.Seed,b.Centre));
                    bool legacy=next.Era>=4 && next.City.IsHistoric(b.Centre);
                    int slot=HouseSlot(b.Kind,v,Detail,legacy);
                    if(!Bank.Houses[slot])
                        return new EntranceModel(Bank.Family,b.Kind,legacy?3:next.Era,v,Detail,slot);
                }
                return null;
            }
        }

        Task retiringModel;
        partial void TraceEntrance(int key,string phase,Mesh model,double started);

        void PreviewEntrance(Approach job)
        {
            var art=job.Art;
            if(art==null || art.Done || job.Rejected || modelFrame==Time.frameCount ||
                art.Work?.IsCompleted==false || retiringModel?.IsCompleted==false ||
                pendingDestroy.Count>ReleasesPerFrame || art.Regional && Time.unscaledDeltaTime>.021f)return;
            retiringModel=null;
            using var cost=prepareEntrance.Auto();
            double started=Time.realtimeSinceStartupAsDouble;
            if(art.Work!=null)
            {
                var part=art.Draft;
                Mesh mesh=null;
                try
                {
                    if(art.Work.IsCompletedSuccessfully)mesh=part.Publish(art);
                    else _=art.Work.Exception;
                }
                catch(Exception ex)
                {
                    Debug.LogWarning("Street preview will retry the model on entry. "+ex.Message);
                }
                finally
                {
                    part.Dispose();
                    art.Work=null;
                    art.Draft=null;
                }
                if(!mesh)
                {
                    // Leave the normal on-demand builder in charge of retries.
                    art.Done=true;
                    TraceEntrance(job.Key,"failed",null,started);
                    return;
                }
                BuiltModel();
                TraceEntrance(job.Key,part.Phase,mesh,started);
                if(Time.realtimeSinceStartupAsDouble-started>.00035)return;
            }
            var draft=art.Next(job);
            if(draft==null)return;
            art.Draft=draft;
            art.Work=Task.Run(draft.Prepare);
            art.Count++;
            TraceEntrance(job.Key,"queued",null,started);
        }


        // The focused city, neighbouring yards, foreground trees and wardrobe
        // share one promotion slot. The base forms are always available.
        int detailFrame=-1;
        internal bool ClaimDetail()
        {
            var owner=districtOwner??this;
            if(owner.detailFrame==Time.frameCount)return false;
            owner.detailFrame=Time.frameCount;
            return true;
        }

        void SelectArt()
        {
            // Districts already share compatible houses, wall sections, plaza
            // and yard meshes with the focus through their regular lookups.
            // Keep distinct satellite fallbacks local to their owning sheet.
            if(districtOwner!=null)
            {
                activeArt=new ModelBank(family,plan.Era);
                return;
            }
            if(recentArt?.Matches(family,plan.Era)!=true)
            {
                if(previousArt?.Matches(family,plan.Era)==true)
                    (previousArt,recentArt)=(recentArt,previousArt);
                else
                {
                    RetireArt(previousArt);
                    previousArt=recentArt;
                    recentArt=new ModelBank(family,plan.Era);
                }
            }
            activeArt=recentArt;
        }

        void RetireArt(ModelBank art)
        {
            if(art==null)return;
            foreach(var mesh in art.Houses)ReleaseModel(mesh);
            if(art.Rural!=null)foreach(var mesh in art.Rural)ReleaseModel(mesh);
            foreach(var mesh in art.Walls.Values)ReleaseModel(mesh);
            foreach(var mesh in art.Details.Values)ReleaseModel(mesh);
            foreach(var mesh in art.Amenities.Values)ReleaseModel(mesh);
            foreach(var mesh in art.Yards.Values)ReleaseModel(mesh);
            foreach(var mesh in art.Plaza.Values)ReleaseModel(mesh);
            art.Shared.Clear();
        }

        // The owning game tick drains the same queue even after leaving the
        // local view for the globe. Dispose is the only unbounded final drain.
        const int ReleasesPerFrame=6;
        readonly Queue<Mesh> pendingDestroy=new();
        int releaseFrame=-1;
        int releasedThisFrame;

        internal void ReleaseModel(Mesh mesh)
        {
            if(!mesh)return;
            var owner=districtOwner??this;
            owner.groups.Remove(mesh);
            owner.pendingDestroy.Enqueue(mesh);
        }

        internal void ProcessRetiredModels()
        {
            if(releaseFrame==Time.frameCount)return;
            releaseFrame=Time.frameCount;
            releasedThisFrame=0;
            while(pendingDestroy.Count>0 && releasedThisFrame<ReleasesPerFrame)
            {
                var mesh=pendingDestroy.Dequeue();
                if(!mesh)continue;
                UnityEngine.Object.Destroy(mesh);
                releasedThisFrame++;
            }
        }

        void DisposeModels()
        {
            RetireArt(recentArt);
            RetireArt(previousArt);
            recentArt=previousArt=null;
            while(pendingDestroy.Count>0)
            {
                var mesh=pendingDestroy.Dequeue();
                if(mesh)UnityEngine.Object.Destroy(mesh);
            }
        }
    }
}
