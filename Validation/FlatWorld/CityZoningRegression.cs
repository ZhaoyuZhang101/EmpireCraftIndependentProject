using System;
using System.Linq;
using System.IO;
using Orbis.Flat;

internal static class CityZoningRegression
{
    sealed class Delta:ICityGroundLimits
    {
        public bool IsWater(double x,double y)=>Math.Abs(y-400-46*Math.Sin(x/190))<42;
        public bool IsSteep(double x,double y)=>x<-925 && y>70;
        public bool StopRoad(double x,double y)=>IsSteep(x,y);
    }
    static int checkedCount;
    static void Test(bool ok,string why)
    {
        checkedCount++;
        if(!ok)throw new InvalidOperationException(why);
    }

    static CityGrowth Make(int stage)
    {
        var s=new CitySite {Terrain=new Delta(),HalfExtent=3600,Seed=8521};
        s.AddTrunks(-.37,.88,2.6,-1.55);
        var city=new CityGrowth(CityChronicle.Preview(s,MetropolitanStyle.Manhattan));
        foreach(var (era,pop) in CityChronicle.Plan(stage))city.Grow(era,pop);
        return city;
    }

    static CityDistrictPlan Reload(CityDistrictPlan plan)
    {
        using var bytes=new MemoryStream();
        using var writer=new BinaryWriter(bytes);
        plan.Write(writer);
        bytes.Position=0;
        using var reader=new BinaryReader(bytes);
        var back=CityDistrictPlan.Read(reader);
        Test(bytes.Position==bytes.Length && back.Signature==plan.Signature,"district save");
        using var reencoded=new MemoryStream();
        using(var output=new BinaryWriter(reencoded))back.Write(output);
        Test(bytes.ToArray().SequenceEqual(reencoded.ToArray()),"district bytes changed on reload");
        return back;
    }
    static void CheckSmokeSources()
    {
        // Three adjoining plots share a 90 m cell. Two warehouse lots
        // must not hide the loss of the only operating factory.
        var city=new CityGrowth(new CitySite{Terrain=new Delta(),HalfExtent=900}){Era=5};
        var layout=new CityLayout();
        for(int i=0;i<3;i++)
        {
            var centre=new CityPoint(195+30*i,210);
            layout.Lots.Add(new CityLot{Zone=CityZone.Industry,
                Outline=CityGeometry.Quad(centre,new CityPoint(1,0),12,20).ToList()});
        }
        byte Level()=>ZoningAndLandValueEngine.Survey(city,layout).Parcels[0].Pollution;
        byte empty=Level();
        var plant=new CityBuilding{Centre=new CityPoint(195,210),Kind=CityBuildingKind.Warehouse,Storeys=2};
        layout.Lots[0].Buildings.Add(plant);
        byte store=Level();
        plant.Kind=CityBuildingKind.Factory;
        byte factory=Level();
        plant.Construction=1;
        Test(Level()==empty,"an unopened factory emitted pollution");
        plant.DistrictWorks=true;
        Test(Level()==factory,"an existing factory stopped emitting before its replacement opened");
        plant.Construction=0;plant.DistrictWorks=false;
        Test(empty<store && store<factory,"empty land or warehouse emitted as much as an operating factory");
        for(int i=1;i<=2;i++)layout.Lots[i].Buildings.Add(new CityBuilding
            {Centre=new CityPoint(195+30*i,210),Kind=CityBuildingKind.Warehouse,Storeys=2});
        byte mixed=Level();
        plant.Kind=CityBuildingKind.Midrise;plant.Storeys=6;
        byte cleared=Level();
        Test(mixed>cleared && cleared>store,"warehouse traffic or operating stacks lost in a shared cell");
        Console.WriteLine($"Industrial pollution empty={empty} warehouse={store} factory={factory} mixed={mixed} cleared={cleared}");
    }

