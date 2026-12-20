using System;
using System.Collections.Generic;
using System.IO;
using Orbis.Flat;

internal static class CityUpgradeRegression
{
    public static void Run()
    {
        int checks=0;
        void Require(bool ok,string reason)
        {
            if(!ok)throw new InvalidOperationException("Upgrade: "+reason);
            checks++;
        }
        var village=new UrbanSurvey(12,1,0,1,570,0,0,CountryTrade.Forest,CityForm.Grid,false);
        var town=new UrbanSurvey(12,1,2,2,980,1,0,CountryTrade.Forest,CityForm.Grid,false);
        var prefecture=new UrbanSurvey(12,1,5,4,1510,2,0,CountryTrade.Forest,CityForm.Grid,false);
        var city=new UrbanSurvey(24,3,16,-1,11371,-1,0,CountryTrade.None,CityForm.Grid,true);
        var work=new CityUpgradeSchedule(village);
        Require(CityUpgradeSchedule.PublicCrewLimit(0,false)==0 &&
            CityUpgradeSchedule.PublicCrewLimit(1500,true)==1,"vacant or rural crew limit");
        Require(CityUpgradeSchedule.PublicCrewLimit(5000,false)==7 &&
            CityUpgradeSchedule.PublicCrewLimit(int.MaxValue,false)==12,"municipal crew budget");
        var payments=new List<(int wood,int stone)>();
        bool Pay(int wood,int stone){payments.Add((wood,stone));return true;}
        work.Request(town);
        Require(work.Pending && work.Built.SamePlan(village) && work.Phase==0,"demand cannot hand over a finished town");
        Require(work.Advance(0,Pay)==0 && payments.Count==0,"idle shift issued goods");
        Require(work.Advance(1000,(w,s)=>false)==0 && work.Phase==0 && !work.Funded,"no supplies should stop the crew");
        double share=work.TotalWork/CityUpgradeSchedule.Steps;
        Require(Math.Abs(work.Advance(share*.75,Pay)-share*.75)<1e-9 &&
            work.Funded && work.Phase==0 && payments.Count==1,"first invoice and fractional work");
        byte[] Encode(CityUpgradeSchedule w)
        {
            using var stream=new MemoryStream();
            using var writer=new BinaryWriter(stream);
            w.Write(writer);writer.Flush();return stream.ToArray();
        }
        CityUpgradeSchedule Decode(byte[] data)
        {
            using var reader=new BinaryReader(new MemoryStream(data));
            return CityUpgradeSchedule.Read(reader);
        }
        // Both early versions omitted the quote. Paid deliveries locate the
        // original price except for a short overlap at the start of a job.
        byte[] Original(double amount,byte paid)
        {
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            void Survey(UrbanSurvey plan)
            {
                w.Write(plan.Seed);w.Write((byte)plan.Era);w.Write((byte)plan.Step);w.Write((sbyte)plan.RuralStage);
                w.Write(plan.Population);w.Write((sbyte)plan.Period);w.Write(plan.Periods);w.Write((sbyte)plan.Trade);
                w.Write((byte)plan.Form);w.Write(plan.Capital);w.Write(plan.Vacant);
            }
            w.Write(CityUpgradeSchedule.LegacyMagic);Survey(prefecture);w.Write(4);w.Write(true);
            Survey(city);Survey(city);w.Write(amount);w.Write(paid);w.Flush();
            return stream.ToArray();
        }
        var first=Decode(Original(110,12));
        var revised=Decode(Original(500,12));
        Require(first.TotalWork==315 && first.Phase==8 && first.Completed==4 && first.Funded,"early invoice lost progress");
        Require(revised.TotalWork==1260 && revised.Phase==9 && revised.Funded,"revised invoice repriced");
        Require(Decode(Original(33,6)).TotalWork==315,"ambiguous quote rolled back paid progress");
        foreach(var old in new[]{first,revised})
        {
            var copy=Decode(Encode(old));
            Require(copy.TotalWork==old.TotalWork && copy.Work==old.Work && copy.Phase==old.Phase,"migrated price forgotten");
            int charges=0;
            double spentAfter=copy.Advance(1e6,(w,s)=>{charges++;return true;});
            Require(charges==2 && spentAfter==old.TotalWork-old.Work && !copy.Pending,"charged twice after migration");
        }
        try{Decode(Original(600,6));Require(false,"accepted impossible legacy invoice");}catch(InvalidDataException){checks++;}
        var invalidPrice=Encode(first);
        BitConverter.GetBytes(316d).CopyTo(invalidPrice,invalidPrice.Length-8);
        try{Decode(invalidPrice);Require(false,"accepted invented quote");}catch(InvalidDataException){checks++;}

        // The old village keeps its bearings and household reservations even
        // after it becomes the capital of a different province and is saved.
        double[] directions={.15,2.52};
        var registered=new UrbanSurvey(12,1,2,2,980,1,0,CountryTrade.Forest,CityForm.Grid,false,
            roads:new SurveyRoads(directions,0,8,13,4));
        var transfer=new CityUpgradeSchedule(town);
        transfer.Request(registered);
        Require(!transfer.Pending && transfer.Built.Roads!=null,"recording a survey became a construction order");
        transfer.Request(city);
        directions[0]=3.14;
        var original=new CitySite{Seed=12,RuralStage=2,MarketSteps=4};
        original.AddTrunks(.15,2.52);
        var promoted=Decode(Encode(transfer));
        var replay=new CitySite{Seed=promoted.Built.Seed,RuralStage=promoted.Built.RuralStage};
        promoted.Built.Roads.Apply(replay);
        Require(replay.Trunks.Count==2 && replay.HamletSites==8 && replay.VillageSites==13 &&
            replay.FirstVillageStage==0 && replay.MarketSteps==4,"lost promoted village road history");
        for(int j=0;j<original.Trunks.Count;j++)
        {
            Require(original.Trunks[j].Length==replay.Trunks[j].Length,"changed survey reach");
            for(int k=0;k<original.Trunks[j].Length;k++)
                Require(CityPoint.Distance(original.Trunks[j][k],replay.Trunks[j][k])==0,"rotated an inhabited street");
        }
        // A negative prefecture key becomes a positive seat key. The
        // normal request path above still supports unrelated settlements.
        // Only a matching geographic transfer may keep the old plan.
        var originalSeat=new UrbanSurvey(371,0,12,3,7315,-1,0,CountryTrade.Forest,CityForm.Radial,false,
            roads:new SurveyRoads(new[]{2.11846,.26003,3.10963,-2.37993,-1.13528}));
        var grownSeat=new UrbanSurvey(371,0,16,4,16038,-1,0,CountryTrade.Forest,CityForm.Radial,false,
            roads:originalSeat.Roads);
        var renamed=new UrbanSurvey(237,0,18,-1,16204,-1,0,CountryTrade.None,CityForm.Grid,false,
            roads:new SurveyRoads(new[]{1.90942,.26003,2.66548,-2.37993,-1.13528}));
        bool OriginalAddress(UrbanSurvey survey)
        {
            if(survey.Seed!=originalSeat.Seed || survey.Form!=originalSeat.Form || survey.Roads==null)return false;
            var a=new CitySite{Seed=originalSeat.Seed,HalfExtent=720};
            var b=new CitySite{Seed=survey.Seed,HalfExtent=720};
            originalSeat.Roads.Apply(a);survey.Roads.Apply(b);
            if(a.Trunks.Count!=b.Trunks.Count)return false;
            for(int i=0;i<a.Trunks.Count;i++)
                if(!System.Linq.Enumerable.SequenceEqual(a.Trunks[i],b.Trunks[i]))return false;
            return true;
        }
        foreach(bool started in new[]{false,true})
        {
            var promotion=new CityUpgradeSchedule(originalSeat);
            promotion.Request(grownSeat);
            if(started)promotion.Advance(5,(w,s)=>true);
            promotion.RequestAtSeat(renamed);
            Require(OriginalAddress(promotion.Built) && OriginalAddress(promotion.Target) &&
                OriginalAddress(promotion.Requested) && promotion.Requested.RuralStage==-1 &&
                promotion.Requested.Population==16204,"promotion rotated the council house");
            Require(started?promotion.Work==5 && promotion.Funded && promotion.Target.RuralStage==4:
                promotion.Work==0 && !promotion.Funded && promotion.Target.RuralStage==-1,"promotion reset a paid shift");
            promotion=Decode(Encode(promotion));
            promotion.Advance(1e6,(w,s)=>true);
            promotion=Decode(Encode(promotion));
            promotion.RequestAtSeat(renamed);
            Require(!promotion.Pending && OriginalAddress(promotion.Built) && promotion.Built.RuralStage==-1,
                "reloading the new seat reverted to its city key");
            promotion.RequestAtSeat(new UrbanSurvey(237,4,21,-1,28700,-1,0,CountryTrade.None,CityForm.Grid,false));
            Require(promotion.Pending && promotion.Target.Era==4 && promotion.Target.Step==21 &&
                OriginalAddress(promotion.Target),"the next census forgot the market approaches");
        }
        var oldTransfer=new CityUpgradeSchedule(originalSeat);
        oldTransfer.Request(renamed);
        oldTransfer.Advance(5,(w,s)=>true);
        oldTransfer=Decode(Encode(oldTransfer));
        double heldPrice=oldTransfer.TotalWork;
        oldTransfer.RequestAtSeat(renamed);
        Require(OriginalAddress(oldTransfer.Target) && oldTransfer.Work==5 && oldTransfer.TotalWork==heldPrice &&
            oldTransfer.Funded && Decode(Encode(oldTransfer)).TotalWork==heldPrice,"reloading a paid historical handover");
        try{new SurveyRoads(new[]{double.NaN});Require(false,"accepted bad direction");}catch(InvalidDataException){checks++;}
        var saved=Encode(work);
        var loaded=Decode(saved);
        Require(Convert.ToBase64String(Encode(loaded))==Convert.ToBase64String(saved),"schedule did not round trip");
        Require(work.Advance(share*.25,Pay)>0 && work.Phase==1 && payments.Count==1,"fraction discarded or charged twice");
        work.Request(prefecture);
        Require(work.Target.SamePlan(town) && work.Phase==1,"new census tore down an active job");
        int held=payments.Count;
        for(int i=2;i<CityUpgradeSchedule.Steps;i++)
        {
            work.Advance(share,Pay);
            Require(work.Phase==i && work.Built.SamePlan(village),"missing phase "+i);
        }
        Require(payments.Count>held,"no restocking between foundation and finishing");
        work.Advance(share,Pay);
        Require(work.Built.SamePlan(town) && work.Pending && work.Target.SamePlan(prefecture) && work.Phase==0,"queued handoff lost");
        int invoices=payments.Count;
        loaded.Request(prefecture);
        double spent=loaded.Advance(share*(CityUpgradeSchedule.Steps-.75),Pay);
        Require(Math.Abs(spent-share*(CityUpgradeSchedule.Steps-.75))<1e-8 &&
            invoices-1==payments.Count-invoices && loaded.Built.SamePlan(work.Built) &&
            loaded.Target.SamePlan(work.Target) && loaded.Phase==work.Phase,"away shift spent a different bill");
        loaded.Request(city);
        loaded.Advance(1e6,Pay);
        Require(!loaded.Pending && loaded.Built.SamePlan(city) && loaded.Advance(1e6,Pay)==0,"unbounded work after completion");
        var stopped=new CityUpgradeSchedule(village);stopped.Request(town);
        int attempts=0;
        double used=stopped.Advance(1e6,(w,s)=>++attempts==1);
        Require(attempts==2 && used>0 && used<stopped.TotalWork && !stopped.Funded && stopped.Phase>0,
            "missing resupply did not stop at a real boundary");
        stopped=Decode(Encode(stopped));
        double resumed=stopped.Advance(1e6,Pay);
        Require(!stopped.Pending && Math.Abs(used+resumed-share*CityUpgradeSchedule.Steps)<1e-8,
            "lost part of the project at a resupply/save boundary");
        var corrupt=(byte[])saved.Clone();corrupt[0]^=1;
        try{Decode(corrupt);Require(false,"accepted bad magic");}catch(InvalidDataException){checks++;}
        Console.WriteLine($"PASS city upgrade ledger: {checks} checks, {CityUpgradeSchedule.Steps} phases, {invoices} paid lots");
    }
}
