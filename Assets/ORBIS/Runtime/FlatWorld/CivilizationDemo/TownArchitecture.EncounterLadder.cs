using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        internal const float LadderLength = 3;

        // All four paired actors share one small ladder mesh and the existing
        // map-lit wood material. The view fits its endpoints to the ground and lip.
        internal static Mesh WallEncounterLadder()
        {
            var art = new Form(false);
            for (int side = -1; side <= 1; side += 2)
                art.Box(side * .245f, 0, 0, .062f, LadderLength, .075f, Timber);
            for (int i = 0; i < 9; i++)
            {
                float y = LadderLength * (i + .5f) / 9f;
                art.Box(0, y - .022f, -.025f, .56f, .044f, .077f, LightWood);
                if (i % 3 == 1)
                    for (int side = -1; side <= 1; side += 2)
                        art.Box(side * .245f, y - .036f, -.016f, .076f, .072f, .10f, Reed);
            }
            return art.Finish("Wall encounter · bound timber ladder");
        }
    }
}