    static void FixedCensus(CityGrowth city,ZoningAndLandValueEngine original,CityPoint core,CityPoint industry)
    {
        int census=city.Population;
        var start=CityDistrictPlan.Empty;
        var noWorkers=ZoningAndLandValueEngine.Survey(city,CityLayout.Build(city),start,true);
        Test(noWorkers.Building==0 && noWorkers.Relocated==0 && noWorkers.Enhanced==0,
            "no automatic redevelopment or factory transfers before the first shift");
        var pending=CityDistrictPlan.Empty.BeginRenewal();
        var first=pending.Advance(60.625);
        var half=Reload(first).Advance(19.375);
        Test(pending.Pending && first.Pending && half.Pending && first.Count==0,
            "automatic construction lost without a painted zone");
        Test(first.AutomaticWork==60.625 && half.AutomaticWork==80,"automatic labour lost across save");
        Test(pending.Advance(80).Signature==half.Signature,"different work across save");
        using(var bad=new MemoryStream())
        {
            using var output=new BinaryWriter(bad);
            using var input=new BinaryReader(bad);
            foreach(var value in new[]{double.NaN,double.NegativeInfinity,-1,160.1})
            {
                bad.Position=0;
                output.Write(CityDistrictPlan.RenewalHeader);output.Write(value);output.Write((byte)0);
                bad.Position=0;
                bool invalid=false;
                try{CityDistrictPlan.Read(input);}catch(InvalidDataException){invalid=true;}
                Test(invalid,"corrupt automatic work ledger was accepted");
            }
        }
        var work=ZoningAndLandValueEngine.Survey(city,CityLayout.Build(city),half,true);
        var done=Reload(half.Advance(230));
        var after=ZoningAndLandValueEngine.Survey(city,CityLayout.Build(city),done,true);
        Test(!done.Pending && done.AutomaticWork==160 && done.BeginRenewal().Signature==done.Signature,"finished programme restarted");
        Test(city.Population==census && work.Building>0 && work.Building<after.Enhanced &&
            work.Enhanced>0 && work.Enhanced<after.Enhanced && after.Building==0 && after.Enhanced>0,
            "fixed census leaves projects permanently scaffolded");
        int Units(ZoningAndLandValueEngine survey)=>survey.Parcels.Sum(p=>p.Lot.Buildings.Count(b=>b.Kind==CityBuildingKind.Factory));
        Test(Units(work)==Units(original) && Units(after)==Units(work),"industrial capacity changed in transition");
        var manual=first.Assign(core,200,DistrictPolicy.Finance);
        var queue=Reload(manual.Advance(155.5));
        Test(queue.AutomaticWork==first.AutomaticWork && queue[0].Work==155.5,"two orders spent the same shift");
        Test(queue.Advance(14.5).AutomaticWork==first.AutomaticWork+10,"shift remainder lost");
        Test(queue.Assign(core,200,DistrictPolicy.Inherit).AutomaticWork==first.AutomaticWork,"cancellation erased unrelated works");
        var freeze=CityDistrictPlan.Empty.Assign(core,400,DistrictPolicy.Historic);
        var critical=ZoningAndLandValueEngine.Survey(city,CityLayout.Build(city),freeze.Advance(60),true);
        Test(critical.Building>0 && critical.Enhanced==0,"instant historic roof change");
        var moving=CityDistrictPlan.Empty.Assign(industry,465,DistrictPolicy.Relocate);
        var underway=ZoningAndLandValueEngine.Survey(city,CityLayout.Build(city),moving.Advance(60),true);
        var moved=ZoningAndLandValueEngine.Survey(city,CityLayout.Build(city),moving.Advance(160),true);
        int newPlants=0,cleared=0;
        bool cleaner=false,smokier=false;
        for(int i=0;i<original.Parcels.Length;i++)
        {
            var old=original.Parcels[i];
            var now=moved.Parcels[i];
            for(int j=0;j<old.Lot.Buildings.Count;j++)
            {
                var pre=old.Lot.Buildings[j];
                var post=now.Lot.Buildings[j];
                Test(pre.Centre.Equals(post.Centre) && pre.Width==post.Width && pre.Depth==post.Depth,"replot moved a frontage");
                if(pre.Kind==post.Kind || pre.Kind!=CityBuildingKind.Factory && post.Kind!=CityBuildingKind.Factory)continue;
                Test(underway.Parcels[i].Pollution==old.Pollution,"pollution changed before the transfer");
                if(post.Kind==CityBuildingKind.Factory){newPlants++;smokier|=now.Pollution>old.Pollution;}
                else {cleared++;cleaner|=now.Pollution<old.Pollution;}
                Console.WriteLine($"Plant site {i} {pre.Kind} to {post.Kind} pollution {old.Pollution} to {now.Pollution}");
            }
        }
        Test(underway.Relocated==0 && underway.Building>=2*moved.Relocated && Units(underway)==Units(moved),"missing receiving site");
        Test(newPlants==moved.Relocated && newPlants==cleared && cleared>0,"plant moved more than once");
        Test(moved.Parcels.Zip(original.Parcels,(a,b)=>a.Pollution<b.Pollution).Any(v=>v),"relocation left old smokestack pollution behind");
        Test(cleaner && smokier,"pollution did not move from the old factory to the receiving site");
        Console.WriteLine($"Fixed census {census} half-built={work.Building} renewed={after.Enhanced} relocated={newPlants} receivers={underway.Building}");
    }
    static void CheckReassignment(CityGrowth city,CityPoint centre,CityDistrictPlan finish,ZoningAndLandValueEngine high)
    {
        // Work in the existing neighbourhood must survive a policy change.
        CityBuilding[] Buildings(CityDistrictPlan plan)=>
            ZoningAndLandValueEngine.Survey(city,CityLayout.Build(city),plan,true).Parcels
                .SelectMany(p=>p.Lot.Buildings).ToArray();
        var before=high.Parcels.SelectMany(p=>p.Lot.Buildings).ToArray();
        string Shape(CityBuilding b)=>$"{b.Kind}/{b.Storeys}/{b.Construction}";
        var pending=CityDistrictPlan.Empty.Assign(centre,260,DistrictPolicy.Finance);
        double left=0;
        int wood=0,stone=0;
        bool Pay(int w,int s)
        {
            if(wood<w || stone<s)return false;
            wood-=w;stone-=s;return true;
        }
        var frozen=pending.Build(240,ref left,Pay,out double idle);
        Test(ReferenceEquals(frozen,pending) && idle==0 && left==0,"unfunded district");
        wood=2;
        var first=frozen.Build(3.875,ref left,Pay,out double firstDays);
        Test(firstDays==3.875 && left==firstDays && wood==0 && ReferenceEquals(first,pending),"first material receipt");
        first=Reload(first.Advance(left));
        left=0;
        var stopped=first.Build(200,ref left,Pay,out double nextDays);
        Test(firstDays+nextDays==40 && stopped.CurrentWork==40 && left==0,"insufficient stone did not stop at delivery boundary");
        wood=4;stone=4;
        for(int frame=0;frame<997;frame++)stopped=stopped.Build(120.0/997,ref left,Pay,out _);
        Test(!stopped.Pending && left==0 && wood==1 && stone==1 && stopped.Signature==finish.Signature,
            "district batching or shift costs changed");
        var lift=Reload(finish.Assign(centre,260,DistrictPolicy.Inherit));
        Test(lift.Count==0 && !lift.Pending,"retired policy is still live");
        Test(Buildings(lift).Select(Shape).SequenceEqual(before.Select(Shape)),"lifting a financial rule demolished paid buildings");
        var replace=Reload(finish.Assign(centre,260,DistrictPolicy.Historic));
        Test(Buildings(replace).Select(Shape).SequenceEqual(before.Select(Shape)),"unfunded rezoning changed existing heights");
        var middle=Buildings(replace.Advance(50));
        var after=Buildings(replace.Advance(160));
        int cut=0;
        for(int i=0;i<middle.Length;i++)
            if(before[i].Storeys>4 && after[i].Storeys==4)
            {
                Test(middle[i].DistrictWorks && middle[i].Construction>0,"a former tower changed without builders");
                cut++;
            }
        Test(cut>0,"historic rule did not commission retrofits");
        var part=CityDistrictPlan.Empty.Assign(centre,260,DistrictPolicy.Finance).Advance(22.5);
        var cancel=Reload(part.Assign(centre,260,DistrictPolicy.Inherit));
        Test(Buildings(part).Select(Shape).SequenceEqual(Buildings(cancel).Select(Shape)),
            "a partly erected shell vanished on cancellation");
        var safe=Buildings(cancel.Advance(160));
        Test(!safe.Any(b=>b.Construction>0),"retired scaffold never made safe");
        var auto=CityDistrictPlan.Empty.BeginRenewal().Advance(160);
        Test(Buildings(auto).Select(Shape).SequenceEqual(Buildings(auto.Assign(centre,260,DistrictPolicy.Finance)).Select(Shape)),
            "assignment undid delivered automatic works");
        // The jurisdiction display may change immediately. A second,
        // offset circle has no physical effect until its own deliveries.
        var offset=centre+new CityPoint(30,0);
        var overlap=Reload(finish.Assign(offset,260,DistrictPolicy.Historic));
        Test(overlap.At(centre).Policy==DistrictPolicy.Historic,"new jurisdiction not shown");
        Test(Buildings(overlap).Select(Shape).SequenceEqual(before.Select(Shape)),
            "an unpaid overlapping policy erased completed offices");
        var funded=Reload(overlap.Advance(160));
        var lower=Buildings(funded);
        Test(lower.Zip(before,(a,b)=>a.Storeys==4 && b.Storeys>4).Any(v=>v),"overlapping work was never performed");
        var withdrawn=Reload(funded.Assign(offset,260,DistrictPolicy.Inherit));
        Test(withdrawn.At(centre).Policy==DistrictPolicy.Finance &&
            Buildings(withdrawn).Select(Shape).SequenceEqual(lower.Select(Shape)),
            "ending an overlapping permit reordered the signed works");
        var retired=Reload(withdrawn.Assign(centre,260,DistrictPolicy.Inherit));
        Test(retired.Count==0 && Buildings(retired).Select(Shape).SequenceEqual(lower.Select(Shape)),
            "reverse withdrawal changed the order of retired permits");
        var issued=finish.BeginRenewal();
        var reserved=high.Parcels.Where(p=>p.District.Policy==DistrictPolicy.Finance)
            .SelectMany(p=>p.Lot.Buildings).ToHashSet();
        for(int days=10;days<=160;days+=10)
        {
            var updated=Reload(issued.Advance(days));
            var houses=Buildings(updated);
            Test(houses.Length==before.Length && !before.Where((b,i)=>reserved.Contains(b) &&
                Shape(b)!=Shape(houses[i])).Any(),"automatic renewal displaced an earlier manual address at day "+days);
            if(days!=60 && days!=160)continue;
            var released=Reload(updated.Assign(centre,260,DistrictPolicy.Inherit));
            Test(Buildings(released).Select(Shape).SequenceEqual(houses.Select(Shape)),
                "active municipal work changed while a prior permit was lifted");
        }
        var issuedAfter=Reload(finish.BeginRenewal().Advance(30).Assign(offset,260,DistrictPolicy.Historic));
        var secondLower=Reload(issuedAfter.Advance(160));
        Test(Buildings(issuedAfter).Select(Shape).SequenceEqual(Buildings(finish.BeginRenewal().Advance(30)).Select(Shape)),
            "queued project displaced the suspended public works");
        Test(Buildings(secondLower).Select(Shape).SequenceEqual(Buildings(Reload(secondLower.Assign(offset,260,DistrictPolicy.Inherit))).Select(Shape)),
            "retiring a permit after municipal work changed the order of delivery");
        // An interrupted automatic job may finish its active shells. It
        // cannot start fresh projects at manually commissioned frontages.
        var concurrent=CityDistrictPlan.Empty.BeginRenewal().Advance(40)
            .Assign(centre,260,DistrictPolicy.Finance).Advance(160);
        var approved=Buildings(concurrent);
        var late=Buildings(Reload(concurrent.Advance(120)));
        var started=Buildings(CityDistrictPlan.Empty.BeginRenewal().Advance(40));
        int stable=0;
        for(int i=0;i<before.Length;i++)
        {
            if(!reserved.Contains(before[i]) || started[i].Construction!=0)continue;
            stable++;
            Test(Shape(approved[i])==Shape(late[i]),"municipal catch-up rewrote a delivered manual plot");
        }
        Test(stable>0,"missing overlapping municipal frontages");
        byte[] Bytes(CityDistrictPlan p)
        {
            using var stream=new MemoryStream();
            using(var writer=new BinaryWriter(stream))p.Write(writer);
            return stream.ToArray();
        }
        var mixed=Bytes(withdrawn);
        var paused=Bytes(concurrent);
        Test(BitConverter.ToInt32(mixed,0)==CityDistrictPlan.OrderedHeader &&
            BitConverter.ToInt32(paused,0)==CityDistrictPlan.OrderedHeader &&
            BitConverter.ToInt32(Bytes(lift),0)==CityDistrictPlan.HistoricalHeader,"order table version");
        mixed[mixed.Length-4]=200; // archived permit after the last live stamp
        paused[paused.Length-1]=80; // issued in a future municipal shift
        foreach(var invalid in new[]{mixed,paused})
        {
            using var input=new BinaryReader(new MemoryStream(invalid));
            bool rejected=false;
            try{CityDistrictPlan.Read(input);}catch(InvalidDataException){rejected=true;}
            Test(rejected,"invalid permit chronology accepted");
        }
        Console.WriteLine($"Reassignment preserves signed work, {cut} tower retrofits, {stable} interrupted renewal sites");
    }

