// Standalone QA only. Run the City player with -cityMode Sound -earthWidth 256 and 512.
// The mix is captured directly from this game's listener, never the desktop or microphone.
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // Hold one known input through the normal material and audio frames.
        internal void RainForMix(float rain)
        {
            rainVersion++;
            gotColumn=true;
            nextColumn=Time.unscaledTime+12;
            StreetRainAmount=rain;
        }
        internal bool DoorFree(int side)=>!ClearingDoor(1<<side);
        internal float PlatformTravel=>rail?.Metres??0;
        internal double TramTravel=>streetTrams.Sum(t=>t.Trip.Travel);
        internal bool RequestedWheels=>listening && audibleEvents[(int)WorldCue.Train].Gain>0;
        internal string DoorLog(int side)=>$"target={requestedClosed} busy={!DoorFree(side)} position={openings[side]:F3} audible={listening} delta={streetDelta:F3} masks={bellMask},{openingMask},{closingMask},{latchMask}";
        internal string AudioPlatform=>rail==null?"no line":$"covered={rail.Covered} speed={rail.Speed:F2} dwell={rail.Pause:F2} coaches={CoachesDrawn}";
        internal void ProbeStroke(LabourCycle cycle,float phase,float delta)
        {
            BeginStreetSounds();
            WorkSound(cycle,frame.Centre+frame.Right*delta,LabourPose.Period(cycle)*phase);
            SubmitStreetSounds(streetDelta);
        }
    }
    public sealed partial class FlatWorldApp
    {
        internal VisualElement ProbeSoundPage()
        {
            if(hudWindow!=null)CloseHudWindow();
            OpenHudWorld(6);
            return hudWindows;
        }
        internal void LeaveSoundPage()=>CloseHudWindow();
        internal void ShowSoundWeather(bool value)=>cloudToggle.value=value;
    }

    internal sealed partial class WorldSound
    {
        internal AudioClip[] SoundClips=>clips;
        internal AudioSource[] SoundVoices=>sources;
        internal float TargetGain(WorldCue cue)=>targets[(int)cue];
        internal void StormForMix(Vector3 where,float amount)
        {
            var flashes=new Vector4[4];
            flashes[0]=new Vector4(where.x,where.y,where.z,amount);
            Lightning(flashes,where,1);
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static int Hz=>AudioSettings.outputSampleRate;
        static readonly HashSet<string> Heard=new(), RecordedClips=new();
        static int simultaneous;
        static float peakMix;

        static void PressSound(VisualElement control)
        {
            Check(control!=null && control.panel!=null,"missing audition control");
            var where=control.worldBound.center;
            var target=control.panel.Pick(where);
            Check(target==control || (target!=null && control.Contains(target)),"intercepted "+control.name+" at "+where);
            using var down=PointerDownEvent.GetPooled(new Event{type=EventType.MouseDown,button=0,mousePosition=where});
            down.target=target;
            target.SendEvent(down);
            using var up=PointerUpEvent.GetPooled(new Event{type=EventType.MouseUp,button=0,mousePosition=where});
            up.target=target;
            target.SendEvent(up);
        }

        static async Task CaptureSoundPage(string file="sound-settings")
        {
            var panel=app.GetComponentInChildren<UIDocument>().panelSettings;
            var previous=panel.targetTexture;
            var clear=panel.clearColor;
            var colour=panel.colorClearValue;
            var target=RenderTexture.GetTemporary(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32);
            var active=RenderTexture.active;
            var tex=new Texture2D(target.width,target.height,TextureFormat.RGBA32,false);
            try
            {
                panel.targetTexture=target;
                panel.clearColor=true;
                panel.colorClearValue=Color.clear;
                await Frames(15);
                RenderTexture.active=target;
                tex.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                tex.Apply(false);
                if (Mode=="Battle" && view!=null && view.width==tex.width && view.height==tex.height)
                {
                    // The standalone probe routes the camera and the UI panel
                    // to independent textures. Recombine premultiplied pixels.
                    var ui=tex.GetPixels32();
                    RenderTexture.active=view;
                    tex.ReadPixels(new Rect(0,0,view.width,view.height),0,0);
                    var pixels=tex.GetPixels32();
                    for (int i=0;i<pixels.Length;i++)
                    {
                        int k=255-ui[i].a;
                        pixels[i]=new Color32((byte)Math.Min(255,ui[i].r+pixels[i].r*k/255),
                            (byte)Math.Min(255,ui[i].g+pixels[i].g*k/255),
                            (byte)Math.Min(255,ui[i].b+pixels[i].b*k/255),255);
                    }
                    tex.SetPixels32(pixels);
                    tex.Apply(false);
                }
                File.WriteAllBytes(Path.Combine(Folder,file+".png"),tex.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active=active;
                panel.targetTexture=previous;
                panel.clearColor=clear;
                panel.colorClearValue=colour;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.Destroy(tex);
            }
        }

        static async Task ListenToEarth(string name,WorldCue cue,bool night=false)
        {
            var w=app.World;
            int tile=Enumerable.Range(0,w.Count).First(i=>i/w.Width>w.Height*.25 && i/w.Width<w.Height*.75 &&
                w.Temperature[12*i+w.Month]>6 && (cue==WorldCue.River ? w.Water[i]==WaterKind.River :
                cue==WorldCue.Shore ? w.Water[i]==WaterKind.ShallowOcean :
                w.Water[i]==WaterKind.Land && (w.Biomes[i] is Biome.Woodland or Biome.Rainforest)));
            var at=Orbis.Planet.PlanetCoordinateSystem.FromMapUV((tile%w.Width+.5)/w.Width,(tile/w.Width+.5)/w.Height);
            double shift=(night?0:.5)-at.Longitude/(2*Math.PI)-app.CalendarDay;
            w.Day+=shift-Math.Floor(shift);
            nav.BeginTownView(at,108,app.CalendarDay);
            await Frames(14);
            await Wait(()=>app.Sounds.TargetGain(cue)>.03f,"environment "+name,8);
            Check(await RecordSound(name,95)>.0001,"silent "+name);
            Check(app.Sounds.SoundVoices[(int)cue].isPlaying,"no bed "+name);
            if(cue==WorldCue.Night)Check(app.Sounds.TargetGain(WorldCue.Canopy)==0,"day birds after dark");
            if(cue==WorldCue.Canopy)Check(app.Sounds.TargetGain(WorldCue.Night)==0,"night insects at noon");
        }

        static async Task<double> RecordSound(string name,int frames,Func<bool> done=null)
        {
            var voices=app.Sounds.SoundVoices;
            var heard=new HashSet<string>();
            double power=0;
            long length=0;
            float maximum=0;
            using var file=File.Create(Path.Combine(Folder,name+".f32"));
            using var data=new BinaryWriter(file);
            for(int f=0;f<frames;f++)
            {
                await Awaitable.NextFrameAsync();
                Check(true,"audio capture");
                int playing=0;
                foreach(var voice in voices)
                {
                    if(!voice.isPlaying || !voice.clip || voice.volume<.001f)continue;
                    playing++;
                    heard.Add(voice.clip.name);
                    Heard.Add(voice.clip.name);
                    RecordedClips.Add(voice.clip.name);
                }
                simultaneous=Math.Max(simultaneous,playing);
                int count=AudioRenderer.GetSampleCountForCaptureFrame();
                Check(count>0 && count<Hz,"audio frame size "+count);
                using var buffer=new NativeArray<float>(2*count,Allocator.Temp,NativeArrayOptions.ClearMemory);
                Check(AudioRenderer.Render(buffer),"Unity mix recording");
                for(int i=0;i<buffer.Length;i++)
                {
                    float v=buffer[i];
                    maximum=Mathf.Max(maximum,Mathf.Abs(v));
                    power+=(double)v*v;
                    data.Write(v);
                }
                length+=buffer.Length;
                if(Mode=="Battle")CaptureBattleFrame(name,f);
                if(done?.Invoke()==true)break;
            }
            double rms=Math.Sqrt(power/Math.Max(length,1));
            peakMix=Mathf.Max(peakMix,maximum);
            Report($"MIX {name} samples={length/2} rms={rms:F6} peak={maximum:F5} voices={string.Join(",",heard)}");
            Check(!double.IsNaN(rms) && maximum<.998f,"overload or invalid sample "+name);
            return rms;
        }

        static async Task CheckSound()
        {
            var sound=app.Sounds;
            await Wait(()=>sound!=null && sound.Ready,"sound bank",30);
            var bank=sound.SoundClips;
            var voices=sound.SoundVoices;
            int count=cam.GetComponents<AudioSource>().Length;
            Check(count==voices.Length && count<=20 && cam.GetComponent<AudioListener>() &&
                UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length==1,"voice/listener budget");
            for(int i=0;i<bank.Length;i++)
            {
                var clip=bank[i];
                Check(clip && clip.name==((WorldCue)i).ToString() && clip.loadState==AudioDataLoadState.Loaded &&
                    clip.samples>3000 && clip.channels==(i<(int)WorldCue.Thunder?2:1),"missing or invalid "+(WorldCue)i);
                var samples=new float[clip.samples*clip.channels];
                Check(clip.GetData(samples,0),"unavailable decoded samples "+clip.name);
                float peak=0,step=0;
                for(int j=0;j<samples.Length;j++)
                {
                    peak=Mathf.Max(peak,Mathf.Abs(samples[j]));
                    if(j>=clip.channels)step=Mathf.Max(step,Mathf.Abs(samples[j]-samples[j-clip.channels]));
                }
                Check(peak>.03f && peak<1,"silent or clipped decoded input "+clip.name);
                if(clip.channels==2)
                for(int j=0;j<2;j++)Check(Mathf.Abs(samples[j]-samples[samples.Length-2+j])<=step+.001f,
                    "loop jump "+clip.name);
            }
            Report($"AUDIO clips={bank.Length} sources={count} hz={Hz} speaker={AudioSettings.speakerMode} listener={AudioListener.volume:F3}");
            Check(Hz>0 && AudioSettings.speakerMode==AudioSpeakerMode.Stereo,"expected stereo player");
            int oldCapture=Time.captureFramerate,vsync=QualitySettings.vSyncCount,frameRate=Application.targetFrameRate;
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=30;
            Time.captureFramerate=30;
            Check(AudioRenderer.Start(),"cannot acquire player audio renderer");
            try
            {
                sound.ResetLevels();
                app.SetFieldSaveTestPause(true);
                var page=app.ProbeSoundPage();
                await Frames(5);
                var slider=page.Q<SliderInt>("soundCity");
                var mute=page.Q<Toggle>("soundMute");
                Check(slider!=null && mute!=null && page.Q("listenGong")!=null && slider.worldBound.width>10,"missing settings");
                await CaptureSoundPage();
                Check(await RecordSound("page",24)>.00001,"no window cue");
                var choices=page.Query<VisualElement>(className:"orbis-audition").ToList()
                    .Where(x=>x.name.StartsWith("listen",StringComparison.Ordinal)).ToArray();
                Check(choices.Length==24,"missing audition choices");
                var preview=voices[voices.Length-1];
                foreach(var button in choices)
                {
                    PressSound(button);
                    var cue=button.name.Substring("listen".Length);
                    var expected=cue.TrimEnd('1');
                    Check(preview.isPlaying && preview.clip.name.StartsWith(expected,StringComparison.Ordinal) &&
                        !preview.loop && preview.volume>0 && voices.Count(v=>v.isPlaying)==1,"wrong audition "+cue);
                }
                PressSound(page.Q("listenCanopy"));
                Check(await RecordSound("audition",18)>.0001,"silent nature audition");
                PressSound(page.Q("soundStop"));
                Check(!preview.isPlaying,"stop audition");
                Report($"AUDITION buttons={choices.Length} stop=ok");
                slider.value=34;
                Check(sound.Level(SoundBus.City)==34 && PlayerPrefs.GetInt("Orbis.Sound.City")==34,"sound level persistence");
                mute.value=true;
                Check(!sound.Play(WorldCue.Confirm,.5f) && !sound.Play(WorldCue.Gong,.5f,preview:true),"mute bypassed");
                mute.value=false;
                sound.ResetLevels();
                PressSound(page.Q("listenShore"));
                app.LeaveSoundPage();
                Check(!preview.isPlaying || preview.clip.name!="Shore","audition on leaving page");
                await RecordSound("close",24);
                Check(sound.Play(WorldCue.Gong,.40f,preview:true),"paused audition");
                await RecordSound("bell",42);
                sound.Mute(true);
                await RecordSound("fade",12);
                Check(await RecordSound("muted",18)<.00001,"mute left samples");
                sound.Mute(false);
                Check(voices.All(s=>!s.isPlaying),"stale unmuted action");
                app.ShowSoundWeather(true);

                double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=noon-Math.Floor(noon);
                CityMapLayer.PreviewEra=2;
                float unit=Mathf.PI*2/app.World.Width/(site.Scale*CityViewTerrain.TownMetresPerCityMetre);
                await CentreOn(site.Location,unit*4.5f);
                await Wait(()=>demo.InStreets && demo.Streets.Paved && demo.Streets.StreetOpacity>.999f &&
                    demo.Streets.Rings.Count>0 && demo.Streets.HousesDrawn>0,"populated district",120);
                var city=demo.Streets;
                var gate=city.Rings.Where(r=>!r.Timber).SelectMany(r=>r.Portals.Where(g=>city.StandardGate(r,g)))
                    .OrderBy(g=>city.DoorFree(g.Face)?0:1).ThenBy(g=>g.Centre.X*g.Centre.X+g.Centre.Y*g.Centre.Y).First();
                await CentreOn(site.Offset(new Vector2((float)gate.Centre.X,(float)gate.Centre.Y)*
                    CityViewTerrain.TownMetresPerCityMetre),unit*14);
                await Frames(6);
                Report($"GATE face={gate.Face} opening={city.Opening(gate.Face):F2} portals={city.PortalsDrawn} street={city.Frame.PixelsPerMetre:F2}");
                app.SetFieldSaveTestPause(false);
                await RecordSound("square",60);
                Heard.Clear();
                Report("before close "+city.DoorLog(gate.Face));
                Check(city.ToggleGate(gate.Face),"gate command");
                await RecordSound("gate-a",500,()=>Heard.Contains("Latch"));
                Report("after close "+city.DoorLog(gate.Face));
                await RecordSound("gate-hold",36);
                Check(city.ToggleGate(gate.Face),"reverse gate");
                await RecordSound("gate-b",230,()=>Heard.Contains("GateOpen"));
                Report("after open "+city.DoorLog(gate.Face));
                await RecordSound("gate-tail",86);
                Shot("sound-gate");
                bool gateOk=Heard.Contains("Gong") && Heard.Contains("GateOpen") && Heard.Contains("GateClose") &&
                    Heard.Contains("Latch");
                var person=city.Residents.Where(r=>r.Drawn && r.Motion==TownStreetMotion.Walk)
                    .OrderBy(r=>r.Position.sqrMagnitude).FirstOrDefault();
                await CentreOn(person==null ? site.Location : site.Offset(person.Position*CityViewTerrain.TownMetresPerCityMetre),unit*11);
                await RecordSound("pedestrians",125);
                Report($"STREET walkers={city.WalkersDrawn} houses={city.HousesDrawn} audible={sound.Audible} shower={city.StreetRainAmount:F3}");
                Shot("sound-street");
                Check(Heard.Contains("Wind") && Heard.Contains("Market") && Heard.Any(s=>s.StartsWith("Step")),"no street mix");
                city.RainForMix(.81f);
                await Frames(5);
                Report($"RAIN street={city.StreetRainAmount:F2} target={sound.TargetGain(WorldCue.Rain):F3}");
                Check(Mathf.Abs(sound.TargetGain(WorldCue.Rain)-.603f)<.01f,"street audio did not follow wet column");
                var n=city.Frame.Radial;
                sound.StormForMix(n,.96f);
                sound.StormForMix(n,.55f);
                await RecordSound("shower",130);
                Check(Heard.Contains("Rain") && Heard.Contains("Thunder"),"missing rain or thunder");
                city.RainForMix(0);
                await Frames(3);
                Check(sound.TargetGain(WorldCue.Rain)==0,"rain continued after clearing");
                await CheckLabourSounds(city);
                sound.SetLevel(SoundBus.City,0);
                await RecordSound("nature-only",18);
                Check(!sound.Play(WorldCue.Step1,.4f) && sound.CityGain==0 && sound.Gain(SoundBus.Nature)>0,"city slider cross-talk");
                sound.ResetLevels();
                app.SetFieldSaveTestPause(true);
                double stopped=Time.unscaledTimeAsDouble;
                await RecordSound("pause-fade",240,()=>voices.All(s=>!s.isPlaying));
                Report($"PAUSE fade={Time.unscaledTimeAsDouble-stopped:F3}s");
                Check(Time.unscaledTimeAsDouble-stopped<.98,"long pause tail");
                await RecordSound("pause-drain",6);
                Check(await RecordSound("paused",18)<.00001,"pause leaked actions or beds");
                app.SetFieldSaveTestPause(false);
                await RecordSound("resume",30);
                Heard.Clear();
                await CheckSoundBattle();
                // The small Earth scenario has no intercity service. Use the same
                // connected railway fixture as the Earth-scale regression.
                if(app.World.Width==512)await CheckSoundStation(unit);
                app.ShowSoundWeather(false);
                await ListenToEarth("woods",WorldCue.Canopy);
                await ListenToEarth("dusk",WorldCue.Night,true);
                await ListenToEarth("river",WorldCue.River);
                await ListenToEarth("shore",WorldCue.Shore);
                nav.GoGlobe(app.CalendarDay);
                await Wait(()=>nav.IsGlobe,"return to planet",25);
                await RecordSound("zoom-out",240,()=>voices.All(s=>!s.isPlaying));
                await RecordSound("drain",6);
                Check(await RecordSound("planet",15)<.00001,"sounds on planet");
                Check(cam.GetComponents<AudioSource>().Length==count && simultaneous<=count,"voice pool grew");
                Check(await RecordSound("steady-orbit",6)<.00001,"unexpected orbital ambience");
                Report($"SOUND MIX peak={peakMix:F4} maximum concurrent={simultaneous} distinct recorded clips={RecordedClips.Count}");
                Check(gateOk,"gate chain missing");
            }
            finally
            {
                sound.ResetLevels();
                sound.Silence();
                AudioRenderer.Stop();
                Time.captureFramerate=oldCapture;
                Application.targetFrameRate=frameRate;
                QualitySettings.vSyncCount=vsync;
                CityMapLayer.PreviewEra=-1;
            }
        }

        static async Task CheckSoundBattle()
        {
            var peer=demo.ChartSites.First(t=>!t.Village && t.City?.Realm!=null && t.City.Realm!=site.City.Realm);
            var encounter=new TownArmyMapLayer.FieldBattleEncounter {
                Tile=site.Tile,Location=site.Location,AttackerRealm=peer.City.Realm,DefenderRealm=site.City.Realm,
                AttackerTotal=1850,DefenderTotal=1850 };
            demo.OpenFieldBattle(encounter,EmpireCraft.Core.RtsBattleEra.EastVsWestGunpowder);
            try
            {
                var battle=demo.ActiveFieldBattle;
                Check(battle!=null,"no field encounter");
                battle.SpeedMultiplier=2.4f;
                await RecordSound("field",380,()=>Heard.Contains("Volley") && Heard.Contains("Cannon"));
                Check(app.Sounds.TargetGain(WorldCue.Canopy)==0 && app.Sounds.TargetGain(WorldCue.Market)<.04f,
                    "bird calls or market crowd at full volume during bombardment");
                await RecordSound("field-tail",100);
                Report($"BATTLE shots={battle.Sim.TotalArrowVolleys} salvos={battle.Sim.TotalCannonSalvos} elapsed={battle.Sim.Elapsed:F2}");
                Shot("sound-battle");
                Check(battle.Sim.TotalCannonSalvos>0 && Heard.Contains("Cannon"),"missing artillery at volley");
                Check(battle.Sim.TotalArrowVolleys>0 && Heard.Contains("Volley"),"missing field volley");
                battle.Paused=true;
                await RecordSound("field-stop",30);
                Check(await RecordSound("field-pause",12)<.00001,"battle pause bleed");
            }
            finally { demo.CloseFieldBattle(false); }
        }

        // Inject known animation phases only in this QA player. An on-screen worker is
        // not guaranteed to be felling a tree on the same day on two generated maps.
        static async Task CheckLabourSounds(LivingCitySurface city)
        {
            var sound=app.Sounds;
            sound.SetLevel(SoundBus.Nature,0);
            await RecordSound("labour-start",7);
            async Task Strike(LabourCycle job,float phase,string clip,bool left)
            {
                float metres=left?-7:7;
                bool AtContact(AudioSource s)=>s.isPlaying && s.clip && s.clip.name.StartsWith(clip,StringComparison.Ordinal);
                city.ProbeStroke(job,.03f,metres);
                Check(!sound.SoundVoices.Any(AtContact),"early strike "+job);
                city.ProbeStroke(job,phase+.001f,metres);
                Check(sound.SoundVoices.Any(s=>AtContact(s) && (left?s.panStereo<0:s.panStereo>0)),"missing or misplaced stroke "+job);
                await RecordSound("stroke-"+job,33);
            }
            await Strike(LabourCycle.Build,.53f,"Hammer",true);
            await Strike(LabourCycle.Fell,.49f,"Chop",false);
            await Strike(LabourCycle.Till,.49f,"Hoe",true);
            await Strike(LabourCycle.Reap,.36f,"Grain",false);
            await Strike(LabourCycle.Quarry,.54f,"Quarry",true);
            await Strike(LabourCycle.Row,.27f,"Oar",false);
            sound.ResetLevels();
        }

        static async Task CheckSoundStation(float unit)
        {
            app.SetFieldSaveTestPause(true);
            await CheckEarthStation(unit);
            app.SetFieldSaveTestPause(false);
            var streets=demo.Streets;
            Report("STATION "+streets.AudioPlatform);
            Heard.Clear();
            float rail=streets.PlatformTravel;
            double tram=streets.TramTravel;
            int still=0;
            bool AtDeparture()
            {
                var main=streets.PlatformTravel;
                var local=streets.TramTravel;
                bool moving=main>rail || local>tram;
                Check(moving || !streets.RequestedWheels,"rail sound without motion");
                if(!moving)still++;
                if(Heard.Contains("Train"))
                {
                    Check(moving && streets.RequestedWheels,"train heard before movement");
                    Report($"ROLLING main={main-rail:F4}m tram={local-tram:F4}m stoppedFrames={still} "+streets.AudioPlatform);
                    return true;
                }
                rail=main;
                tram=local;
                return false;
            }
            await RecordSound("station",540,AtDeparture);
            Check(Heard.Contains("Train"),"quiet moving train");
            await RecordSound("departure",110);
            Report("STATION departure "+demo.Streets.AudioPlatform);
            Shot("sound-station");
        }
    }
}
#endif
