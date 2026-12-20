using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        readonly List<GatePassage> reservationsAtGates=new(16);
        readonly CityPoint[] patrolPositions=new CityPoint[5];
        readonly float[] patrolHolds=new float[5];
        int patrolsLastFrame;

        void MeasureDoorways()
        {
            reservationsAtGates.Clear();
            foreach(var ring in rings)
            {
                if(Fallen(ring))continue;
                foreach(var gate in ring.Portals)
                {
                    if(gate.WaterGate || ring.GateLost(gate,Damage(ring)))continue;
                    surveyedGates.TryGetValue(gate.Centre,out var works);
                    if(works.Water)continue;
                    float end=works.Bridge ? works.DeckStart+6.35f : works.Court ? works.CourtLength : 0;
                    reservationsAtGates.Add(new GatePassage(gate.Centre,gate.Outside,gate.Face,gate.Width,end));
                }
            }
        }

        // The graph owns permanent masonry only. A moving shutter reserves
        // the next step, including the bridge approach. Day/night orders do
        // not discard a commuter, restart a timetable or rebuild A*.
        bool PermanentWall(CityPoint a,CityPoint b)
        {
            foreach(var ring in rings)
                if(!Fallen(ring) && ring.Blocks(a,b,0,Damage(ring)))return true;
            return CrossesGateCourt(a,b,0);
        }

        bool FixedFootBarrier(CityPoint a,CityPoint b)=>PermanentWall(a,b) || TouchesStreetWall(a,b);
        bool FixedFootpath(CityPoint a,CityPoint b)=>FixedFootBarrier(a,b) || FootpathWater(a,b);

        bool GateEntry(Vector2 from,Vector2 to,float radius,bool first=false)
        {
            if(closedSides==0)return false;
            var a=OnLot(from);var b=OnLot(to);
            foreach(var gate in reservationsAtGates)
                if((closedSides&gate.Bit)!=0 && (first ? gate.Inside(b,radius) : gate.Entering(a,b,radius)))return true;
            return false;
        }

        bool ClearingDoor(int bit)
        {
            if(marketGates.Count!=0 && Town!=null)
            {
                double hour=FortificationGateController.Hour(Town.GameDay,site.Location.Longitude);
                foreach(var pair in marketGates)if(pair.Value.Occupies(bit,hour))return true;
            }
            foreach(var gate in reservationsAtGates)
            {
                if(gate.Bit!=bit)continue;
                for(int k=0;k<sidewalkBins.Length;k++)
                for(int i=sidewalkBins[k]-1;i>=0;i=walkers[i].Next-1)
                    if(gate.Inside(OnLot(walkers[i].Point),.39))return true;
                foreach(var rider in Riders)
                    if(gate.Inside(OnLot(rider.At),rider.Half+.18f))return true;
                for(int i=0;i<patrolsLastFrame;i++)
                    if(gate.Inside(patrolPositions[i],.39))return true;
            }
            return false;
        }

        void WaitAtDoor(TownCrowdResident r,in Pedestrian before,ref float travel,ref float lane,
            ref bool returning,ref Vector2 facing,ref Vector2 across,ref bool stationary)
        {
            if(!GateEntry(before.Point,r.Position,.39f,!before.Present))return;
            if(!before.Present)
            {
                // First observation during curfew. Pick the prior legal
                // point on the very same schedule, before its first render.
                for(int k=1;k<=96;k++)
                {
                    r.TrafficWait+=.4f;
                    r.ComputeScheduledState(streetTime-r.TrafficWait,out travel,out lane,out returning,out _);
                    r.Route.SampleLocal(travel,lane,out r.Position,out facing,out across);
                    if(!GateEntry(r.Position,r.Position,.39f,true))break;
                }
            }
            else
            {
                // QueueOnStreet may already have paid part of this step.
                // Restore the last accepted clock instead of charging twice.
                r.TrafficWait=streetTime-before.Clock;
                r.ComputeScheduledState(before.Clock,out _,out lane,out returning,out _);
                travel=before.Travel;
                returning=before.Returning;
                r.Position=before.Point;
                facing=returning ? -before.Direction : before.Direction;
                across=new Vector2(-facing.y,facing.x);
            }
            stationary=true;
            r.Motion=TownStreetMotion.Idle;
        }
    }
}
