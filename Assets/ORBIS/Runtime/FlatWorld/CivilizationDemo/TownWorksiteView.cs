using System;
using UnityEngine;

namespace Orbis.Flat
{
    internal enum TownWorkArt { Soil, Stem, Ear, Rack, Logs, Sacks, Fruit, Meat, Hides, TimberLoad, BasketLoad, Camp }

    // Each farm bed and the receiving rack is seated independently on the native
    // terrain. Inventory and growth only choose the contents of these meshes.
    internal sealed class TownWorksiteView : IDisposable
    {
        readonly TownSettlement town;
        readonly Transform root, rack;
        Transform foundingLogs, camp;
        readonly Transform[] beds, stems, ears;
        readonly GameObject[] stock = new GameObject[5];
        readonly Transform[] carriers;
        readonly GameObject[] timber, baskets;

        public TownWorksiteView(Transform parent, TownSettlement town)
        {
            this.town = town;
            root = TownDemoView.Child(parent, "农田与仓棚");
            beds = new Transform[town.Beds.Length]; stems = new Transform[beds.Length]; ears = new Transform[beds.Length];
            for (int i = 0; i < beds.Length; i++)
            {
                beds[i] = TownDemoView.Child(root, "田畦 " + (i + 1));
                TownArchitecture.WorkArt(beds[i], TownWorkArt.Soil);
                stems[i] = TownArchitecture.WorkArt(beds[i], TownWorkArt.Stem).transform;
                ears[i] = TownArchitecture.WorkArt(beds[i], TownWorkArt.Ear).transform;
            }
            rack = TownDemoView.Child(root, "仓库收货棚");
            TownArchitecture.WorkArt(rack, TownWorkArt.Rack);
            for (int i = 0; i < stock.Length; i++) stock[i] = TownArchitecture.WorkArt(rack, TownWorkArt.Logs + i);
            carriers = new Transform[town.People.Length]; timber = new GameObject[carriers.Length]; baskets = new GameObject[carriers.Length];
        }

        public void SetVisible(bool visible) { if (root) Show(root.gameObject, visible); }

        public void Draw(FlatScrollNavigator nav)
        {
            if (!root || town.Site == null || town.WorkWorld == null) return;
            SetVisible(true);
            var site = town.Site;
            bool farmAndStore = town.ShowsPioneerFarmAndStore;
            if (town.HasTentCamp)
            {
                if (!camp) camp = TownArchitecture.WorkArt(root, TownWorkArt.Camp).transform;
                TownDemoView.Place(camp, nav, site.Offset(town.Lots[town.HallLotIndex].Position), site.Scale);
            }
            else if (camp) Show(camp.gameObject, false);
            bool hasFoundingLogs = town.PioneerFounded && town.Completed == 0 &&
                (site.City.PioneerSiteTimber > 0 || town.PioneerLotFunded);
            if (hasFoundingLogs)
            {
                if (!foundingLogs) foundingLogs = TownArchitecture.WorkArt(root, TownWorkArt.Logs).transform;
                TownDemoView.Place(foundingLogs, nav, site.Offset(town.Depot(0) + Vector2.right), site.Scale);
            }
            else if (foundingLogs) Show(foundingLogs.gameObject, false);
            for (int i = 0; i < beds.Length; i++)
            {
                if (!farmAndStore) { Show(beds[i].gameObject, false); continue; }
                var bed = town.Beds[i];
                if (!TownDemoView.Place(beds[i], nav, site.Offset(bed.Position), site.Scale)) continue;
                float growth = bed.Growth(town.GameDay);
                Show(stems[i].gameObject, bed.Sown);
                Show(ears[i].gameObject, growth > .65f);
                if (bed.Sown)
                {
                    float height = .14f + .86f * growth;
                    stems[i].localScale = new Vector3(1, height, 1);
                    stems[i].localPosition = Vector3.up * (.09f * (1 - height));
                }
                if (growth > .65f) ears[i].localScale = new Vector3(1, .66f + .34f * growth, 1);
            }
            if (!farmAndStore) Show(rack.gameObject, false);
            else if (TownDemoView.Place(rack, nav, site.Offset(town.WarehouseRack), site.Scale))
            {
                FlatHarvestResources.TryGetExisting(town.WorkWorld, out var state);
                var store = state == null ? null : town.CityId < 0 ? state.Camp : state.Cities.TryGetValue(town.CityId, out var recorded) ? recorded : null;
                Show(stock[0], store != null && store.Wood > 0);
                Show(stock[1], store != null && store.Grain > 0);
                Show(stock[2], store != null && store.Fruit > 0);
                Show(stock[3], store != null && store.Meat > 0);
                Show(stock[4], store != null && store.Pelts > 0);
            }
            for (int i = 0; i < carriers.Length; i++)
            {
                var person = town.People[i];
                if (person.HiddenInside || person.Carrying.IsEmpty)
                {
                    if (carriers[i]) Show(carriers[i].gameObject, false);
                    continue;
                }
                if (!carriers[i])
                {
                    carriers[i] = TownDemoView.Child(root, person.Name + "的货物");
                    timber[i] = TownArchitecture.WorkArt(carriers[i], TownWorkArt.TimberLoad);
                    baskets[i] = TownArchitecture.WorkArt(carriers[i], TownWorkArt.BasketLoad);
                }
                if (!TownDemoView.Place(carriers[i], nav, site.Offset(person.Position), site.Scale)) continue;
                if (person.Facing.sqrMagnitude > .0001f)
                    carriers[i].rotation *= Quaternion.Euler(0, Mathf.Atan2(person.Facing.x, person.Facing.y) * Mathf.Rad2Deg, 0);
                Show(timber[i], person.Carrying.Wood > 0);
                Show(baskets[i], person.Carrying.Wood == 0);
            }
        }

