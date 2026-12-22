using System;
using System.Collections.Generic;
namespace EntropyIncluded
{
    public sealed partial class EntropySimulation
    {
        public static bool IsIndustrialDevice(DeviceKind k){return k>=DeviceKind.Refinery && k<=DeviceKind.LiquidVent || k==DeviceKind.HaberBosch || k==DeviceKind.AmmoniaCatalyst || k==DeviceKind.VoltageRegulator || k==DeviceKind.GasCanister || k==DeviceKind.Fabricator || k==DeviceKind.ChipFabricator;}
        public static double CellChemical(CellState c){return (c.AmmoniumCarbonate+(c.Solid==SolidKind.Carbonate?c.SolidMass:0))*PhysicsData.CarbonateChemicalPerKg+c.DissolvedNitrogen*NutrientChemicalPerKg+(c.Moles[5]+(c.CryogenicMoles?[5]??0)+c.DissolvedAmmonia/PhysicsData.MolarMass[5])*PhysicsData.AmmoniaChemicalPerMole+(c.Moles[1]+(c.CryogenicMoles?[1]??0))*PhysicsData.HydrogenChemicalPerMole+PhysicsData.OreChemical(c.Solid,c.SolidMass,c.OreGrade,c.Minerals)+PolymerEnergy(c.Solid,c.SolidMass,0,0);}
        public double ChemicalEnergy {get{double q=0;foreach(var c in Cells)q+=CellChemical(c);foreach(var d in Devices)if(d.CartridgeBody!=null)q+=CellChemical(d.CartridgeBody);return q;}}
        double SpendDevice(SimulationDevice d,double requested)
        {double work=DrawElectricity(d,Math.Max(0,requested));if(!WiringEnabled)ExportedElectricity-=work;d.LastPower-=work;return work;}
        static double GasThermalMole(CellState c,int g)
        {return PhysicsData.MolarCv[g]*(c.Temperature-PhysicsData.ReferenceTemperature)+(g==4?PhysicsData.WaterMolarMass*(PhysicsData.FusionHeat+PhysicsData.VaporizationHeat):0);}
        internal static double WaterSpecific(CellState c){return PhysicsData.WaterCp*(c.Temperature-PhysicsData.ReferenceTemperature)+PhysicsData.FusionHeat;}
        void RefreshFluid(CellState c,int index){if(index>=0)c.Energy-=flow.RefreshCell(index);c.ResolveTemperature();}
        void AddProcessHeat(SimulationDevice d,double heat){HeatDevice(d,heat);}
        // Pipe-preferred ports: water at centre, hydrogen at left/bottom and oxygen
        // at right/top. Without a pipe that port exchanges with the open cell.
        CellState ProcessPort(int x,int y,bool liquid,out int roomIndex,out double volume)
        {
            roomIndex=-1;volume=liquid?LiquidPipeVolume:GasPipeVolume;if(!Contains(x,y))return null;int i=Index(x,y);var pipe=ActivePipe(i,liquid);if(pipe!=null)return pipe.Contents;
            roomIndex=i;volume=CellVolume;return Cells[i].IsSolid?null:Cells[i];
        }
        static double WaterRoom(CellState c,double volume){return Math.Max(0,c.WaterCapacity(volume)-c.LiquidMass);}
        static bool HasGasSpace(CellState c,double volume)
        {
            return c!=null && !c.IsSolid && c.GasVolume(volume)>volume*.05;
        }
        private static double GasOutletWork(CellState gas,double volume,double temperature)
        {
            const double processPressure=101325;
            return PhysicsData.R*temperature*Math.Max(0,Math.Log(gas.Pressure(volume)/processPressure));
        }
        readonly Dictionary<int,List<MaterialStack>> industrialFeed=new Dictionary<int,List<MaterialStack>>();
        bool industrialFeedReady;

        private void IndexRefineryFeed()
        {
            industrialFeedReady=true;
            industrialFeed.Clear();
            foreach(var pile in Work.Piles)
            {
                if(pile.Equipment!=DeviceKind.None || !IsRefinableOre(pile))continue;
                int index=Index(pile.X,pile.Y);
                if(!industrialFeed.TryGetValue(index,out var list))
                    industrialFeed.Add(index,list=new List<MaterialStack>());
                list.Add(pile);
            }
        }

        void StepIndustry(double dt)
        {
            foreach(var d in Devices)
            {
                if(!IsIndustrialDevice(d.Kind))continue;d.LastPower=0;d.LastProduction=0;d.PumpVolumeRate=d.PumpHeadPa=d.PumpCopperLoss=0;d.ProcessStatus=d.Enabled?"Idle":"Stopped";
                if(d.IsPump)
                {
                    d.ClampGasPumpSettings();
                    d.LastHeatFlow=0;d.TurbineBestEmf=0;
                    ReadPumpHead(d);
                    if(!d.Enabled || d.Integrity<=0)d.ProcessStatus="Closed — holding pressure";
                }
                if(!d.Enabled || d.Integrity<=0 || !d.InlineValve && At(d.X,d.Y).IsSolid)continue;
                if(InputOvervoltage(d)){d.ProcessStatus="Overvoltage — protection active";continue;}
                if(d.Kind==DeviceKind.GasCanister)ProcessCanister(d,dt);
                else if(d.Kind==DeviceKind.VoltageRegulator)ProcessRegulator(d,dt);
                else if(d.IsVent)ProcessOpening(d,dt);
                else if(d.Kind==DeviceKind.GasPump || d.Kind==DeviceKind.LiquidPump)ProcessPump(d,dt);
                else if(d.Kind==DeviceKind.Refinery)ProcessOre(d,dt);
                else if(d.Kind==DeviceKind.Fabricator)MakePolymer(d,dt);
                else if(d.Kind==DeviceKind.ChipFabricator)MakeMicrocontrollers(d,dt);
                else if(d.Kind==DeviceKind.Electrolyser)Electrolyse(d,dt);
                else if(d.Kind==DeviceKind.FuelCell)FuelCell(d,dt);
                else if(d.Kind==DeviceKind.HaberBosch || d.Kind==DeviceKind.AmmoniaCatalyst)CatalyseAmmonia(d,dt);
                if(d.Kind==DeviceKind.Fabricator || d.Kind==DeviceKind.ChipFabricator ||
                    d.Kind==DeviceKind.HaberBosch || d.Kind==DeviceKind.AmmoniaCatalyst ||
                    d.Kind==DeviceKind.Refinery || d.Kind==DeviceKind.Electrolyser || d.Kind==DeviceKind.FuelCell)
                    d.TotalProduction+=Math.Max(0,d.LastProduction);
                d.LastPower/=Math.Max(1e-12,dt);d.LastProduction/=Math.Max(1e-12,dt);LastElectricalPower+=d.LastPower;
            }
        }
        public const double ChipPolymerShare=.2, ChipRockShare=.6;
        private const double PolymerChemicalPerKg=40e6;
        internal static double PolymerEnergy(SolidKind kind,double mass,double plastic,double chips)
            =>PolymerChemicalPerKg*(plastic+(kind==SolidKind.Plastic?mass:0)+
                ChipPolymerShare*(chips+(kind==SolidKind.Chip?mass:0)));
        internal static readonly double PolymerMolarMass=PhysicsData.MolarMass[3]+3*PhysicsData.MolarMass[1]-2*PhysicsData.WaterMolarMass;

        // Existing saves already contain plastic inside controller modules.
        // Their old energy baseline excluded its chemical inventory.
        private double LegacyPolymerEnergy(bool includedCellChemistry)
        {
            double total=0;
            if(!includedCellChemistry)
            {
                foreach(var cell in Cells)total+=PolymerEnergy(cell.Solid,cell.SolidMass,0,0);
                foreach(var device in Devices)
                {
                    var body=device.CartridgeBody;
                    if(body!=null)total+=PolymerEnergy(body.Solid,body.SolidMass,0,0);
                }
            }
            foreach(var device in Devices)if(device.CartridgeBody!=null)
                total+=PolymerEnergy(SolidKind.None,0,device.PlasticParts,device.ChipParts);
            foreach(var device in AirMovers)total+=device.Body?.PolymerEnergy??0;
            foreach(var pile in Work.Piles)total+=pile.PolymerEnergy;
            foreach(var structure in Work.Structures)total+=structure?.PolymerEnergy??0;
            foreach(var job in Work.Jobs)total+=job.Delivered?.PolymerEnergy??0;
            foreach(var colonist in Colonists)total+=colonist.Cargo?.PolymerEnergy??0;
            foreach(var wire in WireMetal)total+=wire?.PolymerEnergy??0;
            return total;
        }

        internal static readonly SolidKind[] ChipFeedMaterials={SolidKind.Rock,SolidKind.Copper,SolidKind.Plastic};
        private static readonly double[] ChipFeedShares={ChipRockShare,1-ChipRockShare-ChipPolymerShare,ChipPolymerShare};
        internal static double ChipFeedShare(SolidKind kind)
        {
            int i=Array.IndexOf(ChipFeedMaterials,kind);
            return i<0?0:ChipFeedShares[i];
        }
        internal static bool IsChipFeed(SimulationDevice device,MaterialStack pile)
            =>pile.Equipment==DeviceKind.None && pile.Minerals.Grade==0 &&
                Math.Abs(pile.X-device.X)<=3 && Math.Abs(pile.Y-device.Y)<=3 &&
                Array.IndexOf(ChipFeedMaterials,pile.Kind)>=0;

        internal static void UpgradeFabricator(SimulationDevice device,int version)
        {
            if(version>=17 || device.Kind!=DeviceKind.Fabricator)return;
            if(device.Recipe==1){device.Kind=DeviceKind.ChipFabricator;device.Recipe=0;}
        }

        public static bool HasGasReactorPorts(DeviceKind kind)
            =>kind==DeviceKind.Fabricator || kind==DeviceKind.HaberBosch;

        public static int ReactorPortSide(SimulationDevice device,int port)
        {
            // A permutation assigns the four roles to four distinct sides.
            int layout=device.ReactorPortLayout;
            int available=15;
            for(int role=0;role<=port;role++)
            {
                int stride=role==0?6:role==1?2:1;
                int skip=layout/stride;
                layout%=stride;
                for(int side=0;side<4;side++)
                {
                    if((available&(1<<side))==0 || skip--!=0)continue;
                    if(role==port){
                        int clockwise=side==0?0:side==3?1:side==1?2:3;
                        int rotated=(clockwise+device.ReactorPortRotation)%4;
                        return rotated==0?0:rotated==1?3:rotated==2?1:2;
                    }
                    available&=~(1<<side);
                    break;
                }
            }
            return 0;
        }

