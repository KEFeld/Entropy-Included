using System;
using System.Collections.Generic;
using EntropyIncluded;
using UnityEngine;
using UnityEngine.EventSystems;

// Preview and queued edits use the same brush/orientation snapshot. Rendering
// never creates jobs or mutates the simulation to test a placement.
public partial class GridManager
{
    private struct PlacementRequest
    {
        public int X,Y;
        public SandboxBrush Tool;
        public bool CollectOnce,Horizontal,Testing,PipeInsulated,WireInsulated,HighVoltageWire,ManualControls;
        public SolidKind PipeMaterial;
        public GasPumpModel PumpModel;public bool SmallLiquidPump;
        public int WireGauge,LiquidPumpDirection,DoseGrams,WaterMl;
        public SolidKind WireMaterial;
        public double Temperature;
        public float RtgPower,FanHead;
    }
    private PlacementRequest CapturePlacement(int x,int y)
    {
        return new PlacementRequest{X=x,Y=y,Tool=Brush,CollectOnce=CollectOnce,DoseGrams=CarbonateGrams,WaterMl=WaterMillilitres,Horizontal=HorizontalGenerator,LiquidPumpDirection=liquidPumpBuildDirection,
            Testing=TestingMode,WireInsulated=WireBuildInsulated,HighVoltageWire=WireBuildHighVoltage,ManualControls=ManualBuildFor(Brush),SmallLiquidPump=SmallLiquidPumpBuild,PumpModel=GasPumpBuildModel,WireGauge=WireBuildGauge,WireMaterial=WireBuildMaterial,PipeMaterial=PipeBuildMaterial,PipeInsulated=PipeBuildInsulated,Temperature=BrushTemperature,RtgPower=rtgHeatPower,FanHead=fanPressureRisePa};
    }
    private void ApplyPlacement(PlacementRequest request)
    {
        bool priorControl=ManualBuildFor(request.Tool);
        var current=CapturePlacement(request.X,request.Y);
        try
        {
            Brush=request.Tool;CollectOnce=request.CollectOnce;CarbonateGrams=request.DoseGrams;WaterMillilitres=request.WaterMl;HorizontalGenerator=request.Horizontal;liquidPumpBuildDirection=request.LiquidPumpDirection;TestingMode=request.Testing;GasPumpBuildModel=request.PumpModel;SmallLiquidPumpBuild=request.SmallLiquidPump;
            BrushTemperature=request.Temperature;rtgHeatPower=request.RtgPower;fanPressureRisePa=request.FanHead;
            WireBuildInsulated=request.WireInsulated;WireBuildHighVoltage=request.HighVoltageWire;SetManualBuild(Brush,request.ManualControls);WireBuildGauge=request.WireGauge;WireBuildMaterial=request.WireMaterial;PipeBuildMaterial=request.PipeMaterial;PipeBuildInsulated=request.PipeInsulated;
            PaintCell(request.X,request.Y);
        }
        finally
        {
            Brush=current.Tool;CollectOnce=current.CollectOnce;CarbonateGrams=current.DoseGrams;WaterMillilitres=current.WaterMl;HorizontalGenerator=current.Horizontal;liquidPumpBuildDirection=current.LiquidPumpDirection;TestingMode=current.Testing;GasPumpBuildModel=current.PumpModel;SmallLiquidPumpBuild=current.SmallLiquidPump;
            WireBuildInsulated=current.WireInsulated;WireBuildHighVoltage=current.HighVoltageWire;SetManualBuild(request.Tool,priorControl);WireBuildGauge=current.WireGauge;WireBuildMaterial=current.WireMaterial;PipeBuildMaterial=current.PipeMaterial;PipeBuildInsulated=current.PipeInsulated;
            BrushTemperature=current.Temperature;rtgHeatPower=current.RtgPower;fanPressureRisePa=current.FanHead;
        }
    }
    private readonly List<int> utilityStroke=new List<int>();
    private int utilityStrokeLayer;
    private bool utilityStrokeRemoval,utilityPointerValid;
    private Vector3 utilityPointer;
    private Vector3 utilityStrokeStart;
    private PlacementRequest utilityStrokeSettings;

    private static int BrushUtilityLayer(SandboxBrush brush)
    {
        switch(brush)
        {
            case SandboxBrush.GasPipeJob:case SandboxBrush.RemoveGasPipeJob:return 1;
            case SandboxBrush.LiquidPipeJob:case SandboxBrush.RemoveLiquidPipeJob:return 2;
            case SandboxBrush.WireJob:case SandboxBrush.RemoveWireJob:return 3;
            default:return 0;
        }
    }

    private int OverlayRemovalLayer(int x,int y,Vector3 pointer)
    {
        int i=World.Index(x,y);
        if(Overlay==SandboxOverlay.Electricity)
            return UtilityExists(i,3) || World.Work.WireOrder(GridEdge.Nearest(pointer.x,pointer.y))!=null?3:0;
        if(Overlay!=SandboxOverlay.Pipes && Overlay!=SandboxOverlay.Pressure)return 0;
        var edge=GridEdge.Nearest(pointer.x,pointer.y);
        bool gas=UtilityExists(i,1) || World.Work.PipeOrder(edge,false)!=null;
        bool water=UtilityExists(i,2) || World.Work.PipeOrder(edge,true)!=null;
        return water && (!gas || pointer.x-x>pointer.y-y)?2:gas?1:0;
    }

