namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // The active chart is drawn first and owns the A* and gate clock.
        // When it is not one of the pair, whichever secondary sheet is ready
        // first renders their common curtain for this frame. It can never be
        // missing while waiting for the other district's upload.
        ulong hiddenTwins;

        bool HasTwin(int partner)
        {
            if(rings==null)return false;
            foreach(var ring in rings)
                foreach(var twin in ring.Wall.Twins)
                    if(twin.OtherKey==partner)return true;
            return false;
        }

        void UpdateTwinVisibility(CityStreetWallPlan ring)
        {
            hiddenTwins=0;
            var links=ring.Wall.Twins;
            if(districtOwner==null || links.Length==0)return;
            for(int i=0;i<links.Length;i++)
            {
                int key=links[i].OtherKey;
                if(districtOwner.site.Key==key && districtOwner.HasTwin(site.Key))
                    hiddenTwins|=1UL<<i;
                else
                    foreach(var peer in districtOwner.adjoining)
                        if(peer.drawing && peer.site.Key==key && peer.HasTwin(site.Key))
                            hiddenTwins|=1UL<<i;
            }
        }

        bool SharedElsewhere(CityStreetWallPlan ring,CityPoint p)
        {
            if(hiddenTwins==0)return false;
            var links=ring.Wall.Twins;
            for(int i=0;i<links.Length;i++)
                if((hiddenTwins&(1UL<<i))!=0 &&
                   links[i].OnDivider(p))return true;
            return false;
        }
    }
}