        internal const int CentrePort = 4;
        internal static bool HasWaterMachinePorts(DeviceKind kind)
            => kind == DeviceKind.Electrolyser || kind == DeviceKind.FuelCell;

        internal static int MachinePortCount(DeviceKind kind)
            => HasGasReactorPorts(kind) ? 4 : HasWaterMachinePorts(kind) ? 3 : 0;

        internal static int MachinePortSide(SimulationDevice device,int role)
        {
            if (!HasWaterMachinePorts(device.Kind)) return ReactorPortSide(device,role);
            if (role==2 && !device.WaterPortOnEdge) return CentrePort;
            if (device.CustomWaterMachinePorts) return ReactorPortSide(device,role);
            return role==0 ? (device.Horizontal ? 2 : 0) : (device.Horizontal ? 3 : 1);
        }

        internal static bool AssignMachinePort(SimulationDevice device,int role,int side)
        {
            int roles=MachinePortCount(device.Kind);
            if (role<0 || role>=roles || side<0 || side>CentrePort || side==MachinePortSide(device,role)) return false;
            bool waterMachine=HasWaterMachinePorts(device.Kind);
            if (side==CentrePort)
            {
                if (!waterMachine || role!=2) return false;
                device.WaterPortOnEdge=false;
                return true;
            }

            // Preserve every other assignment except the one occupying the chosen side.
            int[] sides=new int[4];
            if (waterMachine && !device.CustomWaterMachinePorts)
            {
                sides[0]=MachinePortSide(device,0);sides[1]=MachinePortSide(device,1);
                sides[2]=device.Horizontal?0:2;sides[3]=device.Horizontal?1:3;
            }
            else for (int i=0;i<4;i++) sides[i]=ReactorPortSide(device,i);
            int occupied=Array.IndexOf(sides,side);
            // Moving the centre water port onto a gas outlet swaps the outlet
            // onto the reserved edge. The unused fourth edge is still free.
            sides[occupied]=sides[role];sides[role]=side;
            int available=15, layout=0;
            for (int i=0;i<4;i++)
            {
                int rank=0;
                for (int edge=0;edge<sides[i];edge++)
                    if ((available&(1<<edge))!=0) rank++;
                layout+=rank*(i==0?6:i==1?2:1);
                available&=~(1<<sides[i]);
            }
            device.ReactorPortLayout=layout;
            device.ReactorPortRotation=0;
            if (waterMachine)
            {
                device.CustomWaterMachinePorts=true;
                if (role==2) device.WaterPortOnEdge=true;
            }
            return true;
        }

        internal static int PortX(int side) => side==0?-1:side==1?1:0;
        internal static int PortY(int side) => side==2?-1:side==3?1:0;

        private CellState WaterMachinePort(SimulationDevice d,int role,out int roomIndex,out double volume)
        {
            int side=MachinePortSide(d,role);
            return ProcessPort(d.X+PortX(side),d.Y+PortY(side),role==2,out roomIndex,out volume);
        }

        private double WaterMachinePortPotential(SimulationDevice d)
        {
            int water=PortY(MachinePortSide(d,2));
            int hydrogen=PortY(MachinePortSide(d,0)), oxygen=PortY(MachinePortSide(d,1));
            return Gravity*CellSize*(PhysicsData.MolarMass[1]*(hydrogen-water)+
                .5*PhysicsData.MolarMass[0]*(oxygen-water));
        }

        private readonly struct ReactorPort
        {
            internal readonly CellState Fluid;
            internal readonly int Index;
            internal readonly bool Piped;
            internal ReactorPort(CellState gas,int index,bool piped){Fluid=gas;Index=index;Piped=piped;}
        }

        internal bool ReactorPipeConnected(SimulationDevice device,int side,bool liquid=false)
        {
            int center=Index(device.X,device.Y);
            return ActivePipe(center,liquid)?.EdgeWalls?[side]!=null && PipeLinkOpen(liquid?LiquidPipes:GasPipes,center,side);
        }

        private ReactorPort ReadReactorPort(SimulationDevice device,int role)
        {
            int center=Index(device.X,device.Y);
            int side=ReactorPortSide(device,role);
            bool liquid=role==3 && device.Kind==DeviceKind.Fabricator;
            if(ReactorPipeConnected(device,side,liquid))
            {
                int peer=PipeNeighbour(center,side);
                var pipe=ActivePipe(peer,liquid);
                return new ReactorPort(ValveAllowsFlow(pipe,liquid)?pipe.Contents:null,peer,true);
            }
            if(liquid && ReactorPipeConnected(device,side))return new ReactorPort(null,center,false);
            // Keep pre-port installations with a single old shared centre feed usable.
            var legacy=ActivePipe(center,false);
            if(role<2 && legacy?.Wall!=null && (legacy.EdgeWalls==null ||
                Array.TrueForAll(legacy.EdgeWalls,wall=>wall==null)))
                return new ReactorPort(ValveAllowsFlow(legacy,false)?legacy.Contents:null,center,true);
            return new ReactorPort(Cells[center],center,false);
        }

        private void MakePolymer(SimulationDevice device,double dt)=>RunGasReactor(device,dt,true);

        private void RunGasReactor(SimulationDevice device,double dt,bool plastic)
        {
            var hydrogen=ReadReactorPort(device,0);
            var feed=ReadReactorPort(device,1);
            var exhaust=ReadReactorPort(device,2);
            var product=ReadReactorPort(device,3);
            int second=plastic?3:2;
            const int output=5,outputCount=2,hydrogenCount=3;
            double byproductMass=outputCount*(plastic?PhysicsData.WaterMolarMass:PhysicsData.MolarMass[output]);
            double productMass=plastic?PolymerMolarMass:outputCount*PhysicsData.MolarMass[output];
            if(hydrogen.Fluid==null || feed.Fluid==null)
            {device.ProcessStatus="Gas inlet shut";return;}
            double extent=Math.Min(hydrogen.Fluid.Moles[1]/hydrogenCount,feed.Fluid.Moles[second]);
            extent=Math.Min(extent,Math.Max(0,device.ProcessingRate)*dt/productMass);
            if(extent<=1e-12){device.ProcessStatus=plastic?"Needs H2 and CO2":"Needs H2 and N2";return;}
            double hPurge=PurgeRatio(hydrogen,1,hydrogenCount),feedPurge=PurgeRatio(feed,second,1);
            if(plastic)
            {
                if(product.Fluid==null || product.Piped && product.Fluid.IceMass>1e-6)
                {device.ProcessStatus="Water outlet blocked. Use a liquid pipe or leave the port open.";return;}
                double room=WaterRoom(product.Fluid,product.Piped?LiquidPipeVolume:CellVolume);
                extent=Math.Min(extent,room/byproductMass);
                if(extent<=1e-12){device.ProcessStatus="Water outlet full";return;}
            }
            if(!plastic && !HasGasSpace(product.Fluid,product.Piped?GasPipeVolume:CellVolume) ||
                hPurge+feedPurge>0 && !HasGasSpace(exhaust.Fluid,exhaust.Piped?GasPipeVolume:CellVolume))
            {device.ProcessStatus="Product or exhaust outlet blocked";return;}

            double temperature=PhysicsData.Clamp(At(device.X,device.Y).Temperature,273.15,333.15);
            double offset=temperature-PhysicsData.ReferenceTemperature;
            double plasticHeat=plastic?productMass*PhysicsData.Solids[(int)SolidKind.Plastic].HeatCapacity*offset:0;
            double productHeat=plastic?byproductMass*(PhysicsData.WaterCp*offset+PhysicsData.FusionHeat):
                outputCount*PhysicsData.MolarCv[output]*offset;
            double chemical=(plastic?productMass*PolymerChemicalPerKg:outputCount*PhysicsData.AmmoniaChemicalPerMole)-
                hydrogenCount*PhysicsData.HydrogenChemicalPerMole;
            double potential=Gravity*CellSize*(byproductMass*(product.Index/Width-device.Y)-
                hydrogenCount*PhysicsData.MolarMass[1]*(hydrogen.Index/Width-device.Y)-
                PhysicsData.MolarMass[second]*(feed.Index/Width-device.Y))+
                PurgePotential(hydrogen,1,hPurge,hydrogenCount)+PurgePotential(feed,second,feedPurge,1);
            double delta=chemical+plasticHeat+productHeat+potential-
                hydrogenCount*GasThermalMole(hydrogen.Fluid,1)-GasThermalMole(feed.Fluid,second);
            double cost=Math.Max(plastic?350000*productMass:100000,delta);
            if(plastic && product.Piped)
                cost+=byproductMass*Math.Max(0,PipeLiquidOpeningPressure(ActivePipe(product.Index,true),product.Index)-101325)/
                    PhysicsData.WaterDensity;
            if(!plastic)cost+=outputCount*GasOutletWork(product.Fluid,product.Piped?GasPipeVolume:CellVolume,temperature);
            if(hPurge+feedPurge>0)
                cost+=(hPurge+feedPurge)*GasOutletWork(exhaust.Fluid,exhaust.Piped?GasPipeVolume:CellVolume,temperature);
            double work=SpendDevice(device,Math.Min(extent*cost,device.MaximumPower*dt));
            extent=Math.Min(extent,work/cost);
            if(extent<=0){device.ProcessStatus="No electricity";return;}

            Purge(hydrogen,1,hPurge,extent*hydrogenCount);
            Purge(feed,second,feedPurge,extent);
            hydrogen.Fluid.Moles[1]-=Math.Min(hydrogen.Fluid.Moles[1],extent*hydrogenCount);
            hydrogen.Fluid.Energy-=extent*hydrogenCount*GasThermalMole(hydrogen.Fluid,1);
            feed.Fluid.Moles[second]-=Math.Min(feed.Fluid.Moles[second],extent);
            feed.Fluid.Energy-=extent*GasThermalMole(feed.Fluid,second);
            if(plastic)
            {
                product.Fluid.LiquidMass+=extent*byproductMass;
                product.Fluid.CollectedWater+=extent*byproductMass;
            }
            else product.Fluid.Moles[output]+=extent*outputCount;
            product.Fluid.Energy+=extent*productHeat;
            Refresh(hydrogen);Refresh(feed);Refresh(product);
            if(hPurge+feedPurge>0)Refresh(exhaust);
            if(plastic)Work.Drop(new MaterialStack{Kind=SolidKind.Plastic,X=device.X,Y=device.Y,
                Mass=extent*productMass,Energy=extent*plasticHeat});
            AddProcessHeat(device,work-extent*delta);
            device.LastProduction=extent*productMass;
            device.ProcessStatus=plastic?"Making plastic and releasing water":"Making NH3";

            double PurgeRatio(ReactorPort inlet,int species,int consumed)
                =>!inlet.Piped || inlet.Fluid==hydrogen.Fluid && inlet.Fluid==feed.Fluid || inlet.Fluid==exhaust.Fluid?0:
                    consumed*Math.Max(0,inlet.Fluid.GasMoles-inlet.Fluid.Moles[species])/inlet.Fluid.Moles[species];

            double PurgePotential(ReactorPort inlet,int species,double ratio,int consumed)
            {
                if(ratio<=0)return 0;
                double mass=inlet.Fluid.GasMass-inlet.Fluid.Moles[species]*PhysicsData.MolarMass[species];
                return consumed*mass/inlet.Fluid.Moles[species]*Gravity*CellSize*(exhaust.Index/Width-inlet.Index/Width);
            }

            void Purge(ReactorPort inlet,int species,double ratio,double consumed)
            {
                if(ratio<=0)return;
                double fraction=Math.Min(1,consumed/inlet.Fluid.Moles[species]);
                for(int gas=0;gas<PhysicsData.GasCount;gas++)
                {
                    if(gas==species)continue;
                    double amount=inlet.Fluid.Moles[gas]*fraction;
                    double heat=amount*GasThermalMole(inlet.Fluid,gas);
                    inlet.Fluid.Moles[gas]-=amount;
                    exhaust.Fluid.Moles[gas]+=amount;
                    inlet.Fluid.Energy-=heat;
                    exhaust.Fluid.Energy+=heat;
                }
            }

            void Refresh(ReactorPort port)=>RefreshFluid(port.Fluid,port.Piped?-1:port.Index);
        }

