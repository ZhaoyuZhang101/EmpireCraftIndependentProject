using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;
using PlazaPart=Orbis.Flat.CityPlazaPart;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        Dictionary<(PlazaPart,int,int,bool),Mesh> plazaModels=>activeArt.Plaza;
        CityPlazaClock plaza;
        Vector3 squareWind;
        int solarMinute;
        float plazaMoment;
        static readonly int RoofSnowId=Shader.PropertyToID("_CityRoofSnow");
        float squareSnow, roofSnow, squareTemperature=18;
        float sampleAfter;
        double squareDay=double.NaN;
        FlatSkyRenderer squareSky;
        internal int MarketStalls {get;private set;}
        internal int CoffeeTables {get;private set;}
        internal int Fountains {get;private set;}
        internal int StreetSigns {get;private set;}
        internal int PlazaJets {get;private set;}
        internal int MarketServing {get;private set;}
        internal int ClothLines {get;private set;}

        Mesh PlazaModel(PlazaPart piece,int era=0,int dye=0,bool close=true)
        {
            var cache=(districtOwner??this).plazaModels;
            bool hasLod=piece is PlazaPart.Fountain or PlazaPart.Jets or PlazaPart.Patio or
                PlazaPart.Parasol or PlazaPart.Market or PlazaPart.Groceries;
            if(hasLod && (close || frame.PixelsPerMetre>=6) && !cache.ContainsKey((piece,era,dye,true)))
            {
                if(ClaimDetail())cache.Add((piece,era,dye,true),CityPlazaArt.Build(piece,era,dye,true));
                else close=false;
            }
            var key=(piece,era,dye,close);
            if (!cache.TryGetValue(key,out var m))
                cache.Add(key,m=CityPlazaArt.Build(piece,era,dye,close));
            return m;
        }

#if UNITY_EDITOR
        partial void StreetLifeWeather(ref float rain,ref bool shower,ref float temperature,
            ref float snow,ref Vector3 wind,ref float seconds);
        partial void StreetLifePoint(PlazaPart part,Vector3 at,Quaternion direction,uint id,float openness);
