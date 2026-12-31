using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>Everyday occupations with their own working garments, props and work rhythm.</summary>
    internal enum TownProfession
    {
        Commoner, Farmer, Carpenter, Mason, Stonecutter, Porter, Apprentice, Smith, Merchant,
        Scholar, Fisher, Doctor, Weaver, Cook, Woodcutter, Child
    }

    /// <summary>
    /// Life-stage & occupation layer for the Han RT rig:
    ///   - Age classes (adult / child / teen / small child) reshape the body in the vertex shader with child
    ///     proportions (shorter limbs & torso, relatively larger head) — no extra meshes, fully instanced.
    ///   - Running reuses the walk cycle at 1.35–2.1× with a forward lean and crouched stride.
    ///   - Each profession picks a garment colour (nearest authored wardrobe pigment), straw hat / basket
    ///     props and its own work rhythm (hammering, hoeing, carrying, weaving, calm talk/reading).
    /// </summary>
    public sealed partial class HanTownVillager
    {
        private int ageClass;
        private bool running;
        private TownProfession profession = TownProfession.Commoner;
        private uint residentSeed;
        // A street palette variant belongs to the resident, independently
        // of the face shape. Children's tunics use all three pigment rows.
        private int residentStyle;
        private int residentEra = -1;
        private float baseHat = -1f;
        private float baseTunic = -1f;

        internal int AgeClass => ageClass;
        internal bool IsRunning => running;
        internal TownProfession Profession => profession;

        internal static int AgeClassFor(int age) => age >= 16 ? 0 : age >= 12 ? 2 : age >= 7 ? 1 : 3;

        /// <summary>Applies life stage (0 adult, 1 child, 2 teen, 3 small child) and occupation outfit.</summary>
        internal void SetLife(TownProfession job, int lifeStage, int era = 2)
        {
            if (properties == null) return;
            EndLabour();
            ageClass = Mathf.Clamp(lifeStage, 0, 3);
            var next=ageClass!=0 ? TownProfession.Child : job;
            if(studioCrown && profession!=next)ReleaseStudioCrown();
            profession = next;
            residentEra=era;
            ApplyLifeLook();
        }

        // When a city advances without rebuilding its roster, keep the
        // face, trade and current gait. Remove any temporary labour block
        // before repacking the resident's base material properties.
        internal void SetWardrobeEra(int era, int? personId = null, int? modernOverride = null)
        {
            int outfit = era == 5 ? modernOverride ?? RegisteredOutfit(personId) : 0;
            if ((residentEra == era && modernOutfit == outfit) || properties == null) return;
            EndLabour();
            residentEra = era;
            modernOutfit = outfit;
            ApplyLifeLook();
        }

        // Hair is part of the persistent identity. The body shape is not
        // a proxy for a beard and young residents are always clean shaven.
        static float FacialHair(uint seed,bool female,int age)=>
            female || age!=0 ? 0 : (TownCrowdResident.Hash(seed^0x87a2c391u)%7) switch { 1=>1, 2=>2, _=>0 };

        private void ApplyLifeLook()
        {
            if (properties == null || body == null) return;
            var look = properties.GetVector(LookId);
            if (baseHat < 0f) { baseHat = Mathf.Repeat(look.w, 10f); baseTunic = look.z; }
            int row = GarmentRow(profession, residentStyle);
            look.z = row >= 0 ? row : baseTunic;
            float hat = ProfessionHat(profession, baseHat);
            // Modern outfit occupies the tens of look.y. Civilian hats still
            // use the same visibility and coverage bits as the street crowd.
            bool civilian=GuardRole==TownGuardRole.Civilian;
            look.y = FacialHair(residentSeed,IsFemale,ageClass) + (civilian?modernOutfit*10f:0);
            if (!civilian)
            {
                hat=0;
                if(studioCrown)ReleaseStudioCrown();
            }
            if(residentEra>=0 && civilian)
            {
                int era=fieldEra>=0 ? fieldEra : modernOutfit>0 && residentEra<4 ? 5 : residentEra;
                hat=OutdoorHat(TownArchitecture.StyleOf(cultureFamily),profession,residentSeed,era,hat);
                if(studioCrown)hat=0;
                bool covered=hat==1 || studioCrown;
                look.z=TailoringTicket(look.z,residentSeed,profession,IsFemale,era,covered);
            }
            int code = ageClass + (running ? 4 : 0);
            look.w = hat + code * 10f;
            properties.SetVector(LookId, look);
            body.SetPropertyBlock(properties);
            if(studioCrown)studioCrown.SetPropertyBlock(properties);
        }

        private int modernOutfit;
        internal int ModernOutfit => modernOutfit;

        /// <summary>Switches this resident into contemporary clothing (0 = period costume, 1..8 = modern outfits).</summary>
        internal void SetModernOutfit(int outfit)
        {
            outfit = Mathf.Clamp(outfit, 0, ModernOutfitCount);
            if (outfit == modernOutfit || properties == null) return;
            modernOutfit = outfit;
            ApplyLifeLook();
        }

        internal const int ModernOutfitCount = 8;

        // Standalone builders use the same scalp, joint and hat cut as the
        // street crowd. The modern workwear palette includes reflective tape.
        internal void SetConstructionEra(int era)
        {
            if (profession != TownProfession.Mason || ageClass != 0)
                SetLife(TownProfession.Mason, 0, era);
            SetWardrobeEra(era, modernOverride: 8);
        }

        /// <summary>
        /// Contemporary wardrobe chosen by trade: office shirts for merchants/scholars/doctors, hi-vis workwear for builders,
        /// hoodies & bright tees for children, and a mix of jackets/jeans for everyone else.
        /// </summary>
        internal static int ModernOutfitFor(TownProfession job, int seed)
        {
            uint h = unchecked((uint)(seed + 7) * 2246822519u);
            int pick = (int)((h >> 11) % 8u);
            return job switch
            {
                TownProfession.Merchant or TownProfession.Scholar or TownProfession.Doctor => (pick & 1) == 0 ? 1 : 5,
                TownProfession.Mason or TownProfession.Carpenter or TownProfession.Stonecutter or TownProfession.Porter
                    or TownProfession.Smith or TownProfession.Woodcutter => (pick & 1) == 0 ? 8 : 3,
                TownProfession.Child => pick % 3 == 0 ? 2 : pick % 3 == 1 ? 4 : 7,
                TownProfession.Cook or TownProfession.Weaver => (pick & 1) == 0 ? 7 : 1,
                _ => 1 + pick
            };
        }

        // Use the same decision in a field trip and a street instance. No
        // dependence on animation phase, hour, crowd index or rainfall.
        static float OutdoorHat(TownArchitecture.CultureStyle region,TownProfession job,uint identity,int era,float fallback)
        {
            if(era>=4)
            {
                if(job is TownProfession.Farmer or TownProfession.Fisher or TownProfession.Mason or
                    TownProfession.Carpenter or TownProfession.Stonecutter or TownProfession.Woodcutter)
                    return 1f;
                if(job is not (TownProfession.Commoner or TownProfession.Porter or TownProfession.Apprentice))
                    return 0f;
                int chance=region==TownArchitecture.CultureStyle.WinterCamp?8:
                    job==TownProfession.Porter?5:era==4?4:2;
                return (int)(TownCrowdResident.Hash(identity^0xa8ba44c1u)%10)<chance?1f:0f;
            }
            if(era<1 || job is not (TownProfession.Commoner or TownProfession.Merchant
                or TownProfession.Weaver or TownProfession.Scholar)) return fallback;
            int rate=region switch
            {
                TownArchitecture.CultureStyle.WinterCamp=>9,
                TownArchitecture.CultureStyle.Arab or TownArchitecture.CultureStyle.India or
                    TownArchitecture.CultureStyle.Persepolis or TownArchitecture.CultureStyle.Swahili=>7,
                TownArchitecture.CultureStyle.Youmu or TownArchitecture.CultureStyle.Slavonic or
                    TownArchitecture.CultureStyle.Manzhou or TownArchitecture.CultureStyle.Xizang=>5,
                TownArchitecture.CultureStyle.Frankish or TownArchitecture.CultureStyle.Viking or
                    TownArchitecture.CultureStyle.Germanic or TownArchitecture.CultureStyle.Western=>3,
                _=>0
            };
            return (int)(TownCrowdResident.Hash(identity^0xc6b7194du)%10)<rate?1:fallback;
        }

        internal static float ProfessionHat(TownProfession job, float fallback) => job switch
        {
            TownProfession.Farmer or TownProfession.Fisher or TownProfession.Woodcutter => 1f,  // straw hat
            TownProfession.Porter => 1f, // basket follows the manifest, never the job title
            TownProfession.Scholar or TownProfession.Merchant or TownProfession.Doctor
                or TownProfession.Smith or TownProfession.Child => 0f,                            // bare-headed
            _ => fallback
        };

        /// <summary>Packed _HanLook.w for instanced crowds: hat/basket units + life-stage/running tens.</summary>
        internal static float PackLookW(float hat, int lifeStage, bool run) => Mathf.Repeat(hat, 10f) + (Mathf.Clamp(lifeStage, 0, 3) + (run ? 4 : 0)) * 10f;

        internal static TownProfession ProfessionOf(string trade, int seed = 0)
        {
            switch (trade)
            {
                case "农户": case "农夫": case "佃农": return TownProfession.Farmer;
                case "木匠": return TownProfession.Carpenter;
                case "泥瓦匠": return TownProfession.Mason;
                case "石匠": return TownProfession.Stonecutter;
                case "脚夫": case "搬运工": return TownProfession.Porter;
                case "学徒": return TownProfession.Apprentice;
                case "铁匠": return TownProfession.Smith;
                case "商贾": case "摊商": case "商贩": return TownProfession.Merchant;
                case "书生": case "学子": return TownProfession.Scholar;
                case "渔夫": return TownProfession.Fisher;
                case "郎中": case "医者": return TownProfession.Doctor;
                case "织女": case "织工": return TownProfession.Weaver;
                case "厨娘": case "厨子": return TownProfession.Cook;
                case "樵夫": return TownProfession.Woodcutter;
                case "孩童": return TownProfession.Child;
                case "工匠":
                    switch (Math.Abs(seed) % 4) { case 0: return TownProfession.Smith; case 1: return TownProfession.Carpenter; case 2: return TownProfession.Weaver; default: return TownProfession.Mason; }
                case "居民":
                    switch (Math.Abs(seed) % 4) { case 0: return TownProfession.Scholar; case 1: return TownProfession.Doctor; case 2: return TownProfession.Cook; default: return TownProfession.Commoner; }
                default: return TownProfession.Commoner;
            }
        }

        // Desired garment hues (sRGB) per profession; matched to the nearest authored wardrobe pigment row.
        static Color ProfessionColor(TownProfession job, int variant) => job switch
        {
            TownProfession.Farmer => new Color(.72f, .62f, .44f),
            TownProfession.Carpenter => new Color(.55f, .38f, .22f),
            TownProfession.Mason => new Color(.58f, .57f, .53f),
            TownProfession.Stonecutter => new Color(.38f, .40f, .43f),
            TownProfession.Porter => new Color(.30f, .37f, .54f),
            TownProfession.Apprentice => new Color(.55f, .66f, .42f),
            TownProfession.Smith => new Color(.22f, .20f, .19f),
            TownProfession.Merchant => new Color(.18f, .32f, .64f),
            TownProfession.Scholar => new Color(.90f, .88f, .80f),
            TownProfession.Fisher => new Color(.24f, .48f, .50f),
            TownProfession.Doctor => new Color(.20f, .38f, .28f),
            TownProfession.Weaver => new Color(.74f, .30f, .34f),
            TownProfession.Cook => new Color(.82f, .74f, .60f),
            TownProfession.Woodcutter => new Color(.42f, .43f, .24f),
            TownProfession.Child => (variant % 3) switch
            {
                0 => new Color(.86f, .34f, .24f),
                1 => new Color(.95f, .66f, .22f),
                _ => new Color(.40f, .62f, .80f)
            },
            _ => new Color(-1f, 0f, 0f)
        };

        static readonly Dictionary<int, int> garmentRowCache = new Dictionary<int, int>();

        internal static int GarmentRow(TownProfession job, int variant = 0)
        {
            if (assets == null || job == TownProfession.Commoner) return -1;
            int key = (int)job * 8 + (job == TownProfession.Child ? variant % 3 : 0);
            if (garmentRowCache.TryGetValue(key, out int cached)) return cached;
            var target = ProfessionColor(job, variant);
            int row = target.r < 0f ? -1 : assets.NearestGarmentRow(target);
            garmentRowCache[key] = row;
            return row;
        }

        // Work rhythm per profession, built from slices of the authored work clip (or a calm idle).
        private Vector4 WorkPlayback(float time)
        {
            var work = assets.Clips[(int)Motion.Work];
            int first = work.First, count = work.Count;
            float duration = work.Duration;
            (int from, int to, float rate, bool calm) style = profession switch
            {
                TownProfession.Smith or TownProfession.Carpenter or TownProfession.Stonecutter or TownProfession.Mason
                    => (0, Math.Max(2, count / 2), 1.75f, false),                      // quick hammer strikes
                TownProfession.Farmer or TownProfession.Woodcutter => (0, count, .85f, false), // long hoe / axe swings
                TownProfession.Porter or TownProfession.Fisher => (count / 3, count, .95f, false), // bend, lift & haul
                TownProfession.Weaver or TownProfession.Cook => (count * 3 / 5, count, 1.45f, false), // busy hands
                TownProfession.Merchant or TownProfession.Scholar or TownProfession.Doctor => (0, 0, .7f, true), // talk / read
                TownProfession.Child => (0, 0, 1.6f, true),                              // fidgeting play
                _ => (0, count, 1f, false)
            };
            if (style.calm) return assets.Clips[(int)Motion.Idle].Playback(style.rate, time);
            int sliceCount = Mathf.Clamp(style.to - style.from, 1, count);
            float sliceDuration = duration * sliceCount / Mathf.Max(1, count);
            return new Vector4(first + style.from, sliceCount, style.rate / Mathf.Max(.05f, sliceDuration),
                Mathf.Repeat(time / Mathf.Max(.05f, sliceDuration), 1f));
        }

        private sealed partial class SharedAssets
        {
            private int[] garmentRows;

            public int NearestGarmentRow(Color target)
            {
                if (garmentRows == null)
                {
                    var set = new HashSet<int> { 6, 7, 8 };
                    foreach (var outfit in outfits.Values) { set.Add(outfit.Primary); set.Add(outfit.Alternate); }
                    int rows = civilianPalette.Length / 16;
                    var list = new List<int>();
                    foreach (int r in set) if (r >= 0 && r < rows) list.Add(r);
                    list.Sort();
                    garmentRows = list.ToArray();
                }
                int best = -1;
                float bestD = float.MaxValue;
                foreach (int r in garmentRows)
                {
                    int o = r * 16 + 2 * 4; // column 2 = authored base pigment
                    if (civilianPalette[o + 3] > 127) continue; // skip metallic rows
                    float dr = civilianPalette[o] / 255f - target.r;
                    float dg = civilianPalette[o + 1] / 255f - target.g;
                    float db = civilianPalette[o + 2] / 255f - target.b;
                    float d = dr * dr * .30f + dg * dg * .59f + db * db * .11f + (dr - dg) * (dr - dg) * .1f + (dg - db) * (dg - db) * .1f;
                    if (d < bestD) { bestD = d; best = r; }
                }
                return best;
            }
        }
    }
}
