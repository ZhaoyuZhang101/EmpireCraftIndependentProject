using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // Do not cache visibility, facade lights, hit volumes or open-room state.
        // The same mesh can occur in a moving batch (a door) and a fixed batch
        // (a tower). Reuse only exact, unchanged slots in the actual draw order.
        sealed class StreetBatch : IEnumerable<Matrix4x4>
        {
            struct Placement
            {
                internal Vector3 Point,Scale;
                internal Quaternion Rotation;
                internal bool Fixed;
            }

            internal readonly List<Matrix4x4> Matrices=new();
            List<Placement> fixedSlots;
            int fixedCount,previousFixed;
            internal int Count {get;private set;}
            internal bool Changed => fixedCount!=previousFixed;

            // Diagnostic readers inspect the active prefix only. Capacity
            // retained from a wider view must never count as visible art.
            public IEnumerator<Matrix4x4> GetEnumerator()
            {
                for(int i=0;i<Count;i++)yield return Matrices[i];
            }
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()=>GetEnumerator();

            internal void Begin()
            {
                previousFixed=fixedCount;
                Count=fixedCount=0;
            }

            internal void Add(Matrix4x4 matrix)
            {
                if(Count==Matrices.Count)Matrices.Add(matrix);
                else Matrices[Count]=matrix;
                if(fixedSlots!=null && Count<fixedSlots.Count)fixedSlots[Count]=default;
                Count++;
            }

            internal bool Place(Vector3 point,Quaternion rotation,Vector3 scale)
            {
                fixedSlots??=new List<Placement>();
                int index=Count++;
                fixedCount++;
                while(fixedSlots.Count<=index)fixedSlots.Add(default);
                var entry=fixedSlots[index];
                if(entry.Fixed && entry.Point.Equals(point) && entry.Rotation.Equals(rotation) &&
                    entry.Scale.Equals(scale))return false;
                var matrix=Matrix4x4.TRS(point,rotation,scale);
                if(index==Matrices.Count)Matrices.Add(matrix);
                else Matrices[index]=matrix;
                fixedSlots[index]=new Placement { Point=point,Rotation=rotation,Scale=scale,Fixed=true };
                return true;
            }
        }

        bool layoutChanged;
        StreetBatch BatchFor(Mesh mesh)
        {
            if(!groups.TryGetValue(mesh,out var batch))groups.Add(mesh,batch=new StreetBatch());
            return batch;
        }

        void PlaceStructure(Mesh mesh,Vector3 point,Quaternion rotation,Vector3 scale)
        {
            if(!mesh)return;
            if(districtOwner!=null)
            {
                // District placements depend on chart rotation and scale. Keep
                // their full matrix product, including the nonuniform local scale.
                districtOwner.Enqueue(mesh,placement*Matrix4x4.TRS(point,rotation,scale));
                return;
            }
            layoutChanged |= BatchFor(mesh).Place(point,rotation,scale);
        }
    }
}