    private void StartUtilityStroke(int x,int y)
    {
        utilityStroke.Clear();
        utilityPointerValid=false;
        utilityStrokeLayer=BrushUtilityLayer(Brush);
        utilityStrokeRemoval=Brush==SandboxBrush.RemoveGasPipeJob || Brush==SandboxBrush.RemoveLiquidPipeJob ||
            Brush==SandboxBrush.RemoveWireJob || Brush==SandboxBrush.MineJob || Brush==SandboxBrush.RemoveEquipment;
        if(utilityStrokeLayer==0 && utilityStrokeRemoval)
            utilityStrokeLayer=OverlayRemovalLayer(x,y,Camera.main.ScreenToWorldPoint(Input.mousePosition));
        utilityStrokeSettings=CapturePlacement(x,y);
        utilityStrokeStart=Camera.main==null?new Vector3(x,y,0):Camera.main.ScreenToWorldPoint(Input.mousePosition);
    }

    private void SampleUtilityStroke(int x,int y,Vector3 point)
    {
        if(!utilityPointerValid)
        {
            if(utilityStroke.Count>0)utilityStroke.Add(-1);
            utilityStroke.Add(World.Index(x,y));
            utilityPointer=point;utilityPointerValid=true;
            return;
        }
        int from=utilityStroke[utilityStroke.Count-1];
        int cx=from%World.Width,cy=from/World.Width;
        double dx=point.x-utilityPointer.x,dy=point.y-utilityPointer.y;
        int sx=x>cx?1:-1,sy=y>cy?1:-1;
        while(cx!=x || cy!=y)
        {
            double crossX=cx==x?double.PositiveInfinity:(cx+.5*sx-utilityPointer.x)/dx;
            double crossY=cy==y?double.PositiveInfinity:(cy+.5*sy-utilityPointer.y)/dy;
            // At an exact corner, take the horizontal crossing first.
            if(crossX<=crossY)cx+=sx;else cy+=sy;
            utilityStroke.Add(World.Index(cx,cy));
        }
        utilityPointer=point;
    }

    private void FinishUtilityStroke()
    {
        if(utilityStrokeLayer==0)return;
        int layer=utilityStrokeLayer;bool remove=utilityStrokeRemoval;
        var request=utilityStrokeSettings;
        var path=utilityStroke.ToArray();
        var clickEdge=GridEdge.Nearest(utilityStrokeStart.x,utilityStrokeStart.y);
        utilityStrokeLayer=0;utilityStroke.Clear();
        if(path.Length==0)return;
        bool paused=isPaused;
        AtBoundary(()=>
        {
            isPaused=paused;
            strokeHasSnapshot=false;
            EnsureStrokeSnapshot();
            if(path.Length==1)
            {
                int node=path[0];
                if(layer==3 && remove && World.Wires[node] && !World.WireAutoNodes[node] && World.WireConnections(node%World.Width,node/World.Width)==0 &&
                    !World.HasWireSpan(clickEdge) && World.Work.WireOrder(clickEdge)==null &&
                    World.WireSpanAt(node,0)==null && World.WireSpanAt(node,1)==null &&
                    World.WireSpanAt(node,2)==null && World.WireSpanAt(node,3)==null)
                    RemoveUtilityTile(node,3,request.Testing);
                else if(layer!=3 && remove && World.PipeConnections(node,layer==2)==0 &&
                    !World.HasPipeSpan(clickEdge,layer==2) && World.Work.PipeOrder(clickEdge,layer==2)==null)
                    RemoveUtilityTile(node,layer,request.Testing);
                else if(clickEdge.Valid(World))ApplyUtilityEdge(request,clickEdge,layer,remove);
                else Notify("Choose a border between two tiles.");
                World.Work.RecheckAccessibility();
            }
            else ApplyUtilityStroke(request,path,layer,remove);
            CaptureVisualSnapshot();dirty=immediateVisualRefresh=true;
        },notify:false);
    }

    private Conduit UtilityPipe(int index,int layer)
        =>(layer==1?World.GasPipes:World.LiquidPipes)[index];

    private bool BuiltUtility(int index,int layer)
        =>layer==3?World.Wires[index]:UtilityPipe(index,layer) is Conduit pipe && !pipe.Decommissioned;

    private ColonyJob UtilityBuildOrder(int index,int layer)
    {
        var order=World.Work.UtilityOrder(index%World.Width,index/World.Width,layer);
        return order!=null && !ColonyWork.IsRemoval(order.Kind)?order:null;
    }

    private bool UtilityDiffers(int index,int layer,PlacementRequest request)
    {
        if(layer==3)return World.WireFaulted[index] || World.WireGauge[index]!=request.WireGauge || World.WireInsulated(index)!=request.WireInsulated || (World.WireMetal[index]?.HighVoltageWire==true)!=request.HighVoltageWire ||
            (World.WireMetal[index]?.Kind??SolidKind.Copper)!=request.WireMaterial;
        var pipe=UtilityPipe(index,layer);
        return pipe.DisplayWall?.Kind!=request.PipeMaterial || pipe.Insulated!=request.PipeInsulated;
    }

    private bool UtilityExists(int index,int layer)
        =>BuiltUtility(index,layer) || UtilityBuildOrder(index,layer)!=null;

