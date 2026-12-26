using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class WorldSound
    {
        WorldData observed;
        TownSite lastSite;
        TownBattlefieldView observedBattle;
        bool pendingThunder;
        float rankAmbience, bombardment;

        internal void BattleIntensity(float closeQuarters,float guns)
        {
            if(!Audible) return;
            rankAmbience=Mathf.Max(rankAmbience,Mathf.Clamp01(closeQuarters));
            bombardment=Mathf.Max(bombardment,Mathf.Clamp01(guns));
        }
        Vector3 strike;
        float intensity, thunderAt, nextSurvey, river, ocean, shower, rapids, quietUntil;
        readonly Vector3[] seen=new Vector3[4];

        // Called before any scene actions. A cut to a different town must not replay the
        // previous town's sound tails, even when both occupy the same map tile.
        internal void BeginWorld(WorldData world,bool run,TownBattlefieldView battle)
        {
            bool replace=!ReferenceEquals(observed,world);
            if(replace || activeWorld && !run || !ReferenceEquals(observedBattle,battle))
            {
                StopActions(true);
                lastSite=null;
                nextSurvey=0;
            }
            if(replace)
            {
                observed=world;
                System.Array.Clear(seen,0,seen.Length);
                for(int i=0;i<Beds;i++)
                {
                    if(sources[i])sources[i].Stop();
                    envelope[i]=0;
                }
            }
            observedBattle=battle;
            activeWorld=run && initialized && isActiveAndEnabled;
        }

        void StopActions(bool weather)
        {
            rankAmbience=bombardment=0;
            for(int i=(int)WorldCue.BattleRanks;i<Beds;i++)
            {
                if(sources[i])sources[i].Stop();
                envelope[i]=targets[i]=0;
            }
            quietUntil=0;
            for(int i=0;i<Voices-1;i++)
                if(sources[Beds+i] && (weather || Bus(playing[i])==SoundBus.City))
                    sources[Beds+i].Stop();
            for(int i=(int)(weather ? WorldCue.Thunder : WorldCue.GateOpen);i<(int)WorldCue.Page;i++)
                cooldown[i]=0;
            if(weather)pendingThunder=false;
        }

        internal void EnterStreet(TownSite site)
        {
            if(site?.Key==lastSite?.Key)return;
            StopActions(false);
            lastSite=site;
            nextSurvey=0;
        }

        internal void Landscape(FlatScrollNavigator nav,FlatMapRenderer map,Vector3 sun,
            LivingCitySurface street,bool weather,float dt)
        {
            if(!initialized)return;
            if(street==null && lastSite!=null)EnterStreet(null);
            System.Array.Clear(targets,0,Beds);
            // Duck only the nearby scenery while an audible formation is
            // engaged. Respect the City slider, including when it is muted.
            // Mix() handles the attack and release, so switching focus
            // never restarts a nature loop or changes the saved bus levels.
            float combatFocus=observedBattle!=null && CityGain>0 ?
                Mathf.SmoothStep(0,1,Mathf.Max(rankAmbience*1.92f,bombardment*.91f)) : 0;
            targets[(int)WorldCue.BattleRanks]=rankAmbience*.47f;
            targets[(int)WorldCue.DistantGuns]=bombardment*.34f;
            rankAmbience=bombardment=0;
            if(!activeWorld || Muted || levels[0]==0)
            {
                pendingThunder=false;
                Mix(dt);
                return;
            }

            var sky=map.Sky;
            float near=nav.Morph*nav.ParchmentSceneryWeight;
            float ground=near*Mathf.SmoothStep(0,1,Mathf.InverseLerp(3,24,nav.PixelsPerTile));
            var focus=nav.CenterTile;
            float u=focus.x/observed.Width, v=focus.y/observed.Height;
            float lat=(v-.5f)*Mathf.PI, lon=(u-.5f)*2*Mathf.PI, c=Mathf.Cos(lat);
            var normal=new Vector3(c*Mathf.Sin(lon),Mathf.Sin(lat),c*Mathf.Cos(lon));
            float day=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.15f,.18f,Vector3.Dot(normal,sun)));
            int id=observed.Index(Mathf.FloorToInt(focus.x),Mathf.Clamp((int)focus.y,0,observed.Height-1));
            var biome=observed.Biomes[id];
            float urban=street!=null ? street.StreetOpacity : 0;

            if(Time.unscaledTime>=nextSurvey)
            {
                nextSurvey=Time.unscaledTime+.24f;
                SurveyWater(street,focus,id);
                rapids=map.LocalWater.BreakingWater(focus);
                shower=street==null && weather && sky.TrySampleRegionalPrecipitation(u,v,out var d)
                    ? Mathf.Clamp01((1-d.HighIceFalloutShare)*d.SurfacePrecipKgM2Per6h/8f) : 0;
            }
            // Street rain is the exact HP column driving umbrellas, splashes and wet surfaces.
            float rain=weather ? Mathf.Clamp01(street!=null ? street.StreetRainAmount : shower) : 0;
            float dry=1-.78f*Mathf.Sqrt(rain);
            bool green=biome is Biome.Woodland or Biome.Rainforest or Biome.Wetland or Biome.Taiga;
            bool frozen=observed.Temperature[id*12+observed.Month]<1 || biome==Biome.Snow;
            float land=1-Mathf.Max(ocean,river);
            float wildlife=ground*dry*land*(1-.74f*urban)*(green ? 1 : biome is Biome.Grassland or Biome.Steppe ? .47f : .06f);

            targets[(int)WorldCue.Wind]=(.08f*near+.14f*ground)*(1-.52f*urban);
            targets[(int)WorldCue.Shore]=ground*ocean*.36f;
            targets[(int)WorldCue.River]=ground*river*.29f;
            if(rapids>0 && map.LocalWater.HasActiveHazard)
            {
                bool flood=map.LocalWater.ActiveKind==FlatHazardKind.RainFlood;
                var bed=flood?WorldCue.River:WorldCue.Shore;
                targets[(int)bed]=Mathf.Max(targets[(int)bed],ground*rapids*.56f);
                if(map.LocalWater.ActiveKind==FlatHazardKind.TyphoonSurge)
                    targets[(int)WorldCue.Wind]+=ground*rapids*.2f;
            }
            targets[(int)WorldCue.Canopy]=wildlife*day*(frozen?.15f:.36f);
            targets[(int)WorldCue.Night]=frozen?0:wildlife*(1-day)*.56f;
            targets[(int)WorldCue.Rain]=ground*Mathf.Sqrt(rain)*.67f;
            if(street!=null)
            {
                street.SubmitStreetSounds(dt);
                float crowd=Mathf.Clamp01((street.WalkersDrawn+street.MarketCartsDrawn*3)*.055f);
                targets[(int)WorldCue.Market]=urban*crowd*dry*(.055f+day*.235f);
                targets[(int)WorldCue.Street]=urban*street.MotorTraffic*.33f;
            }
            if(combatFocus>0)
            {
                targets[(int)WorldCue.Wind]*=1-.63f*combatFocus;
                targets[(int)WorldCue.Canopy]*=1-.89f*combatFocus;
                targets[(int)WorldCue.Night]*=1-.82f*combatFocus;
                targets[(int)WorldCue.Market]*=1-.68f*combatFocus;
                targets[(int)WorldCue.Street]*=1-.45f*combatFocus;
                // Keep weather and water hazards audible throughout a fight.
                if(!map.LocalWater.HasActiveHazard)
                {
                    targets[(int)WorldCue.Shore]*=1-.26f*combatFocus;
                    targets[(int)WorldCue.River]*=1-.38f*combatFocus;
                }
            }
            // Scatter nearby birds and hush the square briefly after audible gunfire
            // or a breach. The normal envelopes bring them back between encounters.
            if(Time.unscaledTime<quietUntil)
            {
                targets[(int)WorldCue.Canopy]=0;
                targets[(int)WorldCue.Night]*=.2f;
                targets[(int)WorldCue.Market]*=.12f;
            }
            Lightning(sky.LightningFlashes,normal,weather ? ground : 0);
            Mix(dt);
        }

        void SurveyWater(LivingCitySurface street,Vector2 focus,int id)
        {
            ocean=river=0;
            if(street!=null && street.Plan?.City.Site.Terrain is ICityTerrain survey)
            {
                // Physical metres, independent of Earth map resolution. Four probes per ring
                // keep a river audible from a quay without flooding inland neighbourhoods.
                var at=street.Frame.Centre;
                for(int k=0;k<13;k++)
                {
                    float r=k==0 ? 0 : k<=4 ? 12 : k<=8 ? 32 : 65;
                    float x=at.x+(k%4==0?r:k%4==2?-r:0);
                    float z=at.z+(k%4==1?r:k%4==3?-r:0);
                    if(!survey.IsWater(x,z))continue;
                    float weight=1-r/85f;
                    if(survey is ICityCoastalGround coast && coast.IsSea(x,z))ocean=Mathf.Max(ocean,weight);
                    else river=Mathf.Max(river,weight);
                }
                return;
            }
            var kind=observed.Water[id];
            if(FlatTerrainAnalysis.Ocean(kind))ocean=kind==WaterKind.ShallowOcean?1:.55f;
            else if(kind==WaterKind.River || kind==WaterKind.Lake)river=1;
            else if(observed.Biomes[id]==Biome.Beach)ocean=.85f;
            else
            {
                int x=id%observed.Width,y=id/observed.Width;
                for(int k=0;k<4;k++)
                {
                    int dx=(k==0?1:k==1?-1:0),dy=(k==2?1:k==3?-1:0);
                    int cell=observed.Index(x+dx,y+dy);
                    if(cell<0)continue;
                    float edge=.5f-(focus.x-x-.5f)*dx-(focus.y-y-.5f)*dy;
                    float w=.65f*Mathf.Clamp01(1-edge*3);
                    if(FlatTerrainAnalysis.Ocean(observed.Water[cell]))ocean=Mathf.Max(ocean,w);
                    else if(observed.Water[cell]!=WaterKind.Land)river=Mathf.Max(river,w);
                }
            }
        }

        void Lightning(Vector4[] flashes,Vector3 normal,float ground)
        {
            float now=Time.unscaledTime;
            if(ground<.12f || Gain(SoundBus.Nature)==0)pendingThunder=false;
            for(int i=0;i<flashes.Length;i++)
            {
                Vector3 direction=flashes[i];
                if(flashes[i].w<.05f || direction==seen[i])continue;
                seen[i]=direction;
                float proximity=StormProximity(direction,normal);
                if(ground<.12f || proximity==0 || pendingThunder || Gain(SoundBus.Nature)==0)continue;
                pendingThunder=true;
                strike=direction;
                intensity=Mathf.Clamp01(flashes[i].w+.35f);
                thunderAt=now+.26f+2.8f*(1-proximity);
            }
            if(!pendingThunder || now<thunderAt)return;
            pendingThunder=false;
            Play(WorldCue.Thunder,.89f*ground*intensity*StormProximity(strike,normal));
        }

        // The simulation emits flashes in unit-sphere coordinates, sometimes with a
        // second pulse in the same slot. Remember the position rather than pulse strength.
        static float StormProximity(Vector3 a,Vector3 b) =>
            Mathf.Clamp01(1-(a-b).sqrMagnitude/(.039f*.039f));
    }
}
