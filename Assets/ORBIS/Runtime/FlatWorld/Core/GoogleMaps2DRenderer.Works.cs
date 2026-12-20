using System;

namespace Orbis.Flat
{
    public sealed partial class GoogleMaps2DRenderer
    {
        sealed partial class Paper
        {
            // The new district can extend beyond today's accepted road graph.
            // Use the same future survey and its actual dry area as the globe.
            bool MayGrade(int x,int y)
            {
                var field=map.layout.GradingField;
                if(field==null)return false;
                var p=view.Ground(x+.5,y+.5);
                var land=map.layout.GradingSurface;
                return land==null?!field.IsBlocked(p):field.Inside(p) &&
                    !land.IsWater(p.X,p.Y) && !land.IsSteep(p.X,p.Y);
            }

            void GradedLand()
            {
                foreach(var pad in map.layout.UpgradeBlocks)
                {
                    int stage=map.layout.UpgradeGrading-pad.Start+1;
                    if(stage<1)continue;
                    int colour=pad.Paved?0xDED3C1:0xE7D7B9;
                    Fill(pad.Face,colour,Math.Min(3,stage)*(Analytical?.12:.29),grading:true);
                }
            }

            // Draw only the constructed length. The marks on the active
            // end are barricades, not junctions, lanes or an open crossing.
            void RoadWorks(bool decks)
            {
                foreach(var road in map.layout.UpgradeRoads)
                {
                    if(road.Bridge!=decks)continue;
                    var a=road.A;
                    var b=road.GradedEnd;
                    double half=Math.Max(.74*design,road.HalfWidth*scale*.87);
                    double alpha=Analytical?.46:.94;
                    Line(a,b,half,road.Bridge?0x958679:0xC49F77,alpha);
                    Line(a,b,half*.76,Mix(0xE5C18C,0xE6DCCB,road.Progress*.01),alpha);
                    if(half<1.85*design)continue;
                    var u=(road.B-road.A).Normalized;
                    var shift=u.Perp*(half*.82/scale);
                    if(road.Kind==StreetClass.Rail)
                    {
                        var rail=shift*.63;
                        if(road.Progress>=34)
                            Line(a,b,half*.8,0x947D63,alpha*.82,4.5*design);
                        if(road.Progress>=67)
                        {
                            var laid=CityPoint.Lerp(a,b,Math.Min(1,road.SteelFraction));
                            Line(a-rail,laid-rail,.48*design,0x766E64,alpha);
                            Line(a+rail,laid+rail,.48*design,0x766E64,alpha);
                        }
                    }
                    else if(road.Bridge)
                    {
                        Line(a-shift,b-shift,.43*design,0x776956,alpha);
                        Line(a+shift,b+shift,.43*design,0x776956,alpha);
                    }
                    else
                        Line(a,b,.42*design,0xA5815E,alpha,6.3*design);
                    Line(b-shift,b+shift,.84*design,0xB86F36,alpha);
                    Line(b-shift,b+shift,.62*design,0xFFEDD1,alpha,3.5*design);
                }
            }

            // A foundation, frame and partial roof have different silhouettes
            // at lot scale. Reverse the mass and expose rubble for demolition.
            void Worksite(CityBuilding b,int phase,double alpha)
            {
                int level=b.Demolishing?4-phase:phase;
                int beam=b.Demolishing?0x9D614F:b.Storeys>=4?0x7A858B:0xAA7952;
                int fill=level switch {1=>0xD8BEA0,2=>0xE8D7B9,_=>0xE1DED5};
                if(b.Demolishing)fill=Mix(fill,0xC3886A,.45);
                double lift=design*(.2+Math.Min(4.8,Math.Sqrt(Math.Max(1,b.Storeys))*.51)*level/3);
                Fill(b.Footprint,0x6E716D,alpha*.21,lift*.64,lift);
                Fill(b.Footprint,fill,alpha);
                if(Math.Min(b.Width,b.Depth)*LogicalScale<4)return;
                Border(b.Footprint,.46*design,beam,alpha*.9);
                var corners=b.Footprint;
                if(corners.Length!=4 || Math.Min(b.Width,b.Depth)*LogicalScale<7)return;
                CityPoint At(double u,double v)=>corners[0]+(corners[1]-corners[0])*u+(corners[3]-corners[0])*v;
                if(level==3)
                    Fill(new[]{At(.08,.09),At(.92,.09),At(.92,.61),At(.08,.61)},0xF4F0E7,alpha);
                double thickness=design*Math.Clamp(Math.Min(b.Width,b.Depth)*LogicalScale*.016,.4,1.05);
                if(level==1)
                {
                    Line(At(.14,.25),At(.86,.25),thickness,0xF9E5C5,alpha);
                    Line(At(.14,.75),At(.86,.75),thickness,0xF9E5C5,alpha);
                }
                else
                {
                    for(int i=1;i<=3;i++)
                        Line(At(i*.25,level==2?.08:.61),At(i*.25,.92),thickness,beam,alpha*.85);
                    Line(At(.07,.61),At(.93,.61),thickness,beam,alpha*.85);
                }
                if(b.Demolishing)
                {
                    Line(At(.13,.84),At(.41,.58),thickness*1.6,beam,alpha);
                    Line(At(.55,.65),At(.8,.82),thickness*1.5,0xB37958,alpha);
                }
            }
        }
    }
}
