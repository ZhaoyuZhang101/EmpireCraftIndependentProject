using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    // Hand-written half of WildernessSystem: the walk that finds which city each stretch of wilderness lies nearest to.
    // The same walk as the mod's, step for step and with the same ties, over a grid 64 times as fine (a cell here is one
    // tile, the mod's zone held 64): what it asks of the ground is asked once per cell and border and kept for the rest of
    // the pass, and the open states lie in plain arrays.
    public static partial class WildernessSystem
    {
        // What the walk knows of the ground. Good for one pass over the wilderness (one frame of one world): the walks of a
        // pass share it, nothing in it changes between them.
        static EmpireWorld _groundWorld;
        static int _groundFrame = -1;
        static bool _groundHeld;                             // read by Prepare, for the pass to come
        static byte[] _groundKnown = new byte[0];            // GroundSeen, with GroundLand and GroundHigh
        static FrontTerrain[] _groundTerrain = new FrontTerrain[0];
        static float[] _groundRough = new float[0];
        static byte[] _borderKnown = new byte[0], _borderOpen = new byte[0];     // a bit for each of NeighboursAll
        const byte GroundSeen = 1, GroundLand = 2, GroundHigh = 4;

        static void ReadGround(int size)
        {
            if ((_groundHeld || _groundFrame == FrameClock.frameCount) && ReferenceEquals(_groundWorld, EmpireWorld.Current) && _groundKnown.Length == size) return;
            _groundWorld = EmpireWorld.Current;
            _groundFrame = FrameClock.frameCount;
            if (_groundKnown.Length != size)
            {
                _groundKnown = new byte[size]; _groundTerrain = new FrontTerrain[size]; _groundRough = new float[size];
                _borderKnown = new byte[size]; _borderOpen = new byte[size];
                return;
            }
            Array.Clear(_groundKnown, 0, size);
            Array.Clear(_borderKnown, 0, size);
        }

        static byte Ground(Cell cell)
        {
            int id = cell.Index;
            byte known = _groundKnown[id];
            if (known != 0) return known;
            known = GroundSeen;
            if (Land(cell))
            {
                known |= GroundLand;
                _groundRough[id] = Roughness(cell);
            }
            if (TerrainSystem.ImpassableGround(cell)) known |= GroundHigh;
            _groundTerrain[id] = TerrainSystem.Of(cell);
            return _groundKnown[id] = known;
        }

        static bool River(Cell cell) { if (cell == null) return false; Ground(cell); return _groundTerrain[cell.Index] == FrontTerrain.River; }

        // One walk out from the cities, begun and then gone on with for so many steps at a time.
        sealed class Walk
        {
            readonly int _size, _layers;
            readonly Func<City, bool> _starts;
            readonly float _limit;
            readonly bool _block, _overMountains;
            readonly ZoneGrid _grid;
            readonly List<City> _sources = new List<City>();    // which city a state was first reached from, by its place here
            readonly int[] _source;
            readonly float[] _cost, _travel;
            readonly Dictionary<City, int> _numbers = new Dictionary<City, int>();
            float[] _keys = new float[4096];
            int[] _states = new int[4096];
            int _count;

            public bool Done => _count == 0;

            public Walk(Func<City, bool> starts, float limit, bool block, bool overMountains)
            {
                _size = _zones.Length;
                _layers = overMountains ? 1 : MountainDepth + 1;
                _starts = starts; _limit = limit; _block = block; _overMountains = overMountains;
                ReadGround(_size);
                _grid = EmpireWorld.Current?.Zones;
                _source = new int[_size * _layers];
                _cost = new float[_size * _layers];
                _travel = starts != null && !float.IsInfinity(limit) ? new float[_size * _layers] : null;
                for (int i = 0; i < _cost.Length; i++) _cost[i] = float.PositiveInfinity;
                for (int id = 0; id < _size; id++)
                {
                    City city = _zones[id]?.City;
                    if (city == null) continue;
                    if (!_numbers.TryGetValue(city, out int number))
                    {
                        number = -1;
                        if (city.Record != null && !city.IsGone() && (starts == null || starts(city)))
                        {
                            number = _sources.Count;
                            _sources.Add(city);
                        }
                        _numbers[city] = number;
                    }
                    if (number < 0) continue;
                    _source[id * _layers] = number;
                    _cost[id * _layers] = 0f;
                    Push(0f, id * _layers);
                }
            }

            void Push(float key, int state)
            {
                if (_count == _keys.Length) { Array.Resize(ref _keys, _count * 2); Array.Resize(ref _states, _count * 2); }
                int i = _count++;
                while (i > 0)
                {
                    int parent = (i - 1) / 2;
                    if (_keys[parent] <= key) break;
                    _keys[i] = _keys[parent]; _states[i] = _states[parent];
                    i = parent;
                }
                _keys[i] = key; _states[i] = state;
            }

            public void Go(int steps = int.MaxValue)
            {
                while (_count > 0 && steps-- > 0)
                {
                    float at = _keys[0];
                    int state = _states[0];
                    // the last one goes down from the top
                    float lastKey = _keys[--_count];
                    int lastState = _states[_count];
                    int hole = 0;
                    while (true)
                    {
                        int left = hole * 2 + 1, right = left + 1, smallest = hole;
                        float least = lastKey;
                        if (left < _count && _keys[left] < least) { smallest = left; least = _keys[left]; }
                        if (right < _count && _keys[right] < least) smallest = right;
                        if (smallest == hole) break;
                        _keys[hole] = _keys[smallest]; _states[hole] = _states[smallest];
                        hole = smallest;
                    }
                    _keys[hole] = lastKey; _states[hole] = lastState;

                    if (at > _cost[state]) continue;
                    int from = state / _layers, depth = state % _layers;
                    Cell zone = _zones[from];
                    // The wall's own ground, held by no city, is where the walk ends.
                    if (from < _walled.Length && _walled[from] && zone.City == null) continue;
                    Cell[] around = zone.NeighboursAll;
                    if (around == null) continue;
                    byte here = Ground(zone);
                    FrontTerrain terrain = _groundTerrain[from];
                    for (int side = 0; side < around.Length; side++)
                    {
                        Cell next = around[side];
                        if (next == null || next.Index < 0 || next.Index >= _size) continue;
                        int to = next.Index;
                        byte there = Ground(next);
                        if ((there & GroundLand) == 0) continue;
                        if (_block && _starts != null && next.City is City held && held.Record != null && !held.IsGone() &&
                            (!_numbers.TryGetValue(held, out int own) || own < 0)) continue;
                        bool slanted = next.X != zone.X && next.Y != zone.Y;
                        float step = (slanted ? 1.414f : 1f) * _groundRough[to];
                        float walked = _travel == null ? 0f : _travel[state] + step;
                        if (walked > _limit) continue;
                        FrontTerrain onto = _groundTerrain[to];
                        float seam = terrain == FrontTerrain.River ? 0f
                            : onto == FrontTerrain.River || slanted && _grid != null && (River(_grid.Get(zone.X, next.Y)) || River(_grid.Get(next.X, zone.Y))) ? RiverSeam
                            : terrain == onto || terrain == FrontTerrain.Urban || onto == FrontTerrain.Urban ? 0f : TerrainSeam;
                        float total = at + step + seam;
                        int nextDepth = 0;
                        if (!_overMountains)
                        {
                            if ((there & GroundHigh) != 0)
                            {
                                if (depth >= MountainDepth) continue;
                                nextDepth = depth + 1;
                            }
                            else if ((here & GroundHigh) != 0) continue;
                        }
                        int target = to * _layers + nextDepth;
                        if (total >= _cost[target]) continue;
                        if (!_overMountains && (there & GroundHigh) == 0)
                        {
                            int bit = 1 << side;
                            if ((_borderKnown[from] & bit) == 0)
                            {
                                _borderKnown[from] |= (byte)bit;
                                if (TerrainSystem.Crossable(zone, next)) _borderOpen[from] |= (byte)bit;
                                else _borderOpen[from] &= (byte)~bit;
                            }
                            if ((_borderOpen[from] & bit) == 0) continue;
                        }
                        _cost[target] = total;
                        if (_travel != null) _travel[target] = walked;
                        _source[target] = _source[state];
                        Push(total, target);
                    }
                }
            }

            public KingdomTitle[] Result(Dictionary<City, KingdomTitle> titleOf, out bool[] reached, out City[] cities)
            {
                Go();
                var titles = new KingdomTitle[_sources.Count];
                for (int i = 0; i < titles.Length; i++) titles[i] = TitleOfCity(_sources[i], titleOf);
                var result = new KingdomTitle[_size];
                cities = new City[_size];
                reached = new bool[_size];
                for (int id = 0; id < _size; id++)
                {
                    float best = float.PositiveInfinity;
                    int first = -1;
                    for (int d = 0; d < _layers; d++)
                        if (_cost[id * _layers + d] < best) { best = _cost[id * _layers + d]; first = _source[id * _layers + d]; }
                    if (first < 0) continue;
                    result[id] = titles[first];
                    cities[id] = _sources[first];
                    reached[id] = true;
                }
                return result;
            }
        }

        private static KingdomTitle[] Spread(Dictionary<City, KingdomTitle> titleOf, Func<City, bool> starts, float limit, out bool[] reached,
            out City[] cities, bool block = true, bool overMountains = false)
        {
            Walk walk = null;
            if (starts == null && float.IsInfinity(limit) && _groundHeld && ReferenceEquals(_groundWorld, EmpireWorld.Current))
                walk = overMountains ? _walkOver : _walkRound;
            return (walk ?? new Walk(starts, limit, block, overMountains)).Result(titleOf, out reached, out cities);
        }

        // The two walks from every city, made ahead of a pass that is going to hang the land anew, a few milliseconds at a
        // time, so that the pass itself (Tick, which comes right after and is one piece) finds them done.
        static Walk _walkRound, _walkOver;
        const int WalkSteps = 6000;

        internal static IEnumerable<bool> Prepare()
        {
            Release();
            if (!Enabled || !_built || _regions.Count == 0 || _zones.Length == 0 || FrameClock.realtimeSinceStartup < _nextRefresh && !_pending) yield break;
            if (!_pending && !_attachPending && TitleSignature(out _) == _titleSignature) yield break;
            ReadGround(_zones.Length);
            _groundHeld = true;
            _walkRound = new Walk(null, float.PositiveInfinity, true, false);
            while (!_walkRound.Done) { _walkRound.Go(WalkSteps); yield return true; }
            _walkOver = new Walk(null, float.PositiveInfinity, true, true);
            while (!_walkOver.Done) { _walkOver.Go(WalkSteps * 2); yield return true; }
        }

        internal static void Release() { _groundHeld = false; _groundFrame = -1; _walkRound = _walkOver = null; }
    }
}