        private void MakeMicrocontrollers(SimulationDevice device,double dt)
        {
            var materials=ChipFeedMaterials;
            var fractions=ChipFeedShares;
            var stock=new double[materials.Length];
            foreach(var pile in Work.Piles)
            {
                if(!IsChipFeed(device,pile))continue;
                int material=Array.IndexOf(materials,pile.Kind);
                if(material>=0)stock[material]+=pile.Mass;
            }
            double available=double.PositiveInfinity;
            for(int i=0;i<stock.Length;i++)
            {
                if(stock[i]+1e-12<fractions[i])
                {
                    device.ProcessStatus=$"Needs {fractions[i]:0.0} kg {materials[i]}"+(i==0?" (metal-free)":"")+" within 3 tiles";
                    return;
                }
                available=Math.Min(available,Math.Floor(stock[i]/fractions[i]+1e-12));
            }
            const double workPerUnit=500000;
            double progress=device.MicrocontrollerProgress;
            double advance=Math.Min(device.ProcessingRate*dt,available-progress);
            double work=SpendDevice(device,Math.Min(device.MaximumPower*dt,advance*workPerUnit));
            progress+=work/workPerUnit;
            double mass=Math.Floor(progress+1e-12);
            device.MicrocontrollerProgress=Math.Max(0,progress-mass);
            device.ProcessStatus=work>0?"Fabricating microcontrollers":"No electricity or rate zero";
            if(mass==0){AddProcessHeat(device,work);return;}
            double energy=0,potentialReleased=0;
            for(int material=0;material<materials.Length;material++)
            {
                double remaining=mass*fractions[material];
                for(int i=Work.Piles.Count-1;i>=0 && remaining>0;i--)
                {
                    var pile=Work.Piles[i];
                    if(pile.Kind!=materials[material] || !IsChipFeed(device,pile))continue;
                    double amount=Math.Min(remaining,pile.Mass);
                    double thermal=pile.Energy*(amount/pile.Mass);
                    remaining-=amount;
                    energy+=thermal;
                    potentialReleased+=amount*Gravity*CellSize*(pile.Y-device.Y);
                    pile.Mass-=amount;pile.Energy-=thermal;
                    if(pile.Mass<=0)Work.Piles.RemoveAt(i);
                }
            }
            double minimum=mass*PhysicsData.Solids[(int)SolidKind.Chip].HeatCapacity*(1-PhysicsData.ReferenceTemperature);
            // Keep the module above absolute zero even with very cold feedstock.
            double productHeat=Math.Max(minimum,energy);
            Work.Drop(new MaterialStack{Kind=SolidKind.Chip,X=device.X,Y=device.Y,Mass=mass,Energy=productHeat});
            AddProcessHeat(device,work+potentialReleased+energy-productHeat);
            device.LastProduction=mass;
        }
        public const double CanisterVolume=.16;
        public const double CanisterDifferentialRating=30e6;
        public static string CanisterModeLabel(SimulationDevice d)=>
            d.PortMode==1?"Pipe → tank":d.PortMode==2?"Tank → pipe":"Tank → room";

        public string CanisterDescription(SimulationDevice d)
        {
            var gas=d.CanisterGas;
            string text="GAS STORAGE CANISTER | 160 L, 300 bar ΔP\n"+
                (gas?.GasMass??0).ToString("0.00")+" kg stored | "+
                ((gas?.Pressure(CanisterVolume)??0)/1000).ToString("0.0")+" kPa\n"+
                CanisterModeLabel(d)+(d.Enabled?" (open)":" (closed)")+"\n";
            if(gas!=null && gas.GasMoles>0)
                for(int g=0;g<PhysicsData.GasCount;g++)if(gas.Moles[g]>0)
                    text+=PhysicsData.GasNames[g]+" "+TraceReading(gas.Moles[g]/gas.GasMoles*100)+"%  ";
            return text+"\n"+d.ProcessStatus+"\nPipe modes use a gas pipe in this tile.";
        }

