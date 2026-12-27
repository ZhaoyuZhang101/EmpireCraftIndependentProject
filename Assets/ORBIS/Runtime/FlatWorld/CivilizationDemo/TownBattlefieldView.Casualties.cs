using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownBattlefieldView
    {
        struct SoldierPlace
        {
            internal PlanetLocation Location;
            internal float Yaw,LostAt;
            internal int Sequence;
            internal bool Placed,Lost;
        }

        const int FallLimit=32;
        int lossesDrawn;
        internal int PlayedFalls=>lossesDrawn;

        static void AccountForDepartures(RegimentVisual group,RtsUnit unit,int survivors)
        {
            int removed=group.LastFiles-survivors;
            int fled=unit.DesertersLost-group.LastFugitives;
            int losses=group.LastStrength-unit.SoldiersAlive;
            if(removed>0 && fled>0 && losses>0)
            {
                // A retreat already has its own running actor. Apportion a
                // simultaneous volley and rout by their actual head counts.
                int escaped=Mathf.Min(removed,Mathf.RoundToInt(removed*(fled/(float)losses)));
                for(int i=0;i<escaped;i++)group.File[group.LastFiles-i-1].Placed=false;
            }
            group.LastStrength=unit.SoldiersAlive;
            group.LastFiles=survivors;
            group.LastFugitives=unit.DesertersLost;
        }

        void DrawLostFile(RegimentVisual group,int slot,FlatScrollNavigator nav,TownBuildingShadows shadows)
        {
            ref var former=ref group.File[slot];
            var actor=group.Soldiers[slot];
            if(!former.Placed)
            {
                // An unfilled file at handoff was never present. In
                // particular do not replay casualties from previous days.
                if(actor.gameObject.activeSelf)actor.gameObject.SetActive(false);
                return;
            }
            if(!former.Lost)
            {
                former.Lost=true;
                former.Sequence=++lossesDrawn;
                former.LostAt=Sim.Elapsed;
            }
            if(lossesDrawn-former.Sequence>=FallLimit)
            {
                // Projection culling may have disabled the actor first.
                // Always release its pose lease when the history expires.
                actor.EndFall();
                if(actor.gameObject.activeSelf)actor.gameObject.SetActive(false);
                return;
            }
            if(!TownDemoView.Place(actor.transform,nav,former.Location,scale))return;
            var north=actor.transform.forward;
            float t=Mathf.Max(0,Sim.Elapsed-former.LostAt);
            // The last footing stays fixed as the hips give way.
            float turn=Mathf.Sin((slot+1)*17.38f+group.Unit.UnitId*.641f);
            actor.transform.rotation*=Quaternion.Euler(0,former.Yaw+turn*36f*Mathf.SmoothStep(0,1,t*1.8f),0);
            var n=PlanetCoordinateSystem.SurfaceNormal(former.Location);
            var radial=new Vector3((float)n.X,(float)n.Y,(float)n.Z);
            actor.SetMapFooting(radial,nav.IsAtlas?north:Vector3.zero);
            actor.Fall(t*(1+.095f*turn));
            AddFootprint(actor.transform,group.Unit.Mounted,false,Mathf.SmoothStep(0,1,t*1.55f));
            shadows?.DrawResident(ref group.Shadows[slot],actor,radial);
        }
    }
}
