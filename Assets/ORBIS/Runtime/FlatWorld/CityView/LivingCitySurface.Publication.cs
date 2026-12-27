using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    internal sealed partial class CityViewTerrain
    {
        // ForDistrict wraps one immutable survey with an era's radius.
        internal bool SameGround(CityViewTerrain other)=>other!=null && bands==other.bands &&
            district==other.district && outerSquared==other.outerSquared && borders==other.borders;
    }

    internal sealed partial class LivingCitySurface
    {
        CityViewResult pendingPublication,bakingPublication;
        CityParcelIndex publishingParcels;
        readonly Dictionary<long,(CityBuilding old,BuildingShift shift)> retainedShifts=new();

        static bool SameShape(IReadOnlyList<CityPoint> a,IReadOnlyList<CityPoint> b)
        {
            if(ReferenceEquals(a,b))return true;
            if(a==null || b==null || a.Count!=b.Count)return false;
            for(int i=0;i<a.Count;i++)if(!a[i].Equals(b[i]))return false;
            return true;
        }

        // A published work sheet normally shares one immutable road graph
        // with all the neighbouring phases. Paid frontages and new facility
        // receipts can also replay that graph from scratch. Compare actual
        // vertices, lane IDs and obstacles before reusing its A* graphs.
        internal static bool SameStreets(CityViewResult prior,CityViewResult next)
        {
            if(prior==null || next==null || prior.Era!=next.Era)return false;
            var a=prior.City;var b=next.City;
            var old=prior.Layout;var fresh=next.Layout;
            if(a==null || b==null || old==null || fresh==null || old.Bridges.Count!=fresh.Bridges.Count ||
                old.PreservedGates.Count!=fresh.PreservedGates.Count || old.Greenways.Count!=fresh.Greenways.Count ||
                !SameShape(old.CountryPost?.Footprint,fresh.CountryPost?.Footprint))return false;
            for(int i=0;i<old.Bridges.Count;i++)
            {
                var x=old.Bridges[i];var y=fresh.Bridges[i];
                if(x.Edge!=y.Edge || x.Kind!=y.Kind || x.Class!=y.Class || x.Bays!=y.Bays ||
                    x.Flyover!=y.Flyover || x.Half!=y.Half || x.Marine!=y.Marine || x.Rise!=y.Rise ||
                    x.WaterLength!=y.WaterLength || !x.Start.Equals(y.Start) || !x.End.Equals(y.End))return false;
            }
            for(int i=0;i<old.PreservedGates.Count;i++)
                if(!SameShape(old.PreservedGates[i].Shape,fresh.PreservedGates[i].Shape))return false;
            for(int i=0;i<old.Greenways.Count;i++)
                if(!SameShape(old.Greenways[i],fresh.Greenways[i]) ||
                    old.IsResidentialWalk(old.Greenways[i])!=fresh.IsResidentialWalk(fresh.Greenways[i]))return false;
            if(ReferenceEquals(a,b))return true;
            var left=a.Site;var right=b.Site;
            if(left.Seed!=right.Seed || left.Style!=right.Style || left.Form!=right.Form ||
                left.RuralStage!=right.RuralStage || left.Trade!=right.Trade || !left.Centre.Equals(right.Centre) ||
                // A court handover changes the occupant of a civic building.
                // Keep drawing the current bed while its frontage is rebuilt.
                left.CapitalPlot!=right.CapitalPlot || left.FoundingScale!=right.FoundingScale ||
                left.Soil!=right.Soil || left.HalfExtent!=right.HalfExtent ||
                left.Terrain!=right.Terrain && !(left.Terrain is CityViewTerrain t && t.SameGround(right.Terrain as CityViewTerrain)) ||
                a.Walls.Count!=b.Walls.Count || !Nullable.Equals(a.Station,b.Station))return false;
            var stop=a.PassengerTerminal;var replacement=b.PassengerTerminal;
            if(stop!=replacement && (stop==null || replacement==null ||
                stop.Hall!=replacement.Hall || stop.Covered!=replacement.Covered ||
                !stop.Stop.Equals(replacement.Stop) || !stop.Outward.Equals(replacement.Outward) ||
                !SameShape(stop.Plot,replacement.Plot) || !SameShape(stop.Walk,replacement.Walk)))return false;
            for(int i=0;i<a.Walls.Count;i++)
            {
                var x=a.Walls[i];var y=b.Walls[i];
                if(x.Era!=y.Era || x.Demolished!=y.Demolished || x.Twins!=y.Twins ||
                    !SameShape(x.Outline,y.Outline) || !SameShape(x.RingStreet,y.RingStreet) ||
                    !SameShape(x.Gates,y.Gates))return false;
            }
            var src=a.Graph;var dst=b.Graph;
            if(src.Nodes.Count!=dst.Nodes.Count || src.Edges.Count!=dst.Edges.Count)return false;
            for(var kind=StreetClass.Lane;kind<=StreetClass.Rail;kind++)
                if(src.PavedHalfWidth(kind)!=dst.PavedHalfWidth(kind))return false;
            for(int i=0;i<src.Nodes.Count;i++)
                if(!src.Nodes[i].P.Equals(dst.Nodes[i].P))return false;
            for(int i=0;i<src.Edges.Count;i++)
            {
                var x=src.Edges[i];var y=dst.Edges[i];
                if(x.Alive!=y.Alive || x.Id!=y.Id || x.A!=y.A || x.B!=y.B || x.Era!=y.Era ||
                    x.Bridge!=y.Bridge || x.Class!=y.Class)return false;
            }
            return true;
        }

        // A change of scaffold course needs no new paving. A new footprint
        // or a finished yard does. Keep drawing the old sheet while the
        // worker surveys the new stop clearances and ground, then exchange
        // the two together on the frame that installs its replacement bed.
        static bool SameFrontages(CityLayout old,CityLayout fresh)
        {
            if(old.Ground.Count!=fresh.Ground.Count || old.Lots.Count!=fresh.Lots.Count ||
                old.GardenParts.Count!=fresh.GardenParts.Count || old.Commons.Count!=fresh.Commons.Count ||
                old.Courtyards.Count!=fresh.Courtyards.Count)return false;
            if(!ReferenceEquals(old.Courtyards,fresh.Courtyards))
                for(int i=0;i<old.Courtyards.Count;i++)
                {
                    var x=old.Courtyards[i];var y=fresh.Courtyards[i];
                    if(!x.Centre.Equals(y.Centre) || !x.Axis.Equals(y.Axis) ||
                        x.Kind!=y.Kind || x.Radius!=y.Radius || x.Variant!=y.Variant)return false;
                }
            for(int i=0;i<old.Commons.Count;i++)
                if(!SameShape(old.Commons[i].Bound,fresh.Commons[i].Bound))return false;
            for(int i=0;i<old.Ground.Count;i++)
                if(!SameShape(old.Ground[i],fresh.Ground[i]))return false;
            for(int i=0;i<old.GardenParts.Count;i++)
            {
                var x=old.GardenParts[i];var y=fresh.GardenParts[i];
                if(!x.Position.Equals(y.Position) || !x.Along.Equals(y.Along) ||
                    x.Kind!=y.Kind || x.Radius!=y.Radius || x.Variant!=y.Variant)return false;
            }
            for(int i=0;i<old.Lots.Count;i++)
            {
                var left=old.Lots[i];var right=fresh.Lots[i];
                if(left.Zone!=right.Zone || !SameShape(left.Outline,right.Outline) ||
                    left.Buildings.Count!=right.Buildings.Count)return false;
                for(int j=0;j<left.Buildings.Count;j++)
                {
                    var x=left.Buildings[j];var y=right.Buildings[j];
                    if(x!=y && (x.Kind!=y.Kind || x.Landmark!=y.Landmark || x.Storeys!=y.Storeys ||
                        x.Width!=y.Width || x.Depth!=y.Depth || x.RuralEra!=y.RuralEra ||
                        x.EntryRun!=y.EntryRun || x.EntryShift!=y.EntryShift || x.FrontDoorReady!=y.FrontDoorReady ||
                        !x.Centre.Equals(y.Centre) || !x.Axis.Equals(y.Axis) || IsSiteWork(x)!=IsSiteWork(y) ||
                        !SameShape(x.Footprint,y.Footprint)))return false;
                }
            }
            return true;
        }

        bool FollowPublication(CityViewResult next,TownSettlement town)
        {
            if(next==plan){pendingPublication=null;return true;}
            if(!streetBed || pavingFailed || Town==null || town!=null && Town!=town ||
                districtOwner!=null || Town.UnderSiegeBlockade || recovery!=null || practiceInStreet)return false;
            if(pendingPublication==next)return true;
            if(!SameStreets(plan,next))return false;
            pendingPublication=next;
            if(bakingPublication==null && SameFrontages(plan.Layout,next.Layout))InstallPublication(next,false);
            return true;
        }

        void InstallPublication(CityViewResult next,bool newGround)
        {
            if(next==pendingPublication)pendingPublication=null;
            FinishEntrance();
            retainedShifts.Clear();
            if(!newGround)
            {
                foreach(var pair in construction)
                {
                    if(pair.Value==null || pair.Key.Footprint==null || roadWork.ContainsKey(pair.Key))continue;
                    long key=ReadOrder(pair.Key).Job;
                    if(key!=0)retainedShifts[key]=(pair.Key,pair.Value);
                }
            }
            else
            {
                ClearSurveys();
                ForgetPlotLocations();
                ClearFold();
                laneSurvey=null;
                if(transit!=null && !transit.UpdateParcels(publishingParcels))
                    ClearTransit();
            }
            if(!StillPresent(OpenRoom) || !StillPresent(closingRoom)){CloseRoom();ReleaseInteriors();}
            else ClearBusinesses();
            autoCandidate=dismissedRoom=null;
            blocks.Clear();
            occupiedGround.Clear();
            lotsInFront.Clear();
            scaffoldHits.Clear();
            workOrders.Clear();
            construction.Clear();
            nextFacade=default;
            stationAnnex=null;metro=null;purposeBuiltMetro=false;
            skylineRise=skylineFooting=0;
            skylineCorners.Clear();
            shadowCurrent=false;
            plan=next;
            IndexLots();
            if(retainedShifts.Count>0)
            {
                foreach(var lot in workOrders)
                    if(lot.Footprint!=null && !roadWork.ContainsKey(lot) && retainedShifts.TryGetValue(ReadOrder(lot).Job,out var original) &&
                        SameShape(lot.Footprint,original.old.Footprint))construction[lot]=original.shift;
                retainedShifts.Clear();
            }
            // The number of reserved local hands may have changed, even
            // when population and the published household month did not.
            censusMonth=-1;

            bool StillPresent(CityBuilding room)
            {
                if(room==null)return true;
                foreach(var lot in next.Layout.Lots)
                    if(lot.Buildings.Contains(room))return true;
                return false;
            }
        }
    }
}
