using System;
using System.IO;
using System.Text;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    // Versioned binary section for EmpireCraft state, saved beside the ORBIS world
    // save (whose format stays untouched). It is bound to its map by size, seed and
    // a bed fingerprint. Derived indices (tile owners, living list) are rebuilt.
    public static partial class EmpireSave
    {
        public const int Version=21;
        const uint Magic=0x44574345; // "ECWD"
        const int MaxEntities=4_000_000,MaxString=256;

        public static ulong MapFingerprint(WorldData map)
        {
            unchecked
            {
                ulong h=1469598103934665603UL;
                void Mix(ulong v){h^=v;h*=1099511628211UL;}
                Mix((ulong)map.Width);Mix((ulong)map.Height);
                for(int i=0;i<map.Count;i++)Mix((ushort)map.Elevation[i]);
                return h;
            }
        }

        // `version` below the current one writes that older layout (used to check old sections still load). Left out, it is
        // version 21 with active campaigns or withdrawals, version 20 with named freight captains, version 19 with a later alliance accession,
        // version 18 with household journeys and identity, version 17 with personal histories,
        // version 16 with custom per-culture province names, version 15 with founded pioneer cities, version 14 with pioneer parties, version 12 with road parties, version 11 with personal vitals, version 10 with AW3 fusion data, version 9 with chronicle history, version 8 when there
        // is ported state or an entity governor to carry, otherwise version 7.
        public static byte[] Encode(EmpireWorld w,int version=-1)
        {
            // A month being settled over several frames is finished first: a save never holds half of one.
            if(EmpireSimulation.InMonth(w))EmpireSimulation.Finish();
            using var stream=new MemoryStream();using var b=new BinaryWriter(stream,Encoding.UTF8);
            int vitalCount=0;
            if(version<0||version>=11)foreach(var p in w.People)if(p.Health!=100||p.Nutrition!=100)vitalCount++;
            if(version<0 && w.FieldBattles.HasCampaign)version=21;
            if(version<0 && w.Lives.CaptainCount>0)version=20;
            if(version<0 && w.Alliances.Exists(alliance=>alliance.LastJoinedMonth!=alliance.FoundedMonth)) version=19;
            if(version<0 && (w.Lives.Count>0 || w.Lives.LastMonth>=0)) version=18;
            if(version<0 && w.CustomProvinceNameCount>0) version=16;
            if(version<0 && w.Cities.Exists(city=>city.PioneerMotherRealmId>=0)) version=15;
            if(version<0 && w.Pioneers.Count>0) version=14;
            if(version<0)version=w.OverlandDispatches.Count>0?12:vitalCount>0?11:(w.AW3!=null&&w.AW3.HasData?10:(w.Chronicle!=null&&w.Chronicle.HasData?9:(w.PendingPortedState!=null||PortedSave.Applies(w)||PortedSave.HasCityLeaders(w)?8:7)));
            if(version<1||version>Version)throw new ArgumentOutOfRangeException(nameof(version));
            b.Write(Magic);b.Write(version);
            b.Write(w.Map.Seed??"");b.Write(w.Map.Width);b.Write(w.Map.Height);b.Write(MapFingerprint(w.Map));
            b.Write(w.Seed);b.Write(w.StartYear);b.Write(w.Month);
            b.Write(w.Clans.Count);
            foreach(var c in w.Clans){b.Write(c.Surname);b.Write(c.Founder.IdOf());b.Write(c.FoundedMonth);}
            b.Write(w.People.Count);
            foreach(var p in w.People)
            {
                b.Write(p.Given);b.Write((byte)p.Sex);b.Write(p.BirthMonth);b.Write(p.DeathMonth);
                b.Write(p.Father.IdOf());b.Write(p.Mother.IdOf());b.Write(p.Spouse.IdOf());b.Write(p.Clan.IdOf());b.Write(p.City.IdOf());
                b.Write(p.Children.Count);foreach(var c in p.Children)b.Write(c.Id);
            }
            b.Write(w.Cities.Count);
            foreach(var c in w.Cities)
            {
                b.Write(c.Name);b.Write(c.Tile);b.Write(c.Realm.IdOf());b.Write(c.Population);b.Write(c.FoundedMonth);b.Write(c.EndedMonth);
                b.Write(c.Tiles.Count);foreach(int t in c.Tiles)b.Write(t);
            }
            b.Write(w.Realms.Count);
            foreach(var r in w.Realms)
            {
                b.Write(r.Name);b.Write(r.Color);b.Write(r.Capital.IdOf());b.Write(r.Ruler.IdOf());b.Write(r.RulingClan.IdOf());b.Write(r.PreviousRuler.IdOf());
                b.Write(r.FoundedMonth);b.Write(r.EndedMonth);
                b.Write(r.Cities.Count);foreach(var c in r.Cities)b.Write(c.Id);
            }
            b.Write(w.Annals.Entries.Count);
            foreach(var e in w.Annals.Entries){b.Write(e.Month);b.Write((byte)e.Kind);b.Write(e.A);b.Write(e.B);b.Write(e.C);}
            if(version<2){b.Flush();return stream.ToArray();}
            // Version 2: the books kept by RealmAccounts, one account per city and realm id.
            w.Ledger.Ensure(w.Cities.Count,w.Realms.Count);
            foreach(var c in w.Ledger.Cities){b.Write(c.Stability);b.Write(c.Corruption);b.Write(c.TaxCarry);b.Write(c.GovernanceCarry);b.Write(c.GarrisonCarry);b.Write(c.Garrison);b.Write(c.UnrestMonths);}
            foreach(var r in w.Ledger.Realms)
            {
                b.Write(r.Treasury);b.Write(r.Dynasty);b.Write(r.DynastyStart);b.Write(r.Pressure);b.Write(r.SaturatedYears);b.Write(r.Corruption);
                b.Write(r.Legitimacy);b.Write(r.InArrears);b.Write(r.Unpaid);
                b.Write(r.Books.started);var periods=r.Books.periods??new System.Collections.Generic.List<TreasuryPeriod>();b.Write(periods.Count);
                foreach(var p in periods){b.Write(p.timestamp);Amounts(b,p.income);Amounts(b,p.expense);Amounts(b,p.tax_transfer_income);}
            }
            if(version<3){b.Flush();return stream.ToArray();}
            // Version 3: wars. The running-war lists on the world and the realms are rebuilt on load.
            b.Write(w.Wars.Count);
            foreach(var war in w.Wars)
            {
                b.Write(war.Name??"");b.Write(war.Kind.Id);b.Write(war.MainAttacker.IdOf());b.Write(war.MainDefender.IdOf());
                b.Write(war.StartedMonth);b.Write(war.EndedMonth);b.Write((byte)war.Outcome);
                Side(b,war.Attackers);Side(b,war.Defenders);Side(b,war.PastAttackers);Side(b,war.PastDefenders);
            }
            if(version<4){b.Flush();return stream.ToArray();}
            // Version 4: what a person has beyond the family record. Traits are written in order so equal people give equal bytes.
            foreach(var p in w.People)
            {
                b.Write(p.Renown);b.Write(p.Money);b.Write(p.Stewardship);b.Write(p.Warfare);b.Write(p.Intelligence);b.Write(p.Diplomacy);
                var traits=new System.Collections.Generic.List<string>(p.Traits);traits.Sort(StringComparer.Ordinal);
                b.Write(traits.Count);foreach(string trait in traits)b.Write(trait);
            }
            if(version<5){b.Flush();return stream.ToArray();}
            // Version 5: faiths and cultures, and who holds which. A holder of one that is gone is written as holding none.
            b.Write(w.Religions.Count);
            foreach(var x in w.Religions.list){b.Write(x.data.id);b.Write(x.data.name??"");b.Write(x.data.created_time);b.Write(x.data.creator_id);b.Write(x.data.creator_kingdom_id);}
            b.Write(w.Religions.NextKey);
            b.Write(w.Cultures.Count);
            foreach(var x in w.Cultures.list)
            {
                b.Write(x.data.id);b.Write(x.data.name??"");b.Write(x.data.created_time);b.Write(x.data.creator_id);b.Write(x.data.creator_kingdom_id);
                var traits=new System.Collections.Generic.List<string>(x.Traits);traits.Sort(StringComparer.Ordinal);
                b.Write(traits.Count);foreach(string trait in traits)b.Write(trait);
            }
            b.Write(w.Cultures.NextKey);
            foreach(var r in w.Realms){b.Write(Held(r.Religion));b.Write(Held(r.Culture));}
            foreach(var c in w.Cities){b.Write(Held(c.Religion));b.Write(Held(c.Culture));}
            foreach(var p in w.People){b.Write(Held(p.Religion));b.Write(Held(p.Culture));}
            if(version<6){b.Flush();return stream.ToArray();}
            // Version 6: the family of rules each culture follows.
            foreach(var x in w.Cultures.list)b.Write(x.Family??"");
            if(version<7){b.Flush();return stream.ToArray();}
            // Version 7: alliances. Each realm's alliance and the list of standing ones are rebuilt on load.
            b.Write(w.Alliances.Count);
            foreach(var a in w.Alliances)
            {
                b.Write(a.Name??"");b.Write(a.Founder.IdOf());b.Write(a.FoundedMonth);b.Write(a.EndedMonth);
                Side(b,a.Members);Side(b,a.PastMembers);
            }
            if(version<8){b.Flush();return stream.ToArray();}
            // Version 8: the key counter for the records the ported systems make, each realm's war renown, then the ported
            // systems' own state (PortedSave: the mod's save, compressed; empty when there is none).
            b.Write(w.NextRecordId);
            foreach(var r in w.Realms)b.Write(r.WarRenown);
            byte[] ported=w.PendingPortedState??PortedSave.Capture(w);
            b.Write(ported.Length);b.Write(ported);
            if(version<9){b.Flush();return stream.ToArray();}
            // Version 9: Wikipedia-style nation chronicle & RLE historical territory snapshots (compressed).
            byte[] chronicle=w.Chronicle!=null?w.Chronicle.EncodeCompressed():Array.Empty<byte>();
            b.Write(chronicle.Length);b.Write(chronicle);
            if(version<10){b.Flush();return stream.ToArray();}
            // Version 10: AncientWarfare 3.0 fusion state (compressed JSON in-memory tables).
            byte[] aw3=w.AW3!=null?w.AW3.EncodeCompressed():Array.Empty<byte>();
            b.Write(aw3.Length);b.Write(aw3);
            if(version>=11)
            {
                b.Write(vitalCount);
                foreach(var p in w.People)
                    if(p.Health!=100||p.Nutrition!=100){b.Write(p.Id);b.Write((byte)p.Health);b.Write((byte)p.Nutrition);}
            }
            if(version>=12) WriteOverland(b,w);
            if(version>=13) WritePioneers(b,w);
            if(version>=14) WritePioneerTimber(b,w);
            if(version>=15) WritePioneerFrontiers(b,w);
            if(version>=16) WriteCustomProvinceNames(b,w);
            if(version>=17) WriteLives(b,w,version);
            // Version 19: when each alliance last took somebody in.
            if(version>=19) foreach(var a in w.Alliances)b.Write(a.LastJoinedMonth);
            // Keep the exact-length captain table last, including on v21.
            if(version>=21) w.FieldBattles.WriteCampaign(b);
            if(version>=20) WriteCaptains(b,w);
            b.Flush();return stream.ToArray();
        }

        public static EmpireWorld Decode(byte[] bytes,WorldData map)
        {
            using var stream=new MemoryStream(bytes);using var b=new BinaryReader(stream,Encoding.UTF8);
            Check(b.ReadUInt32()==Magic,"Not an EmpireCraft section");
            int version=b.ReadInt32();Check(version>=1&&version<=Version,"Unsupported EmpireCraft save version "+version);
            string mapSeed=b.ReadString();int width=b.ReadInt32(),height=b.ReadInt32();ulong fingerprint=b.ReadUInt64();
            Check(width==map.Width&&height==map.Height&&mapSeed==(map.Seed??"")&&fingerprint==MapFingerprint(map),"EmpireCraft section belongs to a different map");
            var w=new EmpireWorld(map,b.ReadUInt64()){StartYear=b.ReadInt32(),Month=b.ReadInt32()};
            // Entities are read with the ids they refer to and linked once all of them exist.
            int clans=Count(b);var founders=new int[clans];
            for(int i=0;i<clans;i++){var c=new Clan{Id=i,Surname=Text(b)};founders[i]=b.ReadInt32();c.FoundedMonth=b.ReadInt32();w.Clans.Add(c);}
            int people=Count(b);var links=new int[people][];
            for(int i=0;i<people;i++)
            {
                var p=new Person{Id=i,Given=Text(b),Sex=(Sex)b.ReadByte(),BirthMonth=b.ReadInt32(),DeathMonth=b.ReadInt32()};
                int father=Ref(b,people),mother=Ref(b,people),spouse=Ref(b,people),clan=Ref(b,clans),city=b.ReadInt32();
                int children=Count(b);var link=new int[5+children];
                link[0]=father;link[1]=mother;link[2]=spouse;link[3]=clan;link[4]=city;
                for(int k=0;k<children;k++)link[5+k]=Id(b,people);
                links[i]=link;w.People.Add(p);if(p.Alive)w.Living.Add(p);
            }
            int cities=Count(b);var owners=new int[cities];
            for(int i=0;i<cities;i++)
            {
                var c=new City{Id=i,World=w,Name=Text(b),Tile=b.ReadInt32()};owners[i]=b.ReadInt32();
                c.Population=b.ReadDouble();c.FoundedMonth=b.ReadInt32();c.EndedMonth=b.ReadInt32();
                int tiles=Count(b);
                for(int k=0;k<tiles;k++){int t=Id(b,map.Count);Check(w.TileCity[t]<0,"Tile claimed twice");w.TileCity[t]=i;c.Tiles.Add(t);}
                w.Cities.Add(c);
            }
            int realms=Count(b);
            for(int i=0;i<realms;i++)
            {
                var r=new Realm{Id=i,World=w,Name=Text(b),Color=b.ReadUInt32()};
                int capital=Ref(b,cities),ruler=Ref(b,people),house=Ref(b,clans),previous=Ref(b,people);
                r.Capital=capital<0?null:w.Cities[capital];r.Ruler=ruler<0?null:w.People[ruler];
                // Older saves named a realm after its capital with 国 added, and the regime's suffix came on top ("某某国 部落"): back to the bare name.
                if(r.Capital!=null&&r.Name==r.Capital.Name+"国")r.Name=r.Capital.Name;
                r.RulingClan=house<0?null:w.Clans[house];r.PreviousRuler=previous<0?null:w.People[previous];
                r.FoundedMonth=b.ReadInt32();r.EndedMonth=b.ReadInt32();
                int list=Count(b);for(int k=0;k<list;k++)r.Cities.Add(w.Cities[Id(b,cities)]);
                w.Realms.Add(r);
                if(r.Alive){w.LiveRealms.Add(r);if(r.Ruler!=null)r.Ruler.Throne=r;}
            }
            for(int i=0;i<clans;i++){Check(founders[i]>=-1&&founders[i]<people,"Invalid clan founder");w.Clans[i].Founder=founders[i]<0?null:w.People[founders[i]];}
            for(int i=0;i<people;i++)
            {
                var p=w.People[i];var link=links[i];
                p.Father=link[0]<0?null:w.People[link[0]];p.Mother=link[1]<0?null:w.People[link[1]];p.Spouse=link[2]<0?null:w.People[link[2]];
                p.Clan=link[3]<0?null:w.Clans[link[3]];
                Check(link[4]>=-1&&link[4]<cities,"Invalid city reference");p.City=link[4]<0?null:w.Cities[link[4]];
                for(int k=5;k<link.Length;k++)p.Children.Add(w.People[link[k]]);
            }
            for(int i=0;i<cities;i++){Check(owners[i]>=-1&&owners[i]<realms,"Invalid realm reference");w.Cities[i].Realm=owners[i]<0?null:w.Realms[owners[i]];}
            int entries=Count(b);
            for(int i=0;i<entries;i++)
            {
                int month=b.ReadInt32();byte kind=b.ReadByte();Check(kind<=(byte)AnnalKind.AllianceEnded,"Unknown annal kind");
                w.Annals.Entries.Add(new AnnalEntry(month,(AnnalKind)kind,b.ReadInt32(),b.ReadInt32(),b.ReadInt32()));
            }
            if(version>=2)
            {
                w.Ledger.Ensure(cities,realms);
                foreach(var c in w.Ledger.Cities){c.Stability=b.ReadSingle();c.Corruption=b.ReadSingle();c.TaxCarry=b.ReadDouble();c.GovernanceCarry=b.ReadDouble();c.GarrisonCarry=b.ReadDouble();c.Garrison=b.ReadInt32();c.UnrestMonths=b.ReadInt32();}
                foreach(var r in w.Ledger.Realms)
                {
                    r.Treasury=b.ReadInt64();r.Dynasty=b.ReadInt32();r.DynastyStart=b.ReadInt32();r.Pressure=b.ReadSingle();r.SaturatedYears=b.ReadSingle();r.Corruption=b.ReadSingle();
                    r.Legitimacy=b.ReadInt32();r.InArrears=b.ReadBoolean();r.Unpaid=b.ReadInt64();
                    r.Books.started=b.ReadDouble();int periods=Count(b);Check(periods<=64,"Too many treasury periods");
                    for(int k=0;k<periods;k++)
                    {
                        var p=new TreasuryPeriod{timestamp=b.ReadDouble()};Amounts(b,p.income);Amounts(b,p.expense);Amounts(b,p.tax_transfer_income);
                        r.Books.periods.Add(p);
                    }
                }
            }
            if(version>=3)
            {
                int wars=Count(b);
                for(int i=0;i<wars;i++)
                {
                    var war=new War{Id=i,Name=Text(b),Kind=WarKinds.Get(Text(b))};
                    int lead=Ref(b,realms),target=Ref(b,realms);war.MainAttacker=lead<0?null:w.Realms[lead];war.MainDefender=target<0?null:w.Realms[target];
                    war.StartedMonth=b.ReadInt32();war.EndedMonth=b.ReadInt32();
                    byte outcome=b.ReadByte();Check(outcome<=(byte)WarOutcome.Merged,"Unknown war outcome");war.Outcome=(WarOutcome)outcome;
                    Side(b,w,war.Attackers,realms);Side(b,w,war.Defenders,realms);Side(b,w,war.PastAttackers,realms);Side(b,w,war.PastDefenders,realms);
                    w.Wars.Add(war);
                    foreach(var side in new[]{war.Attackers,war.Defenders,war.PastAttackers,war.PastDefenders})foreach(var r in side)r.LastWarAt=Math.Max(r.LastWarAt,war.StartedMonth);
                    if(!war.Alive)continue;
                    w.LiveWars.Add(war);
                    foreach(var r in war.Attackers)r.Wars.Add(war);
                    foreach(var r in war.Defenders)r.Wars.Add(war);
                }
            }
            if(version>=4)
                foreach(var p in w.People)
                {
                    p.Renown=b.ReadInt32();p.Money=b.ReadInt32();p.Stewardship=b.ReadInt32();p.Warfare=b.ReadInt32();p.Intelligence=b.ReadInt32();p.Diplomacy=b.ReadInt32();
                    int traits=Count(b);Check(traits<=4096,"Too many traits");
                    for(int k=0;k<traits;k++)p.AddTrait(Text(b));
                }
            if(version>=5)
            {
                int faiths=Count(b);
                for(int i=0;i<faiths;i++)
                {
                    long key=b.ReadInt64();Check(key>0&&!w.Religions.Has(key),"Invalid religion key");
                    var x=w.Religions.NewObjectFromKey(key);x.data.name=Text(b);x.data.created_time=b.ReadDouble();x.data.creator_id=b.ReadInt64();x.data.creator_kingdom_id=b.ReadInt64();
                }
                w.Religions.RestoreNextKey(b.ReadInt64());
                int cultures=Count(b);
                for(int i=0;i<cultures;i++)
                {
                    long key=b.ReadInt64();Check(key>0&&!w.Cultures.Has(key),"Invalid culture key");
                    var x=w.Cultures.NewObjectFromKey(key);x.data.name=Text(b);x.data.created_time=b.ReadDouble();x.data.creator_id=b.ReadInt64();x.data.creator_kingdom_id=b.ReadInt64();
                    int traits=Count(b);Check(traits<=4096,"Too many traits");
                    for(int k=0;k<traits;k++)x.AddTrait(Text(b));
                }
                w.Cultures.RestoreNextKey(b.ReadInt64());
                foreach(var r in w.Realms){r.Religion=Faith(b,w);r.Culture=Folk(b,w);}
                foreach(var c in w.Cities){c.Religion=Faith(b,w);c.Culture=Folk(b,w);}
                foreach(var p in w.People){p.Religion=Faith(b,w);p.Culture=Folk(b,w);}
            }
            if(version>=6)
                foreach(var x in w.Cultures.list){string family=Text(b);x.Family=family.Length==0?null:family;}
            if(version>=7)
            {
                int alliances=Count(b);
                for(int i=0;i<alliances;i++)
                {
                    var a=new Alliance{Id=i,Name=Text(b)};int founder=Ref(b,realms);a.Founder=founder<0?null:w.Realms[founder];
                    a.FoundedMonth=a.LastJoinedMonth=b.ReadInt32();a.EndedMonth=b.ReadInt32();
                    Side(b,w,a.Members,realms);Side(b,w,a.PastMembers,realms);
                    w.Alliances.Add(a);
                    if(!a.Alive)continue;
                    w.LiveAlliances.Add(a);
                    foreach(var r in a.Members){Check(r.Alliance==null,"Realm in two alliances");r.Alliance=a;}
                }
            }
            if(version>=8)
            {
                w.NextRecordId=b.ReadInt64();
                foreach(var r in w.Realms)r.WarRenown=b.ReadInt32();
                int length=b.ReadInt32();Check(length>=0&&length<=stream.Length-stream.Position,"Invalid ported state length");
                if(length>0)w.PendingPortedState=b.ReadBytes(length);
            }
            if(version>=9)
            {
                int clen=b.ReadInt32();Check(clen>=0&&clen<=stream.Length-stream.Position,"Invalid chronicle length");
                if(clen>0)w.Chronicle.DecodeCompressed(b.ReadBytes(clen));
                w.Chronicle.LastSnapshotRevision=w.TerritoryRevision;
            }
            if(version>=10)
            {
                int aw3Len=b.ReadInt32();Check(aw3Len>=0&&aw3Len<=stream.Length-stream.Position,"Invalid AW3 fusion length");
                if(aw3Len>0)w.AW3.DecodeCompressed(b.ReadBytes(aw3Len));
            }
            if(version>=11)
            {
                int count=Count(b),last=-1;Check(count<=people,"Too many personal vital records");
                for(int i=0;i<count;i++)
                {
                    int id=Id(b,people),health=b.ReadByte(),nutrition=b.ReadByte();
                    Check(id>last&&health<=100&&nutrition<=100,"Invalid personal vital record");
                    w.People[id].Health=health;w.People[id].Nutrition=nutrition;last=id;
                }
            }
            if(version>=12) ReadOverland(b,w);
            if(version>=13) ReadPioneers(b,w);
            if(version>=14) ReadPioneerTimber(b,w);
            if(version>=15) ReadPioneerFrontiers(b,w);
            else if(version>=13)
                foreach(var city in w.Cities)
                    if(city.Alive && city.IsMotherCountrySettlement)
                        PioneerFrontier.Start(w,city,-1,w.Month);
            if(version>=16) ReadCustomProvinceNames(b,w);
            if(version>=17) ReadLives(b,w,version);
            foreach(var p in w.Living) w.Residents.Add(p);
            // Early urban previews used v19 for captains. The released
            // v19 tail is exactly one month per alliance and takes priority.
            long tail=stream.Length-stream.Position;
            bool previewCrew=version==19 && tail!=4L*w.Alliances.Count &&
                w.OverlandDispatches.Count>0 && tail>=16 && (tail-4)%12==0;
            if(version>=19 && !previewCrew) foreach(var a in w.Alliances){a.LastJoinedMonth=b.ReadInt32();Check(a.LastJoinedMonth>=a.FoundedMonth&&a.LastJoinedMonth<=w.Month,"Invalid alliance record");}
            if(version>=21) w.FieldBattles.ReadCampaign(b,w);
            if(version>=20 || previewCrew) ReadCaptains(b,w);
            w.Diplomacy.Rebuild();
            Check(stream.Position==stream.Length,"Trailing bytes in EmpireCraft section");
            foreach(var r in w.Realms)
                if(r.Alive&&r.Ruler!=null&&r.Ruler.Clan!=null&&r.RulingClan!=r.Ruler.Clan)
                    r.RulingClan=r.Ruler.Clan;
            foreach(var p in w.People)
                if(p.Father!=null&&p.Father.BirthMonth>p.BirthMonth-12*12)
                {
                    p.Father.Children.Remove(p);
                    p.Father=null;
                }
            var errors=EmpireInvariants.Check(w,1);
            Check(errors.Count==0,"Inconsistent EmpireCraft section: "+(errors.Count>0?errors[0]:""));
            return w;
        }

        static void Check(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
        // The key a holder is saved with: none for nothing held and for a faith or culture that has left the record.
        static long Held(Entity x)=>x==null||!x.Alive?-1L:x.Key;
        static Religion Faith(BinaryReader b,EmpireWorld w){long key=b.ReadInt64();if(key<0)return null;var x=w.Religions.Get(key);Check(x!=null,"Unknown religion "+key);return x;}
        static Culture Folk(BinaryReader b,EmpireWorld w){long key=b.ReadInt64();if(key<0)return null;var x=w.Cultures.Get(key);Check(x!=null,"Unknown culture "+key);return x;}
        // Category totals in key order, so equal books always encode to equal bytes.
        static void Amounts(BinaryWriter b,System.Collections.Generic.Dictionary<string,long> amounts)
        {
            if(amounts==null){b.Write(0);return;}
            var keys=new System.Collections.Generic.List<string>(amounts.Keys);keys.Sort(StringComparer.Ordinal);
            b.Write(keys.Count);foreach(string key in keys){b.Write(key);b.Write(amounts[key]);}
        }
        static void Amounts(BinaryReader b,System.Collections.Generic.Dictionary<string,long> amounts)
        {
            int n=Count(b);Check(n<=256,"Too many treasury categories");
            for(int i=0;i<n;i++){string key=Text(b);amounts[key]=b.ReadInt64();}
        }
        static int Count(BinaryReader b){int n=b.ReadInt32();Check(n>=0&&n<=MaxEntities,"Invalid count "+n);return n;}
        static int Id(BinaryReader b,int bound){int n=b.ReadInt32();Check(n>=0&&n<bound,"Invalid reference "+n);return n;}
        static void Side(BinaryWriter b,System.Collections.Generic.List<Realm> side){b.Write(side.Count);foreach(var r in side)b.Write(r.Id);}
        static void Side(BinaryReader b,EmpireWorld w,System.Collections.Generic.List<Realm> side,int realms){int n=Count(b);for(int i=0;i<n;i++)side.Add(w.Realms[Id(b,realms)]);}
        static int Ref(BinaryReader b,int bound){int n=b.ReadInt32();Check(n>=-1&&n<bound,"Invalid reference "+n);return n;}
        static string Text(BinaryReader b){string s=b.ReadString();Check(s.Length<=MaxString,"String too long");return s;}

        static void WriteCustomProvinceNames(BinaryWriter b,EmpireWorld w)
        {
            var entries=new System.Collections.Generic.List<(int provinceId,string cultureScope,string name)>();
            foreach(var provincePair in w.CustomProvinceNames)
                foreach(var culturePair in provincePair.Value)
                    if(!string.IsNullOrWhiteSpace(culturePair.Key)&&!string.IsNullOrWhiteSpace(culturePair.Value))
                        entries.Add((provincePair.Key,culturePair.Key,culturePair.Value));
            entries.Sort((a,c)=>
            {
                int cmp=a.provinceId.CompareTo(c.provinceId);
                return cmp!=0?cmp:StringComparer.Ordinal.Compare(a.cultureScope,c.cultureScope);
            });
            b.Write(entries.Count);
            foreach(var e in entries){b.Write(e.provinceId);b.Write(e.cultureScope);b.Write(e.name);}
        }

        static void ReadCustomProvinceNames(BinaryReader b,EmpireWorld w)
        {
            int count=Count(b);
            for(int i=0;i<count;i++)
            {
                int provinceId=b.ReadInt32();
                string cultureScope=Text(b);
                string name=Text(b);
                Check(provinceId>0&&!string.IsNullOrWhiteSpace(cultureScope)&&!string.IsNullOrWhiteSpace(name),
                    "Invalid custom province name entry");
                Check(!w.TryGetCustomProvinceName(provinceId,cultureScope,out _),
                    "Duplicate custom province name entry");
                w.SetCustomProvinceName(provinceId,cultureScope,name);
            }
        }
    }
}
