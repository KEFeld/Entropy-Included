using System;
using System.Collections.Generic;
namespace EntropyIncluded
{
    public enum PipeValve { None, Open, Closed, PressureRelief, Thermostatic }

    [Serializable] public sealed class Conduit
    {
        [NonSerialized] public double FlowX,FlowY,FlowRate,FlowLeft,FlowRight,FlowDown,FlowUp;
        [NonSerialized] public double WaterSurface=-1;
        [NonSerialized] public double WaterReferencePressure=101325;
        public CellState Contents=new CellState();
        public MaterialStack Wall;
        public MaterialStack[] EdgeWalls;
        public int InsulatedEdges;
        public MaterialStack DisplayWall
        {
            get
            {
                if(Wall!=null)return Wall;
                if(EdgeWalls!=null)foreach(var wall in EdgeWalls)if(wall!=null)return wall;
                return null;
            }
        }
        public bool DisplayInsulated=>Wall!=null?Insulated:InsulatedEdges!=0;
        public bool Insulated;
        public int ClosedEdges;
        public bool Decommissioned; // Contents remain here until exposed to the room.
        public PipeValve Valve;
        public bool Ruptured;
        public double RupturePressureDifference, RuptureLimit, RuptureWallTemperature;
        [NonSerialized] public double LeakRate;
        public static double NominalDifferentialRating(SolidKind material)
        {
            switch(material)
            {
                case SolidKind.Iron:return 30e6;
                case SolidKind.HeatResistantAlloy:return 60e6;
                case SolidKind.Aluminium:return 10e6;
                case SolidKind.Rock:case SolidKind.MixedRock:return .3e6;
                default:return 1e6;
            }
        }
        static double ColdRating(MaterialStack wall,double scale)=>NominalDifferentialRating(wall.Kind)*
            Math.Max(0,wall.Mass-wall.CopperParts-wall.ChipParts-wall.SilicaParts)*scale/2;
        static double Strength(MaterialStack wall,double scale)
        {
            var material=PhysicsData.Solids[(int)wall.Kind];
            double temperature=EntropySimulation.StackTemperature(wall);
            double range=wall.Kind==SolidKind.HeatResistantAlloy?.10:.25;
            return ColdRating(wall,scale)*PhysicsData.Clamp(
                (material.MeltingPoint-temperature)/(material.MeltingPoint*range),0,1);
        }
        private MaterialStack WeakestWall()
        {
            var weakest=Wall;
            double rating=Wall==null?double.PositiveInfinity:Strength(Wall,1);
            if(EdgeWalls!=null)foreach(var wall in EdgeWalls)
            {
                if(wall==null)continue;
                double strength=Strength(wall,2);
                if(strength<rating){weakest=wall;rating=strength;}
            }
            return weakest;
        }
        public double ColdDifferentialRating
        {
            get {var wall=WeakestWall();return wall==null?0:ColdRating(wall,wall==Wall?1:2);}
        }
        public double DifferentialStrength
        {
            get {var wall=WeakestWall();return wall==null?0:Strength(wall,wall==Wall?1:2);}
        }
        internal double BurstDifferential
        {
            get
            {
                var wall=WeakestWall();
                return wall==null?0:Strength(wall,wall==Wall?1:2)*ComponentSafetyMargin(wall.X,wall.Y,(int)wall.Kind);
            }
        }
        internal static double ComponentSafetyMargin(int x,int y,int material)
        {
            uint key=unchecked((uint)(x*73856093 ^ y*19349663 ^ material*83492791));
            key=unchecked((key^(key>>16))*0x7feb352du);
            key=unchecked((key^(key>>15))*0x846ca68bu);
            key^=key>>16;
            return 1+.5*(key&0xffffu)/65535.0;
        }
        public bool MarkerPosition(double phase,int mask,out double x,out double y)
        {
            double incoming=0,outgoing=0;int from=-1,to=-1;
            for(int d=0;d<4;d++){if((mask&(1<<d))==0)continue;double f=d==0?FlowLeft:d==1?FlowRight:d==2?FlowDown:FlowUp;if(f<incoming){incoming=f;from=d;}if(f>outgoing){outgoing=f;to=d;}}
            x=y=0;if(from<0 && to<0)return false;phase-=Math.Floor(phase);int edge=phase<.5?from:to;double t=phase<.5?1-2*phase:2*phase-1;if(edge<0)return true;if(edge==0)x=-.48*t;if(edge==1)x=.48*t;if(edge==2)y=-.48*t;if(edge==3)y=.48*t;return true;
        }
        public Conduit Copy()
        {
            return new Conduit{Contents=Contents.Copy(),Wall=Wall==null?null:Wall.Copy(),
                EdgeWalls=EdgeWalls==null?null:Array.ConvertAll(EdgeWalls,wall=>wall?.Copy()),
                InsulatedEdges=InsulatedEdges,Insulated=Insulated,Valve=Valve,ClosedEdges=ClosedEdges,Ruptured=Ruptured,Decommissioned=Decommissioned,
                RupturePressureDifference=RupturePressureDifference,RuptureLimit=RuptureLimit,
                RuptureWallTemperature=RuptureWallTemperature};
        }
    }
    public sealed partial class EntropySimulation
    {
        public const double GasPipeVolume=.05,LiquidPipeVolume=.01;

