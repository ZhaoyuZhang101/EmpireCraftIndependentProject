using System;
using UnityEngine;

namespace Orbis.Flat
{
    // Names match Resources/ORBIS/Sound. Continuous beds precede the one-shots.
    internal enum WorldCue
    {
        Wind, Canopy, Night, River, Shore, Rain, Market, Street,
        BattleRanks, DistantGuns,
        Thunder, GateOpen, GateClose, Latch, Gong, Clapper, Siren, Carriage, Train,
        Step1, Step2, Step3, Step4, Step5, Step6, Hammer1, Hammer2, Hammer3, Hammer4,
        Chop1, Chop2, Chop3, Hoe, Grain, Quarry, Oar, Bow, Volley, Cannon, Rubble,
        Clash1, Clash2,
        Blade, Parry, Shield, Armor, Crossbow, ArrowPass, ArrowHit, Hooves,
        Matchlock, Breech, Thrower, Ram, StoneHit, Breach, Rifle, Burst,
        Launch, Detonation, Torpedo, WaterHit, Pulse, Burning,
        Sling, PikeHit, Pistol, NavalGun, Tracks, Ricochet, Propeller, Whinny,
        Page, Select, Confirm, Count
    }

    internal enum SoundBus { Master, Nature, City, Interface }

    // Scoped to the world camera. Never changes the listener, system volume, or simulation RNG.
    [DisallowMultipleComponent]
    internal sealed partial class WorldSound : MonoBehaviour
    {
        const string Pref="Orbis.Sound.";
        const int Beds=(int)WorldCue.Thunder, Voices=10;
        const int Count=(int)WorldCue.Count;
        static readonly int[] Defaults={80,80,85,70};
        readonly int[] levels=new int[Defaults.Length];
        readonly AudioSource[] sources=new AudioSource[Beds+Voices];
        readonly AudioClip[] clips=new AudioClip[Count];
        readonly ResourceRequest[] loading=new ResourceRequest[Count];
        readonly float[] targets=new float[Beds], envelope=new float[Beds];
        readonly float[] cooldown=new float[Count];
        readonly int[] variants=new int[Count];
        readonly System.Random choice=new System.Random(17891);
        readonly WorldCue[] playing=new WorldCue[Voices];
        readonly float[] gains=new float[Voices];
        readonly int[] ranks=new int[Voices];
        int next, waiting;
        bool activeWorld, initialized, savePending, audition;
        float saveAfter;
        internal bool Muted {get;private set;}
        internal int Level(SoundBus bus) => levels[(int)bus];
        internal float Gain(SoundBus bus) => Muted || !isActiveAndEnabled ? 0 :
            levels[0]*levels[(int)bus]*.0001f;
        internal float CityGain => activeWorld ? Gain(SoundBus.City) : 0;
        internal bool Ready => initialized && waiting==0;
        internal bool Audible => activeWorld && Gain(SoundBus.City)>0;

        void Awake()
        {
            for(int i=0;i<levels.Length;i++)
                levels[i]=Mathf.Clamp(PlayerPrefs.GetInt(Pref+(SoundBus)i,Defaults[i]),0,100);
            Muted=PlayerPrefs.GetInt(Pref+"Muted",0)!=0;
            if(Application.isBatchMode)return;
            // Start loading under the generation screen. A missing clip can only silence its own cue.
            for(int i=Count-1;i>=0;i--)
                loading[i]=Resources.LoadAsync<AudioClip>("ORBIS/Sound/"+(WorldCue)i);
            waiting=Count;
            for(int i=0;i<sources.Length;i++)
            {
                var voice=gameObject.AddComponent<AudioSource>();
                voice.playOnAwake=false;
                voice.loop=i<Beds;
                voice.spatialBlend=0;
                voice.dopplerLevel=0;
                voice.volume=0;
                voice.priority=i<Beds ? 165 : 120;
                sources[i]=voice;
            }
            initialized=true;
        }

        void Update()
        {
            if(savePending && Time.unscaledTime>=saveAfter)Save();
            if(waiting==0)return;
            for(int i=0;i<Count;i++)
            {
                var op=loading[i];
                if(op==null || !op.isDone)continue;
                var clip=op.asset as AudioClip;
                if(clip && clip.loadState==AudioDataLoadState.Loading)continue;
                loading[i]=null;
                waiting--;
                if(clip && clip.loadState==AudioDataLoadState.Loaded)clips[i]=clip;
                else Debug.LogWarning("ORBIS audio unavailable: "+(WorldCue)i,this);
            }
        }

        internal void SetLevel(SoundBus bus,int value)
        {
            levels[(int)bus]=Mathf.Clamp(value,0,100);
            PlayerPrefs.SetInt(Pref+bus,Level(bus));
            Changed();
        }

