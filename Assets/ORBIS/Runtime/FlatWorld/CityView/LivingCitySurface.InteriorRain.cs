using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // This box is expressed in the same surveyed metres as the street
        // shader. A pixel on a nearer tram or a tree above the house stays
        // outside the dry volume regardless of camera pitch or rotation.
        static readonly int rainRoofCentre=Shader.PropertyToID("_CityRoofCentre");
        static readonly int rainRoofAxes=Shader.PropertyToID("_CityRoofAxes");
        static readonly int rainRoofRound=Shader.PropertyToID("_CityRoofRound");
        Vector4 rainCentre,rainAxes;
        internal bool InteriorSheltered => rainCentre.w>0;

        void BindInteriorRain()
        {
            var room=OpenRoom??closingRoom;
            bool enabled=room!=null && roomMesh && !openYard.HasValue && roomReveal>.16f &&
                interiorUse is not (CityInteriorUse.Construction or CityInteriorUse.Farm or CityInteriorUse.Harbour);
            if (!enabled && !InteriorSheltered) return;
            if (enabled)
            {
                bool royal=interiorUse==CityInteriorUse.Palace;
                var centre=royal ? chamberOrigin+roomRotation*Vector3.Scale(roomMesh.bounds.center,RoomScale)
                    : chamberOrigin+Vector3.up*1.465f;
                var half=royal ? Vector3.Scale(roomMesh.bounds.extents,RoomScale)
                    : new Vector3(5*RoomScale.x,1.634f,4*RoomScale.z);
                if(roomDeck.Sides>0)half=new Vector3(roomDeck.Rx,1.634f,roomDeck.Rz);
                if(roundBin)
                {
                    centre=chamberOrigin+Vector3.up*(binHeight*.5f);
                    half=new Vector3(GrainBin.Eave*RoomScale.x,binHeight*.5f+.052f,GrainBin.Eave*RoomScale.z);
                }
                var x=roomRotation*Vector3.right;
                rainCentre=new Vector4(centre.x,centre.y,centre.z,half.y+.018f);
                rainAxes=new Vector4(x.x,x.z,half.x+.016f,half.z+.016f);
            }
            else rainCentre=rainAxes=Vector4.zero;
            Apply(surface);
            if(actors!=null)Apply(actors.StreetMaterial);
            void Apply(Material m)
            {
                if (!m) return;
                m.SetVector(rainRoofCentre,rainCentre);
                m.SetVector(rainRoofAxes,rainAxes);
                m.SetFloat(rainRoofRound,roundBin || roomSides>0?1:0);
            }
        }

#if UNITY_EDITOR
        internal bool UnderInteriorRoof(Vector3 p)
        {
            if (!InteriorSheltered) return false;
            p-=new Vector3(rainCentre.x,rainCentre.y,rainCentre.z);
            float u=(p.x*rainAxes.x+p.z*rainAxes.y)/rainAxes.z,v=(p.z*rainAxes.x-p.x*rainAxes.y)/rainAxes.w;
            return Mathf.Abs(p.y)<=rainCentre.w && (roundBin || roomSides>0?u*u+v*v<=1:Mathf.Max(Mathf.Abs(u),Mathf.Abs(v))<=1);
        }
#endif
    }
}