        public Conduit[] GasPipes,LiquidPipes;
        double[] planterRetention,rowRetention;bool[] planterSegments,waterBoundary;
        int[] pipeQueue,pipeParent,pipeHeightCounts;double[] pipeDelta;bool[] pipeVisited;
        void InitializePipes(){GasPipes=new Conduit[Cells.Length];LiquidPipes=new Conduit[Cells.Length];planterRetention=new double[Cells.Length];rowRetention=new double[Height];planterSegments=new bool[Cells.Length];waterBoundary=new bool[Cells.Length];pipeQueue=new int[Cells.Length];pipeParent=new int[Cells.Length];pipeHeightCounts=new int[Height];pipeDelta=new double[Cells.Length];pipeVisited=new bool[Cells.Length];}
        public double ConduitMass {get{double sum=0;foreach(var nodes in new[]{GasPipes,LiquidPipes})foreach(var p in nodes)if(p!=null)
        {
            sum+=p.Contents.TotalMass+(p.Wall?.Mass??0);
            if(p.EdgeWalls!=null)foreach(var wall in p.EdgeWalls)sum+=wall?.Mass??0;
        }
        return sum;}}
        public double ConduitEnergy
        {
            get
            {
                double sum=0;
                double WallEnergy(MaterialStack wall)=>wall==null?0:wall.Energy+ColonyWork.StackOreEnergy(wall)+wall.Mass*Gravity*CellSize*wall.Y;
                foreach(var nodes in new[]{GasPipes,LiquidPipes})for(int i=0;i<nodes.Length;i++)
                {
                    var p=nodes[i];if(p==null)continue;
                    sum+=p.Contents.Energy+CellChemical(p.Contents)+p.Contents.TotalMass*Gravity*CellSize*(i/Width)+WallEnergy(p.Wall);
                    if(p.EdgeWalls!=null)foreach(var wall in p.EdgeWalls)sum+=WallEnergy(wall);
                }
                return sum;
            }
        }
        internal static Conduit[] CapturePipes(Conduit[] nodes){var copy=new Conduit[nodes.Length];for(int i=0;i<nodes.Length;i++)if(nodes[i]!=null)copy[i]=nodes[i].Copy();return copy;}
        internal void RestorePipes(Conduit[] gas,Conduit[] liquid)
        {
            foreach(bool water in new[]{false,true})
            {
                var src=water?liquid:gas;var dst=water?LiquidPipes:GasPipes;if(src==null)continue;if(src.Length!=Cells.Length)throw new ArgumentException("Invalid pipe layer size");
                for(int i=0;i<src.Length;i++)if(src[i]!=null)
                {
                    var p=src[i];if(p.Contents==null || !ValidCell(p.Contents) || p.Contents.IsSolid || p.Contents.SolidMass!=0 || !PhysicsData.Finite(p.Contents.Pressure(water?LiquidPipeVolume:GasPipeVolume)) || p.Contents.Pressure(water?LiquidPipeVolume:GasPipeVolume)>1e12 || p.ClosedEdges<0 || p.ClosedEdges>15 || !Enum.IsDefined(typeof(PipeValve),p.Valve) ||
                        p.EdgeWalls!=null && p.EdgeWalls.Length!=4 || p.InsulatedEdges<0 || p.InsulatedEdges>15)throw new ArgumentException("Invalid conduit in save");
                    void ValidateWall(MaterialStack wall)
                    {
                        if(wall==null)return;
                        Work.ValidateStack(wall);
                        if(!PipeMaterial(wall.Kind) || wall.Equipment!=DeviceKind.None || wall.X!=i%Width || wall.Y!=i/Width)
                            throw new ArgumentException("Invalid conduit wall in save");
                    }
                    ValidateWall(p.Wall);
                    if(p.EdgeWalls!=null)for(int side=0;side<4;side++)
                    {
                        var wall=p.EdgeWalls[side];if(wall==null)continue;
                        ValidateWall(wall);
                        int other=PipeNeighbour(i,side);
                        var peer=other>=0?src[other]:null;
                        if(peer?.EdgeWalls==null || peer.EdgeWalls.Length!=4 || peer.EdgeWalls[side^1]?.Kind!=wall.Kind ||
                            ((p.InsulatedEdges>>side)^(peer.InsulatedEdges>>(side^1)))%2!=0)
                            throw new ArgumentException("Unpaired conduit link in save");
                    }
                    if(!PhysicsData.Finite(p.RupturePressureDifference) || !PhysicsData.Finite(p.RuptureLimit) ||
                        !PhysicsData.Finite(p.RuptureWallTemperature) || p.RuptureLimit<0 ||
                        p.RupturePressureDifference!=0 && (!p.Ruptured || p.RuptureWallTemperature<1-1e-7 ||
                            Math.Abs(p.RupturePressureDifference)<=p.RuptureLimit))
                        throw new ArgumentException("Invalid pipe rupture readings in save");
                    // Liquid and solid phases share the segment with a vapour headspace.
                    if(water && PipeLiquidVolume(p.Contents)+p.Contents.IceMass/PhysicsData.WaterDensity>LiquidPipeVolume+1e-10)
                        throw new ArgumentException($"Invalid liquid pipe contents at ({i%Width}, {i/Width})");
                    dst[i]=p.Copy();
                }
            }
        }
        public bool HasPipeSpan(GridEdge edge,bool liquid)
        {
            if(!edge.Valid(this))return false;
            var nodes=liquid?LiquidPipes:GasPipes;
            int index=Index(edge.X,edge.Y);
            return nodes[index]!=null && PipeLinkOpen(nodes,index,edge.Vertical?3:1);
        }
        public bool PipeSpanMatches(GridEdge edge,bool liquid,SolidKind material,bool insulated)
        {
            if(!HasPipeSpan(edge,liquid))return false;
            var nodes=liquid?LiquidPipes:GasPipes;
            int side=edge.Vertical?3:1;
            bool Matches(Conduit p,int d)
            {
                var half=p.EdgeWalls?[d];
                return half!=null?half.Kind==material && ((p.InsulatedEdges&(1<<d))!=0)==insulated:
                    p.Wall?.Kind==material && p.Insulated==insulated;
            }
            return Matches(nodes[Index(edge.X,edge.Y)],side) && Matches(nodes[Index(edge.OtherX,edge.OtherY)],side^1);
        }
        public bool InstallPipeSpan(GridEdge edge,bool liquid,MaterialStack wall,bool insulated)
        {
            if(!edge.Valid(this) || wall==null || !PipeMaterial(wall.Kind) || !PhysicsData.Finite(wall.Energy))return false;
            double copper=wall.Kind==SolidKind.HeatResistantAlloy?1:0;
            double rock=insulated?1:0;
            if(Math.Abs(wall.Mass-2-copper-rock)>1e-8 || Math.Abs(wall.CopperParts-copper)>1e-8 ||
                Math.Abs(wall.SilicaParts-rock)>1e-8 || wall.ChipParts!=0 || wall.PlasticParts!=0)return false;
            var nodes=liquid?LiquidPipes:GasPipes;
            if(wall.Kind==SolidKind.MixedRock)wall.Kind=SolidKind.Rock;
            int side=edge.Vertical?3:1;
            Install(Index(edge.X,edge.Y),side);
            Install(Index(edge.OtherX,edge.OtherY),side^1);
            return true;

            void Install(int index,int direction)
            {
                var pipe=nodes[index]??(nodes[index]=new Conduit{ClosedEdges=15});
                pipe.Decommissioned=false;
                if(pipe.EdgeWalls==null)pipe.EdgeWalls=new MaterialStack[4];
                var previous=pipe.EdgeWalls[direction];
                if(previous!=null)Work.RecoverParts(previous);
                var half=wall.Copy();
                half.Mass*=.5;half.Energy*=.5;half.CopperParts*=.5;half.SilicaParts*=.5;
                half.ChipParts*=.5;half.PlasticParts*=.5;
                half.MoveTo(this,index%Width,index/Width);
                pipe.EdgeWalls[direction]=half;
                int bit=1<<direction;
                pipe.InsulatedEdges=insulated?pipe.InsulatedEdges|bit:pipe.InsulatedEdges&~bit;
                pipe.ClosedEdges&=~bit;
            }
        }
        // The machine partitions its centre tile. Never convert it into a manifold on removal.
        void DisconnectProcessPorts(SimulationDevice device)
        {
            if(!HasGasReactorPorts(device.Kind) && !HasWaterMachinePorts(device.Kind))return;
            int x=device.X,y=device.Y;
            for(int side=0;side<4;side++)
            {
                var edge=new GridEdge(x-(side==0?1:0),y-(side==2?1:0),side>=2);
                RemovePipeSpan(edge,false,x,y);
                if(device.Kind==DeviceKind.Fabricator)RemovePipeSpan(edge,true,x,y);
            }
        }

        public bool RemovePipeSpan(GridEdge edge,bool liquid,int workerX,int workerY,bool thermal=false)
        {
            if(!HasPipeSpan(edge,liquid))return false;
            var nodes=liquid?LiquidPipes:GasPipes;
            int side=edge.Vertical?3:1;
            Detach(Index(edge.X,edge.Y),side);
            Detach(Index(edge.OtherX,edge.OtherY),side^1);
            return true;

            void Detach(int index,int direction)
            {
                var pipe=nodes[index];
                pipe.ClosedEdges|=1<<direction;
                pipe.InsulatedEdges&=~(1<<direction);
                var wall=pipe.EdgeWalls?[direction];
                if(wall!=null)
                {
                    pipe.EdgeWalls[direction]=null;
                    wall.MoveTo(this,thermal?index%Width:workerX,thermal?index/Width:workerY);
                    Work.RecoverParts(wall,thermal:thermal);
                }
                if(pipe.DisplayWall==null)
                {
                    if(pipe.Contents.TotalMass==0)nodes[index]=null;
                    else RemoveConduit(index,liquid,workerX,workerY,thermal);
                }
            }
        }

        public static bool PipeMaterial(SolidKind kind)
        {return kind==SolidKind.Rock || kind==SolidKind.MixedRock || kind==SolidKind.Aluminium || kind==SolidKind.Iron || kind==SolidKind.Copper || kind==SolidKind.HeatResistantAlloy;}

        private Conduit ActivePipe(int index,bool liquid)
        {
            var pipe=(liquid?LiquidPipes:GasPipes)[index];
            return pipe?.Decommissioned==true?null:pipe;
        }

        bool ValveAllowsFlow(Conduit pipe,bool liquid)
        {
            if(pipe.Decommissioned || pipe.Valve==PipeValve.Closed)return false;
            if(pipe.Valve==PipeValve.Thermostatic)return pipe.Contents.Temperature>=373.15;
            if(pipe.Valve==PipeValve.PressureRelief)
                return !liquid && (pipe.Wall!=null?PipeWallPressure(pipe,Index(pipe.Wall.X,pipe.Wall.Y),false):
                    pipe.Contents.Pressure(GasPipeVolume))>=200000;
            return true;
        }

        bool[] pipeOpen;
        int[] pipeInlineMask;
        private static int InlineMask(SimulationDevice valve)
        {
            if(!valve.Enabled || valve.Integrity<=0)return 0;
            int axis=valve.Horizontal?2:0;
            return valve.PortMode==1?1<<(axis+1):valve.PortMode==2?1<<axis:3<<axis;
        }
        internal bool PipeLinkOpen(Conduit[] nodes,int i,int direction)
        {
            int j=PipeNeighbour(i,direction);
            return j>=0 && nodes[j]!=null && !nodes[j].Decommissioned && nodes[i]?.Decommissioned!=true && ((nodes[i]?.ClosedEdges??0)&(1<<direction))==0 &&
                (nodes[j].ClosedEdges&(1<<(direction^1)))==0;
        }

