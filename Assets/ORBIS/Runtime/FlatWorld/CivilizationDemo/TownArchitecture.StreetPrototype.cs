using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        // Borrow the same permanent prototypes as the regular town and street
        // renderers. Only the numeric Form is constructed away from Unity.
        internal sealed class StreetPrototype
        {
            internal readonly TownBuildingKind Kind;
            internal readonly int Variant;
            readonly CultureStyle? court;
            Form form;

            StreetPrototype(TownBuildingKind kind,int variant)
            {
                Kind=kind;
                Variant=variant;
            }

            StreetPrototype(CultureStyle style)=>court=style;

            internal static StreetPrototype Modern(TownBuildingKind kind,int variant)
            {
                int v=EffectiveModernVariant(kind,variant,false);
                return modernBuildings.TryGetValue(((int)kind,v,true),out var mesh) && mesh
                    ? null : new StreetPrototype(kind,v);
            }

            internal static StreetPrototype Court(string family)
            {
                var style=StyleOf(family);
                return palaceCourts[(int)style]?null:new StreetPrototype(style);
            }

            internal bool IsCourt=>court.HasValue;

            internal void Prepare()
            {
                if(court is { } style)form=DrawPalaceCourt(style);
                else
                {
                    form=new Form(true);
                    BuildModernInto(form,Kind,Variant);
                }
            }

            // A different renderer may have filled the slot while we worked.
            // Always return that exact mesh, including its identity sockets.
            internal Mesh Upload()
            {
                if(court is { } style)
                {
                    var existing=palaceCourts[(int)style];
                    return existing?existing:FinishPalaceCourt(style,form);
                }
                return modernBuildings.TryGetValue(((int)Kind,Variant,true),out var mesh) && mesh
                    ? mesh : FinishModern(Kind,true,Variant,form);
            }
        }
    }
}
