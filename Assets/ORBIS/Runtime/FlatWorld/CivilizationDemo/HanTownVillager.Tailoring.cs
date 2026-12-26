using UnityEngine;

namespace Orbis.Flat
{
    // Hundreds of _HanLook.y. The tens still select the modern palette
    // and the units encode facial hair. See HanTailoring.cginc.
    internal enum ResidentUniform : byte { None, Apron, Medic, Work, Home, Away, Formal }

    public sealed partial class HanTownVillager
    {
        // Twenty cuts per sex, trade and period. The appearance ticket survives
        // census ordering, migration, zoom, rain and the choice of activity.
        internal const int TailoringCount=20;

        internal static int TailoringFor(uint appearance)=>
            (int)(TownCrowdResident.Hash(appearance^0x837ac52bu)%TailoringCount);

        // The existing civilian palette has 187 rows. Keep its address in the
        // low byte. All 24 bits are exact in the existing instanced float and
        // require no new texture or per-resident buffers in the shadow passes.
        // Codes in HanTailoring.cginc use 5 bits for the pattern (zero is the
        // legacy outfit), 3 for period, 4 for trade and the four fitting flags.
        internal static float TailoringTicket(float dye,TownCrowdResident r,int era,
            bool covered=false,bool overcoat=false,bool seated=false)=>
            TailoringTicket(dye,r.Appearance,r.Profession,r.Female,era,covered,overcoat,seated);

        static float TailoringTicket(float dye,uint seed,TownProfession trade,bool female,int era,
            bool covered,bool overcoat=false,bool seated=false)
        {
            int ticket=(1+TailoringFor(seed)) | (Mathf.Clamp(era,0,5)<<5) |
                ((int)trade<<8) | (female?4096:0) | (covered?8192:0) |
                (overcoat?16384:0) | (seated?32768:0);
            return ((int)dye&255) | (ticket<<8);
        }
    }
}