        internal int PipeNeighbourMask(int i,bool liquid)
        {
            var nodes=liquid?LiquidPipes:GasPipes;
            int mask=0;
            for(int d=0;d<4;d++)if(PipeLinkOpen(nodes,i,d))mask|=1<<d;
            return mask;
        }

        public int PipeConnections(int i,bool liquid)
        {
            int mask=PipeNeighbourMask(i,liquid);
            var device=DeviceAt(i%Width,i/Width);
            if(device!=null && device.IsInlinePump && device.PortMode!=2 && (device.Kind==DeviceKind.LiquidPump)==liquid)
            {
                PumpPorts(device,out int inlet,out int outlet);
                mask&=(1<<inlet)|(1<<outlet);
            }
            return mask|(DevicePipeMask(i,liquid)&~((liquid?LiquidPipes:GasPipes)[i]?.ClosedEdges??0));
        }
        // A visual continuation into the machine port; this does not join pipe
        // circuits through a machine or merge the separated reaction products.
        public int DevicePipeMask(int i,bool liquid)
        {
            int mask=0;
            foreach(var d in Devices)
            {
                if(!liquid && d.Kind==DeviceKind.Refinery &&
                    Contains(d.X+1,d.Y) && Index(d.X+1,d.Y)==i) mask|=1;
                if(!HasWaterMachinePorts(d.Kind)) continue;
                for(int role=liquid?2:0;role<(liquid?3:2);role++)
                {
                    int side=MachinePortSide(d,role);
                    if(side==CentrePort) continue;
                    int x=d.X+PortX(side),y=d.Y+PortY(side);
                    if(Contains(x,y) && Index(x,y)==i) mask|=1<<(side^1);
                }
            }
            return mask;
        }
        int PipeNeighbour(int i,int direction)
        {int j=direction==0?i-1:direction==1?i+1:direction==2?i-Width:i+Width;return j>=0 && j<Cells.Length && Math.Abs(j%Width-i%Width)+Math.Abs(j/Width-i/Width)==1?j:-1;}
        private void RecordPipeFlow(Conduit[] nodes,int source,int target,double rate)
        {
            int dx=target%Width-source%Width,dy=target/Width-source/Width;
            var from=nodes[source];var to=nodes[target];
            if(dx==1){from.FlowRight+=rate;to.FlowLeft-=rate;}
            if(dx==-1){from.FlowLeft+=rate;to.FlowRight-=rate;}
            if(dy==1){from.FlowUp+=rate;to.FlowDown-=rate;}
            if(dy==-1){from.FlowDown+=rate;to.FlowUp-=rate;}
            from.FlowX+=rate*dx;to.FlowX+=rate*dx;from.FlowY+=rate*dy;to.FlowY+=rate*dy;
            from.FlowRate+=Math.Abs(rate);to.FlowRate+=Math.Abs(rate);
        }
        // A connected circuit is a finite, well-mixed buffer, not a second CFD grid.
        // Flood + reduction + redistribution is linear in tiles/segments, including
        // junctions, loops, and long pipes. Separate layers never mix with each other.
        public void MixConduits(bool liquid,double dt=.1)
        {
            MixConduits(liquid,dt,false);
        }
        private void MixConduits(bool liquid,double dt,bool pressureOnly)
        {
            var nodes=liquid?LiquidPipes:GasPipes;
            if(pipeOpen==null){pipeOpen=new bool[Cells.Length];pipeInlineMask=new int[Cells.Length];}
            for(int i=0;i<pipeInlineMask.Length;i++)pipeInlineMask[i]=15;
            foreach(var valve in Devices)
                if((!liquid && (HasGasReactorPorts(valve.Kind) || HasWaterMachinePorts(valve.Kind))) || liquid && valve.Kind==DeviceKind.Fabricator)
                    pipeInlineMask[Index(valve.X,valve.Y)]=0;
                else if(valve.IsVent && valve.InlineValve && (valve.Kind==DeviceKind.LiquidVent)==liquid)
                    pipeInlineMask[Index(valve.X,valve.Y)]=InlineMask(valve);
                else if(valve.IsInlinePump && (valve.Kind==DeviceKind.LiquidPump)==liquid && (valve.PortMode!=2 || !valve.Enabled || valve.Integrity<=0))
                    // The centre segment belongs to the discharge circuit; the inlet can only cross via the pump.
                {
                    PumpPorts(valve,out _,out int output);
                    pipeInlineMask[Index(valve.X,valve.Y)]=valve.PortMode==2?0:1<<output;
                }
            for(int i=0;i<nodes.Length;i++)
            {
                var p=nodes[i];
                if(p==null || p.Decommissioned){pipeOpen[i]=false;continue;}
                p.WaterSurface=-1;
                if(liquid)p.WaterReferencePressure=101325;
                bool open=ValveAllowsFlow(p,liquid);
                if(p.Valve==PipeValve.PressureRelief && !liquid)
                {
                    // A closed relief segment must be able to sense pressure at its inlet.
                    for(int d=0;d<4 && !open;d++)
                    {
                        int j=PipeNeighbour(i,d);
                        if(j>=0 && PipeLinkOpen(nodes,i,d) && nodes[j].Valve!=PipeValve.Closed)
                            open=PipeWallPressure(nodes[j],j,false)>=200000;
                    }
                }
                if(p.Valve==PipeValve.Thermostatic)
                {
                    // The pipe wall senses local temperature, including on an empty line.
                    open=open || p.Wall!=null && StackTemperature(p.Wall)>=373.15;
                }
                pipeOpen[i]=open && (!liquid || p.Contents.IceMass==0);
            }
            if(liquid)
            {
                RefreshRoomFluidPressure();
                Array.Clear(planterSegments,0,planterSegments.Length);
                Array.Clear(waterBoundary,0,waterBoundary.Length);
                foreach(var device in Devices)
                {
                    int index=Index(device.X,device.Y);
                    if(device.Kind==DeviceKind.AlgaePlanter && device.Enabled && device.Integrity>0)planterSegments[index]=true;
                    if(device.Kind==DeviceKind.LiquidVent && !device.InlineValve &&
                        device.Enabled && device.Integrity>0 && !Cells[index].IsSolid)waterBoundary[index]=true;
                }
            }
            foreach(var node in nodes)if(node!=null)node.FlowX=node.FlowY=node.FlowRate=node.FlowLeft=node.FlowRight=node.FlowDown=node.FlowUp=0;Array.Clear(pipeVisited,0,pipeVisited.Length);
            for(int first=0;first<nodes.Length;first++)
            {
                if(nodes[first]==null || pipeVisited[first])continue;
                if(!pipeOpen[first]){pipeVisited[first]=true;continue;}
                int count=1;pipeQueue[0]=first;pipeParent[first]=-1;pipeVisited[first]=true;
                for(int read=0;read<count;read++)for(int d=0;d<4;d++)
                {int j=PipeNeighbour(pipeQueue[read],d);if(j<0 || !PipeLinkOpen(nodes,pipeQueue[read],d) || pipeVisited[j] || !pipeOpen[j] || (pipeInlineMask[pipeQueue[read]]&(1<<d))==0 || (pipeInlineMask[j]&(1<<(d^1)))==0)continue;pipeVisited[j]=true;pipeParent[j]=pipeQueue[read];pipeQueue[count++]=j;}
                if(liquid)
                {
                    if(pressureOnly)
                    {
                        double surface=-1;
                        for(int k=0;k<count;k++)
                        {
                            int index=pipeQueue[k];
                            double fill=PipeLiquidVolume(nodes[index].Contents)/LiquidPipeVolume;
                            if(fill>0)surface=Math.Max(surface,index/Width+fill);
                        }
                        for(int k=0;k<count;k++)nodes[pipeQueue[k]].WaterSurface=surface;
                    }
                    else
                    {
                        bool phaseMixture=false;
                        for(int k=0;k<count && !phaseMixture;k++)
                        {
                            var fluid=nodes[pipeQueue[k]].Contents;
                            phaseMixture=fluid.CryogenicMoles!=null || fluid.GasMoles-fluid.Moles[5]>1e-12;
                        }
                        if(phaseMixture)SettleMixedLiquidPipes(nodes,count,dt);
                        else SettleWaterPipes(nodes,count,dt);
                    }
                    SetWaterPipeReference(nodes,count);
                    continue;
                }
                if(count<2)continue;
                var sum=new CellState();double energy=0,meanY=0,stationarySalt=0;
                for(int k=0;k<count;k++)
                {int i=pipeQueue[k];var c=nodes[i].Contents;for(int g=0;g<PhysicsData.GasCount;g++)sum.Moles[g]+=c.Moles[g];AddCryogenicMoles(sum,c,1);sum.DissolvedNitrogen+=c.DissolvedNitrogen;sum.DissolvedAmmonia+=c.DissolvedAmmonia;sum.DissolvedCO2+=c.DissolvedCO2;sum.AmmoniumCarbonate+=c.AmmoniumCarbonate;double deposit=c.AmmoniumCarbonate;stationarySalt+=deposit;sum.LiquidMass+=c.LiquidMass;sum.IceMass+=c.IceMass;sum.CollectedWater+=c.CollectedWater;energy+=c.Energy+(c.TotalMass-deposit)*Gravity*CellSize*(i/Width);meanY+=i/Width;}
                sum.Energy=energy-(sum.TotalMass-stationarySalt)*Gravity*CellSize*meanY/count;sum.ResolveTemperature();
                if(!ValidCell(sum))continue; // Insufficient heat to lift an extremely cold parcel: wait.
                for(int k=0;k<count;k++)pipeDelta[pipeQueue[k]]=(sum.TotalMass-stationarySalt)/count-nodes[pipeQueue[k]].Contents.TotalMass+
                    nodes[pipeQueue[k]].Contents.AmmoniumCarbonate;
                for(int k=count-1;k>0;k--)
                {
                    int child=pipeQueue[k],parent=pipeParent[child];
                    RecordPipeFlow(nodes,parent,child,pipeDelta[child]/Math.Max(.000001,dt));
                    pipeDelta[parent]+=pipeDelta[child];
                }
                for(int k=0;k<count;k++){var c=nodes[pipeQueue[k]].Contents;for(int g=0;g<PhysicsData.GasCount;g++)c.Moles[g]=sum.Moles[g]/count;c.CryogenicMoles=null;AddCryogenicMoles(c,sum,1.0/count);c.DissolvedNitrogen=sum.DissolvedNitrogen/count;c.DissolvedAmmonia=sum.DissolvedAmmonia/count;c.DissolvedCO2=sum.DissolvedCO2/count;c.LiquidMass=sum.LiquidMass/count;c.IceMass=sum.IceMass/count;c.SnowMass=0;c.CollectedWater=sum.CollectedWater/count;c.Energy=sum.Energy/count+(c.AmmoniumCarbonate-sum.AmmoniumCarbonate/count)*CarbonateSpecific(sum);c.Temperature=sum.Temperature;c.CondensationRate=0;}
            }
        }
        private static double PipeLiquidVolume(CellState c)=>c.LiquidMass/PhysicsData.WaterDensity+c.CryogenicVolume;
        private static double PipeLiquidMass(CellState c)=>c.BulkWater+c.CryogenicMass;
        private static double PipeLiquidDensity(CellState c)
        {
            double volume=c.BulkWater/PhysicsData.WaterDensity+c.CryogenicVolume;
            return volume>0?PipeLiquidMass(c)/volume:PhysicsData.WaterDensity;
        }
        private static double LiquidSpaceFor(CellState source,CellState target,double volume)
            =>Math.Max(0,target.WaterCapacity(volume)-target.LiquidMass)
                /PhysicsData.WaterDensity*PipeLiquidDensity(source);