        void ProcessCanister(SimulationDevice d,double dt)
        {
            int index=Index(d.X,d.Y);
            bool fill=d.PortMode==1, piped=d.PortMode!=0;
            var pipe=ActivePipe(index,false);
            if(piped && (pipe==null || !ValveAllowsFlow(pipe,false)))
            {
                d.ProcessStatus=pipe==null?"Needs a gas pipe in this tile":"Gas pipe valve is closed";
                return;
            }
            var tank=d.CanisterGas??(d.CanisterGas=new CellState());
            var other=piped?pipe.Contents:Cells[index];
            double otherVolume=piped?GasPipeVolume:CellVolume;
            var from=fill?other:tank;
            var to=fill?tank:other;
            double fromVolume=fill?otherVolume:CanisterVolume;
            double toVolume=fill?CanisterVolume:otherVolume;
            double pressureDifference=from.Pressure(fromVolume)-to.Pressure(toVolume);
            if(from.GasMoles<=0 || pressureDifference<=0)
            {d.ProcessStatus="Waiting for forward pressure";return;}

            double hot=Math.Max(from.Temperature,to.Temperature);
            double limit=fill?RoomPressureAtPipe(index)+CanisterDifferentialRating:double.PositiveInfinity;
            double space=Math.Max(0,limit*to.GasVolume(toVolume)/(PhysicsData.R*hot)-to.GasMoles);
            if(space<=0)
            {d.ProcessStatus=fill?"Tank at fill limit":"Gas pipe network at fill limit";return;}
            double equalizingMoles=pressureDifference/(PhysicsData.R*
                (from.Temperature/from.GasVolume(fromVolume)+hot/to.GasVolume(toVolume)));
            double fraction=Math.Min(Math.Min(.1,dt*.25),
                Math.Min(space,equalizingMoles)/from.GasMoles);
            double mass=from.GasMass*fraction;
            for(int species=0;species<PhysicsData.GasCount;species++)
            {
                double amount=from.Moles[species]*fraction;
                double energy=amount*GasThermalMole(from,species);
                from.Moles[species]-=amount;to.Moles[species]+=amount;
                from.Energy-=energy;to.Energy+=energy;
            }
            from.ResolveTemperature();RefreshFluid(to,piped?-1:index);
            d.LastProduction=mass;
            d.ProcessStatus=fill?"Filling from pipe":piped?"Feeding gas pipe":"Releasing into room";
        }
        void ProcessOpening(SimulationDevice d,double dt)
        {
            bool liquid=d.Kind==DeviceKind.LiquidVent;
            var nodes=liquid?LiquidPipes:GasPipes;
            int center=Index(d.X,d.Y);
            var pipe=ActivePipe(center,liquid);
            if(pipe==null || pipe.Decommissioned){d.ProcessStatus="Needs a matching pipe in this tile";return;}
            if(pipe.Valve==PipeValve.Closed){d.ProcessStatus="Legacy pipe shutoff closed";return;}
            double pipeVolume=liquid?LiquidPipeVolume:GasPipeVolume;
            int side=center;
            if(d.InlineValve)
            {
                if(d.PortMode==0){d.ProcessStatus="Open along valve axis";return;}
                int axis=d.Horizontal?2:0;
                side=PipeNeighbour(center,axis+(d.PortMode==2?1:0));
                int outlet=PipeNeighbour(center,axis+(d.PortMode==1?1:0));
                if(!PipeLinkOpen(nodes,center,axis+(d.PortMode==2?1:0)) ||
                    !PipeLinkOpen(nodes,center,axis+(d.PortMode==1?1:0)))
                {d.ProcessStatus="Needs pipe on both sides";return;}
                int inletFace=axis+(d.PortMode==2?0:1);
                var adjacent=DeviceAt(side%Width,side/Width);
                if(adjacent!=null && adjacent.IsVent && adjacent.InlineValve && adjacent.Kind==d.Kind &&
                    (InlineMask(adjacent)&(1<<inletFace))==0)return;
                if(nodes[side].Valve==PipeValve.Closed || nodes[outlet].Valve==PipeValve.Closed)return;
            }
            var other=d.InlineValve?nodes[side].Contents:Cells[center];
            double otherVolume=d.InlineValve?pipeVolume:CellVolume;
            double Head(CellState c,double volume,int i)
            {
                bool room=!d.InlineValve && c==other;
                if(liquid)return room?RoomFluidPressure(i,0):PipeLiquidOpeningPressure(nodes[i],i);
                return room?RoomFluidPressure(i):c.Pressure(volume);
            }
            var from=pipe.Contents;var to=other;
            double fv=pipeVolume,tv=otherVolume;
            int source=center,target=side;
            if(d.InlineValve || d.PortMode==2 || d.PortMode==0 && Head(other,otherVolume,side)>Head(from,fv,center))
            {from=other;to=pipe.Contents;fv=otherVolume;tv=pipeVolume;source=side;target=center;}
            if(!liquid && !d.InlineValve && from==other &&
                PipeLiquidVolume(other)>=.5*CellVolume)
            {d.ProcessStatus="Intake submerged";return;}
            double difference=Head(from,fv,source)-Head(to,tv,target);
            if(liquid && !d.InlineValve && d.PortMode!=2 && pipe.Contents.IceMass<=1e-6 &&
                (from==other || difference<=1e-10 || PipeLiquidMass(pipe.Contents)<=1e-12) &&
                pipe.Contents.GasMoles>0 && pipe.Contents.Pressure(pipeVolume)>other.Pressure(otherVolume))
            {
                pipe.LeakRate=0;
                LeakPipe(pipe,center,true,pipe.Contents.Pressure(pipeVolume)-other.Pressure(otherVolume),dt,true);
                d.LastProduction=pipe.LeakRate*dt;
                if(d.LastProduction>0){d.ProcessStatus="Boil-off → room";return;}
            }
            if(difference<=1e-10){d.ProcessStatus="Waiting for forward pressure or water head";return;}
            double heightChange=Gravity*CellSize*(target/Width-source/Width);
            double rate=Math.Max(0,d.ProcessingRate)*(d.InlineValve?1:20);
            double equalization=1-Math.Exp(-dt*(d.InlineValve?10:60));
            if(liquid)
            {
                if(pipe.Contents.IceMass>1e-6 || d.InlineValve && other.IceMass>1e-6)
                {d.ProcessStatus="Frozen pipe";return;}
                if(!d.InlineValve && to==other)
                {
                    int receivingCell=RoomLiquidDestination(center,from);
                    if(receivingCell<0){d.ProcessStatus="No space in the receiving liquid basin";return;}
                    target=receivingCell;
                    to=Cells[target];
                    heightChange=Gravity*CellSize*(target/Width-source/Width);
                }
                double equalizingMass=difference/(PipeHeadGravity*CellSize*(1/fv+1/tv));
                double mass=Math.Min(Math.Min(PipeLiquidMass(from)*.25,LiquidSpaceFor(from,to,tv)*.25),
                    Math.Min(equalizingMass*equalization,rate*dt));
                if(mass<=1e-12)return;
                double energy=MovePipeLiquid(from,to,mass,source/Width,target/Width);
                from.Energy-=energy;to.Energy+=energy-mass*heightChange;
                d.LastProduction=mass;
            }
            else
            {
                double equalizingMoles=difference/(PhysicsData.R*(from.Temperature/from.GasVolume(fv)+
                    Math.Max(from.Temperature,to.Temperature)/to.GasVolume(tv)));
                double fraction=Math.Min(.9,Math.Min(equalizingMoles*equalization/Math.Max(1e-20,from.GasMoles),
                    rate*dt/Math.Max(1e-20,from.GasMass)));
                // The opening stops at pressure equilibrium.
                if(fraction<=0)return;
                double mass=from.GasMass*fraction,energy=0;
                for(int g=0;g<PhysicsData.GasCount;g++)
                {
                    double amount=from.Moles[g]*fraction;
                    energy+=amount*GasThermalMole(from,g);from.Moles[g]-=amount;to.Moles[g]+=amount;
                }
                from.Energy-=energy;to.Energy+=energy-mass*heightChange;d.LastProduction=mass;
            }
            RefreshFluid(from,!d.InlineValve && from==other?center:-1);
            RefreshFluid(to,!d.InlineValve && from==pipe.Contents?target:-1);
            d.ProcessStatus=d.InlineValve?"Passing flow through pipe":from==other?"Room → pipe":"Pipe → room";
        }

        internal static int PumpDirection(SimulationDevice pump)
        {
            return (pump.Horizontal?0:2)+(pump.PortMode==1?0:1);
        }

        public void PumpPorts(SimulationDevice pump,out int inlet,out int outlet)
        {
            int normal=pump.Horizontal?1:3;
            int mask=PipeNeighbourMask(Index(pump.X,pump.Y),pump.Kind==DeviceKind.LiquidPump);
            inlet=normal^1;outlet=normal;
            int first=-1,second=-1,count=0;
            for(int d=0;d<4;d++)
                if((mask&(1<<d))!=0)
                {
                    if(count==0)first=d;
                    if(count==1)second=d;
                    count++;
                }
            if(count==2)
            {
                outlet=second==normal || first==(normal^1)?second:
                    first==normal || second==(normal^1)?first:second;
                inlet=outlet==first?second:first;
            }
            if(pump.PortMode==1){int swap=inlet;inlet=outlet;outlet=swap;}
        }

        private void ReadPumpHead(SimulationDevice d)
        {
            bool liquid=d.Kind==DeviceKind.LiquidPump;
            int center=Index(d.X,d.Y);
            var nodes=liquid?LiquidPipes:GasPipes;
            var pipe=ActivePipe(center,liquid);
            if(pipe==null)return;
            double volume=liquid?LiquidPipeVolume:GasPipeVolume;
            if(liquid && d.PortMode==2)
            {
                var drain=ActivePipe(center,false);
                if(drain!=null)d.PumpHeadPa=pipe.Contents.Pressure(volume)-drain.Contents.Pressure(GasPipeVolume);
                return;
            }
            if(!d.IsInlinePump)
            {
                d.PumpHeadPa=(d.PortMode==0?1:-1)*(pipe.Contents.Pressure(volume)-Cells[center].Pressure(CellVolume));
                return;
            }
            PumpPorts(d,out int inputPort,out _);
            int inlet=PipeNeighbour(center,inputPort);
            if(inlet<0 || ActivePipe(inlet,liquid)==null)return;
            d.PumpHeadPa=liquid?PipeLiquidDensity(nodes[inlet].Contents)*Gravity*
                (PipeWaterHead(pipe,center)-PipeWaterHead(nodes[inlet],inlet)):
                pipe.Contents.Pressure(volume)-nodes[inlet].Contents.Pressure(volume);
        }

        internal const double DefaultGasPumpRate=.125;

        public bool UsesShaftPump(SimulationDevice d)
            =>WiringEnabled && d.IsInlinePump && (d.Kind!=DeviceKind.LiquidPump || d.PortMode!=2);

