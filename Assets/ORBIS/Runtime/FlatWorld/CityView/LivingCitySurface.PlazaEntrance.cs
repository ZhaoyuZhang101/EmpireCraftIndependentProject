using System.Collections.Generic;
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

        // The paving worker owns a mutable yard list until its viaduct
        // survey finishes. Transfer only bounded, detached value data.
        sealed class PlazaSurvey
        {
            readonly CityStreetFrame view;
            readonly int era;
            internal volatile List<CityYard> Visible;

            internal PlazaSurvey(CityStreetFrame view,int era)
            {
                this.view=view;
                this.era=era;
            }

            internal void Capture(IReadOnlyList<CityYard> all)
            {
                var pitches=new List<CityYard>(32);
                for(int i=0;i<all.Count && i<2048 && pitches.Count<128;i++)
                {
                    var item=all[i];
                    if(item.Planted || item.Kind==CityYardKind.Tree || item.Kind==CityYardKind.Pots ||
                        item.Kind==CityYardKind.Garden && era!=3 || view.PixelsPerMetre*item.Radius<2.1f)continue;
                    if(view.Visible(P(item.Centre,era>=5?.085f:.012f),3))pitches.Add(item);
                }
                Visible=pitches;
            }
        }

        sealed partial class EntranceArt
        {
            int yard;

            // Prepare fixed parts at the actual entry scale. Final placement,
            // water jets, weather and business hours stay on the live street.
            EntranceModel NextPlaza(Approach job,int remaining)
            {
                if(job.Plaza==null){Done=true;return null;}
                var pitches=job.Plaza.Visible;
                if(pitches==null || Time.unscaledDeltaTime>.010f)return null;
                int era=job.Plan.Era;
                for(int n=0;n<remaining && yard<pitches.Count;n++,yard++)
                {
                    var item=pitches[yard];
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
