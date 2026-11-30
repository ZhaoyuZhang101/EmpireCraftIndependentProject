#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Orbis.Flat
{
    public static class TownDistrictLayoutRegression
    {
        [MenuItem("Tools/ORBIS/Civilization/Validate functional town districts")]
        public static void Run()
        {
            CheckPlans();
            var root = new GameObject("Town district route checks");
            try
            {
                using var paths = new TownAstarNavigation(root.transform);
                foreach (bool village in new[] {false, true})
                for (byte plan=1;plan<=2;plan++)
                {
                    var town = new TownSettlement("街区寻路", Vector2.zero, true, village);
                    town.RestoreLayout(true,plan); town.Restart();
                    paths.BindTown(town);
                    try { CheckPaths(town,paths); }
                    finally { paths.UnbindTown(town); }
                }
                Debug.Log("Town districts PASS | two city and two village plans, four gate approaches, every work porch, store and crop bed");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        public static void CheckPlans()
        {
            var town = new TownSettlement("街区测量", Vector2.zero, true);
            Vector2 Position(TownBuildingKind kind) => town.Lots.First(lot => lot.Kind == kind).Position;
            var distance = Vector2.Distance(Position(TownBuildingKind.Granary), Position(TownBuildingKind.Workshop));
            if (distance > 9)
                throw new InvalidOperationException($"Granary and workshop occupy separate quarters ({distance:F1} metres)");
            var used = new HashSet<byte>();
            for(int key=-10;key<10;key++)
            {
                var first=new TownSettlement("初名",Vector2.zero,false,false,key);
                var renamed=new TownSettlement("改名",Vector2.zero,true,false,key);
                Check(first.LayoutPlan==renamed.LayoutPlan && first.LayoutPlan!=0, "A renamed town moved");
                used.Add(first.LayoutPlan);
            }
            Check(used.Count==2 && !TownSettlement.ValidLayoutPlan(3), "Plan version range or deterministic variation");
            foreach (bool village in new[] {false,true})
            {
                var state=new TownSettlement("街区测量",Vector2.zero,false,village);
                foreach (bool oldEstablished in new[] {false,true})
                {
                    state.RestoreLayout(oldEstablished,0);
                    Vector2 oldStore = village ? new Vector2(5.8f,3.8f) : new Vector2(oldEstablished?-9:8,4.9f);
                    Check(state.Lots[2].Position==oldStore && state.Streets.Length==3 && state.Depot(0)==new Vector2(-2.15f,.98f) &&
                        state.Beds[1].Position==(village ? new Vector2(-5.75f,3.65f) : new Vector2(-4.7f,9.9f)), "Legacy parcel moved");
                }
                for(byte plan=1;plan<=2;plan++)
                {
                    state.RestoreLayout(false,plan);
                    Check(state.People.Length==0 && state.Beds.Length==3 && state.Lots.Length==(village?4:8), "Distant layout instantiated people or changed save indices");
                    foreach (var lot in state.Lots)
                    {
                        Check(state.DistrictAt(lot.Position)==TownSettlement.DistrictOf(lot.Kind), "Mislabelled parcel "+lot.Name);
                        Vector2 front = TownSettlement.Door(lot,2);
                        Check(state.StreetDistance(front)<1.4f, $"{lot.Name} has no street frontage on plan {plan} ({front})");
                    }
                    foreach (var bed in state.Beds)
                        Check(state.DistrictAt(bed.Position)==TownDistrict.Farming &&
                            state.StreetDistance(TownSettlement.FieldDoor(bed))<.70f, "Agricultural lane missed its bed");
                    for (int i=0;i<(village?3:TownSettlement.MaxCrew);i++)
                        Check(state.Depot(i)==TownSettlement.Door(state.Lots[0],i), "Material collection detached from first building");
                    Check(state.DistrictAt(state.WarehouseRack)==TownDistrict.Production &&
                        state.DistrictAt(state.WarehouseDoor(0))==TownDistrict.Production, "Cargo yard detached from store");
                    for (int side=0;side<4;side++)
                    {
                        var gate=state.FortificationLayout.Sections[TownFortifications.GateSection(side)];
                        Check(state.StreetDistance(gate.Center)<.001f && state.DistrictAt(gate.Center)==TownDistrict.Defence,
                            "Disconnected gate or military district "+side);
                    }
                    foreach (var street in state.Streets.Where(s=>s.Use!=TownDistrict.CropSoil))
                    for(int i=1;i<street.Points.Length;i++)
                    {
                        var a=street.Points[i-1]; var b=street.Points[i];
                        foreach (var lot in state.Lots)
                            Check(!TownFortifications.Intersects(TownAstarNavigation.Footprint(lot),a,b-a,Vector2.Min(a,b),Vector2.Max(a,b)),
                                $"Street {street.Use} crosses {lot.Name} on {village}/{plan}");
                    }
                }
            }
            DrawPlans();
        }

        static void CheckPaths(TownSettlement town, TownAstarNavigation paths)
        {
            paths.BeginResidentFrame(int.MaxValue);
            foreach (var resident in town.People)
                Check(resident.Position==town.Depot(resident.Index), "New resident spawned outside the civic collecting place");
            town.StartFortifications(); town.AdvanceFortifications(TownFortifications.TotalWork);
            Vector2 depot=town.WarehouseDoor(0);
            void Reach(Vector2 goal)
            {
                Check(paths.TryFindLocal(town,depot,goal,out var route) && route.Length>0 &&
                    (route[route.Length-1]-goal).sqrMagnitude<.0001f, $"Unreachable {goal} from warehouse on {town.Village}/{town.LayoutPlan}");
            }
            for(int side=0;side<4;side++)
            {
                var gate=town.FortificationLayout.Sections[TownFortifications.GateSection(side)];
                Reach(gate.Center-gate.Inward*1.25f);
            }
            for(int side=0;side<4;side++) Check(town.SetGateClosed(side,true),"Could not close "+side);
            foreach(var lot in town.Lots)
            for(int i=0;i<(town.Village?3:TownSettlement.MaxCrew);i++) Reach(TownSettlement.Door(lot,i));
            foreach(var bed in town.Beds) Reach(TownSettlement.FieldDoor(bed));
            for (int worker=0;worker<(town.Village?3:TownSettlement.MaxCrew);worker++) Reach(town.Depot(worker));
            Reach(town.WarehouseDoor(2));
        }

        static void Check(bool condition,string message)
        { if (!condition) throw new InvalidOperationException(message); }

        static void DrawPlans()
        {
            // Draw the production street coordinates, door positions, A* footprints and crop beds in local metres.
            const string target="ValidationOutput/TownDistricts/plans.svg";
            var svg=new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='1100' height='800' viewBox='0 0 1100 800'>");
            svg.Append("<style>text{font-family:'Microsoft YaHei','Noto Sans CJK SC',sans-serif;fill:#ece9df} .label{font-size:12px;text-anchor:middle;paint-order:stroke;stroke:#38413c;stroke-width:1.8;stroke-linejoin:round}</style><rect width='1100' height='800' fill='#202a29'/>");
            string[] colors={"#8b846c","#b4afa0","#94775b","#c19465","#9c8173","#8c9765","#8b9590","#786045"};
            string[] labels={"主街","市政","居民","集市商贸","仓储工坊","农业","城防"};
            void Text(float x,float y,string value,string klass="") =>
                svg.Append(FormattableString.Invariant($"<text x='{x:F1}' y='{y:F1}' class='{klass}'>{value}</text>"));
            Text(30,37,"城市与村庄的功能分区");
            for(int k=1;k<labels.Length;k++)
            {
                int x=200+(k-1)*135;
                svg.Append($"<rect x='{x}' y='24' width='14' height='14' fill='{colors[k]}'/>");
                Text(x+21,37,labels[k]);
            }
            for(int row=0;row<2;row++)
            for(byte plan=1;plan<=2;plan++)
            {
                bool village=row==1;
                var town=new TownSettlement("",Vector2.zero,true,village);
                town.RestoreLayout(true,plan);
                float scale=village?17:12, ox=275+(plan-1)*550, oy=226+row*365;
                string X(float x)=>(ox+scale*x).ToString("F1",CultureInfo.InvariantCulture);
                string Y(float y)=>(oy-scale*y).ToString("F1",CultureInfo.InvariantCulture);
                void Rect(Vector2 lo, Vector2 hi, string fill)
                {
                    string w=((hi.x-lo.x)*scale).ToString("F1",CultureInfo.InvariantCulture);
                    string h=((hi.y-lo.y)*scale).ToString("F1",CultureInfo.InvariantCulture);
                    svg.Append($"<rect x='{X(lo.x)}' y='{Y(hi.y)}' width='{w}' height='{h}' rx='2' fill='{fill}'/>");
                }
                Text(ox-220, row==0?67:439,(village?"村庄":"城市")+" · "+(plan==1?"东仓":"西仓"));
                var wall=town.FortificationLayout;
                var edge=wall.Sections[TownFortifications.GateSection(1)].Center.x;
                var north=wall.Sections[TownFortifications.GateSection(2)].Center.y;
                Rect(new Vector2(-edge,-north),new Vector2(edge,north),"#414c44");
                foreach(var street in town.Streets)
                {
                    if (street.Use==TownDistrict.CropSoil) continue;
                    string points=string.Join(" ",street.Points.Select(p=>X(p.x)+","+Y(p.y)));
                    string width=(street.HalfWidth*2*scale).ToString("F1",CultureInfo.InvariantCulture);
                    svg.Append($"<polyline points='{points}' fill='none' stroke='{colors[(int)street.Use]}' stroke-width='{width}' stroke-linejoin='round' stroke-linecap='round'/>");
                }
                foreach(var lot in town.Lots)
                {
                    var parcel = TownAstarNavigation.Footprint(lot);
                    Rect(parcel.min+Vector2.one*.18f,parcel.max-Vector2.one*.18f,colors[(int)TownSettlement.DistrictOf(lot.Kind)]);
                    Text(ox+scale*lot.Position.x,oy-scale*lot.Position.y+4,lot.Name,"label");
                    var door=TownSettlement.Door(lot,2);
                    svg.Append($"<circle cx='{X(door.x)}' cy='{Y(door.y)}' r='2.6' fill='#eee6ca'/>");
                }
                foreach(var bed in town.Beds)
                    Rect(bed.Position-new Vector2(.50f,.92f),bed.Position+new Vector2(.50f,.92f),colors[5]);
                foreach(var section in wall.Sections)
                {
                    void Curtain(float from,float to)
                    {
                        var a=section.Center+section.Tangent*from; var b=section.Center+section.Tangent*to;
                        svg.Append($"<path d='M{X(a.x)} {Y(a.y)} L{X(b.x)} {Y(b.y)}' stroke='#acb0a4' stroke-width='2'/>");
                    }
                    if (!section.Gate) Curtain(-section.Length*.5f,section.Length*.5f);
                    else
                    {
                        Curtain(-section.Length*.5f,-TownFortifications.PortalHalf);
                        Curtain(TownFortifications.PortalHalf,section.Length*.5f);
                    }
                }
                for(int side=0;side<4;side++)
                {
                    var entry=wall.Sections[TownFortifications.GateSection(side)];
                    var point=entry.Center-entry.Inward*(village?.62f:.75f);
                    Text(ox+scale*point.x,oy-scale*point.y+4,TownFortifications.GateNames[side],"label");
                }
            }
            svg.Append("</svg>"); Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.WriteAllText(target,svg.ToString());
        }
    }
}
#endif