    private int UtilityMask(int index,int layer)
    {
        if(BuiltUtility(index,layer))
            return layer==3?World.WireClosedEdges[index]:UtilityPipe(index,layer).ClosedEdges;
        return UtilityBuildOrder(index,layer)?.PipeClosedEdges??15;
    }

    private int UtilityCrossing(int from,int to)
    {
        int dx=to%World.Width-from%World.Width,dy=to/World.Width-from/World.Width;
        if(dy==0 && Math.Abs(dx)==1)return dx<0?0:1;
        if(dx==0 && Math.Abs(dy)==1)return dy<0?2:3;
        return -1;
    }

    private void RemoveUtilityTile(int index,int layer,bool testing)
    {
        int x=index%World.Width,y=index/World.Width;
        if(!BuiltUtility(index,layer))
        {
            World.Work.CancelUtilityOrder(x,y,layer);
            return;
        }
        var kind=layer==3?ColonyJobKind.RemoveWire:layer==2?ColonyJobKind.RemoveLiquidPipe:ColonyJobKind.RemoveGasPipe;
        if(testing)
        {
            World.Work.CancelUtilityOrder(x,y,layer);
            if(layer==3)World.ToggleWire(x,y);
            else if(!World.RemoveConduit(index,layer==2,x,y))Notify("There is no pipe to remove here.");
        }
        else if(World.Work.UtilityOrder(x,y,layer)?.Kind!=kind && !World.Work.Designate(kind,x,y))
            Notify(World.Work.PlacementBlocker(kind,x,y));
    }

    private void ApplyUtilityStroke(PlacementRequest request,int[] path,int layer,bool remove)
    {
        int from=-1;
        var crossed=new HashSet<GridEdge>();
        foreach(int to in path)
        {
            if(from>=0 && to>=0)
            {
                int side=UtilityCrossing(from,to);
                if(side>=0)
                {
                    int start=Math.Min(from,to);
                    var edge=new GridEdge(start%World.Width,start/World.Width,side>=2);
                    if(crossed.Add(edge))ApplyUtilityEdge(request,edge,layer,remove);
                }
            }
            from=to;
        }
        World.Work.RecheckAccessibility();
    }

    private void ApplyUtilityEdge(PlacementRequest request,GridEdge edge,int layer,bool remove)
    {
        if(layer==3){ApplyWireStrokeEdge(request,edge,remove);return;}
        bool liquid=layer==2;
        if(!request.Testing)
        {
            var order=World.Work.DesignatePipeSpan(edge,liquid,request.PipeMaterial,request.PipeInsulated,remove);
            if(order!=null && !remove)WarnConstructionShortage(order);
            return;
        }
        World.Work.CancelPipeOrder(edge,liquid);
        double beforeMass=World.MassResidual,beforeEnergy=World.EnergyResidual;
        if(remove)World.RemovePipeSpan(edge,liquid,edge.X,edge.Y);
        else if(!World.PipeSpanMatches(edge,liquid,request.PipeMaterial,request.PipeInsulated))
        {
            double copper=request.PipeMaterial==SolidKind.HeatResistantAlloy?1:0;
            double rock=request.PipeInsulated?1:0;
            double mass=2+copper+rock;
            World.InstallPipeSpan(edge,liquid,new MaterialStack{X=edge.X,Y=edge.Y,Kind=request.PipeMaterial,
                Mass=mass,CopperParts=copper,SilicaParts=rock,
                Energy=mass*PhysicsData.Solids[(int)request.PipeMaterial].HeatCapacity*
                    (request.Temperature-PhysicsData.ReferenceTemperature)},request.PipeInsulated);
        }
        World.BalanceTestingEdit(beforeMass,beforeEnergy);
    }

    private void ApplyWireStrokeEdge(PlacementRequest request,GridEdge edge,bool remove)
    {
        if(!request.Testing)
        {
            var job=World.Work.DesignateWireSpan(edge,request.WireGauge,request.WireMaterial,request.WireInsulated,remove,request.HighVoltageWire);
            if(job!=null && !remove)WarnConstructionShortage(job);
            return;
        }
        World.Work.CancelWireOrder(edge);
        double beforeMass=World.MassResidual,beforeEnergy=World.EnergyResidual;
        if(remove)World.RemoveWireSpan(edge);
        else
        {
            var span=World.WireSpanAt(edge);
            if(span!=null && !span.Faulted && span.Gauge==request.WireGauge &&
                span.Metal.Kind==request.WireMaterial && span.Insulated==request.WireInsulated &&
                span.Metal.HighVoltageWire==request.HighVoltageWire)return;
            double metal=EntropySimulation.WireCost(request.WireGauge,World.CellSize);
            double plastic=request.WireInsulated?EntropySimulation.WireJacketMass(request.WireGauge,World.CellSize,request.HighVoltageWire):0;
            double capacity=metal*PhysicsData.Solids[(int)request.WireMaterial].HeatCapacity+
                plastic*PhysicsData.Solids[(int)SolidKind.Plastic].HeatCapacity;
            World.InstallWireSpan(edge,request.WireGauge,new MaterialStack{X=edge.X,Y=edge.Y,
                Kind=request.WireMaterial,Mass=metal+plastic,PlasticParts=plastic,HighVoltageWire=request.HighVoltageWire,
                Energy=capacity*(request.Temperature-PhysicsData.ReferenceTemperature)});
        }
        World.BalanceTestingEdit(beforeMass,beforeEnergy);
    }

