#if UNITY_EDITOR
using System;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // This check observes the published pedestrian slots. It must not
        // inject people, force a destination or advance the street clock.
        internal (int at,int sitting,int away) GardenGuests(CityCommon garden)
        {
            int at=0,sitting=0,away=0;
            if(guests!=null)foreach(var guest in guests)
            {
                if(guest.Person==null || guest.Site!=null)continue;
                if((guest.Address-Plane(garden.Seat(1))).sqrMagnitude>.0001f &&
                    (guest.Address-Plane(garden.Seat(-1))).sqrMagnitude>.0001f)continue;
                at++;
                if(guest.Seated && guest.Person.Drawn)sitting++;
                if(guest.Leaving)away++;
            }
            return (at,sitting,away);
        }

        internal CityAmenityVisit SeatedInGarden(CityCommon garden)
        {
            foreach(var v in guests)
                if(v.Person!=null && v.Site==null && v.Seated && v.Person.Drawn &&
                    ((v.Address-Plane(garden.Seat(1))).sqrMagnitude<.0001f ||
                     (v.Address-Plane(garden.Seat(-1))).sqrMagnitude<.0001f))return v;
            throw new InvalidOperationException("no resident on garden bench");
        }

        internal string CheckLeisureVisits()
        {
            int active=0,seen=0,seats=0,parks=0,games=0,food=0,benches=0,leaving=0,legs=0;
            if(guests!=null)foreach(var v in guests)
            {
                var r=v.Person;
                if(r==null)continue;
                int id=v.Slot;
                if(id<0 || id>=residents.Count || residents[id]!=r || guestAt[id]!=v ||
                    !AvailableForVisit(r) || walkers[id].Seen!=walkIteration || walkers[id].Crossing ||
                    walkers[id].CanQueue || r.Position!=VisitPlane(v.At))
                    throw new InvalidOperationException($"lost or reassigned leisure visitor {id}");
                if(Mathf.Abs(walkers[id].Travel-v.Travel)>.001f ||
                    Mathf.Abs(streetTime-r.TrafficWait-v.Clock)>.015f)
                    throw new InvalidOperationException($"leisure route clock moved for {id}");
                if(r.Drawn && ((r.Feet-v.At).sqrMagnitude>.0001f || ValidationVehicleGap(r.Position)<0))
                    throw new InvalidOperationException($"leisure visitor in traffic or detached at {r.Position}");
                if(v.Seated && (v.At-v.Path[v.Count-1]).sqrMagnitude>.0001f)
                    throw new InvalidOperationException($"seated before arrival {id}");
                for(int i=1;i<v.Count;i++)
                {
                    var a=OnLot(VisitPlane(v.Waypoint(i-1,v.Leaving)));
                    var b=OnLot(VisitPlane(v.Waypoint(i,v.Leaving)));
                    if(!AlongPavement(a,b) || FootpathBarrier(a,b) ||
                        vergeAccess?.Parcels.FirstHitExcept(a,b,.27,v.Site?.Footprint)!=null)
                        throw new InvalidOperationException($"leisure path crosses street or building {id} leg {i}");
                    legs++;
                }
                foreach(var other in guests)
                    if(other!=v && other.Person!=null && (other.Person==r || other.Address==v.Address))
                        throw new InvalidOperationException("duplicate leisure guest or seat");
                active++;
                if(r.Drawn){seen++;if(v.Seated)seats++;}
                if(v.Leaving)leaving++;
                if(v.Site==null)benches++;
                else if(v.Site.Kind==CityBuildingKind.PocketPark)parks++;
                else if(v.Site.Kind==CityBuildingKind.Recreation)games++;
                else if(v.Site.Kind==CityBuildingKind.Eatery)food++;
                else throw new InvalidOperationException("invalid venue");
            }
            if(seen!=ActiveLeisureVisits || seats!=SeatedVisitors || active>VisitLimit)
                throw new InvalidOperationException("leisure counts do not match the street census");
            return $"LEISURE tracked={active} visible={seen} seated={seats} parks={parks} recreation={games} "+
                $"eatery={food} benches={benches} returning={leaving} segments={legs}";
        }
    }
}
#endif