        void ProcessPump(SimulationDevice d,double dt)
        {
            bool liquid=d.Kind==DeviceKind.LiquidPump;
            var nodes=liquid?LiquidPipes:GasPipes;
            double volume=liquid?LiquidPipeVolume:GasPipeVolume;
            int center=Index(d.X,d.Y);
            var pipe=ActivePipe(center,liquid);
            if(pipe==null || pipe.Decommissioned){d.ProcessStatus="Needs a matching pipe in this tile";return;}

            bool drain=liquid && d.PortMode==2;
            bool fromRoom=!drain && !d.IsInlinePump && d.PortMode==0;
            bool toRoom=!drain && !d.IsInlinePump && !fromRoom;
            int inlet=center,liquidOutlet=center;
            bool priming=false;
            Conduit sourcePipe=pipe,dischargePipe=pipe;
            if(drain)
            {
                sourcePipe=ActivePipe(center,false);
                if(sourcePipe==null){d.ProcessStatus="Condensate drain needs gas + liquid pipes in this tile";return;}
            }
            else if(d.IsInlinePump)
            {
                PumpPorts(d,out int inputPort,out int outputPort);
                int towardPump=inputPort^1;
                inlet=PipeNeighbour(center,inputPort);
                int downstream=PipeNeighbour(center,outputPort);
                if(!PipeLinkOpen(nodes,center,inputPort) || !PipeLinkOpen(nodes,center,outputPort))
                {d.ProcessStatus="Needs matching pipe on both sides";return;}
                dischargePipe=nodes[downstream];
                if(!ValveAllowsFlow(dischargePipe,liquid))
                {d.ProcessStatus="Discharge closed";return;}
                var upstreamDevice=DeviceAt(inlet%Width,inlet/Width);
                if(upstreamDevice!=null && upstreamDevice.IsVent && upstreamDevice.InlineValve &&
                    (upstreamDevice.Kind==DeviceKind.LiquidVent)==liquid &&
                    (InlineMask(upstreamDevice)&(1<<towardPump))==0)
                {d.ProcessStatus="Inlet valve blocks flow";return;}
                if(upstreamDevice!=null && upstreamDevice.IsInlinePump && upstreamDevice.PortMode!=2 &&
                    upstreamDevice.Kind==d.Kind)
                {
                    PumpPorts(upstreamDevice,out _,out int upstreamOutlet);
                    if(upstreamOutlet!=towardPump){d.ProcessStatus="Inlet pump faces away";return;}
                }
                sourcePipe=nodes[inlet];
                if(liquid && LiquidSpaceFor(sourcePipe.Contents,pipe.Contents,volume)<=1e-8)
                    liquidOutlet=FindWaterDischargeSpace(center,downstream);
                if(liquid && PipeLiquidMass(sourcePipe.Contents)<1e-8 && (!WiringEnabled || DeviceVoltage(d)*d.TerminalPolarity>1))
                {
                    int wet=FindWetIntake(inlet,center,downstream);
                    if(wet>=0){inlet=wet;sourcePipe=nodes[wet];priming=true;}
                }
            }
            if(!ValveAllowsFlow(sourcePipe,drain?false:liquid) || !ValveAllowsFlow(pipe,liquid))
            {d.ProcessStatus="Pipe shutoff closed";return;}
            if(d.IsSteamTurbine && !UsesShaftPump(d)){d.ProcessStatus="Connect turbine to an electrical circuit";return;}
            if(UsesShaftPump(d))
            {
                if(d.IsSteamTurbine)ProcessSteamTurbine(d,nodes,inlet,center,dt);
                else ProcessReversiblePump(d,nodes,inlet,center,liquid,dt,priming,liquidOutlet);
                return;
            }
            CellState from=fromRoom?Cells[center]:sourcePipe.Contents;
            if(liquid && liquidOutlet<0){d.ProcessStatus="Discharge line full";return;}
            int destination=liquid?liquidOutlet:center;
            CellState to=toRoom?Cells[center]:nodes[destination].Contents;
            double fv=fromRoom?CellVolume:drain?GasPipeVolume:volume,tv=toRoom?CellVolume:volume;
            d.PumpHeadPa=to.Pressure(tv)-from.Pressure(fv);
            double inletDensity=liquid?PipeLiquidDensity(from):from.GasMass/from.GasVolume(fv);
            double lift=Gravity*CellSize*(destination/Width-inlet/Width);
            double mass,work,energy;
            if(liquid)
            {
                if(from.IceMass>1e-6 && !fromRoom || to.IceMass>1e-6 && !toRoom)
                {d.ProcessStatus="Frozen pipe";return;}
                mass=Math.Min(Math.Min(PipeLiquidMass(from)*.25,LiquidSpaceFor(from,to,tv)*.25),Math.Max(0,d.ProcessingRate)*dt);
                if(mass<=1e-12){d.ProcessStatus="No liquid / discharge full";return;}
                double cost=20+Math.Max(0,lift)+Math.Max(0,to.Pressure(tv)-from.Pressure(fv))/(inletDensity*.7);
                work=SpendDevice(d,Math.Min(d.MaximumPower*dt,mass*cost));
                mass=Math.Min(mass,work/cost);
                if(mass<=0){d.ProcessStatus="No electricity";return;}
                energy=MovePipeLiquid(from,to,mass,inlet/Width,destination/Width);
            }
            else
            {
                double n=from.GasMoles;
                if(n<1e-12){d.ProcessStatus="No gas";return;}
                if(!HasGasSpace(to,tv)){d.ProcessStatus="Discharge flooded";return;}
                double delivery=Math.Max(0,1-d.CompressorSlipVoltage(d.PumpHeadPa)/24);
                double fraction=Math.Min(.25,d.ProcessingRate*delivery*dt/from.GasMass);
                mass=from.GasMass*fraction;
                if(mass<=1e-12){d.ProcessStatus="Pressure head stalls compressor or flow is set to zero";return;}
                double inletPressure=Math.Max(1,from.Pressure(fv)),outletPressure=Math.Max(inletPressure,to.Pressure(tv));
                double cost=100+Math.Max(0,lift)+PhysicsData.R*Math.Max(1,from.Temperature)*n/from.GasMass*Math.Log(outletPressure/inletPressure)/.7;
                work=SpendDevice(d,Math.Min(d.MaximumPower*dt,mass*cost));
                mass=Math.Min(mass,work/cost);
                if(mass<=0){d.ProcessStatus="No electricity";return;}
                fraction=mass/from.GasMass;energy=0;
                for(int g=0;g<PhysicsData.GasCount;g++)
                {
                    double amount=from.Moles[g]*fraction;
                    energy+=amount*GasThermalMole(from,g);
                    from.Moles[g]-=amount;to.Moles[g]+=amount;
                }
            }
            from.Energy-=energy;to.Energy+=energy;
            RefreshFluid(from,fromRoom?center:-1);RefreshFluid(to,toRoom?center:-1);
            AddProcessHeat(d,work-mass*lift);d.LastProduction=mass;d.PumpVolumeRate=mass/(dt*inletDensity);
            if(d.IsInlinePump && !drain)
                RecordPipeFlow(nodes,inlet,center,mass/dt);
            d.ProcessStatus=drain?"Condensate: gas pipe → liquid pipe":
                d.IsInlinePump?"Pumping through pipe":fromRoom?"Intake: room → pipe":"Outlet: pipe → room";
        }

        // Draw an unbroken water parcel from the flooded part of a dry intake
        // line. The pump solver charges for lift from the parcel's actual height.
        private int FindWetIntake(int inlet,int pump,int downstream)
        {
            if(LiquidPipes[inlet].Contents.IceMass>1e-6 || LiquidPipes[inlet].Valve==PipeValve.Closed)return -1;
            Array.Clear(pipeVisited,0,pipeVisited.Length);
            pipeVisited[inlet]=pipeVisited[pump]=pipeVisited[downstream]=true;
            pipeQueue[0]=inlet;
            int count=1;
            for(int read=0;read<count;read++)
            {
                int i=pipeQueue[read];
                var device=DeviceAt(i%Width,i/Width);
                if(device!=null && (device.IsPump || device.IsVent && device.InlineValve))continue;
                if(PipeLiquidMass(LiquidPipes[i].Contents)>1e-8)return i;
                for(int side=0;side<4;side++)
                {
                    int j=PipeNeighbour(i,side);
                    if(j<0 || pipeVisited[j] || !PipeLinkOpen(LiquidPipes,i,side))continue;
                    var pipe=LiquidPipes[j];
                    if(pipe.Valve==PipeValve.Closed || pipe.Contents.IceMass>1e-6 ||
                        (pump/Width-j/Width)*CellSize>8)continue;
                    pipeVisited[j]=true;pipeQueue[count++]=j;
                }
            }
            return -1;
        }

        // Gravity can keep the pump's own segment full while a higher
        // discharge segment still has room. Follow the discharge circuit.
        private int FindWaterDischargeSpace(int pump,int downstream)
        {
            Array.Clear(pipeVisited,0,pipeVisited.Length);
            pipeVisited[pump]=pipeVisited[downstream]=true;
            pipeQueue[0]=downstream;
            int count=1;
            for(int read=0;read<count;read++)
            {
                int i=pipeQueue[read];
                var pipe=LiquidPipes[i];
                if(!ValveAllowsFlow(pipe,true) || pipe.Contents.IceMass>1e-6)continue;
                var device=DeviceAt(i%Width,i/Width);
                if(device!=null && device.IsInlinePump)continue;
                int mask=device!=null && device.Kind==DeviceKind.LiquidVent && device.InlineValve?InlineMask(device):15;
                if(mask==15 && LiquidSpaceFor(LiquidPipes[pump].Contents,pipe.Contents,LiquidPipeVolume)>1e-8)return i;
                for(int side=0;side<4;side++)
                {
                    int next=PipeNeighbour(i,side);
                    if(next<0 || pipeVisited[next] || (mask&(1<<side))==0 || !PipeLinkOpen(LiquidPipes,i,side))continue;
                    var valve=DeviceAt(next%Width,next/Width);
                    if(valve!=null && valve.Kind==DeviceKind.LiquidVent && valve.InlineValve &&
                        (InlineMask(valve)&(1<<(side^1)))==0)continue;
                    pipeVisited[next]=true;pipeQueue[count++]=next;
                }
            }
            return -1;
        }

        private static double DryGasExpansionWork(CellState inlet,double logPressureRatio)
        {
            double cv=0;
            for(int g=0;g<PhysicsData.GasCount;g++)cv+=inlet.Moles[g]*PhysicsData.MolarCv[g];
            cv/=inlet.GasMass;
            double gasConstant=PhysicsData.R*inlet.GasMoles/inlet.GasMass;
            double cooling=inlet.Temperature*-ExponentialIncrement(-gasConstant/(cv+gasConstant)*logPressureRatio);
            // Pipe parcels carry internal energy, so only credit the sensible
            // energy they can surrender through adiabatic cooling.
            return cv*Math.Min(cooling,Math.Max(0,inlet.Temperature-1));
        }

        private void ProcessSteamTurbine(SimulationDevice device,Conduit[] pipes,int inlet,int outlet,double dt)
        {
            var from=pipes[inlet].Contents;
            var to=pipes[outlet].Contents;
            double inletPressure=from.Pressure(GasPipeVolume),outletPressure=to.Pressure(GasPipeVolume);
            device.PumpHeadPa=outletPressure-inletPressure;
            if(PowerNode(device)<0){device.ProcessStatus="Connect turbine to an electrical circuit";return;}
            if(DeviceTemperature(device)>=900){device.ProcessStatus="Thermal cutout — cooling before restart";return;}
            double voltage=DeviceVoltage(device)*device.TerminalPolarity;
            if(voltage<0){device.ProcessStatus="Turbine polarity opposes circuit — reverse wire polarity";return;}
            if(inletPressure<=outletPressure || from.GasMass<=1e-12)
            {device.ProcessStatus="Needs a forward pressure drop";return;}
            if(!HasGasSpace(to,GasPipeVolume)){device.ProcessStatus="Discharge flooded";return;}

            double flooded=(PipeLiquidVolume(from)+from.IceMass/PhysicsData.IceDensity)/GasPipeVolume;
            if(flooded>.25 && WearPump(device,(flooded-.25)*dt,"flooded gas inlet"))return;
            double flowLimit=device.ProcessingRate*(flooded>.25?Math.Max(0,1-flooded):1);
            double massLimit=Math.Min(flowLimit*dt,.25*from.GasMass);
            double density=from.GasMass/from.GasVolume(GasPipeVolume);
            double lift=Gravity*CellSize*(outlet/Width-inlet/Width);
            double logRatio=Math.Log(Math.Max(1,inletPressure)/Math.Max(1,outletPressure));
            double availablePerKg=Math.Max(0,DryGasExpansionWork(from,logRatio)-lift);
            if(availablePerKg<=0 || massLimit<=0 || device.MaximumPower<=0)
            {device.ProcessStatus="No expansion work or admission is closed";return;}

            // An ideal reversing impulse blade extracts 4*x*(1-x) of the jet
            // energy when its rim travels at fraction x of the nozzle speed.
            // EMF scales with rim speed, and nozzle speed with sqrt(work/kg).
            double freeEmf=360*device.VoltsPerKilopascal*Math.Sqrt(availablePerKg/400000);
            device.TurbineBestEmf=.5*freeEmf;
            if(voltage>=freeEmf){device.ProcessStatus="Governor closed — circuit at runaway voltage";return;}
            double resistance=.008*Math.Max(.2,1+.0039*(DeviceTemperature(device)-293.15));
            double stallCurrent=4*(massLimit/dt)*availablePerKg/freeEmf;
            // Use the local wire capacitance. Solve blade torque and winding
            // drop at the midpoint bus voltage, including startup from zero.
            double capacitance=LocalCapacitance(PowerNode(device));
            double amps=stallCurrent*(freeEmf-voltage)/(freeEmf+stallCurrent*(resistance+.5*dt/capacitance));
            amps=Math.Min(amps,(freeEmf-voltage)*capacitance/dt);
            double watts=device.MaximumPower;
            amps=Math.Min(amps,2*watts/(voltage+Math.Sqrt(voltage*voltage+2*dt*watts/capacitance)));
            double charge=amps*dt;
            double offered=charge*(voltage+.5*charge/capacitance);
            double work=CoupleVoltage(device,device.TerminalPolarity*freeEmf,1/resistance,dt,offered,0);
            if(work<=0){device.ProcessStatus="Governor closed";return;}
            charge=2*work/(voltage+Math.Sqrt(voltage*voltage+2*work/capacitance));
            amps=charge/dt;
            double rotorEmf=voltage+.5*charge/capacitance+amps*resistance;
            double speedFraction=rotorEmf/freeEmf;
            double shaftPerKg=4*speedFraction*(1-speedFraction)*availablePerKg;
            double loss=amps*amps*resistance*dt;
            double mass=(work+loss)/shaftPerKg;
            device.LastHeatFlow=rotorEmf;
            device.PumpCopperLoss=loss/dt;
            double fraction=mass/from.GasMass;
            double energy=0;
            for(int g=0;g<PhysicsData.GasCount;g++)
            {
                double moles=from.Moles[g]*fraction;
                energy+=moles*GasThermalMole(from,g);
                from.Moles[g]-=moles;
                to.Moles[g]+=moles;
            }
            // Uncaptured jet energy thermalizes in the exhaust.
            from.Energy-=energy;
            to.Energy+=energy-work-loss-mass*lift;
            AddProcessHeat(device,loss);
            from.ResolveTemperature();
            to.ResolveTemperature();
            device.LastPower=work;
            device.LastProduction=mass;
            device.PumpVolumeRate=mass/(dt*density);
            RecordPipeFlow(pipes,inlet,outlet,mass/dt);
            device.ProcessStatus="Generating — steam admission follows electrical load";
        }

