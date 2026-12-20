using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Orbis.Flat;
using Type=Orbis.Flat.CityBuildingKind;

internal static class CityFacilityWorksRegression
{
    public static void Run()
    {
        int checks=0;
        void Require(bool ok,string message)
        {
            if(!ok)throw new InvalidOperationException("Facility works: "+message);
            checks++;
        }
        CityFacilityWorks.Order Get(CityFacilityWorks works,Type kind)
        {
            if(!works.TryGet(kind,out var order))throw new InvalidOperationException("Missing "+kind);
            return order;
        }
        byte[] Save(CityFacilityWorks works)
        {
            using var stream=new MemoryStream();
            using var writer=new BinaryWriter(stream);
            works.Write(writer);writer.Flush();
            return stream.ToArray();
        }
        CityFacilityWorks Read(byte[] bytes)
        {
            using var reader=new BinaryReader(new MemoryStream(bytes));
            var works=CityFacilityWorks.Read(reader);
            Require(reader.BaseStream.Position==bytes.Length,"trailing bytes");
            return works;
        }
        void Reject(byte[] bytes)
        {
            try { Read(bytes); }
            catch(InvalidDataException){checks++;return;}
            catch(EndOfStreamException){checks++;return;}
            throw new InvalidOperationException("Accepted corrupt facility works");
        }
        var bills=new List<(int wood,int stone)>();
        bool Supply(int wood,int stone){bills.Add((wood,stone));return true;}
        var kinds=Enum.GetValues<Type>().Where(CityFacilityWorks.Manages).ToArray();
        Require(kinds.SequenceEqual(new[]{Type.Academy,Type.Quarry,Type.GoldMine,Type.IronMine,Type.FishingDock}),
            "military, vessel or house double invoiced");
        var works=new CityFacilityWorks(true);
        Require(Save(works).Length==5,"idle record too large");
        works.Request(Type.Academy,11,1,true);
        works=Read(Save(works));
        Require(works.InheritMinerals,"lost deferred opening survey");
        foreach(var kind in kinds.Skip(1))works.Request(kind,7,1,true);
        works.FinishSurvey();
        Require(!works.Pending && works.Advance(200,Supply)==0 && bills.Count==0 &&
            kinds.All(k=>Get(works,k).Built==1 && Get(works,k).Phase==0),"rebuilt opening establishments");
        var baseline=Save(works);
        Require(Save(Read(baseline)).SequenceEqual(baseline),"opening save bytes");
        works.Request(Type.Academy,11,2);
        var waiting=Get(works,Type.Academy);
        Require(waiting.Pending && waiting.VisibleTier==1 && waiting.Phase==0,"upgraded school without timber");
        Require(works.Advance(0,Supply)==0 && works.Advance(-1,Supply)==0 &&
            works.Advance(double.NaN,Supply)==0 && works.Advance(double.PositiveInfinity,Supply)==0 &&
            bills.Count==0,"invalid labour spent materials");
        Require(works.Advance(1e6,(w,s)=>false)==0 && !Get(works,Type.Academy).Funded,"working on credit");
        var job=waiting.Job;
        Require(works.Advance(.375,Supply)==.375 && bills.Count==1 && bills[0]==(1,2),
            "first school bill");
        works.Request(Type.Academy,11,3);
        for(int phase=1;phase<=3;phase++)
        {
            var order=Get(works,Type.Academy);
            Require(order.Job==job && order.Built==1 && order.Wanted==3 && order.VisibleTier==2 &&
                order.Phase==phase && order.Funded && order.Progress>(phase-1)/3f &&
                order.Progress<phase/3f,"paid school phase "+phase);
            var bytes=Save(works);
            for(int i=0;i<1000;i++)Get(works,Type.Academy);
            works=Read(bytes);
            Require(Save(works).SequenceEqual(bytes),"view or reload spent materials");
            double rest=order.DaysPerDelivery-.375;
            Require(works.Advance(rest,Supply)==rest && bills.Count==phase,"charged twice at reload");
            if(phase==3)break;
            Require(works.Advance(100,(w,s)=>false)==0 && !Get(works,Type.Academy).Funded,
                "unfunded handoff");
            works=Read(Save(works));
            works.Advance(.375,Supply);
        }
        var next=Get(works,Type.Academy);
        Require(next.Built==2 && next.Job!=0 && next.Job!=job && next.Phase==0 &&
            next.VisibleTier==2,"unpaid next storey");
        Require(works.Advance(1e6,Supply)==30 && !works.Pending && Get(works,Type.Academy).Built==3 &&
            bills.Count==6,"finish school tier three");
        var both=new CityFacilityWorks();
        both.Request(Type.Quarry,13);
        both.Request(Type.GoldMine,15);
        Require(Get(both,Type.Quarry).VisibleTier==0,"free quarry foundation");
        double first=both.Advance(20,(w,s)=>s==0);
        Require(first==12 && Get(both,Type.Quarry).Built==1 && !Get(both,Type.GoldMine).Funded,
            "a quarry required stone from a future mine");
        both.Request(Type.FishingDock,41);
        int count=bills.Count;
        Require(Get(both,Type.FishingDock).Phase==1 && both.Advance(9,Supply)==9 && bills.Count==count &&
            Get(both,Type.FishingDock).Built==1 && both.Pending,"prepaid fishing dock billed twice");
        both.Advance(1,Supply);
        var old=Get(both,Type.GoldMine);
        both.Request(Type.GoldMine,16);
        var moved=Get(both,Type.GoldMine);
        Require(old.Funded && moved.Job!=old.Job && moved.Work==0 && !moved.Funded && moved.VisibleTier==0,
            "moved ore site inherited another plot");
        both.Request(Type.GoldMine,16,0);
        Require(!both.Pending && !both.TryGet(Type.GoldMine,out _),"working on lost territory");

        var many=new CityFacilityWorks();
        foreach(var k in kinds)many.Request(k,(int)k,k==Type.Academy ? 3 : 1);
        var sliced=Read(Save(many));
        bills.Clear();
        double all=many.Advance(1e6,Supply);
        var invoices=bills.ToArray();
        bills.Clear();
        double split=0;
        for(int i=0;i<10000 && sliced.Pending;i++)
        {
            split+=sliced.Advance(.03125*(1+i%11),Supply);
            if(i%19==0)sliced=Read(Save(sliced));
        }
        Require(!many.Pending && !sliced.Pending && all==117 && split==all &&
            invoices.SequenceEqual(bills) && invoices.Length==18 && Save(sliced).SequenceEqual(Save(many)),
            "off-camera labour or material mismatch");
        var live=new CityFacilityWorks();
        live.Request(Type.IronMine,8);
        live.Advance(1,Supply);
        var good=Save(live);
        for(int cut=0;cut<good.Length;cut++)Reject(good.Take(cut).ToArray());
        foreach(var (index,value) in new[]{(0,0),(4,255),(13,2),(14,0),(14,3),(15,0),(15,4)})
        {
            var bad=(byte[])good.Clone();bad[index]=(byte)value;Reject(bad);
        }
        foreach(double value in new[]{-1d,0d,4.01,double.NaN,double.PositiveInfinity})
        {
            var bad=(byte[])good.Clone();
            BitConverter.GetBytes(value).CopyTo(bad,16);Reject(bad);
        }
        Console.WriteLine($"PASS facility works: {checks} checks, {kinds.Length} plots, "+
            $"{all} worker-days, {invoices.Length} paid deliveries, timber={invoices.Sum(b=>b.wood)} "+
            $"stone={invoices.Sum(b=>b.stone)}, prepaid quay=0, idle bytes=5");
    }
}
