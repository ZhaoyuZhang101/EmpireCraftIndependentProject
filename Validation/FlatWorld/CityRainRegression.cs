using System;
using Orbis.Flat;
internal static class CityRainRegression
{
    public static void Run()
    {
        int checks=0, umbrellas=0, clear=0;
        void Require(bool value,string message)
        {
            checks++;
            if(!value)throw new InvalidOperationException(message);
        }
        var storm=new CityRainSession();
        storm.Advance(.24999f,1); Require(!storm.Active,"premature start");
        storm.Advance(.25f,0); Require(storm.Active,"missed exact onset");
        storm.Advance(.10f,7.999); Require(storm.Active,"early release");
        storm.Advance(0,0); Require(storm.Active,"pause advanced shelter");
        storm.Advance(.10001f,.01); Require(storm.Active,"false release");
        storm.Advance(.1f,7.999); Require(storm.Active,"dry time was cumulative");
        storm.Advance(.10f,.001); Require(!storm.Active,"eight seconds");
        for(int f=0;f<480;f++)storm.Advance(.2f,1.0/60);
        Require(!storm.Active,"hysteresis restarted");
        storm.Advance(.7f,.1);
        for(int f=0;f<3600;f++)
        {
            storm.Advance(f%9==0?0:.101f+(f%101)*.008f,1.0/60);
            Require(storm.Active,"jitter");
        }
        for(int f=1;f<=480;f++)
        {
            storm.Advance(.05f,1.0/60);
            Require(storm.Active==(f<480),"release frame "+f);
        }
        for(uint id=0;id<100000;id++)
        {
            var p=new CitizenRainPreference(id,false);
            var q=new CitizenRainPreference(id,false);
            var h=new CitizenRainPreference(id,true);
            Require(!h.Umbrella && h.HandsFree,"working hands");
            Require(q.Umbrella==p.Umbrella && p.Pattern==q.Pattern,"different on re-entry");
            Require(p.Pattern<6 && p.Colour<4,"invalid fabric variant");
            if(p.Umbrella){umbrellas++;if(p.Pattern==5)clear++;}
        }
        Require(umbrellas>25000 && umbrellas<80000 && clear>1000,"wardrobe distribution");
        Console.WriteLine($"CityRain PASS {checks:n0} checks, 100000 IDs, {umbrellas} umbrellas, {clear} clear canopies");
    }
}