        private static void AddCryogenicMoles(CellState target,CellState source,double fraction)
        {
            if(source.CryogenicMoles==null || fraction<=0)return;
            if(target.CryogenicMoles==null)target.CryogenicMoles=new double[PhysicsData.GasCount];
            for(int g=0;g<PhysicsData.GasCount;g++)target.CryogenicMoles[g]+=source.CryogenicMoles[g]*fraction;
        }

        // Move a representative parcel of the available liquids, leaving the headspace behind.
        private double MovePipeLiquid(CellState from,CellState to,double mass,int sourceY,int targetY)
        {
            double fraction=Math.Min(1,mass/PipeLiquidMass(from));
            double water=from.BulkWater*fraction;
            double energy=water*WaterSpecific(from);
            MoveDissolvedNitrogen(from,to,water,from.LiquidMass,sourceY,targetY);
            from.LiquidMass-=water;to.LiquidMass+=water;
            from.CollectedWater=Math.Min(from.CollectedWater,from.LiquidMass);
            to.CollectedWater+=water;
            if(from.CryogenicMoles!=null)
            {
                AddCryogenicMoles(to,from,fraction);
                for(int g=0;g<PhysicsData.GasCount;g++)
                {
                    double moles=from.CryogenicMoles[g]*fraction;
                    from.CryogenicMoles[g]-=moles;
                    energy+=moles*from.CryogenicEnergyPerMole(g);
                }
                if(fraction==1)from.CryogenicMoles=null;
            }
            return energy;
        }

        private void SettleMixedLiquidPipes(Conduit[] nodes,int count,double dt)
        {
            var sum=new CellState();
            double potential=0,stationarySalt=0;
            int bottom=Height,top=0;
            for(int k=0;k<count;k++)
            {
                int index=pipeQueue[k],y=index/Width;
                var c=nodes[index].Contents;
                sum.LiquidMass+=c.LiquidMass;sum.CollectedWater+=c.CollectedWater;sum.DissolvedNitrogen+=c.DissolvedNitrogen;
                sum.DissolvedAmmonia+=c.DissolvedAmmonia;sum.DissolvedCO2+=c.DissolvedCO2;sum.Energy+=c.Energy;
                sum.AmmoniumCarbonate+=c.AmmoniumCarbonate;
                double deposit=c.AmmoniumCarbonate;stationarySalt+=deposit;
                AddCryogenicMoles(sum,c,1);
                for(int g=0;g<PhysicsData.GasCount;g++)sum.Moles[g]+=c.Moles[g];
                potential+=(c.TotalMass-deposit)*y;
                bottom=Math.Min(bottom,y);top=Math.Max(top,y);
            }
            if(count==1){nodes[pipeQueue[0]].WaterSurface=bottom+PipeLiquidVolume(sum)/LiquidPipeVolume;return;}
            Array.Clear(pipeHeightCounts,bottom,top-bottom+1);
            for(int k=0;k<count;k++)pipeHeightCounts[pipeQueue[k]/Width]++;
            double liquidVolume=PipeLiquidVolume(sum);
            double surface=SettleLiquidSurface(bottom,top,liquidVolume,false);
            if(sum.LiquidMass>0 && liquidVolume>0)
            {
                // Retain circulating water even when the headspace contains
                // air or steam. The mixture travels as a representative parcel.
                double waterShare=(sum.LiquidMass/PhysicsData.WaterDensity)/liquidVolume;
                surface=ReservePlanterWater(nodes,count,bottom,top,liquidVolume,surface,waterShare);
            }
            else for(int k=0;k<count;k++)planterRetention[pipeQueue[k]]=0;
            double LiquidShare(int index)=>liquidVolume<=0 || Gravity<=0?1.0/count:
                SettledLiquidVolume(index,surface)/liquidVolume;
            double Headspace(double share)=>Math.Max(LiquidPipeVolume*.0001,LiquidPipeVolume-liquidVolume*share);
            double freeVolume=0;
            for(int k=0;k<count;k++)freeVolume+=Headspace(LiquidShare(pipeQueue[k]));
            double VapourShare(double share)=>Headspace(share)/freeVolume;
            double newPotential=0,gasMass=sum.GasMass,liquidMass=sum.TotalMass-gasMass-stationarySalt;
            for(int k=0;k<count;k++)
            {
                int y=pipeQueue[k]/Width;double share=LiquidShare(pipeQueue[k]);
                newPotential+=(liquidMass*share+gasMass*VapourShare(share))*y;
            }
            sum.Energy+=(potential-newPotential)*Gravity*CellSize;
            sum.ResolveTemperature();
            if(!ValidCell(sum))return;
            for(int k=0;k<count;k++)
            {
                int index=pipeQueue[k];var pipe=nodes[index];var c=pipe.Contents;
                double before=c.TotalMass,share=LiquidShare(index),vapour=VapourShare(share);
                c.DissolvedCO2=sum.DissolvedCO2*share;
                c.LiquidMass=sum.LiquidMass*share;c.IceMass=sum.IceMass*share;c.SnowMass=0;c.CollectedWater=c.LiquidMass;
                c.DissolvedNitrogen=sum.DissolvedNitrogen*share;c.DissolvedAmmonia=sum.DissolvedAmmonia*share;
                for(int g=0;g<PhysicsData.GasCount;g++)c.Moles[g]=sum.Moles[g]*vapour;
                c.CryogenicMoles=null;AddCryogenicMoles(c,sum,share);
                c.SetTemperature(sum.Temperature);pipe.WaterSurface=surface;
                pipeDelta[index]=c.TotalMass-before;
            }
            for(int k=count-1;k>0;k--)
            {
                int child=pipeQueue[k],parent=pipeParent[child];
                RecordPipeFlow(nodes,parent,child,pipeDelta[child]/Math.Max(.000001,dt));
                pipeDelta[parent]+=pipeDelta[child];
            }
        }

