using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        sealed partial class EntranceModel
        {
            internal readonly CityLandmarkGeometry.Job Block;
            internal readonly TownArchitecture.StreetPrototype Borrowed;

            internal EntranceModel(CityLandmarkGeometry.Job block)
            {
                slot=-1;
                Block=block;
            }

            internal EntranceModel(TownArchitecture.StreetPrototype borrowed)
            {
                slot=-1;
                Borrowed=borrowed;
            }

            internal string Phase=>House?"house":Plaza?"plaza":Block!=null?"block":
                Borrowed==null?"service":Borrowed.IsCourt?"court":"commerce";
        }

        sealed partial class EntranceArt
        {
            // Small, survey-specific skyline products never enter the two
            // culture banks. Only the original street may claim the meshes.
            const int BlockLimit=8;
            internal readonly SkylineSheet Sheet;
            internal Dictionary<ulong,Mesh> Blocks;
            CityLandmarkGeometry.Job blockJob;

            internal void ReleaseSkyline(LivingCitySurface owner)
            {
                if(Blocks==null)return;
                foreach(var mesh in Blocks.Values)owner.ReleaseModel(mesh);
                Blocks=null;
            }

            // The direct overview has an exact L0 and view rectangle. The
            // nearby shops and palace use the town renderer's regular slots.
            internal EntranceModel Overview(CityViewResult next,CityBuilding b)
            {
                if(b.Facility!=null || next.Era<4 || View.PixelsPerMetre<2.15f)return null;
                bool sky=CityLandmarkSpec.Fits(b,next.Era);
                if(!sky && b.Kind is not (CityBuildingKind.Workshop or CityBuildingKind.Market or
                    CityBuildingKind.Granary or CityBuildingKind.Palace))return null;
                float h=sky?CityLandmarkSpec.HeightBound(b.Landmark,b.Storeys):Mathf.Max(10,b.Storeys*3.5f);
                if(!View.Visible(P(b.Centre,.10f+h*.5f),((float)b.Width+(float)b.Depth+h)*.6f))return null;

                if(sky)
                {
                    if(Sheet==null || Blocks?.Count>=BlockLimit || b.Landmark!=CityLandmarkKind.None ||
                        b.Storeys>24)return null;
                    // An annex is chosen only by the live transit survey.
                    // Its full key includes the metro flag and route number,
                    // so it cannot accidentally consume a regular entrance.
                    int corner=CityLandmarkSpec.NeedsCorner(b)?CityLandmarkSpec.CornerIndex(b,next.City.Graph):0;
                    var spec=BlockSpec(next,b,CityStreetHouses.Variant(b.Centre),corner,0,
                        CityModernModels.StyleOf(Bank.Family),false,0,TownArchitecture.StyleOf(Bank.Family));
                    if(Blocks?.ContainsKey(spec.Key)==true)return null;
                    blockJob??=new CityLandmarkGeometry.Job();
                    blockJob.Set(spec);
                    return new EntranceModel(blockJob);
                }

                var loan=b.Kind switch
                {
                    CityBuildingKind.Palace=>TownArchitecture.StreetPrototype.Court(Bank.Family),
                    CityBuildingKind.Workshop=>TownArchitecture.StreetPrototype.Modern(TownBuildingKind.Workshop,1),
                    CityBuildingKind.Granary when next.Era>=5=>TownArchitecture.StreetPrototype.Modern(TownBuildingKind.Granary,2),
                    CityBuildingKind.Market when next.Era>=5=>TownArchitecture.StreetPrototype.Modern(TownBuildingKind.Market,
                        CityStreetHouses.Variant(b.Centre)),
                    _=>null
                };
                return loan==null?null:new EntranceModel(loan);
            }

            internal Mesh PublishBlock(CityLandmarkGeometry.Job block)
            {
                Blocks??=new Dictionary<ulong,Mesh>(BlockLimit);
                return Blocks[block.Request.Key]=block.Upload();
            }
        }

        void AdoptEntranceBlocks()
        {
            var draft=districtAhead?.Art;
            if(draft?.Blocks==null || !draft.Sheet.Matches(site,plan,family))return;
            foreach(var pair in draft.Blocks)
            {
                if(skylineModels.ContainsKey(pair.Key))ReleaseModel(pair.Value);
                else RecordSkyline(pair.Key,pair.Value,false);
            }
            draft.Blocks=null;
        }
    }
}