        // Positive solution of linear*speed + quadratic*speed² = drive.
        private static double PumpSpeed(double drive,double linear,double quadratic)
            =>drive>0?2*drive/(linear+Math.Sqrt(linear*linear+4*quadratic*drive)):0;

        private void ProcessReversiblePump(SimulationDevice d,Conduit[] nodes,int inlet,int outlet,
            bool liquid,double dt,bool priming,int liquidOutlet)
        {
            var a=nodes[inlet].Contents;var b=nodes[outlet].Contents;
            double volume=liquid?LiquidPipeVolume:GasPipeVolume;
            if(liquid && (a.IceMass>0 || b.IceMass>0)){d.ProcessStatus="Frozen pipe";return;}
            double head=liquid?PipeLiquidDensity(a)*Gravity*
                (PipeWaterHead(nodes[outlet],outlet)-PipeWaterHead(nodes[inlet],inlet)):
                b.Pressure(volume)-a.Pressure(volume);
            d.PumpHeadPa=head;
            if(PowerNode(d)<0 || d.ProcessingRate<=0){d.ProcessStatus="Unwired or rate is zero";return;}
            double volts=DeviceVoltage(d)*d.TerminalPolarity;
            double ratedEmf=100*d.VoltsPerKilopascal; // Legacy adjustment now controls the gearing.
            ratedEmf=Math.Max(.1,ratedEmf);
            double temperature=DeviceTemperature(d);
            if(temperature>=450){d.ProcessStatus="Thermal cutout — cooling before restart";return;}
            double windingResistance=.008*Math.Max(.2,1+.0039*(temperature-293.15));
            double dragResistance=liquid && d.SmallLiquidPump?500:50;
            const double mechanicalEfficiency=.95;
            double nominalFlow=liquid?d.LiquidRatedFlow:d.ProcessingRate;
            double nominalPower=d.SmallLiquidPump && liquid?40:d.HasGasPumpPreset?GasPumpSpec.For(d.PumpModel).Power:400;
            double dragAtRated=.01*nominalPower/ratedEmf;
            double speedDrag=dragAtRated/(ratedEmf*ratedEmf);
            // Solve torque balance at steady speed in each candidate direction.
            // Flow is proportional to speed. Dividing mechanical watts by EMF
            // converts the associated shaft torque into equivalent motor current.
            int source=-1,target=-1;
            double emf=0,current=0,flow=0,lift=0,shaftPerKg=0,inletDensity=0;
            double compressionStartVoltage=0, motorVoltage=0;
            for(int direction=1;direction>=(priming?1:-1);direction-=2)
            {
                int candidateSource=direction>0?inlet:outlet,candidateTarget=direction>0?(liquid?liquidOutlet:outlet):inlet;
                if(candidateTarget<0)continue;
                var fluid=nodes[candidateSource].Contents;var destination=nodes[candidateTarget].Contents;
                double rise=Gravity*CellSize*(candidateTarget/Width-candidateSource/Width);
                double density=liquid?PipeLiquidDensity(fluid):fluid.GasMass/fluid.GasVolume(volume);
                double signedHead=liquid
                    ?density*Gravity*(PipeWaterHead(nodes[candidateTarget],candidateTarget)-PipeWaterHead(nodes[candidateSource],candidateSource))
                    :direction*head;
                if(liquid && direction>0 && liquidOutlet!=outlet)signedHead=Math.Max(head,Math.Max(signedHead,density*rise));
                if(liquid && (fluid.CryogenicMass>0 || destination.CryogenicMass>0))
                    signedHead+=destination.Pressure(volume)-fluid.Pressure(volume);
                if(density<=1e-12 || liquid && PipeLiquidMass(fluid)<=1e-12)continue;
                double specific;
                if(liquid)specific=Math.Abs(signedHead)/density;
                else
                {
                    double logRatio=Math.Abs(Math.Log(Math.Max(1,destination.Pressure(volume))/
                        Math.Max(1,fluid.Pressure(volume))));
                    double gasConstant=PhysicsData.R*fluid.GasMoles/fluid.GasMass;
                    if(signedHead<0)specific=DryGasExpansionWork(fluid,logRatio);
                    else specific=gasConstant*fluid.Temperature*logRatio;
                }
                double mechanical=signedHead<0?-mechanicalEfficiency*specific:specific/mechanicalEfficiency;
                if(liquid)mechanical=Math.Max(mechanical,Math.Min(0,rise)) + Math.Max(0,rise-specific);
                else mechanical+=Math.Max(0,rise);
                double displacement=nominalFlow;
                double terminal=direction*volts;
                double currentLimit=Math.Min(3*nominalPower/24,3*nominalPower/Math.Max(24,terminal));
                if(!liquid && terminal>0 && mechanical>0)
                {
                    // Unload the compressor at high pressure ratios. The motor
                    // controller limits current even when the suction gas is thin.
                    displacement=Math.Min(displacement,.8*currentLimit*ratedEmf/mechanical);
                }
                double torqueCurrent=mechanical*displacement/ratedEmf;
                if(!liquid && terminal>0)
                {
                    double limitEmf=PumpSpeed(currentLimit-torqueCurrent,1/dragResistance,speedDrag);
                    terminal=Math.Min(terminal,limitEmf+windingResistance*currentLimit);
                }
                if(liquid && terminal>0)
                {
                    double targetEmf=ratedEmf*d.ProcessingRate/nominalFlow;
                    double targetCurrent=torqueCurrent+targetEmf/dragResistance+speedDrag*targetEmf*targetEmf;
                    if(targetCurrent>0)terminal=Math.Min(terminal,targetEmf+windingResistance*targetCurrent);
                }
                bool commandedCompression=!liquid && signedHead>0 && terminal>0;
                double slipVoltage=commandedCompression?d.CompressorSlipVoltage(signedHead):0;
                if(commandedCompression)
                    compressionStartVoltage=windingResistance*torqueCurrent+
                        slipVoltage*(1+windingResistance/dragResistance+windingResistance*speedDrag*slipVoltage);
                // Opposite bus polarity leaves the generator open circuit.
                double speedEmf=PumpSpeed(terminal-windingResistance*torqueCurrent,
                    1+windingResistance/dragResistance,windingResistance*speedDrag);
                double amps=torqueCurrent+speedEmf/dragResistance+speedDrag*speedEmf*speedEmf;
                if(!liquid && terminal>0 && amps < -currentLimit)
                {
                    speedEmf=PumpSpeed(-torqueCurrent-currentLimit,1/dragResistance,speedDrag);
                    amps=-currentLimit;
                }
                if(amps<0 && terminal<=0)
                {
                    speedEmf=PumpSpeed(-torqueCurrent,1/dragResistance,speedDrag);
                    amps=0;
                }
                if(speedEmf<=slipVoltage || !commandedCompression && speedEmf<=Math.Abs(emf))continue;
                source=candidateSource;target=candidateTarget;lift=rise;shaftPerKg=mechanical;
                emf=direction*speedEmf;current=amps;inletDensity=density;
                motorVoltage=Math.Abs(terminal);
                flow=displacement*(speedEmf-slipVoltage)/ratedEmf;
                // The open-circuit turbine speed is a different operating point.
                // It must not override a motor that can sustain uphill flow.
                if(commandedCompression)break;
            }
            string insufficientVoltage=compressionStartVoltage>0 && Math.Abs(volts)<=compressionStartVoltage
                ?$"Motor needs > {compressionStartVoltage:0.##} V at this head. Raise gearing or lower rate.":null;
            if(source<0)
            {
                if(!liquid)
                {
                    var intake=volts<0?b:a;
                    d.ProcessStatus=Math.Abs(volts)<1e-6?"No voltage at pump":
                        intake.GasMoles<=1e-12?"Gas inlet empty":insufficientVoltage??"Motor stalled against pressure head";
                    return;
                }
                d.ProcessStatus=liquid && liquidOutlet<0?"Discharge line full":
                    liquid && PipeLiquidMass(a)<=1e-12?"Liquid inlet dry — check submerged vent and intake path":"Pump stalled";
                return;
            }
            d.LastHeatFlow=emf;
            bool forward=source==inlet;
            var from=nodes[source].Contents;var to=nodes[target].Contents;
            // Bound each parcel for integration stability. Its operating rate
            // comes from the motor/shaft balance above.
            double mass=flow*dt;
            if(liquid)mass=Math.Min(mass,.25*Math.Min(PipeLiquidMass(from),LiquidSpaceFor(from,to,volume)));
            else
            {
                double flooded=(PipeLiquidVolume(from)+from.IceMass/PhysicsData.IceDensity)/volume;
                if(flooded>.25)
                {
                    mass*=Math.Max(0,1-flooded);
                    if(WearPump(d,(flooded-.25)*dt,"flooded gas inlet"))return;
                }
                if(!HasGasSpace(to,volume)){d.ProcessStatus="Discharge flooded";return;}
                mass=Math.Min(mass,.25*from.GasMass);
            }
            if(mass<=1e-12)
            {
                d.ProcessStatus=liquid?"Liquid discharge is full":"Gas flow too small";return;
            }
            double work=0,windingHeat=0;
            string status;
            double terminalVoltage=Math.Abs(volts);
            double activeTime=mass/flow;
            if(current>0 && volts*emf>0)
            {
                double requested=motorVoltage*current*activeTime;
                work=-SpendDevice(d,requested);
                double fraction=requested>0?-work/requested:0;
                mass*=fraction;activeTime*=fraction;
                windingHeat=current*current*windingResistance*activeTime;
                if(mass<=1e-12){d.ProcessStatus="No electricity";return;}
                status="Motor driving pump";
            }
            else if(current<0 && volts*emf>0)
            {
                double offered=terminalVoltage*-current*activeTime;
                double copper=current*current*windingResistance*activeTime;
                double available=Math.Max(0,-shaftPerKg*mass);
                double limit=offered*Math.Min(1,available/Math.Max(1e-20,offered+copper));
                work=CoupleVoltage(d,d.TerminalPolarity*emf,1/windingResistance,dt,limit,0);
                windingHeat=offered>0?copper*work/offered:0;
                d.LastPower=work;
                status=work>0?"Generating from fluid-driven shaft":"Generator needs electrical load";
            }
            else if(shaftPerKg<0 && terminalVoltage<1e-6)
            {
                // Charge an initially empty circuit so a generator can self-start.
                work=CoupleVoltage(d,d.TerminalPolarity*emf,8,dt,
                    -shaftPerKg*mass*.25,0);
                d.LastPower=work;
                status=work>0?"Generator building terminal voltage":"Pressure-driven flow";
            }
            else if(insufficientVoltage!=null)status=insufficientVoltage+" Backflow opposes circuit polarity.";
            else status=volts*emf<0?"Turbine polarity opposes circuit — reverse wire polarity":"Pressure-driven flow";
            double heat=0;
            if(liquid)
            {
                heat=MovePipeLiquid(from,to,mass,source/Width,target/Width);
            }
            else
            {
                double fraction=mass/from.GasMass;
                for(int g=0;g<PhysicsData.GasCount;g++)
                {
                    double n=from.Moles[g]*fraction;heat+=n*GasThermalMole(from,g);
                    from.Moles[g]-=n;to.Moles[g]+=n;
                }
            }
            from.Energy-=heat;to.Energy+=heat;
            double balance=-work-mass*lift-windingHeat;
            if(balance<0)to.Energy+=balance;else AddProcessHeat(d,balance);
            AddProcessHeat(d,windingHeat);
            d.PumpCopperLoss=windingHeat/dt;
            from.ResolveTemperature();to.ResolveTemperature();
            d.LastProduction=forward?mass:-mass;d.PumpVolumeRate=d.LastProduction/(dt*inletDensity);RecordPipeFlow(nodes,source,target,mass/dt);
            d.ProcessStatus=status;
        }