    public static void Run()
    {
        CheckSmokeSources();
        var city=Make(8);
        var before=CityLayout.Build(city);
        var a=ZoningAndLandValueEngine.Survey(city,before);
        Test(a.Parcels.Length==before.Lots.Count && a.Parcels.Length>100,"parcel linkage");
        Test(a.Parcels.Any(p=>p.Value>=65)&&a.Parcels.Any(p=>p.Value<45),"value range");
        Test(a.Parcels.Any(p=>p.Use==CivicUse.Heritage)&&a.Parcels.Any(p=>p.Use==CivicUse.Office),"zoning mix");
        var home=a.Parcels.Where(p=>p.CanRebuild && p.Use is CivicUse.Homes or CivicUse.Flats)
            .OrderByDescending(p=>p.Value).First();
        var seal=CityDistrictPlan.Empty.Assign(home.Centre,260,DistrictPolicy.Historic);
        var plan=CityDistrictPlan.Empty.Assign(home.Centre,260,DistrictPolicy.Finance);
        var restoring=Reload(plan.Advance(11.75));
        var split=restoring.Advance(2.25).Advance(27.5);
        Test(split.Signature==plan.Advance(41.5).Signature,"offscreen work varied by frame");
        Test(restoring.Signature!=split.Signature && plan.Count==1 && CityDistrictPlan.Empty.Count==0,"snapshot mutation");
        Test(plan.Assign(home.Centre,260,DistrictPolicy.Inherit).Count==0,"failed to lift restriction");
        var finish=Reload(plan.Advance(800));
        var forest=ZoningAndLandValueEngine.Survey(city,CityLayout.Build(city),
            CityDistrictPlan.Empty.Assign(home.Centre,320,DistrictPolicy.Eco).Advance(800));
        var high=ZoningAndLandValueEngine.Survey(city,CityLayout.Build(city),finish,true);
        CheckReassignment(city,home.Centre,finish,high);
        var conserved=ZoningAndLandValueEngine.Survey(city,CityLayout.Build(city),seal.Advance(800),true);
        var mid=ZoningAndLandValueEngine.Survey(city,CityLayout.Build(city),split,true);
        int greener=0,quieter=0,permits=0,highrises=0,protectedCount=0,relocated=0;
        for(int i=0;i<a.Parcels.Length;i++)
        {
            var p=a.Parcels[i];var q=high.Parcels[i];var green=forest.Parcels[i];
            Test(p.Value>=0 && p.Value<=100 && p.Noise>=0 && p.Noise<=100 && p.Pollution>=0 && p.Pollution<=100,"invalid score");
            if((home.Centre-p.Centre).Length<=250 && p.CanRebuild)
            {
                if(green.Green>p.Green && green.Value>p.Value)greener++;
                if(green.Noise<p.Noise)quieter++;
                var preserve=conserved.Parcels[i];
                Test(preserve.Use==CivicUse.Heritage,"historic use");
                if(preserve.Lot.Buildings.Count!=0)protectedCount++;
                foreach(var b in preserve.Lot.Buildings)
                    if(b.Landmark==0 && b.Facility==null && b.ContractIndex<0)Test(b.Storeys<=4,"historic limit");
                if(mid.Parcels[i].Lot.Buildings.Any(b=>b.Construction>0))permits++;
                if(q.Lot.Buildings.Any(b=>b.Storeys>=8))highrises++;
            }
            if(p.Lot.Buildings.Any(b=>b.Landmark!=0))
                Test(q.Lot.Buildings.Any(b=>b.Landmark!=0),"removed landmark");
        }
        var industry=a.Parcels.Where(p=>p.CanRebuild && p.Lot.Buildings.Any(b=>b.Kind==CityBuildingKind.Factory))
            .OrderByDescending(p=>p.Value).First();
        var freight=ZoningAndLandValueEngine.Survey(city,CityLayout.Build(city),
            CityDistrictPlan.Empty.Assign(industry.Centre,465,DistrictPolicy.Relocate).Advance(800),true);
        relocated=freight.Relocated;
        var released=a.Parcels.Where((p,i)=>p.Lot.Buildings.Where((b,j)=>b.Kind==CityBuildingKind.Factory &&
            freight.Parcels[i].Lot.Buildings[j].Kind!=CityBuildingKind.Factory).Any()).ToArray();
        foreach(var parcel in a.Parcels.Where((p,i)=>p.Lot.Buildings.Where((b,j)=>b.Kind!=CityBuildingKind.Factory &&
            freight.Parcels[i].Lot.Buildings[j].Kind==CityBuildingKind.Factory).Any()))
        {
            Test((parcel.Centre-industry.Centre).Length>465,"new plant returned to the restricted district");
            Test(released.Any(source=>{
                double outward=(parcel.Centre-city.Site.Centre).Length-(source.Centre-city.Site.Centre).Length;
                return outward>100 || outward>0 && (parcel.Centre-source.Centre).Length>100 &&
                    parcel.Freight>=67 && parcel.Freight>source.Freight;
            }),"plant moved inward or a constrained waterfront received a worse freight connection");
        }
        int Factories(ZoningAndLandValueEngine roll)=>roll.Parcels.Sum(p=>p.Lot.Buildings.Count(b=>b.Kind==CityBuildingKind.Factory));
        Test(Factories(freight)==Factories(a),"industry vanished without replacement");
        Console.WriteLine($"Zoning parcels={a.Parcels.Length} improved={greener} quieter={quieter} protected={protectedCount} works={permits} towers={highrises} moved={relocated}");
        Test(greener>0 && quieter>0 && permits>0 && highrises>0 && relocated>0 && protectedCount>0,"policy has no physical effect");
        FixedCensus(city,a,home.Centre,industry.Centre);
        var early=Make(2);
        var rural=ZoningAndLandValueEngine.Survey(early,CityLayout.Build(early),finish,true);
        Test(!rural.Parcels.Any(p=>p.Lot.Buildings.Any(b=>b.Kind==CityBuildingKind.Highrise)),"modern model in antiquity");
        Console.WriteLine($"Zoning passed checks={checkedCount}");
    }
}
