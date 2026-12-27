// -cityMode Battle -battleArmyMotion, disposable standalone world only.
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownArmyMapLayer
    {
        readonly MaterialPropertyBlock marchProbeBlock = new MaterialPropertyBlock();

        internal (PlanetLocation loc, float facing, float seconds, float gait, Vector3 marker,
            Vector3 soldier, int model, bool arrow, int count, Vector4 pose) InspectArmyMotion(CorpsData corps, Camera camera)
        {
            if (!visuals.TryGetValue(corps.id, out var v) || v.LastCorps != corps || !v.Motion.Ready ||
                !v.SeenThisFrame || !v.OnScreen || !v.Root.gameObject.activeInHierarchy ||
                v.Soldiers == null || !v.Soldiers[0].gameObject.activeInHierarchy)
                throw new InvalidOperationException("Missing map army / soldier " + corps.id);
            var projected = camera.WorldToScreenPoint(v.Root.position);
            if (Vector2.Distance(projected, v.LastScreenPos) > .5f ||
                !TryPickArmy(camera, projected, out _, out var picked) || picked != corps)
                throw new InvalidOperationException("Map picking missed corps " + corps.id);
            var soldier = v.Soldiers[0];
            soldier.GetComponent<MeshRenderer>().GetPropertyBlock(marchProbeBlock);
            return (v.Motion.Position, v.Motion.Heading, animationTime, v.Gait, projected,
                camera.WorldToScreenPoint(soldier.transform.position), soldier.GetInstanceID(),
                v.ArrowGo.activeInHierarchy, v.ActivePhalanxCount, marchProbeBlock.GetVector("_HanPose"));
        }

        internal bool ArmyAndArrowHidden(long id) => visuals.TryGetValue(id, out var v) &&
            !v.Motion.Ready && !v.OnScreen && !v.Root.gameObject.activeInHierarchy && !v.ArrowGo.activeInHierarchy;

        internal void CheckArmySeam()
        {
            var west = TileLocation(map.Height / 2 * map.Width);
            var east = TileLocation(map.Height / 2 * map.Width + map.Width - 1);
            foreach (int hz in new[] { 24, 30, 60, 144 })
            {
                var track = new MapMotion();
                track.Sample(east, 179, 0, tileAngle);
                for (int i = 0; i < hz; i++)
                {
                    var previous = track.Position;
                    track.Sample(west, -179, 1f / hz, tileAngle);
                    double offset = PlanetCoordinateSystem.NearestOffset(track.Position.Longitude - previous.Longitude,
                        PlanetCoordinateSystem.Tau);
                    if (offset < -1e-10 || offset > tileAngle * 1.651 / hz || Mathf.Abs(track.Heading) < 178)
                        throw new InvalidOperationException("Map seam reversal at " + hz + " Hz");
                }
                if (TownRoadNetwork.Separation(track.Position, west) > tileAngle * 1e-6)
                    throw new InvalidOperationException("Map seam endpoint at " + hz + " Hz");
            }
        }
    }

    public static partial class LivingCityPlayProbe
    {
        // Replay monthly and adjacent-zone snapshots at known boundaries. No
        // private simulation caches are written and no order is issued by Draw.
        static async Task CheckArmyMotion(TownSite peer)
        {
            var w = demo.Empire;
            var map = w.Map;
            var layer = demo.ArmyMap;
            layer.CheckArmySeam();
            var realm = peer.City.Realm;
            var army = CorpsSystem.Of(realm);
            var occupied = CorpsSystem.All().Select(entry => entry.corps.zone_id).ToHashSet();
            bool Free(int t) => t >= 0 && map.Walkable(t) && w.TileCity[t] < 0 && !occupied.Contains(t);
            int corner = Enumerable.Range(map.Count / 3, map.Count / 3)
                .Where(t => Free(t) && Free(map.Neighbor(t, 0)) && Free(map.Neighbor(t, 3)))
                .OrderBy(t => Math.Abs(t % map.Width - site.Tile % map.Width) + Math.Abs(t / map.Width - map.Height / 2))
                .First();
            int start = map.Neighbor(corner, 0), finish = map.Neighbor(corner, 3);
            var center = layer.TileLocation(corner);
            float zoom = Mathf.Max(nav.ReturnPixelsPerTile * 1.12f, 208);
            var corps = new CorpsData { id=w.TakeRecordId(), serial=army.Count+1, kingdom_id=realm.Id,
                home_city_id=realm.Capital.Id, zone_id=start, target_zone_id=corner, strength=1510,
                full=1510, org=92, task="march", arm=(int)CorpsArmSystem.Arm.Infantry };
            army.Add(corps);
            long selected = layer.SelectedCorpsId;
            layer.ForcedHoverCorpsId = long.MaxValue;
            double tile = PlanetCoordinateSystem.Tau / map.Width;
            try
            {
                await CentreOn(center, zoom);
                await Frames(8);
                var previous = layer.InspectArmyMotion(corps, cam);
                int model = previous.model;
                int initial = previous.count;
                Check(previous.arrow && previous.gait == 0, "unstarted corps walking or missing order");
                await CaptureSoundPage("army-order");
                using var trace = new StreamWriter(Path.Combine(Folder, "army-motion.csv"));
                trace.WriteLine("id,frame,zone,progress,lon,lat,heading,markerX,markerY,soldierId,soldierX,soldierY,models,gait,seconds");
                double peak = 0, maxAngle = 0, markerPixels = 0, soldierPixels = 0;
                int walking = 0, movingPoses = 0;
                for (int frame = 1; frame <= 70; frame++)
                {
                    if (frame == 30)
                    {
                        corps.zone_id = corner;
                        corps.target_zone_id = finish;
                        corps.strength = 1490;
                    }
                    if (frame == 60) { corps.zone_id=finish; corps.target_zone_id=-1; corps.task="reserve"; }
                    corps.march_progress = frame < 60 ? frame % 30 / 30f : 0;
                    int recordedZone = corps.zone_id;
                    float recordedProgress = corps.march_progress;
                    await Frames(1);
                    var next = layer.InspectArmyMotion(corps, cam);
                    Check(next.model == model && corps.zone_id == recordedZone && corps.march_progress == recordedProgress,
                        "map draw replaced the front soldier or changed the campaign");
                    double distance = TownRoadNetwork.Separation(previous.loc, next.loc) / tile;
                    var beforeGoal = TownRoadNetwork.Separation(previous.loc, layer.TileLocation(finish));
                    var afterGoal = TownRoadNetwork.Separation(next.loc, layer.TileLocation(finish));
                    Check(afterGoal <= beforeGoal + tile * .0001, "march reversed at frame " + frame);
                    peak = Math.Max(peak, distance);
                    maxAngle = Math.Max(maxAngle, Math.Abs(Mathf.DeltaAngle(previous.facing, next.facing)));
                    markerPixels = Math.Max(markerPixels, Vector2.Distance(next.marker, previous.marker));
                    soldierPixels = Math.Max(soldierPixels, Vector2.Distance(next.soldier, previous.soldier));
                    if (next.gait > 0) walking++;
                    if (next.gait > 0 && next.pose != previous.pose) movingPoses++;
                    trace.WriteLine(FormattableString.Invariant(
                        $"{corps.id},{frame},{corps.zone_id},{recordedProgress:R},{next.loc.Longitude:R},{next.loc.Latitude:R},{next.facing:R},{next.marker.x:F3},{next.marker.y:F3},{model},{next.soldier.x:F3},{next.soldier.y:F3},{next.count},{next.gait},{next.seconds:R}"));
                    if (frame == 19)
                    {
                        app.SetFieldSaveTestPause(true);
                        await Frames(12);
                        var held = layer.InspectArmyMotion(corps, cam);
                        Check(TownRoadNetwork.Separation(held.loc, next.loc) < 1e-10 &&
                            held.seconds == next.seconds && held.gait == next.gait && held.facing == next.facing &&
                            held.pose.Equals(next.pose),
                            "map march advanced while paused");
                        await CaptureSoundPage("army-paused");
                        app.SetFieldSaveTestPause(false);
                    }
                    previous = next;
                }
                Report($"ARMY-TRACK id={corps.id} sameSoldier={model} frames=70 walking={walking} peakTiles={peak:F5} " +
                    $"turn={maxAngle:F2} markerPx={markerPixels:F2} soldierPx={soldierPixels:F2} poses={movingPoses} models={initial}->{previous.count}");
                Check(walking >= 52 && movingPoses >= 48 && peak < .061 && maxAngle < 9 && markerPixels < zoom * .09 &&
                    soldierPixels < zoom * .15 && previous.gait == 0 && !previous.arrow && previous.count < initial &&
                    TownRoadNetwork.Separation(previous.loc, layer.TileLocation(finish)) < tile * .001,
                    "bad map continuity or arrival");
                nav.OpenAtlas(app.CalendarDay);
                nav.Recenter(layer.TileLocation(finish), app.CalendarDay);
                await Frames(18);
                var wide = layer.InspectArmyMotion(corps, cam);
                float atlasPpt = nav.PixelsPerTile;
                Check(nav.IsAtlas && wide.model == model && wide.seconds > previous.seconds &&
                    TownRoadNetwork.Separation(wide.loc,previous.loc) < tile * .001, "atlas desync");
                corps.task = "defend";
                corps.target_zone_id = corner;
                corps.march_progress = .46f;
                await Frames(5);
                var batch = layer.InspectArmyMotion(corps, cam);
                double partial = TownRoadNetwork.Separation(batch.loc, wide.loc) / tile;
                Check(partial > .05 && partial < .42 && batch.gait > 0, "batched advance jumped in atlas");
                await CaptureSoundPage("army-atlas");
                var settled = layer.InspectArmyMotion(corps, cam);
                await CentreOn(center, zoom);
                var near = layer.InspectArmyMotion(corps, cam);
                Check(near.model == model && near.arrow && TownRoadNetwork.Separation(near.loc,settled.loc) < tile * .001,
                    "chart re-entry replayed a stale position");
                corps.embarked = true;
                await Frames(3);
                Check(layer.ArmyAndArrowHidden(corps.id), "ghost corps or arrow left after embarkation");
                corps.zone_id = corps.landing_zone_id = start;
                corps.embarked = false;
                corps.target_zone_id = -1;
                corps.march_progress = 0;
                await Frames(3);
                var landed = layer.InspectArmyMotion(corps, cam);
                Check(landed.model == model && !landed.arrow && landed.gait == 0 &&
                    TownRoadNetwork.Separation(landed.loc,layer.TileLocation(start)) < tile * .001,
                    "landed corps interpolated across open water");
                // The two steps settle in one update. The visible file must
                // visit the recorded corner before turning onto the final leg.
                corps.zone_id = corner;
                corps.zone_id = finish;
                double nearest = double.MaxValue;
                for (int i = 0; i < 45; i++)
                {
                    await Frames(1);
                    var frame = layer.InspectArmyMotion(corps, cam);
                    nearest = Math.Min(nearest, TownRoadNetwork.Separation(frame.loc, center) / tile);
                    Check(frame.model == model && TownRoadNetwork.Separation(frame.loc, landed.loc) < tile * .061,
                        "two-step batch lost the original soldier or jumped");
                    landed = frame;
                }
                Check(nearest < .001 && TownRoadNetwork.Separation(landed.loc,layer.TileLocation(finish)) < tile * .001,
                    "two-step batch cut across the recorded corner");
                Report($"ARMY-MOTION id={corps.id} atlasPpt={atlasPpt:F2} partial={partial:F4} " +
                    "pause=held atlas=tracked picking=aligned embark=hidden landing=reset bend=followed seam=24/30/60/144");
            }
            finally
            {
                layer.SelectedCorpsId = selected;
                layer.ForcedHoverCorpsId = -1;
                army.Remove(corps);
                app.SetFieldSaveTestPause(false);
            }
        }
    }
}
#endif
