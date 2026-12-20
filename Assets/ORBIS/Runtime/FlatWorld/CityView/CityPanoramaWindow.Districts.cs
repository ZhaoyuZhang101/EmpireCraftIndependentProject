using System;
using System.Collections.Generic;
using Orbis.Flat;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    internal sealed partial class CityPanoramaWindow
    {
        VisualElement selection,card,order,submit;
        Label parcelTitle,buildingNote,policyNote,areaNote,submitLabel,alert;
        readonly Label[] values=new Label[8];
        readonly VisualElement[] meters=new VisualElement[8];
        DropdownField policy,radius;
        int picked=-1;
        CityPoint? address;
        readonly List<int> footprint=new();
        static readonly int[] Ranges={60,120,250,500,900};
        static readonly string[] Measures={"地价","通达","绿化","市政","滨水","安防","污染","噪声"};
        internal int Picked=>picked;
        internal int Affected=>footprint.Count;
        internal bool CanEdit=>IsCurrent && settlement?.CanPlanDistricts==true;
        DistrictPolicy Brush=>(DistrictPolicy)policy.index;
        double Radius=>Ranges[Math.Clamp(radius.index,0,Ranges.Length-1)];

        static Label Caption(string text,int rgb,int font,FontStyle style=FontStyle.Normal)
        {
            var label=new Label(text);
            label.style.fontSize=font;label.style.color=Pigment(rgb);label.style.unityFontStyleAndWeight=style;
            label.style.marginLeft=label.style.marginRight=0;
            return label;
        }

        void ClearLegend()
        {
            legend.Clear();
            if(paper==null)return;
            void Add(string title,int ink)
            {
                var dot=new VisualElement{pickingMode=PickingMode.Ignore};
                dot.style.height=10;dot.style.width=10;
                dot.style.backgroundColor=Pigment(ink);
                if(legend.childCount>0)dot.style.marginLeft=12;
                Round(dot,3);legend.Add(dot);
                var text=Caption(title,0x3E5362,11);text.style.marginLeft=3;
                text.pickingMode=PickingMode.Ignore;
                legend.Add(text);
            }
            switch(paper.Theme)
            {
                case CityTheme.Streets:
                    Add("公园",0xA5D6A7);Add("主路",0xF4BC78);Add("铁路",0x46596A);
                    Add("地下段",0x7996B2);Add("地铁",0xAD53A0);Add("轻轨",0x12887A);
                    break;
                case CityTheme.Zoning:
                    foreach(var use in new[]{CivicUse.Homes,CivicUse.Flats,CivicUse.Towers,CivicUse.Shops,
                        CivicUse.Commerce,CivicUse.Office,CivicUse.Industry,CivicUse.Farming,CivicUse.Heritage,CivicUse.Park,CivicUse.Civic})
                        Add(GoogleMaps2DRenderer.UseName(use),GoogleMaps2DRenderer.UseInk(use));
                    break;
                case CityTheme.Traffic:
                    int clock=(int)Math.Round(clockHour*60)%1440;
                    Add($"{clock/60:00}:{clock%60:00}  "+(observations==0?"时段估算":$"时段估算与 {observations} 辆车的实况"),0x536B7B);
                    Add("畅通",0x2BAB7A);Add("缓行",0xF1A140);Add("拥堵",0xDF594C);
                    break;
                case CityTheme.History:
                    for(int i=0;i<6;i++)Add(CityViewBuilder.EraNames[i],GoogleMaps2DRenderer.EraInk(i));
                    break;
                default:
                    bool cost=paper.Theme is CityTheme.Pollution or CityTheme.Noise;
                    Add(ThemeNames[(int)paper.Theme]+"低",GoogleMaps2DRenderer.MetricInk(0,cost));
                    Add("中等",GoogleMaps2DRenderer.MetricInk(50,cost));Add("高",GoogleMaps2DRenderer.MetricInk(100,cost));
                    break;
            }
        }

        void CreateInspector()
        {
            selection=new VisualElement();
            Passive(selection);
            selection.style.left=selection.style.top=selection.style.bottom=selection.style.right=0;
            selection.generateVisualContent+=SelectionInk;
            layer.Insert(1,selection);
            card=new VisualElement{name="city-parcel"};
            card.style.position=Position.Absolute;
            card.style.backgroundColor=Pigment(0x17242C,247);
            card.style.top=16;card.style.right=16;card.style.width=291;
            card.style.paddingLeft=card.style.paddingRight=14;
            card.style.paddingTop=card.style.paddingBottom=12;
            card.style.display=DisplayStyle.None;
            card.RegisterCallback<PointerDownEvent>(evt=>evt.StopPropagation());
            card.RegisterCallback<PointerUpEvent>(evt=>evt.StopPropagation());
            card.RegisterCallback<WheelEvent>(evt=>evt.StopPropagation());
            Round(card,10);
            var header=Row();
            parcelTitle=Caption("",0xF8F2DF,16,FontStyle.Bold);
            parcelTitle.style.flexGrow=1;header.Add(parcelTitle);
            header.Add(Hud.Button("ec-win-close",null,"×",CloseInspector));
            card.Add(header);
            buildingNote=Caption("",0xBDD2D6,11);buildingNote.style.marginBottom=8;card.Add(buildingNote);
            for(int i=0;i<8;i++)
            {
                var row=Row();row.style.height=19;
                var key=Caption(Measures[i],0xDEE8EF,12);key.style.width=43;row.Add(key);
                var bar=new VisualElement();bar.style.flexGrow=1;bar.style.height=6;
                bar.style.backgroundColor=Pigment(0x394C54);Round(bar,3);
                var fill=new VisualElement();fill.style.height=6;Round(fill,3);meters[i]=fill;
                bar.Add(fill);row.Add(bar);
                var number=Caption("",0xF8F2DF,12);number.style.width=35;
                number.style.unityTextAlign=TextAnchor.MiddleRight;row.Add(number);values[i]=number;
                card.Add(row);
            }
            policyNote=Caption("",0xF0CA80,12);
            policyNote.style.marginTop=8;policyNote.style.whiteSpace=WhiteSpace.Normal;
            card.Add(policyNote);
            order=new VisualElement();
            var options=Row();options.style.marginTop=7;
            var policies=new List<string>{"撤销当前片区"};
            for(int i=1;i<=4;i++)policies.Add(GoogleMaps2DRenderer.PolicyName((DistrictPolicy)i));
            policy=Choice(policies,139,"按地块中心划片，后划片区优先。撤销会移除所选地块所在的最上层片区。");
            policy.name="city-policy";
            policy.SetValueWithoutNotify(policies[1]);
            var spans=new List<string>();foreach(int r in Ranges)spans.Add(r+" 米");
            radius=Choice(spans,110,"片区半径。划入的地块会整体执行，不切开房屋。");
            radius.name="city-radius";radius.SetValueWithoutNotify(spans[1]);
            policy.RegisterValueChangedCallback(_=>Reassess());
            radius.RegisterValueChangedCallback(_=>Reassess());
            options.Add(policy);options.Add(radius);
            order.Add(options);
            areaNote=Caption("",0xC5D7DD,11);areaNote.style.whiteSpace=WhiteSpace.Normal;
            areaNote.style.marginTop=areaNote.style.marginBottom=6;order.Add(areaNote);
            submit=Arc.Chip("确认划定",true,()=>ApplyOrder());
            submit.name="city-assign";submitLabel=submit.Q<Label>();
            submit.style.alignSelf=Align.Stretch;submit.style.alignItems=Align.Center;
            order.Add(submit);card.Add(order);
            alert=Caption("",0xE9D09D,11);
            alert.style.whiteSpace=WhiteSpace.Normal;
            card.Add(alert);layer.Add(card);
        }

        internal void InspectAt(Vector2 local)
        {
            if(source==null || paper==null || !PlanVisible || shownKey!=WantedKey)return;
            if(TryStation(local))return;
            int i=source.ParcelAt(plan.Ground(local.x,local.y));
            if(i<0){CloseInspector();return;}
            var survey=shown.Assessment;
            if(survey==null || (uint)i>=(uint)survey.Parcels.Length)return;
            var hit=survey.Parcels[i];
            if(openedStation>=0)HideStation();
            address=hit.Centre;
            alert.text="";
            card.style.left=local.x>plan.Width*.57f?16:StyleKeyword.Auto;
            card.style.right=local.x>plan.Width*.57f?StyleKeyword.Auto:16;
            card.style.display=DisplayStyle.Flex;
            Reassess();
        }

        internal void CloseInspector()
        {
            HideStation();
            picked=-1;address=null;footprint.Clear();
            card.style.display=DisplayStyle.None;
            UpdateSelection();
        }

        void Reassess()
        {
            if(address==null || source==null || shown?.Assessment==null)return;
            var survey=shown.Assessment;
            picked=source.ParcelAt(address.Value);
            if((uint)picked>=(uint)survey.Parcels.Length){CloseInspector();return;}
            ref readonly var lot=ref survey.Parcels[picked];
            var current=CanEdit?settlement.Districts:survey.Districts;
            var district=current.At(lot.Centre);
            parcelTitle.text=GoogleMaps2DRenderer.UseName(lot.Use)+"  ·  "+CityViewBuilder.EraNames[lot.Era];
            int works=0;foreach(var b in lot.Lot.Buildings)if(b.Construction>0)works++;
            buildingNote.text=$"{lot.Lot.Buildings.Count} 栋  ·  "+(works>0?$"施工中 {works} 栋":lot.CanRebuild?"可评估改建":"保留现状");
            int[] metrics={lot.Value,lot.Access,lot.Green,lot.Services,lot.Waterside,lot.Safety,lot.Pollution,lot.Noise};
            for(int i=0;i<metrics.Length;i++)
            {
                values[i].text=metrics[i].ToString();
                meters[i].style.width=Length.Percent(metrics[i]);
                meters[i].style.backgroundColor=Pigment(GoogleMaps2DRenderer.MetricInk(metrics[i],i>=6));
            }
            policyNote.text=GoogleMaps2DRenderer.PolicyName(district.Policy);
            if(district.Policy!=DistrictPolicy.Inherit)
                policyNote.text+=$"  ·  {district.Work:0.#} / {CityDistrictPlan.Complete} 人日";
            else if(current.Renewal)policyNote.text+=$"  ·  更新 {current.AutomaticWork:0.#} 人日";
            if(CanEdit && current.Pending)
            {
                if(settlement.UpgradeSchedule?.Pending==true)policyNote.text+="  ·  等候街区交付";
                else if(settlement.OwesDistrictSupply)
                {
                    double at=current.CurrentWork;
                    policyNote.text+=$"  ·  待领料  木 {CityDistrictPlan.TimberFor(at)}  石 {CityDistrictPlan.StoneFor(at)}";
                }
                else if(district.Policy!=DistrictPolicy.Inherit && district.Permit!=current.CurrentPermit)
                    policyNote.text+="  ·  排队中";
                else policyNote.text+="  ·  已领料";
            }
            order.style.display=CanEdit?DisplayStyle.Flex:DisplayStyle.None;
            footprint.Clear();
            if(CanEdit)
            {
                bool remove=Brush==DistrictPolicy.Inherit;
                bool future=(Brush==DistrictPolicy.Finance || Brush==DistrictPolicy.Relocate) && settlement.AcceptedEra<4;
                var centre=remove?district.Centre:lot.Centre;
                double extent=remove?district.Radius:Radius;
                radius.SetEnabled(!remove);
                int targets=0;
                if(!remove || district.Policy!=DistrictPolicy.Inherit)
                {
                    for(int i=0;i<survey.Parcels.Length;i++)
                    {
                        ref readonly var a=ref survey.Parcels[i];
                        if((a.Centre-centre).Length>extent)continue;
                        footprint.Add(i);
                        if(a.CanRebuild)targets++;
                    }
                }
                bool full=!remove && current.Count>=CityDistrictPlan.Limit &&
                    (district.Policy==DistrictPolicy.Inherit || (district.Centre-lot.Centre).Length>2);
                bool same=!remove && district.Policy==Brush && (district.Centre-lot.Centre).Length<=2 &&
                    district.Radius==Radius;
                bool enabled=footprint.Count>0 && !future && !full && !same;
                submit.SetEnabled(enabled);
                submitLabel.text=remove?"确认撤销":"确认划定";
                areaNote.text=future?"金融核心和重工外迁在近代开放。":full?"片区已满，请先撤销一处。":
                    same?"此处已执行相同政策。":footprint.Count==0?"这里没有可撤销的片区。":
                    $"覆盖 {footprint.Count} 块地  ·  可改造 {targets} 块\n已划 {current.Count} / {CityDistrictPlan.Limit} 处  ·  "+
                    (remove?"保留已建房屋，在建工程收尾":targets==0?"本期无可改造地块":"按实际工日分期施工");
            }
            else policyNote.text+=Scripted || shownKey!=liveEra?"  ·  预演只读":"  ·  聚落只读";
            UpdateSelection();
        }

        internal bool ApplyOrder()
        {
            if(!CanEdit || !submit.enabledSelf || picked<0 || source==null || !PlanVisible)return false;
            var lot=shown.Assessment.Parcels[picked];
            try
            {
                if(!settlement.AssignDistrict(lot.Centre,Radius,Brush))return false;
                alert.text=Brush==DistrictPolicy.Inherit?"已撤销政策，已建房屋保留。":"已登记，工人领料后分期施工。";
                Reassess();nextSurvey=0;
                return true;
            }
            catch(InvalidOperationException ex){alert.text=ex.Message;return false;}
        }

        void UpdateSelection()=>selection.MarkDirtyRepaint();

        void SelectionInk(MeshGenerationContext context)
        {
            if(picked<0 || shown?.Assessment==null || source==null)return;
            var parcels=shown.Assessment.Parcels;
            if(picked>=parcels.Length)return;
            var brush=context.painter2D;
            void Shape(int index,int ink,float width,byte alpha)
            {
                var poly=parcels[index].Lot.Outline;
                if(poly==null || poly.Count<3)return;
                brush.BeginPath();
                for(int k=0;k<poly.Count;k++)
                {
                    var at=plan.Pixel(poly[k]);
                    var v=new Vector2((float)at.X,(float)at.Y);
                    if(k==0)brush.MoveTo(v);else brush.LineTo(v);
                }
                brush.ClosePath();
                brush.fillColor=Pigment(ink,alpha);brush.Fill();
                brush.lineWidth=width;brush.strokeColor=Pigment(ink);brush.Stroke();
            }
            int colour=GoogleMaps2DRenderer.PolicyInk(Brush);
            foreach(int index in footprint)
            {
                if(index>=parcels.Length)continue;
                var q=plan.Pixel(parcels[index].Centre);
                double pad=180*plan.Scale;
                if(q.X< -pad || q.X>plan.Width+pad || q.Y< -pad || q.Y>plan.Height+pad)continue;
                Shape(index,colour,.85f,45);
            }
            Shape(picked,0x1555B8,2.25f,90);
        }
    }
}
