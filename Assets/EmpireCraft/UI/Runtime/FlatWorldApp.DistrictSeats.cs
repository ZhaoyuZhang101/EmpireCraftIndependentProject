using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    public sealed partial class FlatWorldApp
    {
        // Province selection reveals the physical seats within this holding.
        // It does not add duplicate place names or capture the map's pointer.
        sealed class DistrictMarks : VisualElement
        {
            readonly (Vector2 Point,bool Capital,bool Selected)[] visibleSeats =
                new (Vector2,bool,bool)[1+ProvinceSettlementSystem.DependencyLimit];
            public int Count { get; private set; }
            public int Selected { get; private set; }=-1;
            int next;
            bool changed;
            public DistrictMarks()
            {
                name="ecDistrictSeats";
                pickingMode=PickingMode.Ignore;
                style.position=Position.Absolute;
                style.left=style.right=style.top=style.bottom=0;
                generateVisualContent+=Draw;
            }
            public void AddSeat(Vector2 point,bool capital,bool picked,int key)
            {
                if(next>=visibleSeats.Length)return;
                if(picked)Selected=key;
                var old=visibleSeats[next];
                if(next>=Count || old.Capital!=capital || old.Selected!=picked ||
                    (old.Point-point).sqrMagnitude>.0025f)
                {
                    visibleSeats[next]=(point,capital,picked);
                    changed=true;
                }
                next++;
            }
            public void Finish()
            {
                if(next!=Count || changed)MarkDirtyRepaint();
                Count=next;
                next=0;
                changed=false;
                if(Count==0)Selected=int.MinValue;
            }
            public void Begin() => Selected=int.MinValue;

            void Draw(MeshGenerationContext context)
            {
                var pen=context.painter2D;
                Color keyline=new Color32(67,44,27,255);
                Color paper=new Color32(255,244,206,255);
                Color seal=new Color32(163,50,30,255);
                for(int i=0;i<Count;i++)
                {
                    var (p,capital,picked)=visibleSeats[i];
                    float radius=capital ? 8f : 4.25f;
                    if(picked)
                    {
                        pen.BeginPath();
                        pen.Arc(p,radius+3.3f,Angle.Degrees(0),Angle.Degrees(360));
                        pen.lineWidth=3.4f;pen.strokeColor=paper;pen.Stroke();
                        pen.lineWidth=1.65f;pen.strokeColor=seal;pen.Stroke();
                    }
                    pen.BeginPath();
                    if(capital)
                    {
                        for(int j=0;j<10;j++)
                        {
                            float a=j*(Mathf.PI/5f);
                            var v=p+new Vector2(Mathf.Sin(a),-Mathf.Cos(a))*(j%2==0?radius:radius*.49f);
                            if(j==0)pen.MoveTo(v);else pen.LineTo(v);
                        }
                        pen.ClosePath();
                    }
                    else pen.Arc(p,radius,Angle.Degrees(0),Angle.Degrees(360));
                    pen.fillColor=capital ? new Color32(252,187,69,255) : paper;
                    pen.Fill();
                    pen.strokeColor=keyline;pen.lineWidth=1.65f;pen.Stroke();
                    if(!capital)
                    {
                        pen.BeginPath();
                        pen.Arc(p,1.65f,Angle.Degrees(0),Angle.Degrees(360));
                        pen.fillColor=picked ? seal : keyline;pen.Fill();
                    }
                }
            }
        }

        City districtSelection;
        int districtPickedId;
        DistrictMarks districtMarks;

        void UpdateDistrictMarks(EmpireWorld world)
        {
            var seat=districtSelection;
            if(world==null || !parchmentVisible || parchmentTheme!=ParchmentTheme.NaturalProvinces ||
                !map.ShowsCk3Atlas || map.InSettlementDetail || !navigation || !viewCamera ||
                aw3LabelLayer==null || townDemo==null || parchmentTile<0 ||
                seat?.Alive!=true || seat.World!=world || navigation.PixelsPerTile<9 ||
                navigation.PixelsPerTile*navigation.GroundMetre>.72f ||
                Screen.width==0 || Screen.height==0)
            {
                if(districtMarks?.Count>0)districtMarks.Finish();
                return;
            }
            if(districtMarks==null || districtMarks.parent!=aw3LabelLayer)
                aw3LabelLayer.Add(districtMarks=new DistrictMarks());
            districtMarks.Begin();
            var rect=root.ChangeCoordinatesTo(aw3LabelLayer,root.contentRect);
            void Add(TownSite site)
            {
                if(site==null || site.City!=seat || !navigation.TryProjectLocationToScreen(site.Location,out var screen) ||
                    !viewCamera.pixelRect.Contains(screen))return;
                var at=new Vector2(rect.xMin+rect.width*screen.x/Screen.width,rect.yMax-rect.height*screen.y/Screen.height);
                districtMarks.AddSeat(at,!site.Village,world.Map.NaturalProvinces.ProvinceAt(site.Tile)==districtPickedId,site.Key);
            }
            Add(townDemo.FindSiteForCity(seat.Id));
            foreach(var village in RuralSettlementSystem.InCityShared(seat))
                if(!village.cleared && !village.fort)Add(townDemo.FindSiteForRural(village.id));
            districtMarks.Finish();
        }
    }
}
