using System;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal enum TownStreetDuty { Errand, Market, Porter, Artisan, Neighbour, Farmer, Play }
    internal enum TownStreetMotion { Idle, Walk, Work }

    internal sealed class TownCrowdResident
    {
        internal readonly TownPersonRef Person;
        internal readonly Person Record;
        internal TownSettlement.StreetPerson Household;
        internal readonly bool Female;
        internal readonly int Style;
        readonly string localName;
        readonly int localAge;
        internal string Name => Record != null ? Record.FullName() : Household?.Name ?? localName;
        internal int Age => Record != null ? Record.Age() : Household?.Age ?? localAge;
        internal Vector2 Position;
        internal Vector3 Feet, Head;
        internal bool Drawn, AtNight, InNightMarket, Carrying;
        internal TownStreetMotion Motion;
        internal Vector4 Pose;
        TownStreetMotion lastMotion;
        bool sampledPose;
        float transitionFrom, transitionAt;
        internal readonly TownCrowdRoute Route;
        readonly TownStreetDuty duty;
        readonly float start, end, stride, stop, phase, lane, pairedSide;
        internal readonly float PoseOffset;
        internal readonly int AgeClass;              // 0 adult, 1 child, 2 teen, 3 small child
        internal readonly TownProfession Profession;
        // Children dash between doorsteps: the accelerated walk cycle plus a forward lean reads as running.
        internal bool Running => Motion == TownStreetMotion.Walk && stride > 1.5f;
        internal float NormalizedLateralRatio => Route != null && Route.VisualHalfWidth > 1e-4f
            ? Mathf.Abs(lane) / Route.VisualHalfWidth : 0f;
        internal bool IsOnModernSidewalk => Route != null && Route.ModernSidewalk
            && NormalizedLateralRatio >= .73f && NormalizedLateralRatio <= .98f;

        internal string Trade => duty switch
        {
            TownStreetDuty.Market => "摊商", TownStreetDuty.Porter => "搬运工", TownStreetDuty.Artisan => "工匠",
            TownStreetDuty.Farmer => "农户", TownStreetDuty.Neighbour => "街坊", TownStreetDuty.Play => "孩童", _ => "居民"
        };

        internal string Activity => AtNight
            ? (InNightMarket
                ? (Motion == TownStreetMotion.Walk
                    ? (duty == TownStreetDuty.Market ? "挑灯穿行夜市" : "逛夜市赏花灯")
                    : (duty == TownStreetDuty.Market ? "夜市招徕食客" : "在夜市摊前吃宵夜"))
                : (Motion == TownStreetMotion.Walk ? "沿街灯赶路归家" : "在路灯下歇脚"))
            : Motion == TownStreetMotion.Walk ? duty switch
        {
            TownStreetDuty.Market => "往返集市", TownStreetDuty.Porter => Carrying ? "提篮沿街送货" : "空手返回取货", TownStreetDuty.Artisan => "前往工坊",
            TownStreetDuty.Farmer => "沿田边小路行走", TownStreetDuty.Neighbour => "赴街口相会", TownStreetDuty.Play => "在街巷追逐嬉戏", _ => "沿街办事"
        } : duty switch
        {
            TownStreetDuty.Market => "照看摊位", TownStreetDuty.Porter => "搬卸货物", TownStreetDuty.Artisan => "整理工具",
            TownStreetDuty.Farmer => "查看农具", TownStreetDuty.Neighbour => "与街坊交谈", TownStreetDuty.Play => "蹲在路边玩耍", _ => "在路旁歇脚"
        };

        internal TownCrowdResident(TownSite site, int slot, Person record, TownCrowdRoute route, uint seed, bool meeting)
        {
            int local = TownSettlement.MaxCrew + slot;
            Person = record == null ? TownPersonRef.Local(local) : TownPersonRef.Recorded(record.Id);
            Record = record;
            var identity = new TownResidentIdentity(site.Key, record?.Id ?? local);
            Female = record == null ? identity.Female : record.Sex == Sex.Female;
            // Roughly one street local in five is a child (small children, children and teens).
            bool youngster = record == null && !meeting && Fraction(seed + 21) < .2f;
            localAge = youngster ? 4 + (int)(seed % 12) : 18 + (int)(seed % 42);
            if (record == null)
            {
                var world = site.City?.World;
                if (world == null) localName = "居民 " + (local + 1);
                else
                {
                    string family = site.Family;
                    string surname = Names.Surname(world, identity.Subject, family);
                    string given = Names.Given(world, Female ? Sex.Female : Sex.Male, identity.Subject, family);
                    bool joined = given.EndsWith("·", StringComparison.Ordinal) || given.EndsWith("・", StringComparison.Ordinal);
                    localName = CultureNames.GivenFirst(family) ? given + (joined ? "" : " ") + surname : surname + given;
                }
            }
            Route = route;
            Style = (int)(Hash(seed + 3) % 6);
            stride = .82f + .43f * Fraction(seed + 4);
            PoseOffset = 3.9f * Fraction(seed + 5);
            duty = meeting ? TownStreetDuty.Neighbour : route.District switch
            {
                TownDistrict.Trade => TownStreetDuty.Market, TownDistrict.Production => (seed & 1) == 0 ? TownStreetDuty.Porter : TownStreetDuty.Artisan,
                TownDistrict.Farming => TownStreetDuty.Farmer, TownDistrict.Housing => TownStreetDuty.Errand,
                TownDistrict.Civic => TownStreetDuty.Errand, _ => (TownStreetDuty)(seed % 4)
            };
            int ageNow = record != null ? record.Age() : localAge;
            AgeClass = HanTownVillager.AgeClassFor(ageNow);
            if (AgeClass != 0 && !meeting)
            {
                duty = TownStreetDuty.Play;
                // Small children toddle, children & teens sprint (1.7–2.4 m/s) between short pauses.
                stride = AgeClass == 3 ? 1.05f + .25f * Fraction(seed + 4) : 1.7f + .7f * Fraction(seed + 4);
            }
            Profession = AgeClass != 0 ? TownProfession.Child : HanTownVillager.ProfessionOf(Trade, (int)(seed >> 3));
            // The ends of a street may be gate leaves or doorsteps. Stop indoors of
            // both gate lines and distribute destinations along the usable street.
            float inset = Mathf.Min(route.Length * .2f, 1.65f);
            float usable = route.Length - inset * 2;
            uint schedule = meeting ? Hash((uint)(site.Key * 31 + slot / 12)) : seed;
            start = inset + usable * (.01f + .22f * Fraction(schedule + 11));
            end = inset + usable * (.52f + .46f * Fraction(schedule + 12));
            pairedSide = (slot & 1) == 0 ? 1 : -1;
            if (meeting) stride = .95f;
            if (route.ModernSidewalk)
            {
                // Modern metropolis streets have raised concrete sidewalks on both sides (|x| in [0.72, 0.985] of VisualHalfWidth).
                // Pedestrians walk strictly inside the paved sidewalk band [0.77, 0.93] — NEVER down the asphalt vehicle lanes!
                float sidewalkSign = meeting
                    ? (((slot / 12) & 1) == 0 ? 1f : -1f)
                    : (Fraction(seed + 6) < .5f ? 1f : -1f);
                float ratio = meeting
                    ? (pairedSide > 0 ? .80f : .90f)
                    : Mathf.Lerp(.77f, .93f, Fraction(seed + 13));
                lane = sidewalkSign * route.VisualHalfWidth * ratio;
            }
            else
            {
                lane = route.Width * (meeting ? pairedSide * .58f : (Fraction(seed + 6) * 2 - 1) * .65f);
            }
            stop = duty switch
            {
                TownStreetDuty.Neighbour => 6.2f, TownStreetDuty.Market => 8f + 4f * Fraction(seed + 9),
                TownStreetDuty.Porter => 2.8f, TownStreetDuty.Errand => 1.1f, TownStreetDuty.Play => 1.4f + 1.6f * Fraction(seed + 9),
                _ => 3.5f + 2f * Fraction(seed + 9)
            };
            phase = Fraction(schedule + 7) * (2 * (end - start) / stride + stop + .6f);
        }

        internal static uint Hash(uint x)
        {
            unchecked { x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; return x ^ (x >> 16); }
        }

        internal static float Fraction(uint x) => (Hash(x) >> 8) / 16777216f;

        // The authored walk plants its foot about 0.058 m per 1/20-second frame.
        internal float AnimationTime(float clock) => clock * (Motion == TownStreetMotion.Walk ? stride / 1.16f : 1) + PoseOffset;

        internal Vector4 BlendPose(float sample, float clock)
        {
            if (!sampledPose) { sampledPose = true; lastMotion = Motion; transitionAt = -1; }
            if (lastMotion != Motion)
            {
                transitionAt = clock; transitionFrom = Pose.y; lastMotion = Motion;
            }
            float t = Mathf.Clamp01((clock - transitionAt) / .16f);
            Pose = t >= 1 ? new Vector4(sample, sample, 1, 0) :
                new Vector4(transitionFrom, sample, t * t * (3 - 2 * t), 0);
            return Pose;
        }

        internal bool Place(float clock, float scale, out Vector3 ground, out Quaternion frame, out Vector2 facing)
        {
            float travel = (end - start) / stride;
            float time = Mathf.Repeat(clock + phase, 2 * travel + stop + .6f);
            bool outward = time < travel, atEnd = !outward && time < travel + stop;
            bool returning = !outward && !atEnd && time < 2 * travel + stop;
            Carrying = !AtNight && duty == TownStreetDuty.Porter && (outward || atEnd && time < travel + stop * .45f);
            float distance = outward ? start + time * stride : returning ? end - (time - travel - stop) * stride : atEnd ? end : start;
            Motion = outward || returning ? TownStreetMotion.Walk :
                !AtNight && atEnd && duty != TownStreetDuty.Errand && duty != TownStreetDuty.Neighbour ? TownStreetMotion.Work : TownStreetMotion.Idle;
            bool placed = Route.Sample(distance, lane, scale, out Position, out facing, out ground, out frame);
            if (returning) facing = -facing;
            else if (!outward && !returning)
            {
                float laneSign = lane >= 0 ? 1f : -1f;
                float side = duty == TownStreetDuty.Neighbour
                    ? (Route.ModernSidewalk ? pairedSide * laneSign : -pairedSide)
                    : laneSign;
                facing = new Vector2(facing.y, -facing.x) * side;
            }
            return placed;
        }
    }
}
