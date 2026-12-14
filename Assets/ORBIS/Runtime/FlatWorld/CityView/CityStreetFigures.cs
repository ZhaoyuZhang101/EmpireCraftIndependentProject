using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    // Metres, facing +Z. These are immutable pose meshes with no transforms, skeletons or
    // materials of their own. The street renderer owns the instancing cache and its lifetime.
    internal static class CityStreetFigures
    {
        internal static Mesh Build(string family, int era, int costume, int variant, int pose, bool detailed)
        {
            if (era < 0 || era > 5 || costume < 0 || costume > 5 || variant < 0 || variant > 2 || pose < -1 || pose > 12)
                return null;
            var figure = new Figure(Style(family), era, costume, variant, pose, detailed);
            var mesh = new Mesh { name = $"Street figure {family} {era}.{costume}.{variant} pose {pose}" };
            mesh.SetVertices(figure.positions);
            mesh.SetNormals(figure.normals);
            mesh.SetColors(figure.colours);
            mesh.SetTriangles(figure.indices, 0, true);
            return mesh;
        }

        enum Dress { Western, North, East, Island, Steppe, Desert, Indigo, Woven, Classical, Forest }
        static Dress Style(string family)
        {
            var name = (family ?? "").Trim();
            if (name.StartsWith("Culture_", StringComparison.OrdinalIgnoreCase)) name = name.Substring(8);
            return name.ToLowerInvariant() switch
            {
                "huaxia" or "china" or "aosong" or "shanhai" or "华夏" or "華夏" or "现代中国" or "現代中國" or
                "澳洲人" or "山海经" or "山海經" => Dress.East,
                "japan" or "日本" => Dress.Island,
                "manzhou" or "nvzhen" or "jurchen" or "女真" or "youmu" or "nomad" or "yurt" or "游牧" or
                "遊牧" or "wintercamp" or "nomad_winter" or "xizang" or "tibet" or "青藏" => Dress.Steppe,
                "arab" or "arabic" or "阿拉伯" or "kosher" or "犹太" or "猶太" or "egypt" or "埃及" => Dress.Desert,
                "india" or "印度" or "persepolis" or "persia" or "波斯" or "swahili" or "斯瓦希里" => Dress.Indigo,
                "bantu" or "班图" or "班圖" or "zulu" or "祖鲁" or "祖魯" or "aztec" or "阿兹特克" or "阿茲特克" => Dress.Woven,
                "roma" or "罗马" or "羅馬" or "emperor" or "帝皇" => Dress.Classical,
                "viking" or "维京" or "維京" or "germanic" or "日耳曼" or "slavonic" or "斯拉夫" => Dress.North,
                "elffancy" or "精灵幻想" or "精靈幻想" or "ojibwe" or "woodland" or "奥吉布瓦" or "奧吉布瓦" => Dress.Forest,
                _ => Dress.Western
            };
        }

        static Color32 Ink(int rgb, byte a = 255) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, a);
        static Color32 Shade(Color32 c, float k) => new Color32((byte)Math.Min(255, c.r * k),
            (byte)Math.Min(255, c.g * k), (byte)Math.Min(255, c.b * k), c.a);

        // A cross-section through a sleeve, head, shoe or piece of clothing. Shared sections
        // let the silhouette bend at a knee or elbow without gaps between adjacent boxes.
        readonly struct Ring
        {
            public readonly Vector3 A, B, C, D;
            public Ring(Vector3 p, Vector3 x, Vector3 z)
            {
                A = p - x - z; B = p + x - z; C = p + x + z; D = p - x + z;
            }
        }

        sealed class Figure
        {
            internal readonly List<Vector3> positions, normals;
            internal readonly List<int> indices;
            internal readonly List<Color32> colours;
            readonly int era, variant, pose;
            readonly Dress dress;
            readonly bool fine, woman, carrier, guard, rich, walking, acting, eastern, wrap;
            readonly Color32 skin, hair, coat, cloth, trim, belt, boots, trousers;
            static readonly Color32 Linen = Ink(0xf0dbb2), Gold = Ink(0xe7af52), Dark = Ink(0x312629);
            readonly Vector3 root, across, forward;
            readonly float scale, shoulder, sway;
            float kneeSlope;

            internal Figure(Dress dress, int era, int costume, int variant, int pose, bool detailed)
            {
                this.dress = dress; this.era = era; this.variant = variant; this.pose = pose; fine = detailed;
                woman = costume == 1; carrier = costume == 2; guard = costume == 3 || costume == 4; rich = costume == 5;
                walking = pose >= 0 && pose < 8; acting = pose >= 8 && pose < 12;
                eastern = dress == Dress.East || dress == Dress.Island;
                wrap = dress == Dress.Desert || dress == Dress.Indigo || dress == Dress.Woven;
                int n = fine ? 1030 : 335;
                positions = new List<Vector3>(n); colours = new List<Color32>(n);
                normals = new List<Vector3>(n); indices = new List<int>(n * 3 / 2);
                scale = 1 + (variant - 1) * .025f + (woman ? -.032f : guard ? .025f : 0);
                shoulder = (guard ? .228f : woman ? .179f : .2f) + (variant == 1 ? .013f : 0);

                int Pick(int a, int b, int c) => variant == 0 ? a : variant == 1 ? b : c;
                skin = Ink(dress == Dress.Woven ? Pick(0xaa6946, 0x864931, 0xc47e50) :
                    wrap ? Pick(0xc78859, 0xab6844, 0xdba06e) : Pick(0xe3ab78, 0xd79664, 0xefba89));
                hair = Ink(dress == Dress.North || dress == Dress.Western ?
                    Pick(0x583831, 0xb27a3d, 0x784730) : Pick(0x30272a, 0x49302a, 0x292331));
                int fabric = dress switch
                {
                    Dress.East => Pick(0x527c89, 0x977144, 0x53745e),
                    Dress.Island => Pick(0x3d5275, 0x753b4a, 0x657673),
                    Dress.Steppe => Pick(0x82543b, 0x994437, 0x386b79),
                    Dress.Desert => Pick(0xdfbd82, 0x467b7a, 0xd8c9a1),
                    Dress.Indigo => Pick(0x426185, 0xae5740, 0xe2a544),
                    Dress.Woven => Pick(0xcf8038, 0x36827f, 0xb2392d),
                    Dress.Classical => Pick(0xd6c5a0, 0xae4637, 0x6e637f),
                    Dress.North => Pick(0x747c64, 0x854d3c, 0x576b84),
                    Dress.Forest => Pick(0x58764e, 0x916743, 0x497a70),
                    _ => Pick(0x748654, 0x4e6985, 0xa5563c)
                };
                if (era <= 1) fabric = era == 0 ? Pick(0x996740, 0x91684d, 0xae8650) : Pick(0xa5895c, 0x767955, 0xa8694d);
                if (woman && era > 1) fabric = Pick(0xb95151, 0x437f79, 0x986080);
                if (carrier && era > 1) fabric = Pick(0x9f603b, 0x72885c, 0x63848c);
                if (rich) fabric = era >= 4 ? Pick(0x454e60, 0x423c49, 0x433e39) : Pick(0x853c42, 0x4b6284, 0x694466);
                if (guard) fabric = costume == 3 ? Pick(0x305883, 0x22637a, 0x394d75) : Pick(0x9d302b, 0xab4738, 0x8a3436);
                cloth = Ink(fabric);
                coat = era == 4 && !guard ? Shade(cloth, .82f) : cloth;
                trim = guard || rich ? Gold : era <= 1 ? Ink(0xd7b77e) : eastern && woman ? Ink(0xf0b978) : Linen;
                belt = rich || woman && era > 1 ? Ink(0x733c39) : Ink(0x55372c);
                trousers = Ink(era == 5 ? Pick(0x344255, 0x485c67, 0x363942) :
                    guard ? 0x35303b : Pick(0x4a3e3a, 0x554740, 0x393b42));
                boots = Ink(era >= 4 ? 0x30292b : Pick(0x483029, 0x392a28, 0x514036));

                // Four samples of planted travel followed by four of recovery. At double support
                // the pelvis is lower. The chest counter-rotates as weight shifts over the stance leg.
                float t = walking ? pose * ((float)Math.PI / 4) : 0;
                sway = walking ? (float)Math.Sin(t) : 0;
                float yaw = walking ? .115f * (float)Math.Cos(t) : acting ?
                    (pose == 8 ? -.22f : pose == 9 ? -.46f : pose == 10 ? .47f : .16f) : 0;
                across = new Vector3((float)Math.Cos(yaw), 0, -(float)Math.Sin(yaw));
                forward = new Vector3(-across.z, 0, across.x);
                root = new Vector3(.033f * sway, walking ? .819f + .048f * sway * sway :
                    acting ? (pose == 10 ? .753f : .791f) : .861f, acting ? (pose == 10 ? .135f : -.024f) : 0);
                Leg(-1); Leg(1);
                Garment();
                Arm(-1); Arm(1);
                Head();
                if (carrier) Cargo();
            }

            Vector3 P(float x, float y, float z) => root + across * x + Vector3.up * y + forward * z;
            Ring Band(float y, float x, float z, float front = 0) => new Ring(P(0, y, front), across * x, forward * z);

            void Add(Vector3 p, Vector3 normal, Color32 col)
            {
                positions.Add(p * scale); normals.Add(normal); colours.Add(col);
            }

            void Tri(Vector3 a, Vector3 b, Vector3 c, Color32 col)
            {
                var normal = Vector3.Cross(b - a, c - a).normalized;
                int i = positions.Count;
                Add(a, normal, col); Add(b, normal, col); Add(c, normal, col);
                indices.Add(i); indices.Add(i + 1); indices.Add(i + 2);
            }

            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 col)
            {
                var normal = Vector3.Cross(b - a, c - a).normalized;
                if (Vector3.Dot(normal, Vector3.Cross(c - a, d - a).normalized) < .9999f)
                {
                    Tri(a, b, c, col); Tri(a, c, d, col); return;
                }
                int i = positions.Count;
                Add(a, normal, col); Add(b, normal, col); Add(c, normal, col); Add(d, normal, col);
                indices.Add(i); indices.Add(i + 1); indices.Add(i + 2);
                indices.Add(i); indices.Add(i + 2); indices.Add(i + 3);
            }

            void Join(Ring a, Ring b, Color32 col, Color32? rear = null)
            {
                Quad(a.A, b.A, b.B, a.B, Shade(rear ?? col, .91f));
                Quad(a.B, b.B, b.C, a.C, col);
                Quad(a.C, b.C, b.D, a.D, col);
                Quad(a.D, b.D, b.A, a.A, Shade(col, .96f));
            }

            void Top(Ring r, Color32 colour) => Quad(r.A, r.D, r.C, r.B, colour);
            void Bottom(Ring r, Color32 colour) => Quad(r.A, r.B, r.C, r.D, colour);

            void Box(float x, float y, float z, float w, float h, float d, Color32 colour)
            {
                var lo = new Ring(P(x, y - h * .5f, z), across * (w * .5f), forward * (d * .5f));
                var hi = new Ring(P(x, y + h * .5f, z), across * (w * .5f), forward * (d * .5f));
                Join(lo, hi, colour); Bottom(lo, Shade(colour, .8f)); Top(hi, Shade(colour, 1.07f));
            }

            // A coloured facet on a garment or face. Each end may have a different depth.
            void Ribbon(float x0, float y0, float z0, float x1, float y1, float z1, float width, Color32 color)
            {
                var a = P(x0, y0, z0); var b = P(x1, y1, z1);
                var side = Vector3.Cross(b - a, forward).normalized * (width * .5f);
                Quad(a - side, a + side, b + side, b - side, color);
            }

            static Ring Joint(Vector3 centre, Vector3 up, float width, float depth)
            {
                var z = Vector3.Cross(Vector3.right, up).normalized;
                var x = Vector3.Cross(up, z).normalized;
                return new Ring(centre, x * width, z * depth);
            }

            void Leg(int sign)
            {
                int k = walking ? (pose + (sign < 0 ? 4 : 0)) % 8 : -1;
                float stride = carrier ? .244f : .269f;
                float z = !walking ? (acting ? -.214f * sign : .029f * sign) :
                    stride * (k <= 4 ? 1 - k * .5f : k == 5 ? -.79f : k == 6 ? -.15f : .65f);
                float lift = k == 5 ? .078f : k == 6 ? .115f : k == 7 ? .065f : 0;
                float pitch = k == 0 ? .106f : k == 4 ? -.24f : k == 5 ? -.42f : k == 6 ? -.17f : k == 7 ? .055f : 0;
                float s = (float)Math.Sin(pitch), c = (float)Math.Cos(pitch);
                var front = new Vector3(0, s, c); var up = new Vector3(0, c, -s);
                var sole = new Vector3(sign * (acting ? .156f : .106f), lift + .127f * Math.Abs(s), z + .035f);
                var low = new Ring(sole, Vector3.right * .076f, front * .127f);
                var high = new Ring(sole + up * .101f - front * .019f, Vector3.right * .064f, front * .095f);
                if (fine)
                {
                    var welt = new Ring(sole + up * .027f, Vector3.right * .076f, front * .127f);
                    Bottom(low, Dark); Join(low, welt, era == 5 && !guard ? Ink(0xb9ac94) : Dark);
                    low = welt;
                }
                Join(low, high, boots); Top(high, boots);

                // Two-link leg with the knee in the forward half-plane. The planted shoe
                // stays at exactly y=0 even in heel strike and toe-off poses.
                var ankle = sole + up * .083f - front * .042f;
                var hip = P(sign * .103f, 0, 0);
                var chord = hip - ankle;
                var bend = Vector3.Cross(Vector3.right, chord).normalized;
                float depth = (float)Math.Sqrt(Math.Max(.0009f, .391f * .391f - chord.sqrMagnitude * .25f));
                var knee = (ankle + hip) * .5f + bend * depth;
                var shin = Joint(ankle, knee - ankle, .061f, .062f);
                var middle = Joint(knee, chord, .076f, .078f);
                if (fine)
                {
                    float rise = guard || dress == Dress.Steppe ? .77f : era <= 3 ? .42f : .18f;
                    var cuff = Joint(Vector3.Lerp(ankle, knee, rise), knee - ankle, .074f, .075f);
                    var seam = Joint(Vector3.Lerp(ankle, knee, rise + .076f), knee - ankle, .074f, .075f);
                    Join(shin, cuff, boots);
                    Join(cuff, seam, guard ? belt : Shade(trousers, 1.29f));
                    shin = seam;
                }
                Join(shin, middle, trousers);
                var thigh = new Ring(P(sign * .085f, .003f, 0), across * .067f, forward * .084f);
                Join(middle, thigh, trousers);
                // Leave room in the lower garment for the leading corner of either knee.
                float extent = Math.Max(Vector3.Dot(middle.C - root, forward), Vector3.Dot(middle.D - root, forward));
                float drop = root.y + .061f - Math.Max(middle.C.y, middle.D.y);
                kneeSlope = Math.Max(kneeSlope, (extent - .119f) / drop);
            }

            void Arm(int sign)
            {
                float swing = walking ? -sign * (float)Math.Cos(pose * (Math.PI / 4)) : 0;
                float edge = shoulder + .033f;
                var upper = P(sign * edge, .402f, .006f);
                var elbow = P(sign * (edge + .044f), .15f + .039f * swing * swing, -.036f + swing * .133f);
                var hand = P(sign * (edge + .04f), -.097f + .061f * swing * swing, .066f + swing * .239f);
                bool torch = pose == 12 && sign > 0;
                if (torch)
                {
                    elbow = P(.336f, .207f, .193f);
                    hand = P(.429f, .419f, .35f);
                }
                else if (acting)
                {
                    // Four exaggerated, unarmed game gestures: brace, wind up, reach, recover.
                    bool leading = sign < 0;
                    float reach = leading ? pose == 9 ? .17f : pose == 10 ? .57f : .348f : .29f;
                    elbow = P(sign * (leading && pose == 9 ? .44f : .32f),
                        leading && pose == 10 ? .362f : .222f, reach * .46f);
                    hand = P(sign * (leading && pose == 9 ? .347f : .16f), pose == 11 ? .253f : .404f, reach);
                }
                else if (carrier)
                {
                    elbow = P(sign * (edge + .057f), .139f, -.006f);
                    hand = P(sign * .154f, .258f, .201f);
                }
                else if (guard && !walking)
                {
                    elbow = P(sign * (edge + .044f), .132f, -.029f);
                    hand = P(sign * .183f, .032f, .229f);
                }

                var fore = (elbow - hand).normalized; var arm = (upper - elbow).normalized;
                float sleeve = carrier ? .072f : rich || guard || era <= 3 && eastern ? .087f : .072f;
                var cap = Joint(upper + arm * .028f, arm, sleeve, sleeve * 1.16f);
                var middle = Joint(elbow, fore + arm, sleeve * .92f, sleeve);
                var wrist = Joint(hand + fore * .055f, fore, .061f, .064f);
                var fingers = Joint(hand - fore * .068f, fore, .050f, .058f);
                Top(cap, coat);
                if (fine)
                {
                    var seam = Joint(upper - arm * .064f, arm, sleeve * 1.09f, sleeve * 1.23f);
                    var cuff = Joint(hand + fore * .109f, fore, .071f, .077f);
                    Join(seam, cap, guard ? Shade(coat, 1.35f) : Shade(coat, .96f));
                    Join(wrist, cuff, era == 5 && !guard && !rich ? skin : trim);
                    cap = seam;
                    Join(cuff, middle, era == 5 && !guard && !rich ? skin : cloth);
                }
                else Join(wrist, middle, era == 5 && !guard && !rich ? skin : cloth);
                Join(middle, cap, coat);
                Join(fingers, wrist, guard ? boots : skin); Bottom(fingers, guard ? boots : skin);
                if (torch) Torch(hand);
            }

            void Torch(Vector3 hand)
            {
                Ring Stick(float height, float radius) =>
                    new Ring(hand + Vector3.up * height, across * radius, forward * radius);
                var tip = Stick(.394f, .024f);
                Join(Stick(-.162f, .023f), tip, Ink(0x734228));
                if (fine)
                {
                    var lip = Stick(.41f, .058f);
                    Join(Stick(.298f, .034f), lip, Ink(0x4d3930)); Top(lip, Ink(0x8d4a29));
                }
                var flame = Stick(.494f, .073f);
                void Fire(Vector3 apex, Color32 col)
                {
                    Tri(flame.A, apex, flame.B, col); Tri(flame.B, apex, flame.C, col);
                    Tri(flame.C, apex, flame.D, col); Tri(flame.D, apex, flame.A, col);
                }
                var basePoint = hand + Vector3.up * .383f;
                var glow = Ink(0xffc454, 160);
                Tri(flame.B, basePoint, flame.A, glow); Tri(flame.C, basePoint, flame.B, glow);
                Tri(flame.D, basePoint, flame.C, glow); Tri(flame.A, basePoint, flame.D, glow);
                Fire(hand + Vector3.up * .677f - across * .041f, Ink(0xff7025, 160));
                if (fine)
                {
                    var heart = hand + Vector3.up * .481f + forward * .081f;
                    Tri(heart - across * .043f, heart + across * .043f, heart + Vector3.up * .098f, Ink(0xffed96, 160));
                }
            }

            void Garment()
            {
                bool robe = era < 4 && !carrier && !guard && (woman || rich || eastern || wrap || dress == Dress.Steppe);
                float length = robe ? woman ? .36f : rich ? .30f : .19f : woman && era == 4 ? .218f : era >= 4 ? .018f : .117f;
                float w = shoulder - .036f;
                float flare = length * .27f;
                float rear = .137f + length * .247f;
                float front = Math.Max(.137f + length * .533f, .129f + kneeSlope * (length + .061f));
                float depth = (front + rear) * .5f, drift = (front - rear) * .5f;
                var hem = Band(-length, shoulder + .012f + flare, depth, drift);
                var waist = Band(.115f, w, .121f);
                var collar = Band(.451f, shoulder, .126f, .013f);
                Color32 skirt = guard ? Shade(coat, .69f) : woman ? Shade(coat, .77f) : coat;
                if (fine)
                {
                    var line = Band(-length + .029f, shoulder + .01f + flare, depth - .003f, drift);
                    Bottom(hem, Shade(skirt, .68f)); Join(hem, line, era > 3 && !guard ? Shade(skirt, .89f) : trim);
                    var beltLine = Band(.061f, w + .013f, .129f);
                    Join(line, beltLine, skirt); Join(beltLine, waist, belt);
                    Box(.015f, .088f, .132f, .075f, .052f, .022f, guard || rich ? Gold : Shade(belt, 1.6f));
                    // Crossed lapels, a shirt front, or a mantle over one shoulder.
                    if (guard)
                    {
                        var plate = era >= 4 ? Shade(coat, .73f) : Ink(0x514946);
                        Join(Band(.155f, w + .008f, .133f), Band(.376f, shoulder + .007f, .142f, .013f), plate);
                        for (int row = 0; row < 3; row++)
                        {
                            float y = .177f + .07f * row;
                            Ribbon(-.17f, y, .139f + row * .007f, .17f, y, .139f + row * .007f, .014f, Shade(plate, 1.46f));
                        }
                        Ribbon(-.058f, .351f, .158f, .086f, .259f, .158f, .03f, trim);
                        Ribbon(.058f, .351f, .159f, -.087f, .259f, .159f, .03f, trim);
                    }
                    else if (era >= 4)
                    {
                        Tri(P(-.105f, .448f, .145f), P(0, .23f, .144f), P(.105f, .448f, .145f), Linen);
                        Ribbon(0, .428f, .149f, 0, .193f, .141f, rich ? .044f : .014f, rich ? Ink(0x993e38) : belt);
                        if (!rich) Ribbon(.061f, .329f, .142f, .163f, .329f, .142f, .023f, Shade(coat, 1.32f));
                    }
                    else if (eastern || wrap || dress == Dress.Steppe)
                    {
                        Ribbon(-.105f, .45f, .147f, .03f, .316f, .143f, .044f, trim);
                        Ribbon(.115f, .45f, .151f, -.148f, .128f, .132f, .05f, trim);
                        Ribbon(.079f, .425f, .154f, -.149f, .143f, .137f, .015f, belt);
                    }
                    else
                    {
                        Ribbon(.157f, .437f, .146f, -.115f, .119f, .128f, .086f, dress == Dress.Classical ? Ink(0x9d4130) : belt);
                        Box(.117f, .392f, .153f, .052f, .059f, .024f, Gold);
                    }
                    if (rich || guard || era == 0 || dress == Dress.North && era <= 3)
                    {
                        var cape = guard ? cloth : era == 0 ? Ink(0x634437) : Shade(coat, .78f);
                        var upper = new Ring(P(0, .418f, -.117f), across * shoulder, forward * .038f);
                        var lower = new Ring(P(.029f * sway, guard && era < 4 ? -.205f : .054f, -.205f),
                            across * (shoulder + .041f), forward * .027f);
                        Join(lower, upper, cape); Bottom(lower, Shade(cape, .66f)); Top(upper, cape);
                        Quad(lower.A - forward * .003f, upper.A - forward * .003f,
                            upper.A + across * .031f - forward * .003f, lower.A + across * .031f - forward * .003f, trim);
                    }
                    var neck = Band(.511f, .082f, .082f, .015f);
                    Join(Band(.447f, .11f, .101f, .01f), neck, skin);
                    Join(Band(.429f, .14f, .119f), Band(.481f, .122f, .107f), era == 0 ? belt : trim);
                }
                else if (pose == 12 && carrier) Join(hem, waist, skirt);
                else
                {
                    var band = Band(.061f, w + .013f, .129f);
                    Join(hem, band, skirt); Join(band, waist, belt);
                    if (guard || era < 4) Ribbon(.113f, .448f, .15f, -.108f, .122f, .134f, .04f, trim);
                }
                Join(waist, collar, coat); Top(collar, coat);
            }

            void Cargo()
            {
                bool crate = era < 5;
                var wood = crate ? Ink(0xad753f) : Ink(0x524640);
                Box(0, .23f, -.249f, .36f, .412f, .251f, wood);
                if (!fine) return;
                for (int i = -1; i <= 1; i++)
                {
                    float y = .223f + .143f * i;
                    Join(Band(y, .19f, .137f, -.249f), Band(y + .03f, .19f, .137f, -.249f), crate ? belt : trousers);
                }
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    float x = sign * .124f;
                    Box(x, .245f, -.38f, .038f, .431f, .027f, trim);
                    Ribbon(x, .451f, .148f, sign * .10f, .13f, .13f, .046f, belt);
                    Box(x, .455f, -.039f, .05f, .024f, .34f, belt);
                }
                Box(0, .466f, -.235f, .331f, .079f, .18f, crate ? Linen : Shade(wood, 1.38f));
            }

            void Head()
            {
                bool helmet = guard && era >= 2;
                bool bonnet = wrap && era <= 3;
                bool hat = rich || carrier && era >= 1 || dress == Dress.Steppe && era < 4 || era == 4 && !woman;
                Color32 hatTone = helmet ? (era >= 4 ? cloth : Ink(0x525259)) :
                    bonnet ? trim : carrier && era <= 3 ? Ink(0xd19b54) : rich ? Dark : Shade(cloth, .8f);
                bool covered = bonnet || helmet || hat;
                float chinY = fine ? .5f : .445f;
                var chin = Band(chinY, .119f, .109f, .034f);
                var brow = Band(.705f, .146f, .133f, .026f);
                if (fine)
                {
                    var jaw = Band(.563f, .143f, .132f, .027f);
                    Bottom(chin, Shade(skin, .84f)); Join(chin, jaw, skin);
                    chin = jaw;
                    // Eyes and eyebrows are tiny coloured planes so they stay legible without textures.
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        float x = .064f * sign;
                        Box(.146f * sign, .611f, .019f, .04f, .084f, .052f, skin);
                        Ribbon(x, .597f, .162f, x, .639f, .162f, .031f, Dark);
                        Ribbon(x - sign * .023f, guard ? .651f : .661f, .162f,
                            x + sign * .032f, .67f, .162f, .014f, hair);
                        Ribbon(x - .004f, .627f, .164f, x - .004f, .639f, .164f, .01f, Linen);
                        Ribbon(x + .008f * sign, .576f, .162f, x + .039f * sign, .576f, .162f, .015f, Shade(skin, .84f));
                        Box(.14f * sign, .695f, .072f, .038f, .108f, .112f, hair);
                    }
                    Box(0, .595f, .166f, .032f, .043f, .026f, Shade(skin, .94f));
                    Ribbon(-.029f, .553f, .16f, .029f, .553f, .16f, .013f, Ink(0x874735));
                    if (!woman && (rich || variant == 1 && era < 5))
                    {
                        Ribbon(-.053f, .565f, .167f, .053f, .565f, .167f, .018f, hair);
                        if (rich && era < 4) Box(0, .495f, .132f, .09f, .068f, .04f, hair);
                    }
                    Box(0, .635f, -.109f, .304f, woman ? .25f : .191f, .084f, hair);
                    if (woman)
                    {
                        Box(0, .562f, -.155f, .128f, .28f, .091f, hair);
                        Box(0, .476f, -.16f, .142f, .035f, .101f, trim);
                        if (era < 4)
                        {
                            Box(-.142f, .618f, .055f, .047f, .205f, .065f, hair);
                            Box(-.154f, .549f, .079f, .044f, .047f, .04f, Gold);
                        }
                    }
                }
                Join(chin, brow, skin, fine ? skin : hair);

                bool straw = !bonnet && carrier && era > 0 && era < 4;
                var crown = straw && fine ? Band(.794f, .079f, .084f) : Band(.821f, .118f, .123f, .008f);
                if (!fine)
                {
                    if (covered && pose != 12 && !carrier)
                    {
                        float width = carrier && era < 4 ? .249f : .18f;
                        var rim = Band(.745f, width, width, .009f);
                        Join(brow, rim, guard ? cloth : belt); Join(rim, crown, hatTone);
                    }
                    else
                    {
                        if (carrier && era > 0 && era < 4) crown = Band(.819f, .186f, .186f, .008f);
                        Join(brow, crown, covered ? hatTone : hair);
                    }
                    Top(crown, covered ? hatTone : hair);
                    if (pose != 12 || !carrier)
                    {
                        for (int sign = -1; sign <= 1; sign += 2)
                            Ribbon(sign * .061f, .593f, .162f, sign * .061f, .639f, .162f, .035f, Dark);
                    }
                    if (pose != 12 && !carrier && !covered && (woman || eastern))
                        Box(0, .832f, -.076f, .142f, .108f, .135f, hair);
                    return;
                }
                var fringe = Band(.725f, .164f, .161f, .013f);
                Join(brow, fringe, hair);
                Join(fringe, crown, covered ? hatTone : hair); Top(crown, covered ? hatTone : hair);
                if (helmet)
                {
                    var rim = Band(.718f, .179f, .18f, .013f);
                    var cap = Band(.756f, .181f, .189f, .014f);
                    var top = Band(.852f, .124f, .129f, .006f);
                    Bottom(rim, Shade(hatTone, .65f)); Join(rim, cap, cloth); Join(cap, top, hatTone); Top(top, hatTone);
                    Box(0, .773f, .202f, .054f, .066f, .019f, trim);
                    if (era < 4)
                    {
                        Box(0, .861f, -.024f, .061f, .062f, .203f, cloth);
                        Box(0, .899f, -.056f, .05f, .045f, .148f, Shade(cloth, 1.29f));
                    }
                    else Box(0, .718f, .183f, .288f, .024f, .109f, hatTone);
                }
                else if (bonnet)
                {
                    Join(Band(.717f, .173f, .17f, .02f), Band(.793f, .191f, .185f, .017f), cloth);
                    var fold = Band(.853f, .139f, .137f, .001f);
                    Join(Band(.782f, .19f, .185f, .017f), fold, trim); Top(fold, trim);
                    Box(-.126f, .668f, -.115f, .102f, .263f, .088f, trim);
                }
                else if (straw)
                {
                    var peak = P(0, .905f, 0); var inner = P(0, .742f, 0);
                    for (int i = 0; i < 8; i++)
                    {
                        double a = (i + .5) * Math.PI / 4, b = a + Math.PI / 4;
                        var x = P(.299f * (float)Math.Cos(a), .728f, .299f * (float)Math.Sin(a));
                        var y = P(.299f * (float)Math.Cos(b), .728f, .299f * (float)Math.Sin(b));
                        Tri(x, peak, y, i % 2 == 0 ? hatTone : Shade(hatTone, .96f));
                        Tri(x, y, inner, Shade(hatTone, .74f));
                    }
                }
                else if (hat)
                {
                    float radius = era == 4 ? .196f : .177f;
                    var brim = Band(.733f, radius, radius, .008f);
                    var ridge = Band(.754f, radius, radius, .008f);
                    var peak = Band(rich ? .898f : .834f, .121f, .13f);
                    Bottom(brim, Shade(hatTone, .83f)); Join(brim, ridge, belt);
                    Join(ridge, peak, hatTone); Top(peak, hatTone);
                    if (rich) Box(0, .793f, .171f, .055f, .054f, .024f, Gold);
                    if (era == 5) Box(0, .744f, .203f, .268f, .026f, .117f, cloth);
                }
                else if (woman || eastern && era < 4)
                {
                    Box(0, .817f, -.086f, .143f, .133f, .143f, hair);
                    Box(0, .817f, -.086f, .156f, .029f, .156f, woman ? trim : cloth);
                    if (woman && era < 4) Box(-.029f, .841f, -.078f, .292f, .018f, .023f, Gold);
                }
                else Box(-.054f, .722f, .145f, .151f, .073f, .049f, hair);
            }
        }
    }
}