        internal void Mute(bool value)
        {
            Muted=value;
            PlayerPrefs.SetInt(Pref+"Muted",value?1:0);
            Changed();
        }

        internal void ResetLevels()
        {
            for(int i=0;i<levels.Length;i++)SetLevel((SoundBus)i,Defaults[i]);
            Mute(false);
        }

        void Changed()
        {
            savePending=true;
            saveAfter=Time.unscaledTime+.75f;
            if(!initialized)return;
            for(int i=0;i<Beds;i++)sources[i].volume=envelope[i]*Gain(Bus((WorldCue)i));
            for(int i=0;i<Voices;i++)
            {
                var source=sources[Beds+i];
                if(!source.isPlaying)continue;
                float volume=gains[i]*Gain(Bus(playing[i]));
                if(volume<=0)source.Stop();
                else source.volume=volume;
            }
        }

        void Save()
        {
            if(!savePending)return;
            PlayerPrefs.Save();
            savePending=false;
        }

        static SoundBus Bus(WorldCue cue) => cue>=WorldCue.Page ? SoundBus.Interface :
            cue<WorldCue.Market || cue==WorldCue.Thunder ? SoundBus.Nature : SoundBus.City;

        internal static bool AtSurface(Camera camera,WorldCue cue,Vector3 point,float level)
        {
            if(!camera || !camera.TryGetComponent(out WorldSound sound) || !sound.Audible)return false;
            var p=camera.WorldToViewportPoint(point);
            if(p.z<camera.nearClipPlane || p.z>camera.farClipPlane ||
                p.x<0 || p.x>1 || p.y<0 || p.y>1)return false;
            var offset=new Vector2(p.x-.5f,p.y-.5f);
            return sound.Play(cue,level*(1-offset.sqrMagnitude),offset.x*1.5f);
        }

        // One cooldown per family even when variants alternate. Higher ranked foreground sounds
        // can take the oldest lower-priority slot. Reserve the last voice for the interface.
        internal bool Play(WorldCue cue,float level,float pan=0,bool preview=false)
        {
            if(!initialized || !isActiveAndEnabled || level<.008f || (uint)cue>=Count ||
                (!preview && (int)cue<Beds))return false;
            var bus=Bus(cue);
            bool ui=preview || bus==SoundBus.Interface;
            if((!ui && !activeWorld) || Gain(bus)<=0)return false;
            int key=(int)cue;
            float now=Time.unscaledTime;
            if(!preview && now<cooldown[key])return false;
            (int count,float spacing,int rank)=cue switch
            {
                WorldCue.Step1=>(6,.17f,1),
                WorldCue.Hammer1=>(4,.26f,2),
                WorldCue.Chop1=>(3,.38f,2),
                WorldCue.Hoe or WorldCue.Grain or WorldCue.Quarry=>(1,.46f,2),
                WorldCue.Oar=>(1,.86f,2),
                WorldCue.Bow=>(1,.38f,2),
                WorldCue.Volley=>(1,.64f,3),
                WorldCue.Clash1=>(2,.37f,2),
                WorldCue.Cannon=>(1,.57f,4),
                WorldCue.Blade=>(1,.21f,1),
                WorldCue.Parry or WorldCue.Shield or WorldCue.Armor or WorldCue.PikeHit=>(1,.20f,2),
                WorldCue.Sling=>(1,.31f,2),
                WorldCue.Pistol=>(1,.32f,3),
                WorldCue.NavalGun=>(1,.82f,4),
                WorldCue.Ricochet=>(1,.66f,2),
                WorldCue.Tracks=>(1,3.8f,1),
                WorldCue.Propeller=>(1,5.5f,2),
                WorldCue.Whinny=>(1,9.2f,2),
                WorldCue.Crossbow or WorldCue.ArrowHit=>(1,.29f,2),
                WorldCue.ArrowPass=>(1,.86f,1),
                WorldCue.Hooves=>(1,4.6f,2),
                WorldCue.Breech=>(1,1.35f,2),
                WorldCue.Rifle or WorldCue.Pulse=>(1,.25f,3),
                WorldCue.Burst or WorldCue.Matchlock=>(1,.63f,3),
                WorldCue.Thrower or WorldCue.Ram or WorldCue.StoneHit=>(1,.74f,3),
                WorldCue.Launch or WorldCue.Torpedo or WorldCue.WaterHit=>(1,.85f,3),
                WorldCue.Detonation=>(1,.64f,4),
                WorldCue.Breach=>(1,1.75f,5),
                WorldCue.Burning=>(1,8.9f,1),
                WorldCue.Gong=>(1,5f,4),
                WorldCue.Thunder=>(1,6.6f,4),
                WorldCue.Siren=>(1,8f,3),
                WorldCue.Train=>(1,6f,2),
                WorldCue.Carriage=>(1,10f,2),
                WorldCue.Clapper=>(1,3.5f,3),
                WorldCue.Rubble=>(1,1.1f,4),
                WorldCue.Page=>(1,.23f,5),
                WorldCue.Select or WorldCue.Confirm=>(1,.075f,5),
                _=>(1,.52f,3)
            };
            int slot=ui ? Voices-1 : -1;
            if(!ui)
            {
                for(int n=0;n<Voices-1;n++)
                {
                    int k=(next+n)%(Voices-1);
                    if(!sources[Beds+k].isPlaying){slot=k;break;}
                    if(ranks[k]<rank && (slot<0 || ranks[k]<ranks[slot]))slot=k;
                }
                if(slot<0)return false;
            }
            int variant=count==1 ? 0 : (variants[key]+1+choice.Next(count-1))%count;
            var clip=clips[key+variant];
            if(!clip)return false;
            variants[key]=variant;
            if(!preview)cooldown[key]=now+spacing;
            if(!ui)next=(slot+1)%(Voices-1);
            var source=sources[Beds+slot];
            if(ui)audition=preview;
            source.Stop();
            source.clip=clip;
            source.pitch=ui || cue==WorldCue.Gong || cue==WorldCue.Siren ? 1 :
                .954f+.092f*(float)choice.NextDouble();
            source.panStereo=Mathf.Clamp(pan,-.82f,.82f);
            source.priority=160-20*rank;
            playing[slot]=cue;
            gains[slot]=Mathf.Clamp01(level);
            ranks[slot]=rank;
            source.volume=gains[slot]*Gain(bus);
            source.Play();
            if(!preview && cue is WorldCue.Cannon or WorldCue.Volley or WorldCue.Rubble or WorldCue.Breach or
                WorldCue.NavalGun or WorldCue.Pistol or
                WorldCue.Matchlock or WorldCue.Burst or WorldCue.Detonation or WorldCue.Rifle or WorldCue.StoneHit)
                quietUntil=now+3.6f;
            return true;
        }

