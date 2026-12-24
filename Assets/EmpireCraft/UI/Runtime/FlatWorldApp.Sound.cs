using EmpireCraft.UI;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    public sealed partial class FlatWorldApp
    {
        internal WorldSound Sounds {get; private set;}

        // The HUD uses Clickable on arbitrary VisualElements. Listen once at the root,
        // before the widgets consume pointer-down for drag suppression.
        void SoundOnPress(PointerDownEvent e)
        {
            if(e.button!=0 || !isActiveAndEnabled || !Sounds)return;
            for(var node=e.target as VisualElement;node!=null && node!=root;node=node.parent)
            {
                if(!node.enabledInHierarchy || node==viewport || node is SliderInt or Slider ||
                    node.ClassListContains("orbis-audition"))return;
                if(node is Button or Toggle or DropdownField || node.ClassListContains("ec-click"))
                {
                    Sounds.Play(WorldCue.Confirm,.19f);
                    return;
                }
            }
        }

        void BuildHudSoundPage(VisualElement page)
        {
            page.Add(Hud.Header("声音","音量调整立即生效，并保存在本机"));
            var panel=Hud.Card("游戏音效",null,"拉近地表可听风雨和水声，进入街区可听行人、车马与劳作声",true);
            var mute=new Toggle("全部静音"){name="soundMute",value=Sounds.Muted};
            mute.AddToClassList("ec-field");
            mute.RegisterValueChangedCallback(e=>Sounds.Mute(e.newValue));
            panel.Add(mute);

            void Channel(SoundBus bus,string label)
            {
                var row=new VisualElement();
                row.AddToClassList("ec-slider-row");
                var slider=new SliderInt(label,0,100){name="sound"+bus,value=Sounds.Level(bus)};
                slider.AddToClassList("ec-field");
                var value=Hud.Text(slider.value+"%","ec-slider-val");
                slider.RegisterValueChangedCallback(e=>
                {
                    Sounds.SetLevel(bus,e.newValue);
                    value.text=e.newValue+"%";
                });
                row.Add(slider);
                row.Add(value);
                panel.Add(row);
            }

            Channel(SoundBus.Master,"总音量");
            Channel(SoundBus.Nature,"自然与天气");
            Channel(SoundBus.City,"城镇与战斗");
            Channel(SoundBus.Interface,"界面与地图");
            page.Add(panel);

            var previews=Hud.Card("试听",null,"暂停时也可试听，切换声音会结束上一段");
            var status=Hud.Text("点选按钮即可试听","ec-hint");
            void Row(params (string label,WorldCue cue,float gain)[] samples)
            {
                var line=new VisualElement();
                line.AddToClassList("ec-chipgrid");
                foreach(var sample in samples)
                {
                    var button=Hud.Button("ec-btn",null,sample.label,()=>
                    {
                        Sounds.StopAudition();
                        if(!Sounds.Ready)status.text="声音正在载入";
                        else if(Sounds.Play(sample.cue,sample.gain,preview:true))status.text="已选择 · "+sample.label;
                        else status.text="请检查静音开关与对应的音量";
                    });
                    button.name="listen"+sample.cue;
                    button.AddToClassList("orbis-audition");
                    button.style.flexBasis=0;
                    line.Add(button);
                }
                previews.Add(line);
            }
            Row(("林间鸟鸣",WorldCue.Canopy,.36f),("夜虫",WorldCue.Night,.56f),("溪流",WorldCue.River,.29f),
                ("海浪",WorldCue.Shore,.36f),("落雨",WorldCue.Rain,.56f),("远雷",WorldCue.Thunder,.68f));
            Row(("街市",WorldCue.Market,.29f),("脚步",WorldCue.Step1,.32f),("马车",WorldCue.Carriage,.36f),
                ("列车",WorldCue.Train,.46f),("城门钟",WorldCue.Gong,.39f),("夜巡梆子",WorldCue.Clapper,.32f));
            Row(("建造",WorldCue.Hammer1,.34f),("伐木",WorldCue.Chop1,.38f),("翻土",WorldCue.Hoe,.25f),
                ("收割",WorldCue.Grain,.19f),("采石",WorldCue.Quarry,.30f),("划船",WorldCue.Oar,.28f));
            Row(("放箭",WorldCue.Bow,.32f),("兵刃",WorldCue.Clash1,.26f),("火枪",WorldCue.Volley,.44f),
                ("火炮",WorldCue.Cannon,.63f),("城墙坍塌",WorldCue.Rubble,.53f),("翻页",WorldCue.Page,.23f));
            var controls=new VisualElement();
            controls.AddToClassList("ec-chipgrid");
            var stop=Hud.Button("ec-btn",null,"停止试听",()=>
            {
                Sounds.StopAudition();
                status.text="已停止试听";
            });
            stop.name="soundStop";
            stop.AddToClassList("orbis-audition");
            controls.Add(stop);
            var reset=Hud.Button("ec-btn",null,"恢复默认",()=>
            {
                Sounds.ResetLevels();
                hudWindow?.Refresh();
            });
            reset.name="soundReset";
            controls.Add(reset);
            previews.Add(controls);
            previews.Add(status);
            previews.RegisterCallback<DetachFromPanelEvent>(_=>{if(Sounds)Sounds.StopAudition();});
            page.Add(previews);
        }
    }
}
