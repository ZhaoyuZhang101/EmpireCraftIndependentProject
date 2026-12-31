using System.Threading.Tasks;

namespace Orbis.Flat
{
    public sealed partial class HanTownVillager
    {
        internal sealed partial class StreetArt
        {
            // Two light patterns share the same cut and articulation as the
            // close meshes. No decompression or Unity resources on the worker.
            internal sealed class Outfits
            {
                internal readonly string Family;
                readonly Task<ResidentPattern[]> task;
                readonly ResidentPattern[] immediate;

                internal Outfits(string family,bool background=true)
                {
                    Family=TownArchitecture.StyleOf(family).ToString();
                    // Materialise immutable head samples before entering Task.Run.
                    _=ResidentHeads.Get(0,false);
                    ResidentPattern[] Cut()=>new[]{
                        new ResidentPattern(Family,0,false),
                        new ResidentPattern(Family,1,false)
                    };
                    if(background)task=Task.Run(Cut);
                    else immediate=Cut();
                }

                internal bool Ready=>immediate!=null || task.IsCompletedSuccessfully;
                internal ResidentPattern[] Result()=>immediate??task.GetAwaiter().GetResult();
            }
        }
    }
}