        internal void StopAudition()
        {
            if(!audition)return;
            audition=false;
            var speaker=sources[Beds+Voices-1];
            if(speaker)speaker.Stop();
        }

        // A long pass-by follows the vehicle. Brake or leave the viewport and the rolling
        // sound fades away, even though the original recording is several seconds long.
        internal void Follow(WorldCue cue,float gain,float pan,float dt)
        {
            for(int k=0;k<Voices-1;k++)
            {
                if(playing[k]!=cue)continue;
                var source=sources[Beds+k];
                if(!source.isPlaying)continue;
                float blend=1-Mathf.Exp(-dt/.115f);
                gains[k]=Mathf.Lerp(gains[k],gain,blend);
                source.volume=gains[k]*CityGain;
                if(gain>0)source.panStereo=Mathf.Lerp(source.panStereo,Mathf.Clamp(pan,-.82f,.82f),blend);
                if(gains[k]<.005f)source.Stop();
                return;
            }
            if(gain>.035f)Play(cue,gain,pan);
        }

        void Mix(float dt)
        {
            if(!initialized)return;
            for(int i=0;i<Beds;i++)
            {
                float current=envelope[i],target=activeWorld ? targets[i] : 0;
                var source=sources[i];
                float gain=Gain(Bus((WorldCue)i));
                if(gain<=0)current=target=0;
                if(current==0 && target<=.001f && !source.isPlaying)continue;
                float tau=activeWorld ? (target>current?.54f:.34f) : .085f;
                current=Mathf.Lerp(current,target,1-Mathf.Exp(-dt/tau));
                if(target<=.001f && current<.0015f)
                {
                    source.Stop();
                    envelope[i]=0;
                    continue;
                }
                envelope[i]=current;
                source.volume=current*gain;
                if(!source.isPlaying && clips[i] && gain>0)
                {
                    source.clip=clips[i];
                    source.timeSamples=choice.Next(clips[i].samples);
                    source.Play();
                }
            }
        }

        internal void Silence()
        {
            activeWorld=audition=false;
            pendingThunder=false;
            Array.Clear(cooldown,0,Count);
            Array.Clear(envelope,0,Beds);
            Array.Clear(targets,0,Beds);
            if(initialized)foreach(var voice in sources)if(voice)voice.Stop();
            Save();
        }

        void OnDisable()=>Silence();
        void OnApplicationPause(bool pause){if(pause)Silence();}
        void OnDestroy()
        {
            foreach(var voice in sources)if(voice)Destroy(voice);
        }
    }
}
