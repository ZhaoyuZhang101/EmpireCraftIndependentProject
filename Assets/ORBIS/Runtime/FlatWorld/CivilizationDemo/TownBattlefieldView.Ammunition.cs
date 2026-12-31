using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownBattlefieldView
    {
        // Different weapons share trajectory rules. Pick their visible
        // projectile from the firing unit even after the crew has fallen.
        bool DrawEarlyMissiles(RtsProjectile shot,float time,Vector3 ground,Quaternion frame,ref int used)
        {
            if(shot.Kind!=RtsProjectileKind.Arrow && shot.Kind!=RtsProjectileKind.Cannonball)return false;
            regiments.TryGetValue(shot.SourceUnitId,out var origin);
            var unit=origin?.Unit;
            bool thrower=SiegeThrower(unit);
            if(shot.Kind!=RtsProjectileKind.Arrow && !thrower)return false;
            bool sling=unit?.EeSpec?.Id==EeUnitId.StoneSlinger;
            bool bolt=unit?.EeSpec?.Id==EeUnitId.HeavyCrossbow;
            var shape=thrower ? rockMesh : sling ? slingMesh : bolt ? boltMesh : arrowMesh;
            var aim=new Vector2(shot.TargetX-shot.StartX,shot.TargetZ-shot.StartZ);
            float distance=Mathf.Max(.1f,aim.magnitude);
            float bearing=FieldBearing(aim.x,aim.y,Mathf.Lerp(shot.StartZ,shot.TargetZ,time));
            var path=frame*Quaternion.Euler(0,bearing,0);
            float release=thrower?1.75f:sling?1.59f:1.34f;
            float end=Mathf.Max(.48f,shot.TargetY);
            int count=thrower?1:Mathf.Clamp(origin?.Soldiers?.Length??3,1,5);
            // A single event represents several archers. Stagger shafts at
            // the apex, meeting the simulation's exact start and impact time.
            for(int k=0;k<count;k++)
            {
                int salt=unchecked(shot.Id*37+shot.SourceUnitId*7+k*47)&255;
                float shift=count==1?0:((salt%11)-5)*.008f;
                float t=time+shift*4f*time*(1-time);
                float arch=shot.ArcHeight*(1+shift);
                float height=Mathf.Lerp(release,end,t)+4*t*(1-t)*arch;
                float pitch=-Mathf.Atan2(end-release+4*arch*(1-2*t),distance)*Mathf.Rad2Deg;
                float width=(k-(count-1)*.5f);
                float side=width*Mathf.Lerp(.68f,.43f,t);
                var place=ground+path*new Vector3(side,height,(t-time)*distance)*scale;
                Quaternion rotation=sling || thrower ? Quaternion.Euler(t*450,salt*13,t*191):
                    Quaternion.Euler(pitch,Mathf.Atan2(-width*.25f,distance)*Mathf.Rad2Deg,salt*31+t*128);
                var go=TakePooled(projectilePool,used++,shape,"弹道弹丸",groundMat);
                go.transform.SetPositionAndRotation(place,path*rotation);
                go.transform.localScale=Vector3.one*scale;
                go.SetActive(true);
            }
            return true;
        }

        // A few shafts from each volley remain lodged in soil. Store the
        // strike in field metres so they stay grounded during camera travel.
        struct FallenShaft
        {
            internal Vector2 Tip;
            internal float Time, Yaw, Pitch;
            internal Mesh Shape;
        }
        readonly FallenShaft[] spent = new FallenShaft[24];
        int nextShaft;

        void LodgeArrows(BattleContact impact)
        {
            var source=impact.Source;
            if (source==null || source.EeSpec?.Id==EeUnitId.StoneSlinger || SiegeThrower(source) ||
                source.Domain!=EeDomain.Land || IsOverWater(impact.X)) return;
            var aim=new Vector2(impact.X-source.X,impact.Z-source.Z);
            if (aim.sqrMagnitude<1f) return;
            bool bolt=source.EeSpec?.Id==EeUnitId.HeavyCrossbow;
            float slope=Mathf.Atan2(8.7f,aim.magnitude)*Mathf.Rad2Deg;
            aim.Normalize();
            var side=new Vector2(aim.y,-aim.x);
            for(int k=0;k<(impact.Hit?1:2);k++)
            {
                float skew=Mathf.Sin(nextShaft*2.4f+source.UnitId);
                var tip=new Vector2(impact.X,impact.Z)+side*((k==0?1:-1)*(.71f+.24f*skew))+aim*(.48f+.38f*skew);
                if(IsOverWater(tip.x))continue;
                spent[nextShaft]=new FallenShaft
                {
                    Tip=tip, Time=impact.Time, Shape=bolt?boltMesh:arrowMesh,
                    Yaw=FieldBearing(aim.x,aim.y,tip.y)+skew*6,
                    Pitch=Mathf.Clamp(slope+8+skew*9,23,72)
                };
                nextShaft=(nextShaft+1)%spent.Length;
            }
        }

        void DrawLodgedArrows(FlatScrollNavigator nav,ref int used)
        {
            foreach(var shaft in spent)
            {
                float age=Sim.Elapsed-shaft.Time;
                if(!shaft.Shape || age<0 || age>=7f ||
                    !nav.TryTownSurface(OffsetMetres(shaft.Tip.x,shaft.Tip.y),out var ground,out var frame))continue;
                float tremor=6*Mathf.Exp(-age*13)*Mathf.Sin(age*59);
                var rot=frame*Quaternion.Euler(shaft.Pitch+tremor,shaft.Yaw,0);
                float length=shaft.Shape==boltMesh?.62f:.95f;
                float buried=Mathf.SmoothStep(.11f,1.04f,Mathf.InverseLerp(5.7f,7f,age));
                var centre=ground+rot*Vector3.forward*((buried-.5f)*length*scale);
                var go=TakePooled(projectilePool,used++,shaft.Shape,"落地箭矢",groundMat);
                go.transform.SetPositionAndRotation(centre,rot);
                go.transform.localScale=Vector3.one*scale;
                go.SetActive(true);
            }
        }

        static Mesh MakeShaft(bool bolt)
        {
            var shaft=new List<Vector3>(80);
            var tint=new List<Color32>(80);
            var indices=new List<int>(200);
            var ash=new Color32(194,139,72,255);
            var iron=new Color32(96,111,125,255);
            var edge=new Color32(204,206,207,255);
            var down=bolt?new Color32(167,66,39,255):new Color32(235,217,169,255);
            float length=bolt?.62f:.95f;
            int Ring(float z,float rx,float ry,Color32 tone,int previous=-1)
            {
                int first=shaft.Count;
                for(int k=0;k<6;k++)
                {
                    float angle=k*(Mathf.PI/3);
                    shaft.Add(new Vector3(Mathf.Cos(angle)*rx,Mathf.Sin(angle)*ry,z*length));
                    tint.Add(tone);
                    if(previous<0)continue;
                    int j=(k+1)%6;
                    indices.Add(previous+k);indices.Add(previous+j);indices.Add(first+k);
                    indices.Add(first+k);indices.Add(previous+j);indices.Add(first+j);
                }
                return first;
            }
            int last=Ring(-.50f,.013f,.013f,ash);
            last=Ring(.33f,.012f,.012f,ash,last);
            last=Ring(.34f,.017f,.017f,iron,last);
            last=Ring(.36f,bolt?.03f:.044f,.014f,iron,last);
            Ring(.50f,.001f,.001f,edge,last);
            for(int k=0;k<3;k++)
            {
                var vane=Quaternion.Euler(0,0,k*120);
                int i=shaft.Count;
                shaft.Add(vane*new Vector3(.009f,0,-.455f*length));
                shaft.Add(vane*new Vector3(.053f,0,-.433f*length));
                shaft.Add(vane*new Vector3(.041f,.006f,-.335f*length));
                shaft.Add(vane*new Vector3(.009f,.005f,-.28f*length));
                tint.Add(down);tint.Add(down);tint.Add(down);tint.Add(ash);
                indices.AddRange(new[]{i,i+1,i+2,i,i+2,i+3});
                // Independent back face for the feather's lit normals.
                for(int j=0;j<4;j++){shaft.Add(shaft[i+j]);tint.Add(tint[i+j]);}
                i+=4;
                indices.AddRange(new[]{i,i+2,i+1,i,i+3,i+2});
            }
            return OrdnanceMesh(bolt?"Crossbow bolt":"Fletched arrow",shaft,tint,indices);
        }

        static Mesh MakeShot(bool heavy)
        {
            const int steps=8;
            var rock=new List<Vector3>(steps*6);
            var tint=new List<Color32>(steps*6);
            var indices=new List<int>(steps*30);
            for(int r=0;r<=5;r++)
            for(int k=0;k<steps;k++)
            {
                float angle=(k+r*.32f)*Mathf.PI*2/steps;
                float vertical=(r/5f-.5f)*Mathf.PI;
                float h=Mathf.Cos(vertical);
                float grain=(k*3+r*7)%13;
                float radius=(heavy?.266f:.077f)*(1.03f-grain*.009f);
                rock.Add(new Vector3(h*Mathf.Cos(angle),Mathf.Sin(vertical)*.95f,
                    h*Mathf.Sin(angle)*(heavy?1.09f:1.36f))*radius);
                int v=(int)(grain*3);
                tint.Add(new Color32((byte)(121+v),(byte)(110+v),(byte)(90+v),255));
                if(r==0)continue;
                int a=r*steps+k,b=r*steps+(k+1)%steps;
                if(r>1){indices.Add(a-steps);indices.Add(a);indices.Add(b-steps);}
                if(r<5){indices.Add(b-steps);indices.Add(a);indices.Add(b);}
            }
            return OrdnanceMesh(heavy?"Stone shot":"Sling stone",rock,tint,indices);
        }

        static Mesh OrdnanceMesh(string name,List<Vector3> points,List<Color32> colours,List<int> indices)
        {
            var m=new Mesh{name=name};
            m.SetVertices(points);
            m.SetColors(colours);
            m.SetTriangles(indices,0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