        private bool WearPump(SimulationDevice d,double severity,string cause)
        {
            d.Integrity=Math.Max(0,d.Integrity-.02*severity);
            if(d.Integrity>0)return false;
            d.Enabled=false;
            d.ProcessStatus="Broken: "+cause;
            return true;
        }

        private void ProcessRegulator(SimulationDevice d,double dt)
        {
            if(!WiringEnabled){d.ProcessStatus="Requires wiring";return;}
            int input=RegulatorPort(d,false),output=RegulatorPort(d,true);
            if(input<0 || output<0){d.ProcessStatus="Connect wires on opposite sides";return;}
            if(NodeCircuit(input).Contains(output)){d.ProcessStatus="Input and output share a circuit";return;}
            double target=d.OutputVoltage;
            double volts=NodeVoltage(output);
            if(volts<0){d.ProcessStatus="Output has opposite polarity";return;}
            double demand=Math.Max(0,LocalCapacitorEnergy(output,target)-LocalCapacitorEnergy(output,volts));
            double work=DrawNode(input,d.X,d.Y,Math.Min(d.MaximumPower*dt,demand/.95));
            double delivered=.95*work;
            if(delivered>0)
            {
                WireEnergy[output]+=delivered;
                WireNegative[output]=false;
                AddProcessHeat(d,work-delivered);
            }
            d.LastPower=delivered-work;
            d.LastProduction=delivered;
            d.ProcessStatus=$"Input {NodeVoltage(input):0.0} V | output {NodeVoltage(output):0.0} V";
        }

        // Native-metal gameplay recipe with a small oxygen byproduct.
        internal const double OreOxygenPerKgMetal=.025;
        const double OreWorkPerKgMetal=500000;
        internal static bool IsRefinableOre(MaterialStack pile)
            =>pile.Equipment==DeviceKind.None && pile.Mass>1e-8 &&
                (PhysicsData.IsOre(pile.Kind) || pile.Kind==SolidKind.Rock) &&
                (pile.Minerals.Grade>1e-6 || PhysicsData.IsOre(pile.Kind) && pile.OreGrade>1e-6);

        public static string RefineryRecipeName(int recipe)
            =>recipe==1?"Aluminium":recipe==2?"Iron":recipe==3?"Copper":"Auto";

        private static double RefineryFeedGrade(SimulationDevice refinery,MaterialStack pile)
        {
            if(!IsRefinableOre(pile))return 0;
            switch(refinery.Recipe)
            {
                case 1:return pile.Kind==SolidKind.AluminiumOre && pile.Minerals.Grade<=1e-6
                    ?pile.OreGrade:pile.Minerals.Alumina;
                case 2:return pile.Kind==SolidKind.IronOre && pile.Minerals.Grade<=1e-6
                    ?pile.OreGrade:pile.Minerals.IronOxide;
                case 3:return pile.Minerals.CopperOxide;
                default:return pile.Minerals.Grade>1e-6?pile.Minerals.Grade:pile.OreGrade;
            }
        }

        internal static bool IsRefineryFeed(SimulationDevice refinery,MaterialStack pile)
            =>RefineryFeedGrade(refinery,pile)>1e-6;