    private static GridEdge PlacementEdge(Vector3 point,bool airlock)=>airlock
        ?new GridEdge((int)Math.Floor(point.x),(int)Math.Floor(point.y+.5),false)
        :GridEdge.Nearest(point.x,point.y);

    private bool rectangleStroke;
    private int rectangleX,rectangleY,rectangleEndX,rectangleEndY;
    private PlacementRequest rectangleSettings;
    private readonly HashSet<int> selectedJobIds=new HashSet<int>();

    private static bool RectangleTool(SandboxBrush tool)
        =>tool==SandboxBrush.MineJob || tool==SandboxBrush.CancelJob || tool==SandboxBrush.SelectJobs;

    private void StartRectangle(int x,int y)
    {
        rectangleStroke=utilityStrokeLayer==0 && RectangleTool(Brush);
        if(!rectangleStroke)return;
        rectangleSettings=CapturePlacement(x,y);
        rectangleX=rectangleEndX=x;
        rectangleY=rectangleEndY=y;
    }

    private void FinishRectangle(bool pointerInWorld)
    {
        rectangleStroke=false;
        int x=rectangleEndX,y=rectangleEndY;
        if(x==rectangleX && y==rectangleY && rectangleSettings.Tool!=SandboxBrush.SelectJobs)
        {
            if(pointerInWorld)PaintLine(x,y,x,y);
            return;
        }
        var request=rectangleSettings;
        int left=Math.Min(rectangleX,x),right=Math.Max(rectangleX,x);
        int bottom=Math.Min(rectangleY,y),top=Math.Max(rectangleY,y);
        if(request.Tool==SandboxBrush.SelectJobs)
        {
            ApplyJobRectangle(request,left,bottom,right,top);
            return;
        }
        bool paused=isPaused;
        AtBoundary(()=>
        {
            isPaused=paused;
            ApplyJobRectangle(request,left,bottom,right,top);
            CaptureVisualSnapshot();
        },notify:false);
    }

    private void ApplyJobRectangle(PlacementRequest request,int left,int bottom,int right,int top)
    {
        if(request.Tool==SandboxBrush.SelectJobs)
        {
            selectedJobIds.Clear();
            foreach(var order in World.Work.OrdersInRectangle(left,bottom,right,top))selectedJobIds.Add(order.Id);
            pinned=false;inspectedColonist=null;SelectedDevice=null;SelectedAir=null;selectedPipeIndex=-1;
            PerformancePanel=ColonyPanel=false;
            buttonController?.HideBuilding();buttonController?.ResetInspectionScroll();
            lastInspection=BuildInspection();
            nextInterface=0;
        }
        else if(request.Tool==SandboxBrush.CancelJob)
        {
            var orders=World.Work.OrdersInRectangle(left,bottom,right,top);
            if(orders.Count==0)return;
            strokeHasSnapshot=false;EnsureStrokeSnapshot();
            World.Work.CancelOrders(orders);
            Notify("Cancelled "+orders.Count+" orders.");
        }
        else
        {
            strokeHasSnapshot=false;
            int queued=0;
            for(int y=bottom;y<=top;y++)for(int x=left;x<=right;x++)
            {
                if(!World.Contains(x,y) || !request.Testing && !World.Work.CanDesignate(ColonyJobKind.Mine,x,y))continue;
                EnsureStrokeSnapshot();
                if(request.Testing)
                {
                    request.X=x;request.Y=y;ApplyPlacement(request);
                }
                else if(World.Work.Designate(ColonyJobKind.Mine,x,y))queued++;
            }
            if(!request.Testing)Notify(queued==0?"No mineable targets in that area.":"Queued "+queued+" mining orders.");
        }
        if(request.Tool!=SandboxBrush.SelectJobs)World.Work.RecheckAccessibility();
        dirty=immediateVisualRefresh=true;
    }

