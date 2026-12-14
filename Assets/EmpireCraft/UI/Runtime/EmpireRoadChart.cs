using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    // EmpireCraft's tile collection is authoritative. This sparse chart connects centres through
    // shared edge midpoints. It has no independent route planner or simulation state.
    internal enum EmpireRoadInk : byte { None, Dirt, Post, Imperial, Highway, Asphalt, Silk, Work, Trail, Lane }

    internal sealed class EmpireRoadChart
    {
        internal static readonly Color32[] Colours =
        {
            default, new Color32(238,232,220,170), new Color32(255,255,255,215), new Color32(255,240,170,235),
            new Color32(255,216,110,245), new Color32(255,176,70,250), new Color32(128,58,186,245),
            new Color32(170,170,170,150), new Color32(226,204,158,175), new Color32(232,244,255,205)
        };
        internal static bool Major(EmpireRoadInk kind) => kind >= EmpireRoadInk.Imperial && kind <= EmpireRoadInk.Silk;
        static int Family(EmpireRoadInk kind) => kind == EmpireRoadInk.Lane ? 2 : 1;

        internal struct Stroke
        {
            internal int A, B, Tile;
            internal EmpireRoadInk Kind;
        }
        internal sealed class Block
        {
            internal readonly List<Stroke> Strokes = new List<Stroke>();
            internal PlanetVector Centre;
        }
        const int BlockSize = 16;
        // 32 fixed point positions per tile make shared edge and rounded corner coordinates
        // identical on either side of a tile, including the international date line.
        const int Units = 32;
        static readonly Vector2Int[] Directions =
        {
            Vector2Int.right, Vector2Int.up, Vector2Int.left, Vector2Int.down,
            new Vector2Int(1,1), new Vector2Int(-1,1), new Vector2Int(-1,-1), new Vector2Int(1,-1)
        };
        readonly Dictionary<int, EmpireRoadInk> tiles = new Dictionary<int, EmpireRoadInk>();
        readonly Dictionary<int, Block> blockIndex = new Dictionary<int, Block>();
        readonly Dictionary<long,int> pointIndex = new Dictionary<long,int>();
        readonly Vector2Int[] arms = new Vector2Int[8];
        internal readonly List<PlanetLocation> Points = new List<PlanetLocation>();
        internal IEnumerable<Block> Blocks => blockIndex.Values;
        internal double MaxBlockRadius { get; private set; }
        int width, height;

        internal void Collect(EmpireWorld w)
        {
            width = w.Width; height = w.Height;
            tiles.Clear(); blockIndex.Clear(); pointIndex.Clear(); Points.Clear();
            foreach (int id in RoadNetwork.LaneTileIds) Set(id, EmpireRoadInk.Lane);
            foreach (int id in RoadNetwork.TrailTileIds)
                if ((uint)id < (uint)w.Map.Count && w.TileCity[id] < 0 && WildernessSystem.IsWild(w.CellAt(id)))
                    Set(id, EmpireRoadInk.Trail);
            foreach (int id in RoadNetwork.BuildingTileIds) Set(id, EmpireRoadInk.Work);
            // WorldBox inserts an extra orthogonal tile beside each diagonal so two
            // square sprites touch. Our lines already join diagonally. Drawing that
            // extra cell leaves a false elbow beside the physical road when zooming in.
            // Resolve the merged grade at each actual built or painted centreline cell.
            var grades = RoadNetwork.RoadTileGrades;
            void SetRoad(int tile)
            {
                if (grades.TryGetValue(tile,out int grade))
                    Set(tile,RoadPaintSystem.IsSilk(tile) ? EmpireRoadInk.Silk : (EmpireRoadInk)Mathf.Clamp(grade,1,5));
            }
            foreach (var route in RoadNetwork.Plans)
                if (RoadBuildingSystem.Get(route.Key) is { grade: > 0 })
                    foreach (int tile in route.Value.tiles) SetRoad(tile);
            foreach (var painted in RoadPaintSystem.Tiles) SetRoad(painted.Key);

            int columns = (width + BlockSize - 1) / BlockSize;
            MaxBlockRadius = .5 * BlockSize * (2 * Math.PI / width + Math.PI / height);
            foreach (var tile in tiles)
            {
                int x = tile.Key % width, y = tile.Key / width;
                int bx = x / BlockSize, by = y / BlockSize;
                int key = by * columns + bx;
                if (!blockIndex.TryGetValue(key, out var block))
                {
                    double u = (bx * BlockSize + Math.Min(BlockSize, width - bx * BlockSize) * .5) / width;
                    double v = (by * BlockSize + Math.Min(BlockSize, height - by * BlockSize) * .5) / height;
                    block = new Block { Centre = PlanetCoordinateSystem.SurfaceNormal(PlanetCoordinateSystem.FromMapUV(u, v)) };
                    blockIndex.Add(key, block);
                }
                AddTile(block, tile.Key, tile.Value, x, y);
            }
            // These dictionaries only construct the immutable strokes; do not retain their entries.
            pointIndex.Clear(); tiles.Clear();
        }

        void Set(int tile, EmpireRoadInk kind)
        {
            if ((uint)tile < (uint)(width * height)) tiles[tile] = kind;
        }
        bool Connects(int tile, EmpireRoadInk kind, int dx, int dy, out bool recorded)
        {
            recorded = false;
            int y = tile / width + dy;
            if ((uint)y >= (uint)height) return false;
            int neighbour = y * width + FMath.Wrap(tile % width + dx, width);
            if (!tiles.TryGetValue(neighbour, out var next) || Family(next) != Family(kind)) return false;
            if (kind != EmpireRoadInk.Silk || next != EmpireRoadInk.Silk) return true;
            byte a = RoadPaintSystem.Tiles[tile].silkEdges, b = RoadPaintSystem.Tiles[neighbour].silkEdges;
            recorded = a != 0 || b != 0;
            return !recorded || ((a == 0 || (a & SilkRoadSystem.EdgeBit(dx,dy)) != 0) &&
                (b == 0 || (b & SilkRoadSystem.EdgeBit(-dx,-dy)) != 0));
        }
        void AddTile(Block block, int tile, EmpireRoadInk kind, int x, int y)
        {
            int count = 0;
            foreach (var d in Directions)
            {
                if (!Connects(tile,kind,d.x,d.y,out bool recorded)) continue;
                // Unordered brush marks infer their corners. A surveyed route already
                // knows which adjacent tracks join and which merely run alongside it.
                if (!recorded && d.x != 0 && d.y != 0 &&
                    (Connects(tile,kind,d.x,0,out _) || Connects(tile,kind,0,d.y,out _))) continue;
                arms[count++] = d * (Units / 2);
            }
            var c = new Vector2Int(x * Units + Units/2, y * Units + Units/2);
            void Line(Vector2Int a, Vector2Int b)
            {
                block.Strokes.Add(new Stroke { A = Point(c+a), B = Point(c+b), Tile = tile, Kind = kind });
            }
            if (count == 2)
            {
                var a = arms[0]; var b = arms[1];
                if (a == -b) { Line(a, b); return; }
                // Quadratic through the two half-edges with the tile centre as its control.
                var first = (9*a+b)/16; var middle = (a+b)/4; var last = (a+9*b)/16;
                Line(a,first); Line(first,middle); Line(middle,last); Line(last,b);
            }
            else if (count == 0) Line(Vector2Int.zero, Vector2Int.zero);
            else for (int i = 0; i < count; i++) Line(Vector2Int.zero,arms[i]);
        }
        int Point(Vector2Int p)
        {
            int period = width * Units;
            int x = FMath.Wrap(p.x, period);
            long key = (long)p.y * period + x;
            if (pointIndex.TryGetValue(key, out int index)) return index;
            index = Points.Count;
            Points.Add(PlanetCoordinateSystem.FromMapUV((double)x / period, (double)p.y / (height*Units)));
            pointIndex.Add(key, index);
            return index;
        }
    }
}