        void ProcessOre(SimulationDevice d,double dt)
        {
            if(!industrialFeedReady)IndexRefineryFeed();
            MaterialStack feed=null;
            double best=0;
            bool hot=false,auto=d.Recipe==0;
            for(int y=Math.Max(0,d.Y-3);y<=Math.Min(Height-1,d.Y+3) && (!auto || feed==null);y++)
                for(int x=Math.Max(0,d.X-3);x<=Math.Min(Width-1,d.X+3) && (!auto || feed==null);x++)
                {
                    if(!industrialFeed.TryGetValue(Index(x,y),out var list))continue;
                    foreach(var pile in list)
                    {
                        if(pile.Mass<1e-8)continue;
                        double candidateGrade=RefineryFeedGrade(d,pile);
                        if(candidateGrade<=1e-6)continue;
                        if(StackTemperature(pile)>1000){hot=true;continue;}
                        if(candidateGrade>best)
                        {
                            feed=pile;best=candidateGrade;
                            if(auto)break;
                        }
                    }
                }
            if(feed==null){d.ProcessStatus=hot?"Feed must be below 1000 K":"Needs matching mined ore within 3 tiles";return;}
            if(!Contains(d.X+1,d.Y)){d.ProcessStatus="Oxygen port outside map";return;}
            int oxygenIndex;double oxygenVolume;var oxygen=ProcessPort(d.X+1,d.Y,false,out oxygenIndex,out oxygenVolume);if(oxygen==null){d.ProcessStatus="Oxygen port blocked (right)";return;}
            if(feed.Kind==SolidKind.MixedRock || feed.Minerals.Grade>0){ProcessMixedRock(d,dt,feed,oxygen,oxygenIndex,oxygenVolume);return;}
            bool al=feed.Kind==SolidKind.AluminiumOre;double metalAtom=al?.0269815385:.055845,metalFraction=2*metalAtom/(2*metalAtom+1.5*PhysicsData.MolarMass[0]);
            double temp=PhysicsData.ReferenceTemperature+feed.Energy/(feed.Mass*PhysicsData.Solids[(int)feed.Kind].HeatCapacity);
            if(temp<1 || temp>1000){d.ProcessStatus="Feed must be below 1000 K";return;}
            double grade=feed.OreGrade,metalMassPerKg=grade*metalFraction;
            double oxygenMassPerKg=metalMassPerKg*OreOxygenPerKgMetal;
            double tailMassPerKg=1-metalMassPerKg-oxygenMassPerKg;
            double oxygenThermal=PhysicsData.MolarCv[0]/PhysicsData.MolarMass[0]*(temp-PhysicsData.ReferenceTemperature),metalCp=PhysicsData.Solids[(int)(al?SolidKind.Aluminium:SolidKind.Iron)].HeatCapacity;
            double outputPerKg=oxygenMassPerKg*oxygenThermal+(metalMassPerKg*metalCp+tailMassPerKg*800)*(temp-PhysicsData.ReferenceTemperature);
            double binding=-PhysicsData.OreChemical(feed.Kind,1,grade),delta=outputPerKg-feed.Energy/feed.Mass+binding;
            double cost=Math.Max(binding/.8,metalMassPerKg*OreWorkPerKgMetal)+Math.Max(0,outputPerKg-feed.Energy/feed.Mass);
            cost+=oxygenMassPerKg/PhysicsData.MolarMass[0]*GasOutletWork(oxygen,oxygenVolume,temp);
            double mass=HasGasSpace(oxygen,oxygenVolume)?Math.Min(feed.Mass,d.ProcessingRate*dt):0;
            mass=Math.Min(mass,d.MaximumPower*dt/cost);if(mass<=1e-12){d.ProcessStatus="Oxygen output full / rate zero";return;}
            double work=SpendDevice(d,mass*cost);mass=Math.Min(mass,work/cost);if(mass<=0){d.ProcessStatus="No electricity";return;}
            double inputEnergy=feed.Energy*mass/feed.Mass;feed.Mass-=mass;feed.Energy-=inputEnergy;
            double movedPotential=mass*Gravity*CellSize*(feed.Y-d.Y);
            Work.Drop(new MaterialStack{Kind=al?SolidKind.Aluminium:SolidKind.Iron,X=d.X,Y=d.Y,Mass=mass*metalMassPerKg,Energy=mass*metalMassPerKg*metalCp*(temp-PhysicsData.ReferenceTemperature)});
            if(tailMassPerKg>1e-9)Work.Drop(new MaterialStack{Kind=SolidKind.Rock,X=d.X,Y=d.Y,Mass=mass*tailMassPerKg,Energy=mass*tailMassPerKg*800*(temp-PhysicsData.ReferenceTemperature)});
            oxygen.Moles[0]+=mass*oxygenMassPerKg/PhysicsData.MolarMass[0];oxygen.Energy+=mass*oxygenMassPerKg*oxygenThermal;RefreshFluid(oxygen,oxygenIndex);
            AddProcessHeat(d,work-mass*delta+movedPotential);d.LastProduction=mass*metalMassPerKg;d.ProcessStatus=al?"Recovering aluminium, rock and oxygen":"Recovering iron, rock and oxygen";
            if(feed.Mass<1e-8)Work.Piles.Remove(feed);
        }
        private static readonly SolidKind[] RefinedMetals={SolidKind.Aluminium,SolidKind.Iron,SolidKind.Copper,SolidKind.Uranium};
        private void ProcessMixedRock(SimulationDevice d,double dt,MaterialStack feed,CellState oxygen,int oxygenIndex,double oxygenVolume)
        {
            double input=feed.Energy/feed.Mass;
            double offset=input/PhysicsData.Solids[(int)feed.Kind].HeatCapacity;
            double temperature=PhysicsData.ReferenceTemperature+offset;
            if(temperature<1 || temperature>1000){d.ProcessStatus="Feed must be below 1000 K";return;}
            var mix=feed.Minerals;
            // Most deposits are native metal. A small oxidized fraction releases oxygen.
            double[] yield={mix.Alumina,mix.IronOxide,mix.CopperOxide,mix.UraniumOxide};
            double metalShare=0,outputCapacity=0;
            for(int i=0;i<yield.Length;i++)
            {
                metalShare+=yield[i];
                outputCapacity+=yield[i]*PhysicsData.Solids[(int)RefinedMetals[i]].HeatCapacity;
            }
            double oxygenShare=Math.Min(1-metalShare,OreOxygenPerKgMetal*metalShare);
            double rockShare=1-metalShare-oxygenShare;
            outputCapacity+=rockShare*PhysicsData.Solids[(int)SolidKind.Rock].HeatCapacity;
            double oxygenSpecific=offset*PhysicsData.MolarCv[0]/PhysicsData.MolarMass[0];
            double output=offset*outputCapacity+oxygenShare*oxygenSpecific;
            double binding=-PhysicsData.OreChemical(feed.Kind,1,mix.Grade,mix);
            double cost=Math.Max(binding/.8,metalShare*OreWorkPerKgMetal)+Math.Max(0,output-input);
            cost+=oxygenShare/PhysicsData.MolarMass[0]*GasOutletWork(oxygen,oxygenVolume,temperature);
            double mass=Math.Min(feed.Mass,Math.Max(0,d.ProcessingRate)*dt);
            mass=Math.Min(mass,d.MaximumPower*dt/cost);
            if(oxygenShare>0 && !HasGasSpace(oxygen,oxygenVolume))mass=0;
            if(mass<=1e-12){d.ProcessStatus="Oxygen output full / rate zero";return;}
            double work=SpendDevice(d,mass*cost);
            mass=Math.Min(mass,work/cost);
            if(mass<=1e-12){d.ProcessStatus="No electricity";return;}
            feed.Mass-=mass;feed.Energy-=mass*input;
            void Product(SolidKind kind,double share)
            {
                if(share<=0)return;
                double quantity=mass*share;
                Work.Drop(new MaterialStack{Kind=kind,X=d.X,Y=d.Y,Mass=quantity,
                    Energy=quantity*offset*PhysicsData.Solids[(int)kind].HeatCapacity});
            }
            for(int i=0;i<yield.Length;i++)Product(RefinedMetals[i],yield[i]);
            Product(SolidKind.Rock,rockShare);
            oxygen.Moles[0]+=mass*oxygenShare/PhysicsData.MolarMass[0];
            oxygen.Energy+=mass*oxygenShare*oxygenSpecific;
            RefreshFluid(oxygen,oxygenIndex);
            HeatDevice(d,work-mass*(output-input+binding)+mass*Gravity*CellSize*(feed.Y-d.Y));
            d.LastProduction=mass*metalShare;d.ProcessStatus="Refining mixed rock into metals, rock and oxygen";
            if(feed.Mass<1e-8)Work.Piles.Remove(feed);
        }
        void Electrolyse(SimulationDevice d,double dt)
        {
            var water=WaterMachinePort(d,2,out int waterIndex,out double wv);
            var hydrogen=WaterMachinePort(d,0,out int hIndex,out double hv);
            var oxygen=WaterMachinePort(d,1,out int oIndex,out double ov);
            if(water==null || hydrogen==null || oxygen==null){d.ProcessStatus="Water inlet or gas outlet blocked";return;}
            double massPerMole=PhysicsData.MolarMass[1]+.5*PhysicsData.MolarMass[0],t=PhysicsData.Clamp(water.Temperature,273.15,373.15);
            double product=PhysicsData.MolarCv[1]*(t-273.15)+.5*PhysicsData.MolarCv[0]*(t-273.15),input=massPerMole*WaterSpecific(water);
            double potential=WaterMachinePortPotential(d);
            double delta=PhysicsData.HydrogenChemicalPerMole+product-input+potential,cost=Math.Max(1000,delta/.95);
            cost+=GasOutletWork(hydrogen,hv,t)+.5*GasOutletWork(oxygen,ov,t);
            double n=Math.Min(water.BulkWater*.25/massPerMole,d.ProcessingRate*dt/massPerMole);if(!HasGasSpace(hydrogen,hv) || !HasGasSpace(oxygen,ov))n=0;n=Math.Min(n,d.MaximumPower*dt/cost);
            if(n<=1e-12 || water.IceMass>1e-6){d.ProcessStatus=water.IceMass>1e-6?"Frozen water inlet":"No bulk water / gas outlet full";return;}
            double work=SpendDevice(d,n*cost);n=Math.Min(n,work/cost);if(n<=0){d.ProcessStatus="No electricity";return;}
            double mass=n*massPerMole;water.LiquidMass-=mass;water.CollectedWater=Math.Min(water.CollectedWater,water.LiquidMass);water.Energy-=n*input;RefreshFluid(water,waterIndex);
            hydrogen.Moles[1]+=n;hydrogen.Energy+=n*PhysicsData.MolarCv[1]*(t-273.15);RefreshFluid(hydrogen,hIndex);
            oxygen.Moles[0]+=.5*n;oxygen.Energy+=.5*n*PhysicsData.MolarCv[0]*(t-273.15);RefreshFluid(oxygen,oIndex);
            AddProcessHeat(d,work-n*delta);d.LastProduction=mass;d.ProcessStatus="Water -> hydrogen + oxygen";
        }
        void FuelCell(SimulationDevice d,double dt)
        {
            var water=WaterMachinePort(d,2,out int waterIndex,out double wv);
            var hydrogen=WaterMachinePort(d,0,out int hIndex,out double hv);
            var oxygen=WaterMachinePort(d,1,out int oIndex,out double ov);
            if(water==null || hydrogen==null || oxygen==null){d.ProcessStatus="Gas inlet or water outlet blocked";return;}
            double massPerMole=PhysicsData.MolarMass[1]+.5*PhysicsData.MolarMass[0],t=PhysicsData.Clamp(At(d.X,d.Y).Temperature,273.15,373.15);
            double n=Math.Min(hydrogen.Moles[1]*.25,oxygen.Moles[0]*.5);n=Math.Min(n,Math.Min(d.ProcessingRate*dt/massPerMole,WaterRoom(water,wv)*.25/massPerMole));
            double input=GasThermalMole(hydrogen,1)+.5*GasThermalMole(oxygen,0),output=massPerMole*(PhysicsData.WaterCp*(t-273.15)+PhysicsData.FusionHeat);
            double potential=WaterMachinePortPotential(d);
            double available=PhysicsData.HydrogenChemicalPerMole+input-output+potential,electricPerMole=Math.Max(0,available)*.55;
            if(n<=1e-12 || electricPerMole<=0){d.ProcessStatus="Needs hydrogen + oxygen / water output full";return;}
            double desired=Math.Min(n*electricPerMole,d.MaximumPower*dt),work=WiringEnabled?CoupleVoltage(d,d.TerminalPolarity*24,1,dt,desired,0):desired;
            if(!WiringEnabled)ExportedElectricity+=work;n=work/electricPerMole;if(n<=0){d.ProcessStatus="No electrical demand (24 V source)";return;}d.LastPower+=work;
            double hEnergy=n*GasThermalMole(hydrogen,1),oEnergy=.5*n*GasThermalMole(oxygen,0);hydrogen.Moles[1]-=n;hydrogen.Energy-=hEnergy;RefreshFluid(hydrogen,hIndex);oxygen.Moles[0]-=.5*n;oxygen.Energy-=oEnergy;RefreshFluid(oxygen,oIndex);
            water.LiquidMass+=n*massPerMole;water.CollectedWater+=n*massPerMole;water.Energy+=n*output;RefreshFluid(water,waterIndex);AddProcessHeat(d,n*available-work);d.LastProduction=n*massPerMole;d.ProcessStatus="Hydrogen + oxygen -> water + electricity + heat";
        }
    }
}
