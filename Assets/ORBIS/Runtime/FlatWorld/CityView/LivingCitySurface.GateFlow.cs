using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        readonly List<GatePassage> reservationsAtGates=new(16);
        readonly CityPoint[] patrolPositions=new CityPoint[5];
        readonly float[] patrolHolds=new float[5];
        readonly List<(LivingCitySurface owner,GatePassage gate)> adjacentDoors=new(4);
        int patrolMask;

        void ShareDoors(LivingCitySurface peer,CityStreetJoin.Transform chart,CityPoint anchor)
        {
            foreach(var door in peer.reservationsAtGates)
                if(CityPoint.Distance(door.Centre,anchor)<=62)
                    adjacentDoors.Add((peer,new GatePassage(door,chart.Apply(door.Centre),chart.Apply(door.Centre+door.Axis))));
        }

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
            if(closedSides==0 && adjacentDoors.Count==0)return false;
            var a=OnLot(from);var b=OnLot(to);
            if(closedSides!=0)
                foreach(var gate in reservationsAtGates)
                    if((closedSides&gate.Bit)!=0 && (first ? gate.Inside(b,radius) : gate.Entering(a,b,radius)))return true;
            foreach(var (peer,gate) in adjacentDoors)
                if((peer.closedSides&gate.Bit)!=0 && (first ? gate.Inside(b,radius) : gate.Entering(a,b,radius)))return true;
            return false;
        }

        bool ClearingDoor(int bit)
        {
            if(marketGates.Count!=0 && Town!=null)
            {
                double hour=FortificationGateController.Hour(Town.GameDay,site.Location.Longitude);
                foreach(var pair in marketGates)if(pair.Value.Occupies(bit,hour))return true;
            }
            if(districtOwner!=null)
                foreach(var (peer,door) in districtOwner.adjacentDoors)
                    if(peer==this && door.Bit==bit && districtOwner.UsingDoor(door))return true;
            foreach(var gate in reservationsAtGates)
                if(gate.Bit==bit && UsingDoor(gate))return true;
            return false;
        }

        bool UsingDoor(GatePassage gate)
        {
            for(int k=0;k<sidewalkBins.Length;k++)
            for(int i=sidewalkBins[k]-1;i>=0;i=walkers[i].Next-1)
                if(gate.Inside(OnLot(walkers[i].Point),.39f))return true;
            foreach(var rider in Riders)
                if(gate.Inside(OnLot(rider.At),rider.Half+.18f))return true;
            for(int i=0;i<patrolPositions.Length;i++)
                if((patrolMask&(1<<i))!=0 && gate.Inside(patrolPositions[i],.39f))return true;
            return false;
        }

        void WaitAtDoor(TownCrowdResident r,in Pedestrian before,ref float travel,ref float lane,
            ref bool returning,ref Vector2 facing,ref Vector2 across,ref bool stationary)
        {
            bool continued=before.Seen!=0 && before.Seen==walkIteration-1;
            if(!GateEntry(before.Point,r.Position,.39f,!continued))return;
            if(!continued)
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