        static void Show(GameObject obj, bool active) { if (obj.activeSelf != active) obj.SetActive(active); }
        public void Dispose() { if (root) { root.gameObject.SetActive(false); UnityEngine.Object.Destroy(root.gameObject); } }
    }

    public static partial class TownArchitecture
    {
        static readonly Mesh[] workMeshes = new Mesh[(int)TownWorkArt.Camp+1];

        internal static GameObject WorkArt(Transform parent, TownWorkArt kind) =>
            Instance(parent,kind.ToString(),WorkMesh(kind));

        internal static Mesh WorkMesh(TownWorkArt kind)
        {
            int key = (int)kind;
            if (!workMeshes[key])
            {
                var a = new Form(false);
                switch (kind)
                {
                    case TownWorkArt.Camp:
                        // Two pieces of portable canvas stay on the future hall
                        // parcel, leaving the surveyed supply door to the south.
                        CampShelter(a,-.84f,.26f,1f,Linen,0x99472d);
                        CampShelter(a,1.30f,.39f,.70f,0xc0b598,Indigo);
                        a.Box(1.23f,.18f,-.96f,.67f,.36f,.41f,Timber);
                        a.Box(1.23f,.38f,-.96f,.72f,.07f,.46f,DarkWood);
                        a.Round(.64f,.22f,-.98f,.16f,.16f,.44f,1f,Reed,9);
                        break;
                    case TownWorkArt.Soil:
                        a.Box(0,.005f,0,.84f,.055f,1.82f,0x62442f);
                        for (int j=0;j<4;j++) a.Box((j-1.5f)*.20f,.055f,0,.10f,.045f,1.75f,Shade(0x9b704b,j*4));
                        break;
                    case TownWorkArt.Stem:
                    case TownWorkArt.Ear:
                        for (int z=0;z<9;z++)
                        for (int x=0;x<3;x++)
                        {
                            float px=(x-1)*.23f + .035f*Mathf.Sin(z*4.4f+x), pz=(z-4)*.18f;
                            float height=.45f+.10f*Mathf.Sin(x*3.2f+z*2.3f);
                            var tip=P(px+.035f,height,pz+.03f);
                            if(kind==TownWorkArt.Ear)
                            {
                                a.Beam(tip,tip+P(.025f,.105f,.005f),.037f,.034f,Shade(0xd6af57,(x+z)%3*7));
                                a.Beam(tip+P(.018f,.058f,0),tip+P(.063f,.14f,.010f),.011f,.016f,0xe2bf72);
                            }
                            else
                            {
                                a.Beam(P(px,.075f,pz),tip,.017f,.019f,0x8e9c47);
                                a.Beam(P(px,.12f,pz),P(px-.095f,height*.73f,pz+.03f),.03f,.014f,0x70873c);
                                a.Beam(P(px,.20f,pz),P(px+.11f,height*.86f,pz-.014f),.028f,.014f,0x829c49);
                            }
                        }
                        break;
                    case TownWorkArt.Rack:
                        for (int x=-1;x<=1;x+=2) for (int z=-1;z<=1;z+=2)
                            a.Round(x*.54f,.025f,z*.30f,.045f,.045f,1.04f,1,DarkWood,6);
                        for(int j=0;j<6;j++) a.Box((j-2.5f)*.20f,.105f,0,.18f,.062f,.72f,Shade(Timber,j*3));
                        a.Beam(P(-.58f,.98f,0),P(.58f,.98f,0),.058f,.065f,LightWood);
                        a.Quad(P(-.66f,1.01f,-.42f),P(.66f,1.01f,-.42f),P(.66f,1.17f,0),P(-.66f,1.17f,0),Vector3.up,Thatch);
                        a.Quad(P(-.66f,1.17f,0),P(.66f,1.17f,0),P(.66f,1.01f,.42f),P(-.66f,1.01f,.42f),Vector3.up,Reed);
                        break;
                    case TownWorkArt.Logs:
                        for(int j=0;j<4;j++)a.Beam(P(-.53f,.23f+j/2*.09f,-.22f+j%2*.12f),P(-.07f,.23f+j/2*.09f,-.22f+j%2*.12f),.106f,.108f,Shade(Timber,8*j));
                        break;
                    case TownWorkArt.Sacks:
                        for(int j=0;j<2;j++)
                        {
                            float x=.18f+j*.18f;
                            a.Round(x,.17f,.15f,.12f,.107f,.22f,.64f,Shade(Linen,-10*j),8);
                            a.Round(x,.39f,.15f,.055f,.054f,.045f,.7f,LightWood,6);
                        }
                        break;
                    case TownWorkArt.Fruit:
                        a.Round(.30f,.17f,-.14f,.19f,.13f,.12f,1.16f,LightWood,10);
                        for(int j=0;j<5;j++)a.Round(.20f+j%3*.09f,.28f,-.21f+j/3*.10f,.048f,.045f,.07f,.65f,Shade(0xb96132,5*j),6);
                        break;
                    case TownWorkArt.Meat:
                        for(int j=0;j<3;j++)a.Beam(P(-.35f+j*.15f,.91f,.18f),P(-.40f+j*.15f,.59f,.15f),.062f,.044f,Shade(0x945442,6*j));
                        break;
                    case TownWorkArt.Hides:
                        a.Box(-.34f,.17f,.16f,.39f,.065f,.24f,0x815637);
                        a.Box(-.30f,.235f,.16f,.36f,.057f,.22f,0xa6794f);
                        break;
                    case TownWorkArt.TimberLoad:
                        for(int j=0;j<3;j++)a.Beam(P(-.40f,1.04f+(j/2)*.075f,-.19f+j%2*.08f),P(.40f,1.11f+(j/2)*.075f,-.17f+j%2*.08f),.079f,.08f,Shade(Timber,j*12));
                        a.Beam(P(-.14f,1.04f,-.22f),P(-.14f,1.19f,-.07f),.022f,.023f,Linen);
                        break;
                    case TownWorkArt.BasketLoad:
                        a.Round(0,.68f,-.19f,.20f,.143f,.33f,.79f,Reed,10);
                        a.Round(0,.98f,-.19f,.171f,.125f,.034f,1,DarkWood,10);
                        a.Beam(P(-.14f,.72f,-.21f),P(-.12f,1.17f,.08f),.027f,.027f,Linen);
                        a.Beam(P(.14f,.72f,-.21f),P(.12f,1.17f,.08f),.027f,.027f,Linen);
                        break;
                }
                workMeshes[key]=a.Finish(kind.ToString());
            }
            return workMeshes[key];
        }

