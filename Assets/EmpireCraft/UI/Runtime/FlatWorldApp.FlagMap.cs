using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    // 国旗图层(照模组 SmoothBorders.Flags，用户 2026-12-08 "地图上的国旗图层也用生成的旗")：政区图的一种上色，
    // 归属、国界、国名、点选全照列国版图，只换各方领土的颜色——
    //   · 一方：帝国算一方，取中央国的旗；不在帝国里的国取自己的；
    //   · 领土整片涂那面旗的底色，旗上的主纹缩小摆在领土中间：中间 = 各格的重心，主纹边长取领土范围
    //     (横竖两个方向各截去两头 2% 的那一段，海外飞地不算)短边的一半，至多 FlagMarkMax 格、至少 FlagMarkMin 格；
    //   · 撞色：挨着的两方底色太近，编号靠后的一方底色往它自己的国家色上偏一档，还近再偏，至多三档；
    //   · 没有生成旗的(取不到文明的)整片涂国家色，不摆主纹。
    // 颜色写进 _OwnerTex(A 是国界号，同一方同一个号，国界只描在两方之间)，着色器照旧按它上色。
    public sealed partial class FlatWorldApp
    {
        sealed class FlagParty
        {
            public Realm Realm;
            public byte BorderId;
            public int[] Hx, Hy;
            public double SumX, SumY;
            public long Count;
            public PolityFlags.MapMark Mark;
            public Color32 Nation, Ground;
            public float Cx, Cy, Half;
            public readonly List<int> Near = new List<int>();
        }

        const int FlagBin = 8;
        const float FlagTrim = 0.02f, FlagMarkShare = 0.5f, FlagMarkMax = 112f, FlagMarkMin = 10f;
        const float FlagClash = 64f, FlagToneStep = 0.28f;
        const int FlagToneMax = 3;

        int[] flagPartyOfTile = Array.Empty<int>();

        void PaintFlagTerritory(EmpireWorld w, Color32[] pixels)
        {
            int width = w.Width, height = w.Height;
            int size = Math.Min(pixels.Length, w.TileCity.Length);
            if (flagPartyOfTile.Length != size) flagPartyOfTile = new int[size];
            var tileCity = w.TileCity;
            var cities = w.Cities;
            PolityFlags.KitPath = System.IO.Path.Combine(Application.streamingAssetsPath, "flagkit", "FlagKit.bin");

            // 各格归哪一方(编号从 1 起，按国编号排，撞色时编号靠后的让)
            var partyIndex = new Dictionary<int, int>();
            var parties = new List<FlagParty> { null };
            var realmParty = new Dictionary<int, int>();
            int PartyOf(Realm realm)
            {
                if (realm == null || !realm.Alive) return 0;
                if (realmParty.TryGetValue(realm.Id, out int known)) return known;
                Realm core = realm.GetEmpire()?.CoreKingdom;
                Realm owner = core != null && core.Alive ? core : realm;
                if (!partyIndex.TryGetValue(owner.Id, out int index))
                {
                    index = parties.Count;
                    partyIndex[owner.Id] = index;
                    parties.Add(new FlagParty
                    {
                        Realm = owner, BorderId = (byte)(owner.Id % 255 + 1),
                        Hx = new int[width / FlagBin + 1], Hy = new int[height / FlagBin + 1],
                    });
                }
                realmParty[realm.Id] = index;
                return index;
            }

            for (int t = 0; t < size; t++)
            {
                int c = tileCity[t];
                flagPartyOfTile[t] = c < 0 || c >= cities.Count || !cities[c].Alive ? 0 : PartyOf(cities[c].Realm);
            }
            foreach (var region in WildernessSystem.Regions)
            foreach (int tile in region.Zones)
            {
                if ((uint)tile >= size || tileCity[tile] >= 0) continue;
                flagPartyOfTile[tile] = PartyOf(ClaimedWildernessAt(w, tile));
            }

            // 各方的直方图、重心；谁挨着谁
            var pairs = new HashSet<long>();
            for (int y = 0; y < height; y++)
            {
                int row = y * width;
                if (row + width > size) break;
                int left = 0;
                for (int x = 0; x < width; x++)
                {
                    int p = flagPartyOfTile[row + x];
                    if (p == 0) { left = 0; continue; }
                    if (left != 0 && left != p) pairs.Add(Pair(p, left));
                    left = p;
                    if (y > 0)
                    {
                        int below = flagPartyOfTile[row - width + x];
                        if (below != 0 && below != p) pairs.Add(Pair(p, below));
                    }
                    var party = parties[p];
                    party.Hx[x / FlagBin]++;
                    party.Hy[y / FlagBin]++;
                    party.SumX += x; party.SumY += y; party.Count++;
                }
            }
            foreach (long pair in pairs)
            {
                int a = (int)(pair >> 32), b = (int)(pair & 0xFFFFFFFF);
                parties[Math.Max(a, b)].Near.Add(Math.Min(a, b));
            }

            // 各方的旗、主纹落点、底色(编号小的先排，大的遇到近色的邻居往国家色上偏)
            for (int i = 1; i < parties.Count; i++)
            {
                var party = parties[i];
                uint col = party.Realm.Color;
                party.Nation = new Color32((byte)(col >> 16), (byte)(col >> 8), (byte)col, 255);
                if (party.Count == 0) { party.Ground = party.Nation; continue; }
                var polity = w.Chronicle?.ActiveForRealm(party.Realm.Id);
                try { party.Mark = polity != null ? PolityFlags.MapMarkOf(w, polity.PolityId) : null; }
                catch (Exception e) { Debug.LogWarning("[EmpireCraft] flag map: " + e.Message); party.Mark = null; }
                Span(party.Hx, out int x0, out int x1);
                Span(party.Hy, out int y0, out int y1);
                float shorter = Math.Min(x1 - x0 + 1, y1 - y0 + 1) * FlagBin;
                party.Half = Math.Min(FlagMarkMax, Math.Max(FlagMarkMin, shorter * FlagMarkShare)) * 0.5f;
                party.Cx = (float)(party.SumX / party.Count) + 0.5f;
                party.Cy = (float)(party.SumY / party.Count) + 0.5f;
                if (party.Mark == null) { party.Ground = party.Nation; continue; }
                int tone = 0;
                Color32 ground = Mix(party.Mark.Ground, party.Nation, tone);
                while (tone < FlagToneMax && Clashes(ground, party.Near, parties)) ground = Mix(party.Mark.Ground, party.Nation, ++tone);
                party.Ground = ground;
            }

            // 上色：底色，落在主纹上的取主纹
            for (int t = 0; t < size; t++)
            {
                int p = flagPartyOfTile[t];
                if (p == 0) { pixels[t] = default; continue; }
                var party = parties[p];
                Color32 c = party.Ground;
                var mark = party.Mark;
                if (mark != null)
                {
                    float dx = t % width + 0.5f - party.Cx, dy = t / width + 0.5f - party.Cy, half = party.Half;
                    if (dx > -half && dx < half && dy > -half && dy < half)
                    {
                        float scale = mark.Size / (half * 2f);
                        // 主纹自上而下，地图的格行自南向北
                        int u = (int)((dx + half) * scale), v = (int)((half - dy) * scale);
                        if (u >= 0 && u < mark.Size && v >= 0 && v < mark.Size)
                        {
                            int texel = mark.Argb[v * mark.Size + u];
                            if (texel != 0) c = new Color32((byte)(texel >> 16), (byte)(texel >> 8), (byte)texel, 255);
                        }
                    }
                }
                c.a = party.BorderId;
                pixels[t] = c;
            }
        }

        static long Pair(int a, int b) => a < b ? (long)a << 32 | (uint)b : (long)b << 32 | (uint)a;

        // 直方图截去两头各 2% 之后的那一段(按块)
        static void Span(int[] counts, out int from, out int to)
        {
            long total = 0;
            int first = -1, last = -1;
            for (int i = 0; i < counts.Length; i++)
            {
                if (counts[i] == 0) continue;
                if (first < 0) first = i;
                last = i;
                total += counts[i];
            }
            from = first; to = last;
            if (total == 0) { from = to = 0; return; }
            long cut = (long)(total * FlagTrim), sum = 0;
            for (int i = first; i <= last; i++) { sum += counts[i]; if (sum > cut) { from = i; break; } }
            sum = 0;
            for (int i = last; i >= first; i--) { sum += counts[i]; if (sum > cut) { to = i; break; } }
            if (to < from) { from = first; to = last; }
        }

        // 旗的底色往国家色上偏 tone 档
        static Color32 Mix(int ground, Color32 nation, int tone)
        {
            float k = tone * FlagToneStep;
            int r = (ground >> 16) & 0xFF, g = (ground >> 8) & 0xFF, b = ground & 0xFF;
            return new Color32((byte)(r + (nation.r - r) * k), (byte)(g + (nation.g - g) * k), (byte)(b + (nation.b - b) * k), 255);
        }

        // 同已经排好的邻居(编号比它小的)里哪一方的底色太近
        static bool Clashes(Color32 ground, List<int> near, List<FlagParty> parties)
        {
            for (int i = 0; i < near.Count; i++)
            {
                var other = parties[near[i]];
                if (other == null || other.Count == 0) continue;
                float dr = ground.r - other.Ground.r, dg = ground.g - other.Ground.g, db = ground.b - other.Ground.b;
                if (2f * dr * dr + 4f * dg * dg + 3f * db * db < FlagClash * FlagClash) return true;
            }
            return false;
        }
    }
}