        private void SettleWaterPipes(Conduit[] nodes,int count,double dt)
        {
            const double capacity=PhysicsData.WaterDensity*LiquidPipeVolume;
            double mass=0,energy=0,potential=0,nitrogen=0,ammonia=0,gas=0,co2=0,stationarySalt=0;
            int bottom=Height,top=0;
            for(int k=0;k<count;k++)
            {
                int i=pipeQueue[k],y=i/Width;var c=nodes[i].Contents;
                double deposit=c.AmmoniumCarbonate;
                co2+=c.DissolvedCO2;stationarySalt+=deposit;
                mass+=c.LiquidMass;energy+=c.Energy;potential+=(c.TotalMass-deposit)*y;
                nitrogen+=c.DissolvedNitrogen;ammonia+=c.DissolvedAmmonia;gas+=c.Moles[5];
                bottom=Math.Min(bottom,y);top=Math.Max(top,y);
            }
            if(count==1 || mass<=0)
            {
                for(int k=0;k<count;k++)
                {
                    int i=pipeQueue[k];
                    nodes[i].WaterSurface=i/Width+nodes[i].Contents.LiquidMass/capacity;
                }
                return;
            }
            Array.Clear(pipeHeightCounts,bottom,top-bottom+1);
            for(int k=0;k<count;k++)pipeHeightCounts[pipeQueue[k]/Width]++;
            double volume=mass/PhysicsData.WaterDensity;
            double surface=SettleLiquidSurface(bottom,top,volume,false);
            surface=ReservePlanterWater(nodes,count,bottom,top,volume,surface,1);
            double Share(int i)=>Gravity>0?SettledLiquidVolume(i,surface)*PhysicsData.WaterDensity:mass/count;
            double newPotential=0,fillSum=0;
            for(int k=0;k<count;k++)fillSum+=Share(pipeQueue[k]);
            for(int k=0;k<count;k++)
            {
                int i=pipeQueue[k],y=i/Width;
                double fraction=Share(i)/fillSum;
                newPotential+=(mass+NutrientMass(nitrogen)+ammonia+co2)*fraction*y+gas*PhysicsData.MolarMass[5]*y/count;
            }
            energy+=(potential-newPotential)*Gravity*CellSize;
            // Distribute thermal energy by heat capacity, with latent heat staying with the water.
            double liquidCapacity=mass*PhysicsData.WaterCp+nitrogen*PhysicsData.NitrogenCp+ammonia*PhysicsData.AmmoniaCp+co2*PhysicsData.DissolvedCO2Cp;
            double gasCapacity=gas*PhysicsData.MolarCv[5];
            double sensible=energy-mass*PhysicsData.FusionHeat;
            // Let cold pipes freeze locally via wall heat exchange; avoid rebalancing into ice.
            if(sensible<0)return;
            for(int k=0;k<count;k++)
            {
                int i=pipeQueue[k];var p=nodes[i];var c=p.Contents;
                double fraction=Share(i)/fillSum;
                double before=c.TotalMass;
                double deposit=c.AmmoniumCarbonate;
                c.DissolvedCO2=co2*fraction;
                c.LiquidMass=mass*fraction;c.CollectedWater=c.LiquidMass;
                c.DissolvedNitrogen=nitrogen*fraction;c.DissolvedAmmonia=ammonia*fraction;c.Moles[5]=gas/count;
                c.Energy=c.LiquidMass*PhysicsData.FusionHeat+sensible*
                    (liquidCapacity*fraction+gasCapacity/count+deposit*PhysicsData.CarbonateCp)/
                    (liquidCapacity+gasCapacity+stationarySalt*PhysicsData.CarbonateCp);
                c.ResolveTemperature();p.WaterSurface=surface;
                pipeDelta[i]=c.TotalMass-before;
            }
            for(int k=count-1;k>0;k--)
            {
                int child=pipeQueue[k],parent=pipeParent[child];
                RecordPipeFlow(nodes,parent,child,pipeDelta[child]/Math.Max(.000001,dt));
                pipeDelta[parent]+=pipeDelta[child];
            }
        }
        private double SettleLiquidSurface(int bottom,int top,double volume,bool useRetention)
        {
            for(int y=bottom;y<=top;y++)
            {
                double room=LiquidPipeVolume*pipeHeightCounts[y]-(useRetention?rowRetention[y]:0);
                if(room<=0)continue;
                if(volume<=room)return y+volume/room;
                volume-=room;
            }
            return top+1;
        }

        private double SettledLiquidVolume(int index,double surface)
        {
            double held=planterRetention[index];
            return held+(LiquidPipeVolume-held)*PhysicsData.Clamp(surface-index/Width,0,1);
        }

        private double ReservePlanterWater(Conduit[] nodes,int count,int bottom,int top,
            double volume,double surface,double waterShare)
        {
            for(int k=0;k<count;k++)
            {
                int i=pipeQueue[k];
                double stored=PipeLiquidVolume(nodes[i].Contents);
                pipeDelta[i]=(Gravity>0?PhysicsData.Clamp(surface-i/Width,0,1)*LiquidPipeVolume:volume/count)-stored;
                planterRetention[i]=stored;
            }
            // Follow parcels along the same tree used to record network flow.
            // When a parcel crosses the grow bed, catch a small amount there.
            for(int k=count-1;k>0;k--)
            {
                int child=pipeQueue[k],parent=pipeParent[child];
                double change=pipeDelta[child];
                if(change<0)planterRetention[parent]-=change;
                else planterRetention[child]+=change;
                pipeDelta[parent]+=change;
            }
            Array.Clear(rowRetention,bottom,top-bottom+1);
            double held=0, sample=Math.Min(LiquidPipeVolume,.00025/waterShare);
            for(int k=0;k<count;k++)
            {
                int i=pipeQueue[k];
                planterRetention[i]=planterSegments[i]?Math.Min(sample,planterRetention[i]):0;
                held+=planterRetention[i];
            }
            double scale=held>volume?volume/held:1;
            for(int k=0;k<count;k++)
            {
                int i=pipeQueue[k];
                planterRetention[i]*=scale;rowRetention[i/Width]+=planterRetention[i];
            }
            return SettleLiquidSurface(bottom,top,Math.Max(0,volume-held*scale),true);
        }

        private void SetWaterPipeReference(Conduit[] nodes,int count)
        {
            double reference=0,ambient=0;
            int boundaries=0,primed=0;
            for(int k=0;k<count;k++)
            {
                int index=pipeQueue[k];
                if(!waterBoundary[index])continue;
                var pipe=nodes[index];
                double gas=pipe.Contents.Pressure(LiquidPipeVolume);
                double room=RoomFluidPressure(index,0);
                // Unprimed openings set the free-surface pressure. Only a
                // continuous liquid column can transmit the load from a vent.
                bool wet=PipeLiquidVolume(pipe.Contents)>=.999*LiquidPipeVolume;
                if(wet)primed++;
                reference+=wet?room-gas-PipeLiquidColumnPressure(pipe,index,0):room-gas;
                ambient+=RoomSurfaceGasPressure(index)-gas;
                boundaries++;
            }
            if(boundaries==0)return;
            double datum=(boundaries>1 && primed==boundaries?reference:ambient)/boundaries;
            for(int k=0;k<count;k++)nodes[pipeQueue[k]].WaterReferencePressure=datum;
        }