        static void CampShelter(Form f,float x,float z,float scale,uint cloth,uint trim)
        {
            Vector3 At(float u,float v,float w) => P(x+scale*u,scale*v,z+scale*w);
            f.Box(x,.09f*scale,z,1.94f*scale,.17f*scale,2.59f*scale,0x746045);
            f.Tri(At(-1,.14f,1.3f),At(0,1.94f,1.3f),At(1,.14f,1.3f),Vector3.forward,cloth);
            f.Tri(At(-1,.14f,-1.3f),At(0,1.94f,-1.3f),At(1,.14f,-1.3f),Vector3.back,0x4c3a2d);
            for(int side=-1;side<=1;side+=2)
            {
                var n=P(side,1,0);
                Vector3 Fold(float u,float w)=>At(side*u,1.94f-1.8f*u-.11f*Mathf.Sin(u*Mathf.PI),w);
                for(int i=0;i<2;i++)
                {
                    float a=i*.5f,b=a+.5f;
                    f.Quad(Fold(a,-1.42f),Fold(a,1.42f),Fold(b,1.42f),Fold(b,-1.42f),n,cloth);
                }
                f.Quad(At(side,.14f,-1.33f),At(side*.52f,.14f,-1.33f),At(0,1.44f,-1.33f),
                    At(0,1.94f,-1.33f),Vector3.back,cloth);
                f.Beam(At(0,1.94f,-1.44f),At(side,.14f,-1.44f),.045f*scale,.055f*scale,trim);
                f.Beam(At(side,.1f,-1.45f),At(side,.1f,1.45f),.08f*scale,.12f*scale,trim);
                f.Beam(At(0,.02f,side*1.34f),At(0,2.08f,side*1.34f),.075f*scale,.075f*scale,DarkWood);
            }
            f.Beam(At(0,1.96f,-1.5f),At(0,1.96f,1.5f),.09f*scale,.09f*scale,trim);
        }
    }
}
