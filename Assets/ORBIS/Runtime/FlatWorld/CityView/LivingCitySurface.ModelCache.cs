using System.Collections.Generic;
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
            internal readonly Dictionary<(CityBuildingKind,int,int,bool),Mesh> Amenities=new();
            internal readonly Dictionary<(CityYardKind,int,TownArchitecture.YardCraft,int,bool),Mesh> Yards=new();
            internal readonly Dictionary<(CityPlazaPart,int,int,bool),Mesh> Plaza=new();
            // Shared prototypes are borrowed from TownArchitecture.
            internal readonly Dictionary<(TownBuildingKind,string,int,bool,bool),Mesh> Shared=new();

            internal ModelBank(string family,int era) { Family=family; Era=era; }
            internal bool Matches(string family,int era)=>Family==family && Era==era;
        }

        ModelBank activeArt,recentArt,previousArt;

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