        // A small fill-pressure slope keeps a pumped line numerically
        // drainable in zero-gravity sandboxes, where static head vanishes.
        private double PipeHeadGravity=>Math.Max(1e-6,Gravity);
        private double PipeLiquidColumnPressure(Conduit pipe,int index,double offset)
        {
            if(PipeLiquidVolume(pipe.Contents)<=0)return 0;
            return PipeLiquidDensity(pipe.Contents)*PipeHeadGravity*
                Math.Max(0,PipeWaterHead(pipe,index)-(index/Width+offset)*CellSize);
        }
        private double PipeLiquidOpeningPressure(Conduit pipe,int index)
            => Math.Max(0,pipe.Contents.Pressure(LiquidPipeVolume)+pipe.WaterReferencePressure+
                PipeLiquidColumnPressure(pipe,index,0));
        private double PipeWaterHead(Conduit pipe,int index)
        {
            double fill=PipeLiquidVolume(pipe.Contents)/LiquidPipeVolume;
            return (fill>.999 && pipe.WaterSurface>=0
                ?Math.Max(index/Width+fill,pipe.WaterSurface):index/Width+fill)*CellSize;
        }
    internal static string TraceReading(double value)
    {
        double magnitude=Math.Abs(value);
        return value.ToString(magnitude==0 || magnitude>=1?"0.00":magnitude>=.001?"0.0000":"0.###E+0");
    }
        void StepPipes(double dt)
        {
            foreach(var nodes in new[]{GasPipes,LiquidPipes})for(int i=0;i<nodes.Length;i++)
            {
                var p=nodes[i];if(p==null)continue;
                if(p.Decommissioned || p.DisplayWall==null && p.ClosedEdges==15 && p.Contents.TotalMass>0)
                {
                    p.Decommissioned=true;
                    if(SpillPipeContents(i,p))nodes[i]=null;
                    continue;
                }
                var fluid=p.Contents;
                void ExchangeWall(MaterialStack wall,bool insulated,double scale)
                {
                    if(wall==null)return;
                    double capacity=wall.Mass*PhysicsData.Solids[(int)wall.Kind].HeatCapacity;
                    double conductance=(wall.Kind==SolidKind.Aluminium?8:wall.Kind==SolidKind.Iron?3:1.5)*scale;
                    double outside=conductance*(insulated?.02:1);
                    if(Cells[i].Solid==SolidKind.Insulation)outside*=.005;
                    ExchangePipeHeat(Cells[i],wall,capacity,outside,dt);
                    ExchangePipeHeat(fluid,wall,capacity,conductance*4,dt);
                }
                ExchangeWall(p.Wall,p.Insulated,1);
                if(p.EdgeWalls!=null)for(int side=0;side<4;side++)
                    ExchangeWall(p.EdgeWalls[side],(p.InsulatedEdges&(1<<side))!=0,.5);
                double volume=nodes==GasPipes?GasPipeVolume:LiquidPipeVolume;
                if(nodes==GasPipes)fluid.EquilibrateWater(dt,volume,.5);
                fluid.EquilibrateCryogenics(dt,volume);
            }
            MixConduits(false,dt);MixConduits(true,dt);
        }
        private int RoomFace(int i,int other,int direction)
            => direction==0?rightFaceIndex[other]:direction==1?rightFaceIndex[i]:
                direction==2?topFaceIndex[other]:topFaceIndex[i];

        private double[] roomLiquidBase,roomLiquidHeight,roomLiquidWeight,roomSurfaceGas;
        private int[] roomLiquidQueue;

        public void RefreshRoomFluidPressure()
        {
            if(roomLiquidBase==null)
            {
                roomLiquidBase=new double[Cells.Length];roomLiquidHeight=new double[Cells.Length];
                roomLiquidWeight=new double[Cells.Length];roomSurfaceGas=new double[Cells.Length];
                roomLiquidQueue=new int[Cells.Length];
            }
            int tail=0;
            for(int i=Cells.Length-1;i>=0;i--)
            {
                var cell=Cells[i];
                double fill=cell.IsSolid?0:PipeLiquidVolume(cell)/CellVolume;
                double surface=fill>0?Math.Min(1,fill+(cell.MineralVolume+cell.CarbonateVolume+cell.IceMass/PhysicsData.IceDensity)/CellVolume):0;
                roomLiquidHeight[i]=surface;
                roomLiquidWeight[i]=fill>0?PipeLiquidDensity(cell)*Gravity*CellSize:0;
                roomSurfaceGas[i]=surface<1-CellState.MinimumFlowVoid?cell.Pressure(CellVolume):0;
                if(fill<=0){roomLiquidBase[i]=roomSurfaceGas[i];continue;}
                if(surface<1-CellState.MinimumFlowVoid)
                    roomLiquidBase[i]=roomSurfaceGas[i]+surface*roomLiquidWeight[i];
                else
                {
                    int above=i+Width;
                    if(above>=Cells.Length && OpenTop)roomLiquidBase[i]=roomLiquidWeight[i];
                    else if(above<Cells.Length && !Cells[above].IsSolid && !ClosedHatchFace(topFaceIndex[i]) &&
                        !double.IsNaN(roomLiquidBase[above]))
                    {
                        roomSurfaceGas[i]=roomSurfaceGas[above];
                        roomLiquidBase[i]=roomLiquidBase[above]+roomLiquidWeight[i];
                    }
                    else roomLiquidBase[i]=double.NaN;
                }
                if(!double.IsNaN(roomLiquidBase[i]))roomLiquidQueue[tail++]=i;
            }
            // A submerged passage under a ceiling can borrow its hydraulic
            // datum from the nearest connected column with a free surface.
            for(int read=0;read<tail;read++)
            {
                int i=roomLiquidQueue[read];
                for(int direction=0;direction<4;direction++)
                {
                    int other=PipeNeighbour(i,direction);
                    if(other<0 || !double.IsNaN(roomLiquidBase[other]))continue;
                    if(ClosedHatchFace(RoomFace(i,other,direction)) || direction==3 && roomLiquidHeight[i]<1-CellState.MinimumFlowVoid)continue;
                    roomSurfaceGas[other]=roomSurfaceGas[i];
                    roomLiquidBase[other]=Math.Max(0,roomLiquidBase[i]+(direction==2?roomLiquidWeight[other]:
                        direction==3?-roomLiquidWeight[i]:0));
                    roomLiquidQueue[tail++]=other;
                }
            }
            // A sealed full basin has no resolved gas datum. Use one
            // common zero-gauge reference at the top of each sealed basin.
            for(int seed=0;seed<Cells.Length;seed++)if(double.IsNaN(roomLiquidBase[seed]))
            {
                int count=1,highest=seed/Width;
                double weight=0;
                roomLiquidQueue[0]=seed;roomLiquidBase[seed]=0;
                for(int read=0;read<count;read++)
                {
                    int i=roomLiquidQueue[read];
                    highest=Math.Max(highest,i/Width);
                    weight+=roomLiquidWeight[i];
                    for(int direction=0;direction<4;direction++)
                    {
                        int other=PipeNeighbour(i,direction);
                        if(other<0 || !double.IsNaN(roomLiquidBase[other]) || ClosedHatchFace(RoomFace(i,other,direction)))continue;
                        roomLiquidBase[other]=0;
                        roomLiquidQueue[count++]=other;
                    }
                }
                for(int k=0;k<count;k++)
                {
                    int i=roomLiquidQueue[k];
                    roomLiquidBase[i]=(highest-i/Width+1)*weight/count;
                }
            }
        }

        private double RoomSurfaceGasPressure(int index)
            => roomSurfaceGas==null?Cells[index].Pressure(CellVolume):roomSurfaceGas[index];

        public double RoomFluidPressure(int index,double offset=.5)
        {
            if(roomLiquidBase==null)RefreshRoomFluidPressure();
            if(roomLiquidHeight[index]<=offset)return Cells[index].Pressure(CellVolume);
            return Math.Max(0,roomLiquidBase[index]-roomLiquidWeight[index]*offset);
        }

