// -cityMode StreetEntry. Each model must come from the active bank and
// have exactly the original slot. Track first use, not the number of draws.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        sealed class EntranceUsage
        {
            internal int Town,Frame=-1,Queued,Published,Houses,Services,Used,Cancelled,Failed,Blocks,Courts,Commerce;
            internal double Peak,Total;
            internal readonly HashSet<Mesh> Unused=new();
            internal readonly HashSet<Mesh> Plaza=new();
        }
        EntranceUsage entranceUsage;

        partial void TraceEntrance(int key,string phase,Mesh model,double started)
        {
            if(phase=="begin")entranceUsage=new EntranceUsage{Town=key};
            var use=entranceUsage;
            if(use==null || use.Town!=key)return;
            switch(phase)
            {
                case "queued":use.Queued++;break;
                case "cancelled":use.Cancelled++;break;
                case "failed":use.Failed++;break;
                case "used":
                    if(use.Unused.Remove(model))use.Used++;
                    break;
                case "house":case "service":case "plaza":case "court":case "commerce":case "block":
                    if(use.Frame==Time.frameCount || !model || model.vertexCount==0 || !use.Unused.Add(model) ||
                        plan!=null || activeArt!=null || actors!=null || routes!=null || transit!=null)
                        throw new InvalidOperationException("invalid speculative model publication");
                    use.Frame=Time.frameCount;
                    if(phase=="house")use.Houses++;
                    else if(phase=="plaza")use.Plaza.Add(model);
                    else if(phase=="court")use.Courts++;
                    else if(phase=="commerce")use.Commerce++;
                    else if(phase=="block")use.Blocks++;
                    else use.Services++;
                    use.Published++;
                    double elapsed=(Time.realtimeSinceStartupAsDouble-started)*1000;
                    use.Peak=Math.Max(use.Peak,elapsed);
                    use.Total+=elapsed;
                    break;
            }
        }

        internal string CheckEntranceArt(int key,bool require)
        {
            var use=entranceUsage;
            if(use==null || use.Town!=key)
            {
                if(require)throw new InvalidOperationException("missing approach model survey "+key);
                return $"ENTRY ART #{key} no survey";
            }
            int placed=0;
            foreach(var mesh in use.Plaza)
            {
                if(!mesh || activeArt?.Plaza.ContainsValue(mesh)!=true)
                    throw new InvalidOperationException("stale plaza art after approach");
                if(groups.TryGetValue(mesh,out var batch) && batch.Count>0)placed++;
            }
            int lots=use.Houses+use.Services+use.Commerce+use.Blocks+use.Courts;
            if(use.Published>use.Queued || use.Used>lots || use.Failed!=0 ||
                use.Published!=lots+use.Plaza.Count ||
                use.Published>EntranceArt.Limit || require && use.Used==0 ||
                site?.Key!=key || activeArt?.Matches(family,plan.Era)!=true)
                throw new InvalidOperationException($"stale or missing entrance models #{key} queued={use.Queued} "+
                    $"published={use.Published} used={use.Used} failed={use.Failed}");
            return $"ENTRY ART #{key} queued={use.Queued} published={use.Published} houses={use.Houses} "+
                $"services={use.Services} used={use.Used} blocks={use.Blocks} shops={use.Commerce} courts={use.Courts} plaza={placed}/{use.Plaza.Count} cancelled={use.Cancelled} failed={use.Failed} "+
                $"uploadPeak={use.Peak:F3}ms total={use.Total:F3}ms";
        }
    }
}
#endif