    private bool IsColonyBrush(SandboxBrush tool)
    {
        ColonyJobKind kind;SolidKind material;
        return tool==SandboxBrush.SelectJobs || tool==SandboxBrush.CancelJob || tool==SandboxBrush.GasValve || tool==SandboxBrush.WaterValve || TryColonyPlacement(tool,0,0,out kind,out material);
    }
    private bool TryColonyPlacement(SandboxBrush tool,int x,int y,out ColonyJobKind kind,out SolidKind material)
    {
        material=SolidKind.Rock;kind=ColonyJobKind.Mine;
        switch(tool)
        {
            case SandboxBrush.CollectWaterJob:kind=ColonyJobKind.CollectWater;return true;
            case SandboxBrush.DumpWaterJob:kind=ColonyJobKind.DumpWater;return true;
            case SandboxBrush.FillingStationJob:kind=ColonyJobKind.FillingStation;return true;
            case SandboxBrush.AddCarbonateJob:kind=ColonyJobKind.AddCarbonate;return true;
            case SandboxBrush.GearWorkstationJob:kind=ColonyJobKind.GearWorkstation;return true;
            case SandboxBrush.CylinderMaskJob:kind=ColonyJobKind.CylinderMask;return true;
            case SandboxBrush.RescueRocketJob:kind=ColonyJobKind.RescueRocket;return true;
            case SandboxBrush.SpaceSuitJob:kind=ColonyJobKind.SpaceSuit;return true;
            case SandboxBrush.StorageJob:kind=ColonyJobKind.Storage;return true;
            case SandboxBrush.RecycleJob:case SandboxBrush.MineJob:return true;
            case SandboxBrush.WallJob:kind=ColonyJobKind.Wall;return true;
            case SandboxBrush.AluminiumJob:kind=ColonyJobKind.Wall;material=SolidKind.Aluminium;return true;
            case SandboxBrush.InsulationJob:kind=ColonyJobKind.Wall;material=SolidKind.Insulation;return true;
            case SandboxBrush.IronJob:kind=ColonyJobKind.Wall;material=SolidKind.Iron;return true;
            case SandboxBrush.LadderJob:kind=ColonyJobKind.Ladder;return true;
            case SandboxBrush.PlatformJob:kind=ColonyJobKind.Platform;return true;
            case SandboxBrush.StairsJob:kind=HorizontalGenerator?ColonyJobKind.StairsLeft:ColonyJobKind.StairsRight;return true;
            case SandboxBrush.RTGJob:kind=ColonyJobKind.RTG;return true;
            case SandboxBrush.ScrubberJob:kind=ColonyJobKind.Scrubber;return true;
            case SandboxBrush.PeltierJob:kind=ColonyJobKind.Peltier;return true;
            case SandboxBrush.AirMoverJob:kind=ColonyJobKind.AirMover;return true;
            case SandboxBrush.AirlockJob:case SandboxBrush.HatchJob:kind=ColonyJobKind.Hatch;return true;
            case SandboxBrush.WireJob:kind=ColonyJobKind.Wire;return true;
            case SandboxBrush.BatteryJob:kind=ColonyJobKind.Battery;return true;
            case SandboxBrush.HeaterJob:kind=ColonyJobKind.Heater;return true;
            case SandboxBrush.DehumidifierJob:kind=ColonyJobKind.Dehumidifier;return true;
            case SandboxBrush.MonitorJob:kind=ColonyJobKind.EnvironmentMonitor;return true;
            case SandboxBrush.GasPipeJob:kind=ColonyJobKind.GasPipe;return true;
            case SandboxBrush.LiquidPipeJob:kind=ColonyJobKind.LiquidPipe;return true;
            case SandboxBrush.RemoveWireJob:kind=ColonyJobKind.RemoveWire;return true;
            case SandboxBrush.RemoveGasPipeJob:kind=ColonyJobKind.RemoveGasPipe;return true;
            case SandboxBrush.RemoveLiquidPipeJob:kind=ColonyJobKind.RemoveLiquidPipe;return true;
            case SandboxBrush.ChipFabricatorJob:kind=ColonyJobKind.ChipFabricator;return true;
            case SandboxBrush.FabricatorJob:kind=ColonyJobKind.Fabricator;return true;
            case SandboxBrush.RefineryJob:kind=ColonyJobKind.Refinery;return true;
            case SandboxBrush.ElectrolyserJob:kind=ColonyJobKind.Electrolyser;return true;
            case SandboxBrush.FuelCellJob:kind=ColonyJobKind.FuelCell;return true;
            case SandboxBrush.EmptyGasCanisterJob:case SandboxBrush.GasCanisterJob:kind=ColonyJobKind.GasCanister;return true;
            case SandboxBrush.VoltageRegulatorJob:kind=ColonyJobKind.VoltageRegulator;return true;
            case SandboxBrush.GasPumpJob:kind=ColonyJobKind.GasPump;return true;
            case SandboxBrush.LiquidPumpJob:kind=ColonyJobKind.LiquidPump;return true;
            case SandboxBrush.GasValve:case SandboxBrush.GasVentJob:kind=ColonyJobKind.GasVent;return true;
            case SandboxBrush.WaterValve:case SandboxBrush.LiquidVentJob:kind=ColonyJobKind.LiquidVent;return true;
            case SandboxBrush.ToiletJob:kind=ColonyJobKind.Toilet;return true;
            case SandboxBrush.HaberBoschJob:kind=ColonyJobKind.HaberBosch;return true;
            case SandboxBrush.AmmoniaCatalystJob:kind=ColonyJobKind.AmmoniaCatalyst;return true;
            case SandboxBrush.AlgaePlanterJob:kind=ColonyJobKind.AlgaePlanter;return true;
            default:return false;
        }
    }
    private readonly List<SpriteRenderer> placementGhosts=new List<SpriteRenderer>();
    private int ghostCount;
    private void Ghost(Sprite sprite,Vector3 position,Vector3 scale,float angle,Color tint)
    {
        if(sprite==null)return;
        SpriteRenderer renderer;
        if(ghostCount<placementGhosts.Count)renderer=placementGhosts[ghostCount];
        else {var obj=new GameObject("Placement preview",typeof(SpriteRenderer));renderer=obj.GetComponent<SpriteRenderer>();placementGhosts.Add(renderer);}
        ghostCount++;renderer.sprite=sprite;renderer.transform.position=position;
        renderer.transform.localScale=scale;renderer.transform.rotation=Quaternion.Euler(0,0,angle);renderer.color=tint;
    }
    private void HideUnusedGhosts()
    {for(int i=ghostCount;i<placementGhosts.Count;i++)placementGhosts[i].color=new Color(0,0,0,0);}
    private void DisposePlacementPreview()
    {foreach(var view in placementGhosts)if(view!=null)Destroy(view.gameObject);placementGhosts.Clear();ghostCount=0;}
    private void RenderPlacementPreview()
    {
        ghostCount=0;
        if(World==null || Camera.main==null || !Application.isFocused || buttonController!=null && buttonController.TypingLogic || EventSystem.current!=null && EventSystem.current.IsPointerOverGameObject()) {HideUnusedGhosts();return;}
        if(dragging && rectangleStroke)
        {
            int left=Math.Min(rectangleX,rectangleEndX),right=Math.Max(rectangleX,rectangleEndX);
            int bottom=Math.Min(rectangleY,rectangleEndY),top=Math.Max(rectangleY,rectangleEndY);
            var tint=rectangleSettings.Tool==SandboxBrush.CancelJob?new Color(1,.35f,.23f,.20f):new Color(.28f,.75f,1,.20f);
            float centerX=(left+right)*.5f,centerY=(bottom+top)*.5f,w=right-left+1,h=top-bottom+1;
            Ghost(white,new Vector3(centerX,centerY,-.48f),new Vector3(w,h,1),0,tint);
            tint.a=.85f;
            Ghost(white,new Vector3(centerX,bottom-.5f,-.49f),new Vector3(w,.04f,1),0,tint);
            Ghost(white,new Vector3(centerX,top+.5f,-.49f),new Vector3(w,.04f,1),0,tint);
            Ghost(white,new Vector3(left-.5f,centerY,-.49f),new Vector3(.04f,h,1),0,tint);
            Ghost(white,new Vector3(right+.5f,centerY,-.49f),new Vector3(.04f,h,1),0,tint);
            HideUnusedGhosts();return;
        }
        if(dragging && utilityStrokeLayer!=0)
        {
            Color tint=utilityStrokeRemoval?new Color(1,.30f,.16f,.7f):new Color(.35f,.85f,1,.7f);
            Vector3 offset=utilityStrokeLayer==1?new Vector3(-.12f,.12f,0):
                utilityStrokeLayer==2?new Vector3(.12f,-.12f,0):Vector3.zero;
            int previous=-1;
            foreach(int i in utilityStroke)
            {
                if(i<0){previous=-1;continue;}
                var position=new Vector3(i%World.Width,i/World.Width,-.48f)+offset;
                if(previous>=0)
                {
                    var before=new Vector3(previous%World.Width,previous/World.Width,-.48f)+offset;
                    Ghost(white,(position+before)*.5f,new Vector3(.86f,.08f,1),
                        previous%World.Width==i%World.Width?90:0,tint);
                }
                previous=i;
            }
            HideUnusedGhosts();return;
        }
        int x,y;if(!Locate(out x,out y)){HideUnusedGhosts();return;}
        if(Brush==SandboxBrush.WireJob || Brush==SandboxBrush.GasPipeJob || Brush==SandboxBrush.LiquidPipeJob)
        {HideUnusedGhosts();return;}
        if(BrushUtilityLayer(Brush)==3)
        {
            var p=Camera.main.ScreenToWorldPoint(Input.mousePosition);
            var edge=GridEdge.Nearest(p.x,p.y);
            if(edge.Valid(World))
            {
                bool remove=Brush==SandboxBrush.RemoveWireJob;
                Ghost(white,WireSpanCenter(edge,-.48f),new Vector3(.55f,.06f,1),edge.Vertical?90:0,
                    remove?new Color(1,.45f,.2f,.65f):new Color(.35f,.85f,1,.7f));
            }
            HideUnusedGhosts();return;
        }
        bool edgeTool=Brush==SandboxBrush.AirMoverJob || Brush==SandboxBrush.HatchJob || Brush==SandboxBrush.AirlockJob || Brush==SandboxBrush.Fan || Brush==SandboxBrush.Turbine || Brush==SandboxBrush.PressurePump;
        if(edgeTool)
        {
            var p=Camera.main.ScreenToWorldPoint(Input.mousePosition);bool airlock=Brush==SandboxBrush.AirlockJob;var edge=PlacementEdge(p,airlock);bool hatch=airlock || Brush==SandboxBrush.HatchJob;
            bool valid=edge.Valid(World) && (TestingMode?!airlock || World.AirlockSite(edge):World.Work.CanDesignateEdge(hatch?ColonyJobKind.Hatch:ColonyJobKind.AirMover,edge,airlock));
            Ghost(hatch?hatchSprite:edgeSprite,new Vector3(edge.X+(edge.Vertical?0:.5f),edge.Y+(edge.Vertical || airlock?.5f:0),-.48f),new Vector3(hatch?.3f:.45f,airlock?2:1,1),edge.Vertical?90:0,valid?new Color(1,1,1,.48f):new Color(1,.25f,.2f,.48f));
            HideUnusedGhosts();return;
        }
        if(Brush==SandboxBrush.Pan || Brush==SandboxBrush.RemoveEquipment || Brush==SandboxBrush.Inspect || Brush==SandboxBrush.CancelJob || Brush==SandboxBrush.MineJob || Brush==SandboxBrush.Warm || Brush==SandboxBrush.Cool){HideUnusedGhosts();return;}
        EnsureNeedsSprites();
        for(int oy=-BrushRadius;oy<=BrushRadius;oy++)for(int ox=-BrushRadius;ox<=BrushRadius;ox++)
        {
            int px=x+ox,py=y+oy;if(!World.Contains(px,py))continue;
            ColonyJobKind kind;SolidKind material;bool isJob=TryColonyPlacement(Brush,px,py,out kind,out material);
            int layer=BrushUtilityLayer(Brush);
            bool valid=TestingMode && kind!=ColonyJobKind.AddCarbonate && !ColonyWork.IsGearOrder(kind) && Brush!=SandboxBrush.RescueRocketJob || !isJob || (layer!=0 && UtilityExists(World.Index(px,py),layer)) ||
                World.Work.CanDesignate(kind,px,py,material,HorizontalGenerator);
            if(kind==ColonyJobKind.AddCarbonate && CarbonateGrams==0 || kind==ColonyJobKind.DumpWater && WaterMillilitres==0)valid=false;
            Sprite sprite;Vector3 offset,scale;float angle;Color tint;
            if(!PreviewAppearance(Brush,px,py,out sprite,out offset,out scale,out angle,out tint))continue;
            if(isJob && (ColonyWork.IsRemoval(kind) || kind==ColonyJobKind.Mine)){sprite=mineMarker;offset=Vector3.zero;scale=Vector3.one;angle=0;tint=new Color(1,.45f,.2f,.65f);}
            if(!valid)tint=new Color(1,.25f,.2f,.45f);
            Ghost(sprite,new Vector3(px,py,-.48f)+offset,scale,angle,tint);
            if(Brush==SandboxBrush.ElectrolyserJob || Brush==SandboxBrush.FuelCellJob)
            {
                for(int port=0;port<2;port++)
                {
                    float sign=port==0?-1:1;
                    Ghost(white,new Vector3(px+(HorizontalGenerator?0:sign*.46f),py+(HorizontalGenerator?sign*.46f:0),-.5f),HorizontalGenerator?new Vector3(.12f,.4f,1):new Vector3(.4f,.12f,1),0,port==0?new Color(.75f,.35f,1,.7f):new Color(.3f,.65f,1,.7f));
                }
            }
        }
        HideUnusedGhosts();
    }
    private SandboxBrush GhostTool(ColonyJob job)
    {
        switch(job.Kind)
        {
            case ColonyJobKind.Wall:return job.Material==SolidKind.Aluminium?SandboxBrush.AluminiumJob:job.Material==SolidKind.Iron?SandboxBrush.IronJob:job.Material==SolidKind.Insulation?SandboxBrush.InsulationJob:SandboxBrush.WallJob;
            case ColonyJobKind.StairsLeft:case ColonyJobKind.StairsRight:return SandboxBrush.StairsJob;
            case ColonyJobKind.Wire:return SandboxBrush.WireJob;
            case ColonyJobKind.EnvironmentMonitor:return SandboxBrush.MonitorJob;
            case ColonyJobKind.LiquidPipe:return SandboxBrush.LiquidPipeJob;
            case ColonyJobKind.GasVent:return job.InlineValve?SandboxBrush.GasValve:SandboxBrush.GasVentJob;
            case ColonyJobKind.LiquidVent:return job.InlineValve?SandboxBrush.WaterValve:SandboxBrush.LiquidVentJob;
            default:return JobGhostTools.TryGetValue(job.Kind,out var brush)?brush:SandboxBrush.Inspect;
        }
    }
    private static readonly Dictionary<ColonyJobKind,SandboxBrush> JobGhostTools=CreateJobGhostTools();
    private static Dictionary<ColonyJobKind,SandboxBrush> CreateJobGhostTools()
    {
        var result=new Dictionary<ColonyJobKind,SandboxBrush>();
        foreach(ColonyJobKind kind in Enum.GetValues(typeof(ColonyJobKind)))
            if(Enum.TryParse(kind+"Job",out SandboxBrush brush))result.Add(kind,brush);
        return result;
    }
    private bool PreviewAppearance(SandboxBrush tool,int x,int y,out Sprite sprite,out Vector3 offset,out Vector3 scale,out float angle,out Color tint)
    {
        sprite=white;offset=Vector3.zero;scale=Vector3.one;angle=0;tint=new Color(1,1,1,.45f);
        switch(tool)
        {
            case SandboxBrush.WallJob:case SandboxBrush.Rock:sprite=LoadSprite("rock");return true;
            case SandboxBrush.AluminiumJob:case SandboxBrush.Aluminium:sprite=LoadSprite("metal");return true;
            case SandboxBrush.IronJob:case SandboxBrush.Iron:sprite=LoadSprite("metal");tint=new Color(.5f,.6f,.67f,.45f);return true;
            case SandboxBrush.InsulationJob:case SandboxBrush.Insulation:sprite=LoadSprite("rockwool");return true;
            case SandboxBrush.AluminiumOre:sprite=LoadSprite("rock");tint=new Color(.9f,.7f,.4f,.45f);return true;
            case SandboxBrush.IronOre:sprite=LoadSprite("rock");tint=new Color(.75f,.28f,.17f,.45f);return true;
            case SandboxBrush.Ice:sprite=iceSprite;return true;
            case SandboxBrush.Water:tint=new Color(.12f,.45f,.85f,.45f);return true;
            case SandboxBrush.RTGJob:case SandboxBrush.HeatSource:case SandboxBrush.Thermostat:sprite=LoadSprite("RTG100");return true;
            case SandboxBrush.PeltierJob:case SandboxBrush.Generator:sprite=LoadSprite("peltier");angle=HorizontalGenerator?90:0;return true;
            case SandboxBrush.ScrubberJob:case SandboxBrush.Scrubber:case SandboxBrush.HeaterJob:case SandboxBrush.DehumidifierJob:sprite=cartridgeSprite;return true;
            case SandboxBrush.CollectWaterJob:case SandboxBrush.DumpWaterJob:sprite=waterFillSprites[0,8];return true;
            case SandboxBrush.FillingStationJob:sprite=IndustrialSprite(DeviceKind.FillingStation);return true;
            case SandboxBrush.AddCarbonateJob:sprite=white;tint=new Color(1,1,1,.35f);return true;
            case SandboxBrush.GearWorkstationJob:case SandboxBrush.CylinderMaskJob:sprite=IndustrialSprite(DeviceKind.GearWorkstation);tint=new Color(.62f,.83f,1,.53f);return true;
            case SandboxBrush.RescueRocketJob:sprite=RocketSprite();offset=new Vector3(0,2,0);return true;
            case SandboxBrush.SpaceSuitJob:sprite=storageSprite;tint=new Color(.70f,.89f,1,.60f);return true;
            case SandboxBrush.StorageJob:sprite=storageSprite;return true;
            case SandboxBrush.BatteryJob:sprite=batterySprite;return true;
            case SandboxBrush.MonitorJob:sprite=monitorSprite;return true;
            case SandboxBrush.LadderJob:case SandboxBrush.Ladder:sprite=ladderSprite;return true;
            case SandboxBrush.PlatformJob:case SandboxBrush.Platform:sprite=platformSprite;offset=new Vector3(0,.45f,0);return true;
            case SandboxBrush.StairsJob:case SandboxBrush.Stairs:sprite=stairsSprite;scale=new Vector3(HorizontalGenerator?-1:1,1,1);return true;
            case SandboxBrush.AirMoverJob:sprite=edgeSprite;return true;
            case SandboxBrush.HatchJob:sprite=hatchSprite;return true;
            case SandboxBrush.RemoveWireJob:sprite=mineMarker;return true;
            case SandboxBrush.RemoveGasPipeJob:sprite=mineMarker;offset=new Vector3(-.12f,.12f,0);return true;
            case SandboxBrush.RemoveLiquidPipeJob:sprite=mineMarker;offset=new Vector3(.12f,-.12f,0);return true;
            case SandboxBrush.WireJob:sprite=WireSprite(0,WireBuildGauge,WireBuildInsulated);return true;
            case SandboxBrush.GasPipeJob:sprite=PipeSprite(0,false,8,PipeBuildInsulated);offset=new Vector3(-.12f,.12f,0);return true;
            case SandboxBrush.LiquidPipeJob:sprite=PipeSprite(0,true,8,PipeBuildInsulated);offset=new Vector3(.12f,-.12f,0);return true;
            case SandboxBrush.GasValve:scale=new Vector3(.52f,.30f,1);angle=HorizontalGenerator?90:0;goto case SandboxBrush.GasVentJob;
            case SandboxBrush.GasVentJob:sprite=ventSprite;offset=new Vector3(-.12f,.12f,0);tint=OtherFluidColour;tint.a=.45f;return true;
            case SandboxBrush.WaterValve:scale=new Vector3(.52f,.30f,1);angle=HorizontalGenerator?90:0;goto case SandboxBrush.LiquidVentJob;
            case SandboxBrush.LiquidVentJob:sprite=ventSprite;offset=new Vector3(.12f,-.12f,0);tint=FluidColours[4];tint.a=.45f;return true;
            case SandboxBrush.ChipFabricatorJob:sprite=IndustrialSprite(DeviceKind.ChipFabricator);return true;
            case SandboxBrush.FabricatorJob:sprite=IndustrialSprite(DeviceKind.Fabricator);return true;
            case SandboxBrush.RefineryJob:sprite=IndustrialSprite(DeviceKind.Refinery);return true;
            case SandboxBrush.ElectrolyserJob:sprite=IndustrialSprite(DeviceKind.Electrolyser);return true;
            case SandboxBrush.FuelCellJob:sprite=IndustrialSprite(DeviceKind.FuelCell);return true;
            case SandboxBrush.EmptyGasCanisterJob:case SandboxBrush.GasCanisterJob:sprite=canisterSprite;return true;
            case SandboxBrush.VoltageRegulatorJob:sprite=IndustrialSprite(DeviceKind.VoltageRegulator);angle=HorizontalGenerator?0:90;return true;
            case SandboxBrush.GasPumpJob:case SandboxBrush.LiquidPumpJob:offset=tool==SandboxBrush.GasPumpJob?new Vector3(-.12f,.12f,0):new Vector3(.12f,-.12f,0);sprite=tool==SandboxBrush.GasPumpJob?gasPumpSprite:waterPumpSprite;angle=tool==SandboxBrush.LiquidPumpJob?OutletAngle(liquidPumpBuildDirection):HorizontalGenerator?0:90;return true;
            case SandboxBrush.ToiletJob:sprite=toiletSprite;return true;
            case SandboxBrush.HaberBoschJob:sprite=IndustrialSprite(DeviceKind.HaberBosch);return true;
            case SandboxBrush.AmmoniaCatalystJob:sprite=IndustrialSprite(DeviceKind.AmmoniaCatalyst);return true;
            case SandboxBrush.AlgaePlanterJob:sprite=algaeSprite;return true;
            default:return false;
        }
    }
}