        private int[] roomDisplacementSeen;
        private int roomDisplacementStamp;
        private int RoomLiquidDestination(int index,CellState source)
        {
            if(LiquidSpaceFor(source,Cells[index],CellVolume)>1e-10)return index;
            if(Cells[index].IsSolid || PipeLiquidVolume(Cells[index])<=0)return -1;
            if(roomDisplacementSeen==null)roomDisplacementSeen=new int[Cells.Length];
            if(++roomDisplacementStamp==int.MaxValue)
            {Array.Clear(roomDisplacementSeen,0,roomDisplacementSeen.Length);roomDisplacementStamp=1;}
            int tail=1;
            roomLiquidQueue[0]=index;
            roomDisplacementSeen[index]=roomDisplacementStamp;
            for(int read=0;read<tail;read++)
            {
                int i=roomLiquidQueue[read];
                // Prefer venting into the free surface above the outlet.
                for(int direction=3;direction>=0;direction--)
                {
                    int other=PipeNeighbour(i,direction);
                    if(other<0 || roomDisplacementSeen[other]==roomDisplacementStamp || Cells[other].IsSolid)continue;
                    if(ClosedHatchFace(RoomFace(i,other,direction)) || direction!=3 && PipeLiquidVolume(Cells[other])<=0)continue;
                    if(LiquidSpaceFor(source,Cells[other],CellVolume)>1e-10)return other;
                    roomDisplacementSeen[other]=roomDisplacementStamp;
                    roomLiquidQueue[tail++]=other;
                }
            }
            return -1;
        }

        private double RoomPressureAtPipe(int index)=>RoomFluidPressure(index);
        private double PipeWallPressure(Conduit pipe,int index,bool liquid)
        {
            return PipeInternalPressure(pipe,index,liquid)-RoomPressureAtPipe(index);
        }

        private double PipeInternalPressure(Conduit pipe,int index,bool liquid)
        {
            double inside=pipe.Contents.Pressure(liquid?LiquidPipeVolume:GasPipeVolume);
            if(liquid)
            {
                inside+=pipe.WaterReferencePressure;
                inside+=PipeLiquidColumnPressure(pipe,index,.5);
            }
            return Math.Max(0,inside);
        }

        internal void StepPipeRuptures(double dt)
        {
            for(int layer=0;layer<2;layer++)
            {
                bool liquid=layer==1;
                var nodes=liquid?LiquidPipes:GasPipes;
                for(int i=0;i<nodes.Length;i++)
                {
                    var pipe=nodes[i];
                    if(pipe==null || pipe.Decommissioned)continue;
                    pipe.LeakRate=0;
                    if(pipe.Wall!=null && PipeWallMelted(pipe.Wall) &&
                        RemoveConduit(i,liquid,i%Width,i/Width,true))continue;
                    if(pipe.EdgeWalls!=null)for(int side=0;side<4;side++)
                    {
                        var wall=pipe.EdgeWalls[side];
                        if(wall==null || !PipeWallMelted(wall))continue;
                        int other=PipeNeighbour(i,side),start=Math.Min(i,other);
                        RemovePipeSpan(new GridEdge(start%Width,start/Width,side>=2),liquid,i%Width,i/Width,true);
                    }
                    if(nodes[i]==null || Cells[i].IsSolid)continue;
                    double delta=PipeWallPressure(pipe,i,liquid);
                    if(!pipe.Ruptured)
                    {
                        // A thin shell buckles under external loading before it
                        // would tear at the same pressure difference outward.
                        double limit=pipe.BurstDifferential*(delta<0?.5:1);
                        if(pipe.DisplayWall==null || Math.Abs(delta)<=limit)continue;
                        pipe.Ruptured=true;
                        pipe.RupturePressureDifference=delta;
                        pipe.RuptureLimit=limit;
                        pipe.RuptureWallTemperature=StackTemperature(pipe.DisplayWall);
                        string direction=delta<0?"collapsed inward":"burst outward";
                        QueueWarning("pipe_rupture",$"{(liquid?"Liquid":"Gas")} pipe {direction} at ({i%Width}, {i/Width}).\n"+
                            $"Wall ΔP {Math.Abs(delta)/1e5:0.##} bar | failure threshold {limit/1e5:0.##} bar | wall {pipe.RuptureWallTemperature-273.15:0.#} °C.",(i%Width,i/Width));
                    }
                    double openingDelta=liquid?PipeLiquidOpeningPressure(pipe,i)-RoomFluidPressure(i,0):delta;
                    if(openingDelta!=0)LeakPipe(pipe,i,liquid,openingDelta,dt);
                }
            }
        }

        private void LeakPipe(Conduit pipe,int index,bool liquid,double delta,double dt,bool vapourOnly=false)
        {
            var room=Cells[index];
            bool outward=delta>0;
            var from=outward?pipe.Contents:room;
            var to=outward?room:pipe.Contents;
            double pipeVolume=liquid?LiquidPipeVolume:GasPipeVolume;
            double fromVolume=outward?pipeVolume:CellVolume;
            double toVolume=outward?CellVolume:pipeVolume;
            const double openingArea=.0005;
            double mass,energy,lift=0;
            int roomIndex=index;
            if(liquid && !vapourOnly && !(outward && PipeLiquidMass(from)<=1e-12))
            {
                if(PipeLiquidMass(from)<=0 || !outward && pipe.Contents.IceMass>1e-6)return;
                if(outward)
                {
                    roomIndex=RoomLiquidDestination(index,from);
                    if(roomIndex<0)return;
                    to=room=Cells[roomIndex];
                }
                double space=LiquidSpaceFor(from,to,toVolume);
                double rate=openingArea*Math.Sqrt(2*PipeLiquidDensity(from)*Math.Abs(delta));
                mass=Math.Min(rate*dt,Math.Min(PipeLiquidMass(from)*.5,space*.5));
                if(mass<=0)return;
                int y=index/Width,targetY=roomIndex/Width;
                energy=MovePipeLiquid(from,to,mass,y,targetY);
                lift=mass*Gravity*CellSize*(targetY-y);
            }
            else
            {
                if(from.GasMoles<=0 || !HasGasSpace(to,toVolume) ||
                    !outward && room.BulkWater>=.5*PhysicsData.WaterDensity*CellVolume)return;
                double density=from.GasMass/from.GasVolume(fromVolume);
                double equalizingMoles=Math.Abs(delta)/(PhysicsData.R*(from.Temperature/from.GasVolume(fromVolume)+
                    Math.Max(from.Temperature,to.Temperature)/to.GasVolume(toVolume)));
                double acousticScale=Math.Sqrt(PhysicsData.R*from.Temperature*from.GasMoles/from.GasMass);
                double rate=openingArea*Math.Min(Math.Sqrt(2*density*Math.Abs(delta)),density*acousticScale);
                double fraction=Math.Min(.5,Math.Min(equalizingMoles/from.GasMoles,rate*dt/from.GasMass));
                mass=from.GasMass*fraction;
                energy=0;
                for(int g=0;g<PhysicsData.GasCount;g++)
                {
                    double amount=from.Moles[g]*fraction;
                    energy+=amount*GasThermalMole(from,g);
                    from.Moles[g]-=amount;to.Moles[g]+=amount;
                }
            }
            from.Energy-=energy;to.Energy+=energy-lift;
            pipe.Contents.ResolveTemperature();
            RefreshFluid(room,roomIndex);
            if(room.HeatCapacity>0 && room.Temperature<1)
            {
                room.Energy-=flow.ClearAt(roomIndex);
                room.ResolveTemperature();
            }
            pipe.LeakRate=(outward?mass:-mass)/dt;
        }

        internal bool RupturedPipeAt(int index,bool liquid)=>
            (liquid?LiquidPipes:GasPipes)[index]?.Ruptured==true;

        internal bool CanSafelyRepairPipe(int index,bool liquid)
        {
            var pipe=(liquid?LiquidPipes:GasPipes)[index];
            if(pipe?.Ruptured!=true)return false;
            if(Cells[index].IsSolid)return true;
            double delta=PipeWallPressure(pipe,index,liquid);
            return Math.Abs(delta)<=pipe.BurstDifferential*(delta<0?.5:1);
        }

        internal bool RepairPipe(int index,bool liquid)
        {
            var pipe=(liquid?LiquidPipes:GasPipes)[index];
            if(pipe==null || !pipe.Ruptured)return false;
            pipe.Ruptured=false;pipe.LeakRate=0;
            pipe.RupturePressureDifference=pipe.RuptureLimit=pipe.RuptureWallTemperature=0;
            return true;
        }

