using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    internal sealed partial class TownDemoHud
    {
        enum RouteMode { Auto, Always, Off }
        RouteMode routeMode;
        VisualElement planBar,fieldOrders;
        Label phaseLabel,opponentLabel;
        Button routeBtn;
        readonly Button[] planButtons=new Button[5];
        float previewUntil;
        readonly List<RouteStroke> routeStrokes=new(24);

        struct RouteStroke
        {
            public Vector2 A,B,C,D;
            public int Segments;
            public FieldTask Task;
            public bool Selected;
        }

        void BuildPlanBar()
        {
            fieldOrders=new VisualElement {name="battle-routes",pickingMode=PickingMode.Ignore};
            fieldOrders.style.position=Position.Absolute;
            fieldOrders.style.left=fieldOrders.style.right=fieldOrders.style.top=fieldOrders.style.bottom=0;
            fieldOrders.style.overflow=Overflow.Hidden;
            fieldOrders.generateVisualContent+=PaintOrders;
            Root.Insert(0,fieldOrders);
            planBar=new VisualElement{name="field-doctrine"};
            planBar.style.position=Position.Absolute;
            planBar.style.left=Length.Percent(50);
            planBar.style.width=560;
            planBar.style.marginLeft=-280;
            planBar.style.backgroundImage=new StyleBackground(BattleArtAtlas.LacquerPanelBg);
            planBar.style.paddingTop=planBar.style.paddingBottom=7;
            planBar.style.paddingLeft=planBar.style.paddingRight=9;
            SetBorder(planBar,1.5f,new Color32(172,133,76,255));
            SetRadius(planBar,4);
            planBar.RegisterCallback<PointerDownEvent>(e=>e.StopPropagation());
            var readout=new VisualElement();
            readout.style.flexDirection=FlexDirection.Row;
            readout.style.justifyContent=Justify.SpaceBetween;
            phaseLabel=new Label {name="field-phase"};
            phaseLabel.style.color=(Color)new Color32(251,220,152,255);
            phaseLabel.style.fontSize=11;
            phaseLabel.style.unityFontStyleAndWeight=FontStyle.Bold;
            phaseLabel.style.whiteSpace=WhiteSpace.NoWrap;
            phaseLabel.style.overflow=Overflow.Hidden;
            phaseLabel.style.textOverflow=TextOverflow.Ellipsis;
            phaseLabel.style.flexShrink=1;
            readout.Add(phaseLabel);
            opponentLabel=new Label();
            opponentLabel.style.fontSize=10;
            opponentLabel.style.flexShrink=0;
            opponentLabel.style.color=(Color)new Color32(233,168,140,255);
            readout.Add(opponentLabel);
            planBar.Add(readout);
            var row=new VisualElement();
            row.style.marginTop=4;
            row.style.flexDirection=FlexDirection.Row;
            planBar.Add(row);
            Button Choice(string key,string label,string tip,System.Action callback)
            {
                var button=new Button(callback){name=key,text=label,tooltip=tip};
                button.AddToClassList("town-action");
                button.style.unityFontStyleAndWeight=FontStyle.Bold;
                button.style.fontSize=11;
                button.style.marginLeft=button.style.marginRight=2;
                button.style.paddingLeft=button.style.paddingRight=1;
                button.style.paddingTop=button.style.paddingBottom=2;
                button.style.flexGrow=1;
                button.style.flexBasis=0;
                button.style.minHeight=25;
                row.Add(button);
                return button;
            }
            for(int i=0;i<planButtons.Length;i++)
            {
                FieldPlan order=(FieldPlan)i;
                string help=order switch
                {
                    FieldPlan.CentrePush=>"集中火力攻击中路，等前锋接战后投入预备队。",
                    FieldPlan.Counter=>"稳住前线，先射击。敌军逼近时反击，久候无果则前压。",
                    FieldPlan.Automatic=>"统帅根据前线兵力和侧翼威胁选择战法。单独下令的部队仍听原令。",
                    _=>"步兵正面牵制，机动部队从指定侧翼绕入敌后。需要骑兵或装甲部队。"
                };
                planButtons[i]=Choice("field-plan-"+order,RtsFieldBattleSim.PlanName(order),help,()=>
                {
                    var sim=commandView?.Sim;
                    if(sim!=null && sim.OrderPlan(order))previewUntil=sim.Elapsed+3.5f;
                });
            }
            routeBtn=Choice("field-route-toggle","路线 · 自动",
                "自动在部署、暂停及下令后短暂显示。蓝色表示战线，金色表示突击，虚线表示火力，圆环表示预备队。",
                ()=>routeMode=(RouteMode)(((int)routeMode+1)%3));
            Root.Add(planBar);
        }

        void ClosePlans()
        {
            Visible(planBar,false);
            Visible(fieldOrders,false);
            routeStrokes.Clear();
        }

        void UpdatePlanBar(TownBattlefieldView battle)
        {
            var sim=battle.Sim;
            if(!sim.CanPlan(FieldPlan.Automatic)){ClosePlans();return;}
            Visible(planBar,true);
            planBar.style.bottom=battle.SelectedUnitId>=0?201:sim.Era==RtsBattleEra.Classic?17:77;
            phaseLabel.text=sim.PlayerAiAutoControl && sim.Plan(0)!=FieldPlan.Automatic?
                $"我军   {sim.AttackerPlan}  /  {sim.StageName(0)}     {sim.PlanReason(0)}":"我军   手动指挥";
            opponentLabel.text=$"对手   {sim.DefenderPlan}";
            for(int i=0;i<planButtons.Length;i++)
            {
                var b=planButtons[i];
                var order=(FieldPlan)i;
                bool supported=sim.CanPlan(order);
                if(b.enabledSelf!=supported)b.SetEnabled(supported);
                bool selected=sim.PlayerAiAutoControl && sim.RequestedPlan==order;
                b.style.backgroundColor=selected?(Color)new Color32(126,78,29,255):(Color)new Color32(47,44,36,255);
                b.style.color=!supported?(Color)new Color32(139,132,115,255):selected?
                    (Color)new Color32(255,242,191,255):(Color)new Color32(235,217,186,255);
                SetBorder(b,1,selected?(Color)new Color32(255,203,101,255):(Color)new Color32(108,87,53,255));
            }
            routeBtn.text=routeMode switch { RouteMode.Off=>"路线 · 关",RouteMode.Always=>"路线 · 常显",_=>"路线 · 自动" };
        }

        // Project the simulation's metre coordinates on the same wrapped
        // planet as the troops. Draw beneath the controls and never pick input.
        internal void ProjectOrders(TownBattlefieldView battle,FlatScrollNavigator nav,Camera camera)
        {
            EnsureBattleHud();
            if(commandView!=battle)
            {
                routeMode=RouteMode.Auto;
                previewUntil=2.5f;
            }
            routeStrokes.Clear();
            var sim=battle.Sim;
            if(!camera || Root.panel==null || !sim.CanPlan(FieldPlan.Automatic) || routeMode==RouteMode.Off ||
                routeMode==RouteMode.Auto && !battle.Paused && sim.Elapsed>=previewUntil)
            {Visible(fieldOrders,false);return;}
            bool Project(float x,float z,out Vector2 pos)
            {
                pos=default;
                if(!nav.TryTownSurface(battle.OffsetMetres(x,z),out var ground,out _))return false;
                var screen=camera.WorldToScreenPoint(ground);
                if(screen.z<=0)return false;
                pos=Local(screen);
                return Mathf.Abs(pos.x)<Root.layout.width*5 && Mathf.Abs(pos.y)<Root.layout.height*5;
            }
            foreach(var u in sim.Units)
            {
                if(u.Side!=0 || !u.IsCombatCapable)continue;
                RouteStroke stroke=default;
                if(!Project(u.X,u.Z,out stroke.A))continue;
                stroke.Selected=u.UnitId==battle.SelectedUnitId;
                if(u.HasManualMoveOrder || u.ManualTargetUnitId>=0)
                {
                    var target=u.ManualTargetUnitId>=0?sim.FindUnit(u.ManualTargetUnitId):null;
                    if(!Project(target?.X??u.TargetX,target?.Z??u.TargetZ,out stroke.B))continue;
                    stroke.Task=target!=null?FieldTask.Fire:FieldTask.Pin;
                    stroke.Segments=1;
                }
                else
                {
                    if(!sim.PlayerAiAutoControl || !u.HasObjective)continue;
                    stroke.Task=u.Mission;
                    stroke.Segments=sim.Waypoints(u,out float x2,out float z2,out float x3,out float z3);
                    if(!Project(u.ObjectiveX,u.ObjectiveZ,out stroke.B) ||
                        stroke.Segments>=2 && !Project(x2,z2,out stroke.C) ||
                        stroke.Segments==3 && !Project(x3,z3,out stroke.D))continue;
                }
                routeStrokes.Add(stroke);
            }
            Visible(fieldOrders,routeStrokes.Count>0);
            if(routeStrokes.Count>0)fieldOrders.MarkDirtyRepaint();
        }

        void PaintOrders(MeshGenerationContext ctx)
        {
            var pen=ctx.painter2D;
            var edge=(Color)new Color32(23,24,19,175);
            Vector2 Normal(Vector2 delta)=>new Vector2(-delta.y,delta.x);
            void Line(Vector2 a,Vector2 b,bool dash,Color tint,float w)
            {
                pen.BeginPath();
                pen.strokeColor=tint;
                pen.lineWidth=w;
                if(!dash){pen.MoveTo(a);pen.LineTo(b);}
                else
                {
                    float d=(b-a).magnitude;
                    var v=(b-a).normalized;
                    for(float t=0;t<d;t+=12)
                    {
                        pen.MoveTo(a+v*t);
                        pen.LineTo(a+v*Mathf.Min(t+6,d));
                    }
                }
                pen.Stroke();
            }
            void Corner(Vector2 a,Vector2 b,Vector2 c,Color shade,float width)
            {
                pen.lineWidth=width;
                pen.strokeColor=shade;
                pen.BeginPath();
                pen.MoveTo(a);
                pen.QuadraticCurveTo(b,c);
                pen.Stroke();
            }
            foreach(var r in routeStrokes)
            {
                var tint=r.Task switch
                {
                    FieldTask.Brace or FieldTask.Pin=>(Color)new Color32(139,222,248,228),
                    FieldTask.Fire=>(Color)new Color32(255,217,160,195),
                    FieldTask.Reserve=>(Color)new Color32(175,235,198,240),
                    _=>(Color)new Color32(255,203,94,247)
                };
                float width=r.Selected?4:r.Task==FieldTask.Fire?1.7f:3;
                if(r.Task is FieldTask.Reserve or FieldTask.Brace)
                {
                    for(int k=0;k<2;k++)
                    {
                        pen.lineWidth=width+2-2*k;
                        pen.strokeColor=k==0?edge:tint;
                        pen.BeginPath();
                        if(r.Task==FieldTask.Reserve)pen.Arc(r.A,17,Angle.Degrees(0),Angle.Degrees(360));
                        else
                        {
                            pen.MoveTo(r.A+new Vector2(-12,-16));
                            pen.LineTo(r.A+new Vector2(16,-16));
                            pen.LineTo(r.A+new Vector2(16,16));
                            pen.LineTo(r.A+new Vector2(-12,16));
                        }
                        pen.Stroke();
                    }
                    continue;
                }
                for(int j=0;j<r.Segments;j++)
                {
                    var a=j==0?r.A:j==1?r.B:r.C;
                    var b=j==0?r.B:j==1?r.C:r.D;
                    float dist=(b-a).magnitude;
                    if(dist<4)continue;
                    var dir=(b-a)/dist;
                    bool last=j==r.Segments-1;
                    if(last && j==0 && dist<34)continue;
                    var next=j==0?r.C:r.D;
                    var lastBend=b;
                    if(j==0)a+=dir*Mathf.Min(16,dist*.24f);
                    else a+=dir*Mathf.Min(25,dist*.26f);
                    if(last)b-=dir*Mathf.Min(14,dist*.15f);
                    else
                    {
                        b-=dir*Mathf.Min(25,dist*.26f);
                        var turn=lastBend+Vector2.ClampMagnitude((next-lastBend)*.26f,25);
                        Corner(b,lastBend,turn,edge,width+2);
                        Corner(b,lastBend,turn,tint,width);
                    }
                    bool fire=r.Task==FieldTask.Fire;
                    var end=last?b-dir*6:b;
                    Line(a,end,fire,edge,width+2);
                    Line(a,end,fire,tint,width);
                    if(!last)continue;
                    Vector2 right=Normal(dir)*(fire?4.5f:7);
                    pen.BeginPath();
                    pen.MoveTo(b+dir*2);pen.LineTo(b-dir*12+right);
                    pen.LineTo(b-dir*7);pen.LineTo(b-dir*12-right);
                    pen.ClosePath();
                    pen.fillColor=tint;pen.Fill();
                    pen.strokeColor=edge;pen.lineWidth=1;pen.Stroke();
                }
            }
        }
    }
}
