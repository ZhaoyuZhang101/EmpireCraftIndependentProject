using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // A detached record for the worker painting the map. Leave the live payroll,
    // ongoing effects and worker positions on the simulation thread. The only
    // animation on the map is the completed row count, shared with street LOD.
    public sealed class CityDamageSurvey
    {
        public const int Rows=6;
        public readonly int StandingMask,Ring,Section,Courses;
        public readonly bool District,Funded;
        public readonly long Signature;
        readonly ulong inner,mid,outer,homesInner,homesMid,homesOuter;

        public static int FinishedRows(float fraction) =>
            (int)(Rows*Math.Max(0f,Math.Min(1f,(fraction-.08f)/(.91f-.08f))));

        public CityDamageSurvey(int standingMask,ulong wall1,ulong wall2,ulong wall3,
            ulong district1,ulong district2,ulong district3,int ring,int section,bool district,
            bool funded,float progress)
        {
            StandingMask=standingMask; inner=wall1; mid=wall2; outer=wall3;
            homesInner=district1; homesMid=district2; homesOuter=district3;
            Ring=ring; Section=section; District=district; Funded=funded;
            Courses=funded ? FinishedRows(progress) : 0;
            unchecked
            {
                ulong h=14695981039346656037UL;
                void Add(ulong bits)=>h=(h^bits)*1099511628211UL;
                Add(wall1); Add(wall2); Add(wall3);
                Add(district1); Add(district2); Add(district3);
                Add((ulong)(standingMask | ring<<3 | section<<5 | (district?1024:0) |
                    (funded?2048:0) | Courses<<12));
                Signature=(long)h;
            }
        }

        // The campaign can have more defensive rings than the street plan has
        // geographical outlines. Keep the worst loss on each shared section.
        public static int Rank(int mask,List<CityStreetWallPlan> rings,int era)
        {
            int rank=0;
            if(era<3 && (mask&4)!=0)++rank;
            if(era<2 && (mask&2)!=0)++rank;
            while(rank>0 && (rank>=rings.Count || rings[rank].Rank<0))--rank;
            return rank;
        }
        public static ulong OverlayStage(ulong a,ulong b)
        {
            if(a==0 || b==0)return a|b;
            for(int i=0;i<40;i+=2)
                if(((b>>i)&3)>((a>>i)&3))a=(a & ~(3UL<<i)) | (b & (3UL<<i));
            return a;
        }

        internal ulong DamageAt(List<CityStreetWallPlan> rings,int rank)
        {
            if(rank<0 || rank>2)return 0;
            ulong bits=0;
            if(outer!=0 && Rank(StandingMask,rings,3)==rank)bits=outer;
            if(mid!=0 && Rank(StandingMask,rings,2)==rank)bits=OverlayStage(bits,mid);
            if(inner!=0 && Rank(StandingMask,rings,1)==rank)bits=OverlayStage(bits,inner);
            return bits;
        }

        // Resolve a sector to real parcels in both views. This only runs on a
        // changed survey. Walking the plan in its own order keeps ties stable,
        // even if the camera changes which spatial buckets are loaded.
        public static (CityBuilding first,CityBuilding second,CityBuilding third) Parcels(
            CityLayout layout,CityPoint centre,int section,CityWatchDamageSite span)
        {
            var direction=(section/5) switch
            {
                0=>new CityPoint(0,-1),1=>new CityPoint(1,0),2=>new CityPoint(0,1),_=>new CityPoint(-1,0)
            };
            var target=span.Length>0 ? span.Centre-span.Outside*18 : centre+direction*30;
            CityBuilding a=null,b=null,c=null;
            double d1=double.MaxValue,d2=double.MaxValue,d3=double.MaxValue;
            foreach(var lot in layout.Lots)
            foreach(var house in lot.Buildings)
            {
                if(house.Facility!=null || house.Construction>0 || house.Kind is not
                    (CityBuildingKind.House or CityBuildingKind.Rowhouse or CityBuildingKind.Villa or CityBuildingKind.Hut
                    or CityBuildingKind.Longhouse or CityBuildingKind.Midrise or CityBuildingKind.Slab or CityBuildingKind.Workshop
                    or CityBuildingKind.Store or CityBuildingKind.Granary or CityBuildingKind.Warehouse))continue;
                if(Math.Abs(house.Centre.X-target.X)>=d3 || Math.Abs(house.Centre.Y-target.Y)>=d3)continue;
                double dist=CityPoint.Distance(house.Centre,target);
                if(span.Length>0 && CityPoint.Dot(house.Centre-span.Centre,span.Outside)>0)dist+=26;
                if(dist<d1){c=b;d3=d2;b=a;d2=d1;a=house;d1=dist;}
                else if(dist<d2){c=b;d3=d2;b=house;d2=dist;}
                else if(dist<d3){c=house;d3=dist;}
            }
            return (a,d2<d1+19?b:null,d3<d1+25?c:null);
        }

        public static bool MirrorFirst(CityGrowth city,CityBuilding primary) =>
            primary!=null && (CityLandmarkPlanner.DoorKey(city.Site.Seed,primary.Centre)&4u)!=0;

        internal Dictionary<CityBuilding,(int Stage,bool Mirrored)> Losses(CityGrowth city,CityLayout layout,
            List<CityStreetWallPlan> rings,out CityBuilding active)
        {
            active=null;
            if((homesInner|homesMid|homesOuter)==0)return null;
            var losses=new Dictionary<CityBuilding,(int Stage,bool Mirrored)>();
            void Mark(CityBuilding b,int stage,bool mirrored)
            {
                if(b==null || stage<=0)return;
                if(!losses.TryGetValue(b,out var prior))losses[b]=(stage,mirrored);
                else if(stage>prior.Stage)losses[b]=(stage,prior.Mirrored);
            }
            for(int era=3;era>0;--era)
            {
                ulong homes=era==1?homesInner:era==2?homesMid:homesOuter;
                if(homes==0)continue;
                int rank=Rank(StandingMask,rings,era);
                var ring=rank<rings.Count?rings[rank]:null;
                for(int sector=0;sector<20;++sector)
                {
                    int level=(int)(homes>>(sector*2))&3;
                    if(level==0)continue;
                    var span=new CityWatchDamageSite(ring,sector);
                    var targets=Parcels(layout,city.Site.Centre,sector,span);
                    bool reverse=MirrorFirst(city,targets.first);
                    Mark(targets.first,level,reverse);
                    Mark(targets.second,level-1,!reverse);
                    Mark(targets.third,level-1,reverse);
                    if(Funded && District && Ring==era && Section==sector)active=targets.first;
                }
            }
            return losses;
        }
    }

    // On small enclosures one gate can occupy an entire survey sector.
    // Use its real threshold then, placing the works against the jamb so
    // that people still have a way through the open centre.
    public readonly struct CityWatchDamageSite
    {
        public readonly CityPoint Centre,Outside;
        public readonly double Length;
        public readonly bool Portal;
        public CityPoint Bench => Portal ? Centre+Outside.Perp*(Length*.48) : Centre;
        public double WorkWidth => Portal ? Math.Min(2.4,Length*.32) : Length;

        public CityWatchDamageSite(CityStreetWallPlan ring,int section)
        {
            var span=ring?.HitSpan(section)??default;
            Centre=span.Centre; Outside=span.Outside; Length=span.Length;
            Portal=false;
            if(Length>0 || ring==null)return;
            foreach(var gate in ring.Portals)
            {
                if (gate.Section!=section)continue;
                Centre=gate.Centre; Outside=gate.Outside; Length=gate.Width;
                Portal=true;
                break;
            }
        }
    }
}
