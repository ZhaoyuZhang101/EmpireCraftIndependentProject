using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // A holding is a cadastral rectangle. Only the occupied apron and the
    // short walk to its actual street are bare earth. The rest stays in season.
    // The street mesh and the regional chart share these exact coordinates.
    public sealed class CityFarmyard
    {
        public readonly CityPoint[] Rim,Lane;
        public readonly CityPoint Start,End;
        public readonly double Radius;

        internal CityFarmyard(CityGrowth city,CityLayout layout,CityLot lot)
        {
            var home=lot.Buildings[0];
            var u=home.Axis;
            var front=u.Perp*(-1);
            var random=new CityRng(CityRng.Hash(city.Site.Seed,(long)(home.Centre.X*100),(long)(home.Centre.Y*100)));
            bool round=home.Kind==CityBuildingKind.Hut;
            double width=home.Width*.5,depth=home.Depth*.5;
            double exponent=round?.88:.48;
            double Warp(double t)=>Math.Sign(t)*Math.Pow(Math.Abs(t),exponent);
            Rim=new CityPoint[20];
            for(int i=0;i<Rim.Length;i++)
            {
                double a=Math.PI*2*i/Rim.Length;
                double x=Warp(Math.Cos(a))*(width+random.Range(.40,.89));
                double z=Warp(Math.Sin(a))*(depth+random.Range(.42,.91));
                Rim[i]=home.Centre+u*x-front*z;
            }

            // The original generation lane is parallel to the facade. Reject
            // side streets at corners and never cross a grant to chase a road.
            var g=city.Graph;
            double nearest=double.MaxValue;
            foreach(var edge in g.Edges)
            {
                if(!edge.Alive || edge.Bridge || edge.Class==StreetClass.Rail)continue;
                var a=g.PA(edge);var b=g.PB(edge);
                if(Math.Abs(CityPoint.Dot((b-a).Normalized,u))<.9999)continue;
                double d=CityGeometry.SegmentDistance(home.Centre,a,b,out double t);
                double shoulder=g.PavedHalfWidth(edge.Class);
                var foot=CityPoint.Lerp(a,b,t);
                if(d>=nearest || d>depth+shoulder+4.6 || CityPoint.Dot(foot-home.Centre,front)<d*.97)continue;
                nearest=d;
                End=foot+(home.Centre-foot)*((shoulder-.22)/d);
            }
            if(nearest==double.MaxValue)return;

            Start=home.Centre+front*(depth-.35);
            var mid=(Start+End)*.5;
            var route=End-Start;
            Radius=home.VillageWork!=CountryTrade.None?.95:random.Range(.55,.72);
            for(int i=0;i<2;i++)
            {
                if(i>0)Radius=.37;
                var walk=CityGeometry.Quad(mid,route.Normalized,route.Length*.5,Radius);
                if(!CityLayout.OnLand(city,mid,walk) || !CityLayout.GroundOnBank(city,walk) ||
                    city.Site.Interferes(walk))continue;
                bool blocked=false;
                foreach(var other in layout.Lots)
                    if(other!=lot && CityGeometry.ConvexOverlap(walk,other.Outline)){blocked=true;break;}
                if(!blocked){Lane=walk;break;}
            }
        }
    }

    public sealed partial class CityLayout
    {
        Dictionary<CityLot,CityFarmyard> farmyards;
        public CityFarmyard Doorstep(CityLot lot) =>
            farmyards!=null && farmyards.TryGetValue(lot,out var court)?court:null;

        void SurveyFarmyards(CityGrowth city)
        {
            foreach(var lot in Lots)
                if(lot.Zone==CityZone.Tribe && lot.Frontage && lot.Buildings.Count==1)
                    (farmyards??=new Dictionary<CityLot,CityFarmyard>()).Add(lot,new CityFarmyard(city,this,lot));
        }
    }
}
