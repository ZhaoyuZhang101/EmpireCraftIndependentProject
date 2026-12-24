using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal TownGatheringMapLayer Gathering;
        internal int LabourersDrawn {get;private set;}
        internal int FieldRowsDrawn {get;private set;}
        internal int RipeRowsDrawn {get;private set;}
        internal int WorkPlotsDrawn {get;private set;}
        readonly WorkSurvey[] plots=new WorkSurvey[3];

        internal bool FarmTarget(bool needFold,out Vector2 point)
        {
            point=FoldCentre;
            if(needFold && HasFold)return true;
            if(needFold && !FoldSurveyDone)return false;
            foreach(var field in plots)
                if(field?.Located==true) { point=field.Middle; return true; }
            return false;
        }

        // Rows persist after the hands have walked away. Their height and grain
        // heads come from the campaign sowing dates, including after reloading.
        void DrawFields()
        {
            if(site.Village || site.City==null || Roads?.StreetMaps?.Access(site.Key) is not { Pioneer:false } access ||
                !FlatHarvestResources.TryGetExisting(site.City.World.Map,out var stock) ||
                !stock.GatheringFarms.TryGetValue(site.City.Id,out var farm))return;
            for(int i=0;i<plots.Length;i++)
            {
                bool sown=!double.IsNaN(farm.Sown[i]);
                if(plots[i]==null)
                {
                    if(!sown || !CityGatheringSites.FieldLocation(site.City,i,out var x,out var y))continue;
                    var job=new GatheringWorkerView{Kind=CityWorkKind.Grain,SourceTile=site.Tile,Target=i,SourceLongitude=x,SourceLatitude=y};
                    var fresh=new WorkSurvey{Tile=site.Tile,Target=i,Route=new CityStreetPaths.WorkRoute()};
                    fresh.Located=LocateGround(access,job,fresh);
                    plots[i]=fresh;
                }
                var bed=plots[i];
                if(!bed.Located)continue;
                var spot=bed.Route.Resource;
                var at=new Vector3(spot.x,.052f,spot.y);
                if(!frame.Visible(at,bed.Radius+bed.Inset+1f))continue;
                var axis=spot-bed.Route.Stance;
                var align=Quaternion.LookRotation(new Vector3(axis.x,0,axis.y));
                var model=Matrix4x4.TRS(at,align,Vector3.one);
                float growth=sown ? Mathf.Clamp01((float)((Gathering.Day-farm.Sown[i])/18)) : 0;
                bool ripe=growth>=.92f;
                float h=.095f+Mathf.SmoothStep(0,1,growth);
                int count=bed.Side*bed.Side;
                for(int b=0;b<count;b++)
                {
                    int row=b/bed.Side;
                    float col=b%bed.Side-(bed.Side-1)*.5f;
                    var offset=model*Matrix4x4.Translate(new Vector3(col*2.013f,0,row*1.56f));
                    Enqueue(TownArchitecture.Plot(row==bed.Side-1 ? WorkPlot.Furrows : WorkPlot.OpenBed),offset);
                    FieldRowsDrawn+=5;
                    if(growth<=.015f)continue;
                    float gust=Mathf.Sin(streetTime*2.1f+spot.y+col*.37f+row*.64f)*.08f*growth;
                    float jitter=.965f+.05f*Mathf.Cos(11.02f*b+spot.x);
                    var stems=Matrix4x4.Scale(new Vector3(1,h*jitter,1));stems.m01=gust;
                    Enqueue(TownArchitecture.Plot(ripe?WorkPlot.Ripe:WorkPlot.Shoots),
                        offset*Matrix4x4.Translate(Vector3.up*.068f)*stems);
                    if(ripe)RipeRowsDrawn+=5;
                }
            }
        }

        void WorkFace(TownGatheringMapLayer.Actor crew)
        {
            var job=crew.Job;
            if(crew.Origin.Key!=site.Key || job.Phase is WorkPhase.Outbound or WorkPhase.Returning ||
                !surveys.TryGetValue(job.Id,out var survey) || !survey.Located)return;
            var spot=survey.Route.Resource;
            var axis=spot-survey.Route.Stance;
            var model=Matrix4x4.TRS(new Vector3(spot.x,.047f,spot.y),
                Quaternion.LookRotation(new Vector3(axis.x,0,axis.y)),Vector3.one);
            switch(job.Kind)
            {
                case CityWorkKind.Gold:
                case CityWorkKind.Iron:
                case CityWorkKind.Stone:
                    Enqueue(TownArchitecture.Plot(job.Kind==CityWorkKind.Gold?WorkPlot.Gold:
                        job.Kind==CityWorkKind.Stone?WorkPlot.Stone:WorkPlot.Iron),model);
                    break;
                case CityWorkKind.Wood:
                    if(job.WorkFraction>.08)Enqueue(TownArchitecture.Plot(WorkPlot.Chips),model);
                    break;
                default:return;
            }
            WorkPlotsDrawn++;
        }

        void DrawLabour()
        {
            LabourersDrawn=FieldRowsDrawn=RipeRowsDrawn=WorkPlotsDrawn=0;
            if(Gathering==null || actors==null || frame.PixelsPerMetre<2.8f)return;
            DrawFields();
            foreach(var crew in Gathering.VisibleActors)
            {
                var relative=site.LocalMetres(crew.PreviousFooting);
                var local=new CityPoint(relative.x,relative.y);
                bool boat=crew.AtSea;
                var feet=new Vector3(relative.x,boat ? crew.Heave+.018f : .032f+(float)plan.Layout.BridgeHeight(local),relative.y);
                if(!frame.Visible(feet,boat?3.75f:2.2f))continue;
                if(!boat && Roads?.StreetMaps?.Access(site.Key)?.Parcels.Blocked(local,local,.20)==true)
                {
                    // Do not draw a legacy campaign marker through the new house
                    // while its asynchronous walking route is being prepared.
                    crew.OnStreetFrame=Time.frameCount;
                    crew.HoverRadius=0;
                    continue;
                }
                if(LabourersDrawn+DriversDrawn+PortersDrawn>=actors.Limit)break;
                WorkFace(crew);
                var facing=Quaternion.Euler(0,crew.Heading,0)*crew.Roll;
                var model=Matrix4x4.TRS(feet,facing,Vector3.one);
                if(boat)Enqueue(crew.HullMesh,model);
                if(crew.Loading)Enqueue(crew.LoadMesh,model*Matrix4x4.TRS(crew.LoadAt,Quaternion.identity,crew.LoadScale));
                var member=crew.Representative;
                member.Motion=crew.Cycle!=LabourCycle.None?TownStreetMotion.Work:
                    crew.Walk>.04f?TownStreetMotion.Walk:TownStreetMotion.Idle;
                var deck=model*Matrix4x4.TRS(crew.DeckAt,crew.DeckRotation,Vector3.one);
                actors.Add(member,LabourersDrawn,deck,crew.Clock,crew.Cycle,fieldMember:crew.Person);
                WorkSound(crew.Cycle,feet,crew.Clock);
                crew.OnStreetFrame=Time.frameCount;
                crew.ScreenFoot=frame.Screen(deck.MultiplyPoint3x4(Vector3.zero));
                crew.ScreenHead=frame.Screen(deck.MultiplyPoint3x4(Vector3.up*1.75f));
                crew.HoverRadius=Mathf.Max(6f,frame.PixelsPerMetre*(boat?.98f:.43f));
                LabourersDrawn++;
            }
        }
    }
}