#endif

        void BeginStreetLife(FlatScrollNavigator nav)
        {
            ClearPatrons(false);
            BeginFlocks();
            MarketStalls=CoffeeTables=Fountains=StreetSigns=PlazaJets=MarketServing=ClothLines=0;
            plazaMoment=SolarMinute();
            solarMinute=(int)plazaMoment;
            squareWind=SmokeWind(streetTime);
            var world=Town?.WorkWorld ?? site?.City?.World?.Map;
            if(world!=null && (streetTime>=sampleAfter || double.IsNaN(squareDay) ||
                System.Math.Abs(world.Day-squareDay)>.03))
            {
                sampleAfter=streetTime+.33f;
                squareDay=world.Day;
                roofSnow=0;
                if((uint)site.Tile<(uint)world.Count)
                {
                    squareTemperature=new FlatMonthlyForcing(world.Day).Sample(world.Temperature,12*site.Tile);
                    // Snow persists after the shower stops. Sample the same
                    // seasonal cover as the land, only once per weather update.
                    FlatEcology.SampleSurfaceSeason(world,site.Tile,world.Day,out _,out _,out roofSnow,out _);
                }
                squareSnow=0;
                // Only fallout in a cold near-surface column can reach a
                // pavement as snow. Ice aloft in summer is not ground ice.
                if(squareTemperature<2)
                {
                    if(!squareSky)squareSky=nav.GetComponent<FlatSkyRenderer>();
                    if(squareSky && squareSky.TrySampleRegionalPrecipitation(
                        PlanetCoordinateSystem.MapU(site.Location),PlanetCoordinateSystem.MapV(site.Location),out var a))
                        squareSnow=Mathf.Clamp01(a.HighIceFalloutShare*a.SurfacePrecipKgM2Per6h/5) *
                            Mathf.Clamp01((2-squareTemperature)*.5f);
                }
            }
            surface.SetFloat(RoofSnowId,world!=null ? roofSnow : 0);
            float rain=StreetRainAmount,temperature=squareTemperature,snow=squareSnow,seconds=streetDelta;
            bool shower=Town?.StreetShower.Active==true;
#if UNITY_EDITOR
            StreetLifeWeather(ref rain,ref shower,ref temperature,ref snow,ref squareWind,ref seconds);
#endif
            plaza.Advance(seconds,rain,shower,temperature,snow,squareWind.magnitude);
        }

        void DrawStreetLife()
        {
            DrawAmenityLife();
            DrawPatrons();
            DrawFlocks();
        }

        void ReleaseStreetLife()
        {
            ReleaseSwings();
            ClearPatrons(true);
            ClearFlocks();
            plaza=default;
            squareDay=double.NaN;
            squareSnow=roofSnow=0;
            squareTemperature=18;
            sampleAfter=0;
            squareSky=null;
        }

        float StallOpening(uint key) => CityPlazaClock.Stall(plazaMoment,key,Town?.HasNightMarket==true && (key&3)==0);

        // All pitches have already passed the water, street, building, tree
        // and cutaway visibility checks of the courtyard survey. Nothing is
        // added to the route plan, nor can new furniture obstruct a doorway.
        bool DrawPlaza(LivingCitySurface district,in CityYard yard,CityYardKind kind,Vector3 pos,float scale,bool close)
        {
            int era=district.plan.Era;
            if(era<1)return false;
            uint seed=yard.Variant;
            bool stall=kind==CityYardKind.Stall;
            bool cafe=stall && era>=2 && (seed>>7)%5<2;
            bool water=era>=2 && (kind==CityYardKind.Well && (era>=4 || seed%3==0) ||
                kind==CityYardKind.Bench && (seed>>12)%4==0);
            if(!water && !stall && kind!=CityYardKind.Bench && kind!=CityYardKind.Well)return false;
            var q=Alignment(yard.Axis);
            if(district==this && scale>.92f && frame.PixelsPerMetre>=11 &&
                (kind==CityYardKind.Bench || kind==CityYardKind.Well || stall))
                AddRoost(pos,q,seed,(float)yard.Radius*scale,water,stall,cafe);
            if(!stall && !water)return false;
            var basis=Matrix4x4.TRS(pos,q,new Vector3(scale,1,scale));
            int period=era>=5?5:era>=4?4:era>=2?2:1;
            if(water)
            {
                district.Enqueue(PlazaModel(PlazaPart.Fountain,period>=5?5:2,0,close),basis);
                Fountains++;
                float power=CityPlazaClock.Jet(plazaMoment)*plaza.Fountain;
                if(power>.015f)
                {
                    float phase=streetTime*3.18f+(seed&15);
                    float height=power*(.947f+.064f*Mathf.Sin(phase));
                    var origin=Matrix4x4.Translate(new Vector3(0,.398f,0));
                    var jet=basis*origin*Matrix4x4.Scale(new Vector3(1,height,1));
                    district.Enqueue(PlazaModel(PlazaPart.Jets,0,0,close),jet);
                    if(close)
                    {
                        var splash=Matrix4x4.Scale(new Vector3(1,1+.052f*Mathf.Sin(phase*2.89f),1));
                        district.Enqueue(PlazaModel(PlazaPart.Spray),jet*splash);
                        var ring=Matrix4x4.Scale(Vector3.one*(1+.057f*Mathf.Sin(phase*2.37f)));
                        district.Enqueue(PlazaModel(PlazaPart.Wake),basis*origin*ring);
                    }
                    PlazaJets++;
                }
                else if(plaza.Frozen)district.Enqueue(PlazaModel(PlazaPart.Ice),basis);
#if UNITY_EDITOR
                StreetLifePoint(PlazaPart.Fountain,pos,q,seed,power);
#endif
                return true;
            }
            int dye=period==1 ? 0:(int)(seed>>19)%4;
            float open=StallOpening(seed);
            float spread=open*plaza.Canopy;
            bool active=open>.85f && spread>.72f;
            float along=Vector3.Dot(squareWind,q*Vector3.right);
            float wind=along*Mathf.Sin(streetTime*2.6f+seed%72);
            if(cafe)
            {
                district.Enqueue(PlazaModel(PlazaPart.Patio,period>=4?4:2,dye,close),basis);
                float r=.124f+.876f*spread;
                var pole=Matrix4x4.TRS(new Vector3(0,1.802f+.282f*spread-.075f*(1-spread),-.37f),
                    Quaternion.Euler(0,0,wind*spread*1.4f),new Vector3(r,1+1.05f*(1-spread),r));
                district.Enqueue(PlazaModel(PlazaPart.Parasol,period>=4?4:2,dye,close),basis*pole);
                if(active && plaza.Exposed && close)
                    district.Enqueue(PlazaModel(PlazaPart.Coffee,period>=4?4:2),
                        basis*Matrix4x4.Translate(new Vector3(0,.762f,0)));
                CoffeeTables++;
            }
            else
            {
                district.Enqueue(PlazaModel(PlazaPart.Market,period,dye,close),basis);
                open=Mathf.Min(open,plaza.Canopy);
                if(open>.12f)district.Enqueue(PlazaModel(PlazaPart.Groceries,0,0,close),basis*
                    Matrix4x4.TRS(new Vector3(0,.821f,.326f),Quaternion.identity,new Vector3(1,open,1)));
                if(open<.91f)
                {
                    var cover=Matrix4x4.TRS(new Vector3(0,.851f+.347f*open,.326f*(1-open)),
                        Quaternion.Euler(open*95,0,0),Vector3.one);
                    district.Enqueue(PlazaModel(PlazaPart.Cover),basis*cover);
                }
                float forward=.138f+1.769f*spread;
                float fall=.224f*forward;
                var roller=Matrix4x4.Translate(new Vector3(0,2.628f,-.881f));
                var roof=Matrix4x4.TRS(Vector3.zero,Quaternion.Euler(12.62f,0,0),
                    new Vector3(1,1,forward*1.0248f));
                district.Enqueue(PlazaModel(PlazaPart.Canvas,period==1?1:2,dye),basis*roller*roof);
                var trim=Matrix4x4.TRS(new Vector3(0,-fall,forward),Quaternion.Euler(wind*7,0,0),Vector3.one);
                district.Enqueue(PlazaModel(PlazaPart.Valance,period==1?1:2,dye),basis*roller*trim);
                MarketStalls++;
            }
#if UNITY_EDITOR
            StreetLifePoint(cafe?PlazaPart.Patio:PlazaPart.Market,pos,q,seed,spread);
#endif
            if(active && plaza.Exposed && close && district==this && scale>.925f && frame.PixelsPerMetre>=11)
                AddPatio(pos,q,seed,cafe);
            if(active)MarketServing++;
            return true;
        }
    }
}