        static void ExchangePipeHeat(CellState c,MaterialStack wall,double capacity,double g,double dt)
        {
            if(c.HeatCapacity<=1e-12 || capacity<=0)return;double t=PhysicsData.ReferenceTemperature+wall.Energy/capacity;
            double reduced=1/(1/c.HeatCapacity+1/capacity),q=(t-c.Temperature)*reduced*(1-Math.Exp(-g*dt/reduced));wall.Energy-=q;c.Energy+=q;c.ResolveTemperature();
        }
        private static bool PipeWallMelted(MaterialStack wall)
        {
            double structuralMass=wall.Mass-wall.SilicaParts-wall.CopperParts;
            return FullyMelted(wall.Kind,structuralMass,wall.Energy*structuralMass/wall.Mass);
        }

        internal bool RemoveConduit(int i,bool liquid,int workerX,int workerY,bool thermal=false)
        {
            var nodes=liquid?LiquidPipes:GasPipes;var p=nodes[i];if(p==null)return false;
            p.Ruptured=false;
            if(p.EdgeWalls!=null)for(int side=0;side<4;side++)
            {
                if(p.EdgeWalls[side]==null)continue;
                int other=PipeNeighbour(i,side),start=Math.Min(i,other);
                RemovePipeSpan(new GridEdge(start%Width,start/Width,side>=2),liquid,workerX,workerY,thermal);
            }
            if(p.Wall!=null)
            {
                p.Wall.MoveTo(this,workerX,workerY);
                Work.RecoverParts(p.Wall,thermal:thermal);
                p.Wall=null;
            }
            p.Decommissioned=true;
            p.ClosedEdges=15;
            if(SpillPipeContents(i,p))nodes[i]=null;
            return true;
        }

        private bool SpillPipeContents(int index,Conduit pipe)
        {
            var contents=pipe.Contents;
            if(contents.TotalMass<=0)return true;
            for(int side=-1;side<4;side++)
            {
                int destination=side<0?index:PipeNeighbour(index,side);
                if(destination<0 || Cells[destination].IsSolid || !Cells[destination].AllowsRoomAirflow(CellVolume))continue;
                if(side>=0 && ClosedHatchFace(RoomFace(index,destination,side)))continue;
                var room=Cells[destination].Copy();
                double volume=PipeLiquidVolume(contents)+contents.IceMass/PhysicsData.IceDensity+contents.CarbonateVolume;
                if(volume>0 && volume>room.GasVolume(CellVolume)-CellVolume*CellState.MinimumFlowVoid)continue;
                for(int g=0;g<PhysicsData.GasCount;g++)room.Moles[g]+=contents.Moles[g];
                AddCryogenicMoles(room,contents,1);
                room.LiquidMass+=contents.LiquidMass;
                room.CollectedWater+=contents.CollectedWater;
                room.IceMass+=contents.IceMass;
                room.SnowMass+=contents.SnowMass;
                room.DissolvedNitrogen+=contents.DissolvedNitrogen;
                room.DissolvedAmmonia+=contents.DissolvedAmmonia;
                room.DissolvedCO2+=contents.DissolvedCO2;
                room.AmmoniumCarbonate+=contents.AmmoniumCarbonate;
                room.Energy+=contents.Energy+contents.TotalMass*Gravity*CellSize*(index/Width-destination/Width);
                room.ResolveTemperature();
                if(!ValidCell(room))continue;
                Cells[destination]=room;
                RefreshFluid(room,destination);
                pipe.Contents=new CellState();
                return true;
            }
            return false;
        }
        static string PipeDirections(int mask){return mask==0?"isolated":((mask&1)!=0?"left ":"")+((mask&2)!=0?"right ":"")+((mask&4)!=0?"down ":"")+((mask&8)!=0?"up":"");}
        public double ConduitPressure(int i,bool liquid)
        {
            var pipe=(liquid?LiquidPipes:GasPipes)[i];
            return pipe==null?0:PipeInternalPressure(pipe,i,liquid);
        }
        public string ConduitDescription(int i,bool liquid)
        {
            var p=(liquid?LiquidPipes:GasPipes)[i];if(p==null)return "";var c=p.Contents;
            if(p.Decommissioned)return $"Trapped former pipe contents: {c.TotalMass:0.######} kg. Releases when exposed to open space.\n";
            string wall=p.DisplayWall==null?"":$"Wall temperature: {StackTemperature(p.DisplayWall)-273.15:0.00} °C\n";
            if(p.EdgeWalls!=null)for(int side=0;side<4;side++)
            {
                var edgeWall=p.EdgeWalls[side];
                if(edgeWall!=null)wall+=$"{PipeDirections(1<<side).Trim()}: {edgeWall.Kind}{((p.InsulatedEdges&(1<<side))!=0?" (insulated)":"")}\n";
            }
            double delta=PipeWallPressure(p,i,liquid);
            string condition=Cells[i].IsSolid?"Supported by solid tile\n":
                $"Current wall ΔP: {delta/1e5:+0.###;-0.###;0} bar\n";
            if(p.DisplayWall!=null)
            {
                condition+=$"Cold outward rating: {p.ColdDifferentialRating/1e5:0.##} bar\n"+
                    $"At wall temperature, minimum outward / inward: {p.DifferentialStrength/1e5:0.##} / {p.DifferentialStrength/2e5:0.##} bar\n";
            }
            if(p.Ruptured)
            {
                string failure=p.RupturePressureDifference==0?"":$"At rupture: {p.RupturePressureDifference/1e5:+0.##;-0.##;0} bar ΔP"+
                    $" | failure threshold {p.RuptureLimit/1e5:0.##} bar | wall {p.RuptureWallTemperature-273.15:0.#} °C\n";
                condition=(Cells[i].IsSolid?"RUPTURED — buried in solid\n":"RUPTURED — open to the room\n")+failure+condition+
                    $"Leak (+ out): {TraceReading(p.LeakRate)} kg/s\nSelect the burst pipe on the Pipes overlay to repair.\n";
            }
            string text=(c.AmmoniumCarbonate>0 || c.DissolvedCO2>0?CarbonateDescription(c)+"\n":"")+condition+(p.Wall==null?"":PhysicsData.Solids[(int)p.Wall.Kind].Name+(p.Insulated?" | insulated":"")+"\n")+(p.Valve==PipeValve.None?"":"Valve: "+p.Valve+"\n")+"Dissolved NH3: "+c.DissolvedAmmonia.ToString("0.######")+" kg\n"+wall+"Dissolved nitrogen: "+c.DissolvedNitrogen.ToString("0.000000")+" kg | "+(c.LiquidMass>0?1e6*c.DissolvedNitrogen/c.LiquidMass:0).ToString("0.0")+" mg/kg water\n"+(liquid?"LIQUID PIPE":"GAS PIPE")+"\nConnections: "+PipeDirections(PipeConnections(i,liquid))+"\nContents: "+c.TotalMass.ToString("0.0000")+" kg\nTransfer activity: "+TraceReading(p.FlowRate)+" kg/s\nTemperature: "+(c.Temperature-273.15).ToString("0.00")+" C\n";
            if(liquid || c.DissolvedNitrogen>0)text+="Dissolved N: "+c.DissolvedNitrogen.ToString("0.######")+" kg | Dirtiness: "+Math.Min(1e9,c.Dirtiness*1e6).ToString("0.0")+" mg N/L\n";
            if(c.CryogenicMass>0)text+=$"Cryogenic liquid: {c.CryogenicMass:0.###} kg\n";
            if(liquid)return text+$"Liquid pressure: {ConduitPressure(i,true)/1000:0.00} kPa\n"+
                $"Fill: {100*(PipeLiquidVolume(c)+c.IceMass/PhysicsData.WaterDensity)/LiquidPipeVolume:0.0}% of 10 L\n"+
                $"Water: {c.LiquidMass:0.###} kg | vapour headspace: {c.Pressure(LiquidPipeVolume)/1000:0.##} kPa\n"+
                $"Ice: {c.IceMass:0.###} kg"+(c.IceMass>1e-6?" — frozen, flow blocked":"");
            text+="Pressure: "+(c.Pressure(GasPipeVolume)/1000).ToString("0.00")+" kPa\nCondensate: "+(c.LiquidMass+c.IceMass).ToString("0.0000")+" kg\n";
            for(int g=0;g<PhysicsData.GasCount;g++)text+=PhysicsData.GasNames[g]+": "+TraceReading(c.GasMoles>0?100*c.Moles[g]/c.GasMoles:0)+"%\n";return text;
        }
    }
}
