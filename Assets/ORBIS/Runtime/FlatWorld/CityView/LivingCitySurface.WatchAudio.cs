using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        enum WatchTone { Bell, Clapper, Siren }

        // One short-lived voice for the visible district. Reuse the same
        // samples and never create audio sources on individual street actors.
        AudioSource watchVoice;
        readonly AudioClip[] watchClips=new AudioClip[3];
        float nextWatchTone;
        bool heardStroke;
        void WatchSound(WatchTone tone)
        {
            if (districtOwner!=null || camera==null || Application.isBatchMode || streetDelta<=0 ||
                frame.PixelsPerMetre<5 || Time.unscaledTime<nextWatchTone) return;
            if (!watchVoice)
            {
                var anchor=new GameObject("City · civic signals") {hideFlags=HideFlags.HideAndDontSave};
                anchor.transform.SetParent(camera.transform,false);
                watchVoice=anchor.AddComponent<AudioSource>();
                watchVoice.playOnAwake=false;
                watchVoice.spatialBlend=0;
                watchVoice.priority=192;
            }
            int kind=(int)tone;
            var clip=watchClips[kind];
            if(!clip)
            {
                const int hz=22050;
                int count=tone==WatchTone.Clapper ? 10500:27400;
                var samples=new float[count];
                float phase=0;
                for(int n=0;n<count;n++)
                {
                    float t=(float)n/hz;
                    float fade=Mathf.Min(1,Mathf.Min(t*83,(count-n)*.0023f));
                    if(tone==WatchTone.Siren)
                    {
                        phase+=(560+213*Mathf.Sin(t*10))*Mathf.PI*2/hz;
                        samples[n]=fade*(.24f*Mathf.Sin(phase)+.048f*Mathf.Sin(phase*2));
                    }
                    else
                    {
                        bool gong=tone==WatchTone.Bell;
                        float pulse=gong?t:Mathf.Repeat(t,.238f);
                        float note=pulse*(gong?413:714)*Mathf.PI*2;
                        float envelope=Mathf.Exp(-pulse*(gong?3.9f:29))*Mathf.Min(1,pulse*433);
                        samples[n]=fade*envelope*(.42f*Mathf.Sin(note)+.28f*Mathf.Sin(note*1.431f)+.19f*Mathf.Sin(note*2.43f));
                    }
                }
                clip=watchClips[kind]=AudioClip.Create("City · "+tone,count,1,hz,false);
                clip.hideFlags=HideFlags.DontSave;
                clip.SetData(samples,0);
            }
            nextWatchTone=Time.unscaledTime+clip.length+.25f;
            watchVoice.PlayOneShot(clip,tone==WatchTone.Siren?.14f:.22f);
        }

        void ReleaseWatchAudio()
        {
            if(watchVoice) UnityEngine.Object.Destroy(watchVoice.gameObject);
            for (int i=0;i<watchClips.Length;i++)
                if (watchClips[i]) UnityEngine.Object.Destroy(watchClips[i]);
            nextWatchTone=0; heardStroke=false;
        }
    }
}
