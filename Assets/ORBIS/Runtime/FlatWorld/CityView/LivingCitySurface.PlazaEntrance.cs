using UnityEngine;
using PlazaPart=Orbis.Flat.CityPlazaPart;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        static (bool stall,bool cafe,bool water,int period,int dye) PlazaLayout(CityYardKind kind,int era,uint seed)
        {
            bool stall=kind==CityYardKind.Stall;
            bool cafe=stall && era>=2 && (seed>>7)%5<2;
            bool water=era>=2 && (kind==CityYardKind.Well && (era>=4 || seed%3==0) ||
                kind==CityYardKind.Bench && (seed>>12)%4==0);
            int period=era>=5?5:era>=4?4:era>=2?2:1;
            int dye=period==1 ? 0:(int)(seed>>19)%4;
            return (stall,cafe,water,period,dye);
        }

        sealed partial class EntranceArt
        {
            int yard;

            // Only the completed, private street survey supplies pitches.
            // Prepare fixed parts at the actual entry scale. Water jets, goods,
            // weather and business hours are decided on the live street.
            EntranceModel NextPlaza(Approach job,int remaining)
            {
                float ppm=View.PixelsPerMetre;
                if(ppm<2.15f || ppm>=5.3f){Done=true;return null;}
                if(!job.Reserved || Time.unscaledDeltaTime>.010f)return null;
                var bed=job.Bed??job.Detail;
                if(bed?.IsCompletedSuccessfully!=true || bed.Result.Yards==null){Done=true;return null;}

                var pitches=bed.Result.Yards;
                int era=job.Plan.Era;
                for(int n=0;n<remaining && yard<pitches.Count;n++,yard++)
                {
                    var item=pitches[yard];
                    if(item.Kind==CityYardKind.Tree || ppm*item.Radius<2.1f ||
                        !View.Visible(P(item.Centre,era>=5?.085f:.012f),3))continue;
                    var kind=TownArchitecture.YardKey(item.Kind,item.Variant,era,default,false).kind;
                    var (stall,cafe,water,period,dye)=PlazaLayout(kind,era,item.Variant);
                    // Revisit a pitch after its first piece uploads. A hit
                    // in the same dictionary advances to the next piece.
                    EntranceModel model;
                    if(water)model=Missing(PlazaPart.Fountain,period>=5?5:2,0);
                    else if(cafe)model=Missing(PlazaPart.Patio,period>=4?4:2,dye) ??
                        Missing(PlazaPart.Parasol,period>=4?4:2,dye);
                    else if(stall)model=Missing(PlazaPart.Market,period,dye) ??
                        Missing(PlazaPart.Canvas,period==1?1:2,dye,true) ??
                        Missing(PlazaPart.Valance,period==1?1:2,dye,true);
                    else continue;
                    if(model!=null)return model;
                }
                Done=yard>=pitches.Count;
                return null;
            }

            EntranceModel Missing(PlazaPart part,int period,int dye,bool close=false)=>
                Bank.Plaza.TryGetValue((part,period,dye,close),out var mesh) && mesh
                    ? null : new EntranceModel(part,period,dye,close);
        }
    }
}
