using System;
using System.Collections.Generic;

namespace EntropyIncluded
{
    // Engine-independent conservative finite-volume sandbox solver.
    // Gas retains staggered-grid momentum with an implicit variable-density pressure solve.
    public sealed partial class EntropySimulation
    {
        public readonly int Width, Height;
        public readonly double CellSize, CellVolume;
        public readonly CellState[] Cells;
        public bool[] Ladders,Platforms;
        public int[] Stairs;
        public readonly ColonyWork Work;
        public readonly List<AirMover> AirMovers=new List<AirMover>();
        private AirMover[] edgeMovers;
        private double lastAirPower;
        public readonly List<Colonist> Colonists=new List<Colonist>();
        public readonly List<SimulationDevice> Devices = new List<SimulationDevice>();
        public double Time { get; private set; }
        public double ExternalHeat { get; private set; }
        public double EditedEnergy { get; private set; }
        public double EditedMass { get; private set; }
        public double ExportedElectricity { get; private set; }
        public double InitialEnergy { get; private set; }
        public double InitialMass { get; private set; }
        public double LastElectricalPower { get; private set; }
        public string Fault { get; private set; }
        public int LastSubsteps { get; private set; }
        public double GasDiffusivity = 0.00002; // m2/s, approximate molecular diffusion.
        public double GasViscosity = 0.000015; // m2/s, nominal air kinematic viscosity.
        public double WaterRelaxationTime = 0.5;
        public bool BuoyancyEnabled = true;
        public double Gravity = PhysicsData.Gravity;
        public double MaximumStep = 0.25;
        public double TransportFraction = 0.2;
        public bool GameplayMode;
        public double LiquidTransferFraction=1;
        private double[] waterBudget;
        public const float DefaultRtgHeatPower=8000;
        public double SolidConductionMultiplier = 1000;
        public double ContactTime = 0.1;
        public double PressureToleranceMultiplier = 1;
        private double previousStep;
        public Action CompletedStep;
        public IPressureAccelerator PressureAccelerator;
        public string LastPressureBackend { get; internal set; } = "CPU";
        public int LastGpuIterations { get; internal set; }
        public double LastGpuMilliseconds { get; internal set; }

        private readonly int[] faceA, faceB, faceDY,rightFaceIndex,topFaceIndex;
        private int[] waterVisit,waterQueue;
        private readonly double[] heatRate, waterRate, gasRate, deltaEnergy, deltaWater;
        private readonly double[] deltaGas, outgoingGas, outgoingWater, incomingWater, conductance;
        private readonly double[] pressure, heatCapacity, gasVolume;
        private readonly GasFlowSolver flow;
        private readonly double[] velocityX, velocityY;

        public EntropySimulation(int width, int height, double cellSize = 0.1)
        {
            if (width < 2 || height < 2 || width > 256 || height > 256 ||
                !PhysicsData.Finite(cellSize) || cellSize < 0.01 || cellSize > 10)
                throw new ArgumentException("World dimensions or cell size are outside supported limits.");
            Width = width; Height = height; CellSize = cellSize; CellVolume = cellSize * cellSize * cellSize;
            int n = width * height;
            Cells = new CellState[n];Wires=new bool[n];WireNegative=new bool[n];WireEnergy=new double[n];InitializeWireThermals(n);
            for (int i = 0; i < n; i++) Cells[i] = new CellState();
            int faces = (width - 1) * height + width * (height - 1);
            faceA = new int[faces]; faceB = new int[faces]; faceDY = new int[faces];
            rightFaceIndex=new int[n];topFaceIndex=new int[n];for(int i=0;i<n;i++)rightFaceIndex[i]=topFaceIndex[i]=-1;
            int f = 0;
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            {
                int a = Index(x, y);
                if (x + 1 < width) { rightFaceIndex[a]=f;faceA[f] = a; faceB[f] = a + 1; f++; }
                if (y + 1 < height) { topFaceIndex[a]=f;faceA[f] = a; faceB[f] = a + width; faceDY[f] = 1; f++; }
            }
            heatRate = new double[faces]; waterRate = new double[faces]; gasRate = new double[faces * PhysicsData.GasCount];
            deltaEnergy = new double[n]; deltaWater = new double[n]; deltaGas = new double[n * PhysicsData.GasCount];
            outgoingGas = new double[n * PhysicsData.GasCount]; outgoingWater = new double[n]; incomingWater = new double[n];
            Ladders=new bool[n];Platforms=new bool[n];Stairs=new int[n];Work=new ColonyWork(this);InitializePipes();
            conductance = new double[n]; pressure = new double[n];
            heatCapacity = new double[n]; gasVolume = new double[n];
            flow = new GasFlowSolver(this, faceA, faceB, faceDY); velocityX = flow.U; velocityY = flow.V;
        }
        public int Index(int x, int y) { return x + y * Width; }
        public bool Contains(int x, int y) { return x >= 0 && y >= 0 && x < Width && y < Height; }
        public CellState At(int x, int y) { return Cells[Index(x, y)]; }
        public double WindX(int index) { return velocityX[index]; }
        public double WindY(int index) { return velocityY[index]; }
        public double KineticEnergy { get { return flow.TotalKinetic; } }
        public int PressureIterations { get { return flow.Iterations; } }
        public double PressureResidual { get { return flow.Residual; } }
        public SimulationDevice DeviceAt(int x, int y)
        {
            for (int i = 0; i < Devices.Count; i++) if (Devices[i].X == x && Devices[i].Y == y) return Devices[i];
            return null;
        }
        public double TotalEnergy
        {
            get
            {
                double sum = 0;
                for (int i = 0; i < Cells.Length; i++) sum += Cells[i].Energy + Cells[i].TotalMass * Gravity * (i / Width) * CellSize;
                foreach(var d in Devices)
                {if(d.Kind==DeviceKind.Battery)sum+=d.BatteryEnergy;if(d.Rocket!=null)sum+=d.Rocket.Energy+d.Rocket.Mass*Gravity*CellSize*d.Y;}
                foreach(var d in Devices)if(d.Kind==DeviceKind.Scrubber || d.Kind==DeviceKind.StarterStore)sum-=d.StoredCO2*d.BindingEnergyPerKg;
                foreach(var m in AirMovers)if(m.Body!=null)sum+=m.Body.Energy+m.Body.PolymerEnergy+m.Body.Mass*Gravity*CellSize*m.Y;
                foreach(var d in Devices)if(d.CartridgeBody!=null)sum+=d.CartridgeBody.Energy+PolymerEnergy(SolidKind.None,0,d.PlasticParts,d.ChipParts)+d.CartridgeBody.TotalMass*Gravity*CellSize*d.Y;
                foreach(var d in Devices)if(d.CanisterGas!=null)
                    sum+=d.CanisterGas.Energy+CellChemical(d.CanisterGas)+d.CanisterGas.TotalMass*Gravity*CellSize*d.Y;
                foreach(var colonist in Colonists)sum+=colonist.StoredEnergy;
                if(WireEnergy!=null)foreach(double q in WireEnergy)sum+=q;foreach(double q in WireHeat)sum+=q;foreach(var metal in WireMetal)if(metal!=null)sum+=metal.Energy+metal.PolymerEnergy+metal.Mass*Gravity*CellSize*metal.Y;foreach(var span in WireSpans)if(span!=null)sum+=span.Metal.Energy+span.Metal.PolymerEnergy+span.Heat+span.Metal.Mass*Gravity*CellSize*span.Metal.Y;return sum + flow.TotalKinetic + Work.Energy + ChemicalEnergy + ConduitEnergy + NeedsEnergy;
            }
        }
        public double TotalMass
        {get{double sum=0;foreach(var c in Cells)sum+=c.TotalMass;foreach(var d in Devices)if(d.CartridgeBody!=null)sum+=d.CartridgeBody.TotalMass;foreach(var m in AirMovers)if(m.Body!=null)sum+=m.Body.Mass;foreach(var d in Devices){if(d.CanisterGas!=null)sum+=d.CanisterGas.TotalMass;if(d.Rocket!=null)sum+=d.Rocket.Mass;}foreach(var metal in WireMetal)if(metal!=null)sum+=metal.Mass;foreach(var span in WireSpans)if(span!=null)sum+=span.Metal.Mass;return sum+Work.Mass+ConduitMass+NeedsMass;}}
        public double EnergyResidual { get { return TotalEnergy + ExportedElectricity + EscapedEnergy + RadiatedEnergy - InitialEnergy - ExternalHeat - EditedEnergy; } }
        public double MassResidual { get { return TotalMass + EscapedMass - InitialMass - EditedMass; } }
        private void NormalizeRtgBodies()
        {
            foreach(var d in Devices)if(d.Kind==DeviceKind.HeatSource && d.CartridgeBody==null)
            {
                var c=At(d.X,d.Y);if(c.SolidMass<=10)continue;double mass=c.SolidMass-10,energy=c.Energy*mass/c.SolidMass;c.SolidMass-=mass;c.Energy-=energy;c.ResolveTemperature();Work.Drop(new MaterialStack{Kind=SolidKind.Aluminium,X=d.X,Y=d.Y,Mass=mass,Energy=energy});
            }
        }
        private void DetachScrubbers()
        {
            foreach(var d in Devices)if(d.Kind==DeviceKind.Scrubber && d.CartridgeBody==null)
            {
                int i=Index(d.X,d.Y);if(!Cells[i].IsSolid)continue;
                d.CartridgeBody=Cells[i];Cells[i]=new CellState();
            }
        }
        internal static void ValidateCanister(SimulationDevice d)
        {
            if(d!=null && !Enum.IsDefined(typeof(GasPumpModel),d.PumpModel))
                throw new ArgumentException("Invalid compressor model");
            if(d!=null && (!PhysicsData.Finite(d.MicrocontrollerProgress) || d.MicrocontrollerProgress<0 || d.MicrocontrollerProgress>=1))
                throw new ArgumentException("Invalid microcontroller fabrication progress");
            if(d!=null && (d.ReactorPortLayout<0 || d.ReactorPortLayout>=24 ||
                d.ReactorPortRotation<0 || d.ReactorPortRotation>=4 ||
                !PhysicsData.Finite(d.TotalProduction) || d.TotalProduction<0))
                throw new ArgumentException("Invalid reactor port configuration or production total");
            var gas=d?.CanisterGas;
            if(gas!=null && (d.Kind!=DeviceKind.GasCanister || !ValidCell(gas) || gas.TotalMass!=gas.GasMass))
                throw new ArgumentException("Invalid gas canister contents");
        }
        public void SpawnColonist(int x,int y)
        {
            if(!Colonist.Fits(this,x,y))return;
            var colonist=new Colonist{X=x,Y=y,Name="Colonist "+(Colonists.Count+1)};
            Colonists.Add(colonist);
            EditedEnergy+=colonist.StoredEnergy;
        }
        public void ResetLedger()
        {
            NormalizeRtgBodies();DetachScrubbers();DetachPassableDevices();InitialEnergy = TotalEnergy; InitialMass = TotalMass;
            ExternalHeat = EditedEnergy = EditedMass = ExportedElectricity = LastElectricalPower = Time = 0;EscapedMass=EscapedEnergy=RadiatedEnergy=0;
            Fault = null;
            StepException = null;
        }
        public void ReplaceCell(int x, int y, CellState cell, SimulationDevice device = null)
        {
            if (IsBusy) throw new InvalidOperationException("Editing must wait for the active simulation step.");
            if (!Contains(x, y)) return;
            int i = Index(x, y);
            double oldMass = Cells[i].TotalMass, oldEnergy = Cells[i].Energy+CellChemical(Cells[i]) + oldMass * Gravity * y * CellSize;
            var oldDevice=DeviceAt(x,y);
            if(oldDevice!=null && (oldDevice.Kind==DeviceKind.Scrubber || oldDevice.Kind==DeviceKind.StarterStore))oldEnergy-=oldDevice.StoredCO2*oldDevice.BindingEnergyPerKg;
            if(oldDevice!=null && oldDevice.Kind==DeviceKind.Battery)oldEnergy+=oldDevice.BatteryEnergy;
            if(oldDevice?.CanisterGas!=null)
            {
                var gas=oldDevice.CanisterGas;
                oldMass+=gas.TotalMass;
                oldEnergy+=gas.Energy+CellChemical(gas)+gas.TotalMass*Gravity*y*CellSize;
            }
            if(oldDevice!=null && oldDevice.CartridgeBody!=null){oldMass+=oldDevice.CartridgeBody.TotalMass;oldEnergy+=oldDevice.CartridgeBody.Energy+oldDevice.CartridgeBody.TotalMass*Gravity*y*CellSize;}
            if(oldDevice!=null){oldMass+=oldDevice.WasteWater+oldDevice.WasteNitrogen;oldEnergy+=oldDevice.WasteEnergy;}
            cell.ResolveTemperature(); Cells[i] = cell;
            EditedMass += cell.TotalMass - oldMass;
            EditedEnergy += cell.Energy+CellChemical(cell) + cell.TotalMass * Gravity * y * CellSize - oldEnergy;
            EditedEnergy += flow.ClearAt(i);
            for (int d = Devices.Count - 1; d >= 0; d--) if (Devices[d].X == x && Devices[d].Y == y) Devices.RemoveAt(d);
            if (device != null) { device.X = x; device.Y = y; Devices.Add(device); }
        }
        public void AddHeat(int index, double joules)
        {
            if (IsBusy) throw new InvalidOperationException("Editing must wait for the active simulation step.");
            CellState c = Cells[index];
            if (c.HeatCapacity <= 1e-15) return;
            // Editing is an explicit external exchange, including removal of heat.
            double before = c.Energy;
            double minimum = MinimumEnergy(c);
            c.Energy = Math.Max(minimum, c.Energy + joules);
            c.ResolveTemperature(); EditedEnergy += c.Energy - before;
        }
        private static double MinimumEnergy(CellState c)
        {
            CellState temp = c.Copy(); temp.SetTemperature(1); return temp.Energy;
        }

        private System.Collections.Generic.IEnumerator<int> activeWork;
        private double finishedStepSeconds;
        public bool IsBusy { get { return activeWork != null; } }
        public int CompletedSteps { get; private set; }
        public int ActiveStepSlices { get; private set; }
        public bool WaitingForPressureBackend { get; private set; }
        public Exception StepException { get; private set; }
        private long activeStepStarted;
        public double ActiveStepWallSeconds => IsBusy?ElapsedMilliseconds(activeStepStarted)/1000:0;
        private string workPhase = "Idle";
        private long phaseClock, profileStarted;
        private readonly Dictionary<string,long> phaseTicks = new Dictionary<string,long>();
        private double profileSeconds, profileMin=double.PositiveInfinity, profileMax;
        private int profileSteps;
        public string PerformanceSummary { get; private set; } = "Collecting a 1.5 s sample…";
        public string WorkPhase
        {
            get => workPhase;
            private set
            {
                if(workPhase==value)return;
                if(phaseClock!=0)RecordPhaseTime();
                workPhase=value;
            }
        }
        public double LastSimulationStep {get;private set;}
        public double LastDeviceInterval {get;private set;}
        public double LastPassiveInterval {get;private set;}
        public string LastStepLimit {get;private set;} = "Waiting for first step";
        private string stepLimit;
        private void RecordPhaseTime()
        {
            long now=System.Diagnostics.Stopwatch.GetTimestamp();
            phaseTicks.TryGetValue(workPhase,out long elapsed);
            phaseTicks[workPhase]=elapsed+now-phaseClock;
            phaseClock=now;
        }
        private void PublishPerformanceSample()
        {
            double elapsed=ElapsedMilliseconds(profileStarted)/1000;
            if(elapsed<1.5)return;
            long total=0;
            var ranked=new List<KeyValuePair<string,long>>(phaseTicks);
            foreach(var item in ranked)total+=item.Value;
            ranked.Sort((a,b)=>b.Value.CompareTo(a.Value));
            double milliseconds=total*1000.0/System.Diagnostics.Stopwatch.Frequency;
            var summary=new System.Text.StringBuilder()
                .AppendLine($"{profileSteps/elapsed:0.0} steps/s | {profileSeconds/elapsed:0.00} sim s/s")
                .AppendLine(profileSteps>0?$"Step range {profileMin:G3}–{profileMax:G3} s": "No step completed in this sample")
                .AppendLine($"Physics CPU {milliseconds/elapsed/10:0.#}% of wall time");
            foreach(var item in ranked)
            {
                if(item.Value==0 || total==0)continue;
                summary.AppendLine($"{item.Key}  {100.0*item.Value/total:0.#}%  ({item.Value*1000.0/System.Diagnostics.Stopwatch.Frequency/elapsed:0.#} ms/s)");
            }
            PerformanceSummary=summary.ToString().TrimEnd();
            profileStarted=System.Diagnostics.Stopwatch.GetTimestamp();
            phaseTicks.Clear();
            profileSeconds=profileMax=0;profileMin=double.PositiveInfinity;profileSteps=0;
        }
        public double LastFrameWorkMilliseconds { get; private set; }

        // Blocking entry point for offline verification; the game uses Pump.
        public double Advance(double seconds, int maximumSubsteps = 16, double maximumMilliseconds = 0)
        {
            if (IsBusy) throw new InvalidOperationException("Finish the active step with Pump before using blocking Advance.");
            if (PressureAccelerator != null && PressureAccelerator.IsAvailable && PressureAccelerator.RequiresFramePumping)
                throw new InvalidOperationException("The GPU backend needs frame pumping; use Pump instead of blocking Advance.");
            LastSubsteps = 0;
            if (Fault != null || ExpeditionWon || !PhysicsData.Finite(seconds) || seconds <= 0) return 0;
            double advanced = 0;
            long started = maximumMilliseconds > 0 ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            while (advanced + 1e-10 < seconds && LastSubsteps < maximumSubsteps)
            {
                if (LastSubsteps > 0 && maximumMilliseconds > 0 && ElapsedMilliseconds(started) >= maximumMilliseconds) break;
                finishedStepSeconds = 0;
                foreach (int slice in StepSlices(seconds - advanced)) { }
                if (finishedStepSeconds <= 0) break;
                advanced += finishedStepSeconds; LastSubsteps++; if (CompletedStep != null) CompletedStep();
            }
            return advanced;
        }
        // Cooperative work: returns after the budget or work-unit limit, even in
        // the middle of a pressure solve. No threads or browser-specific APIs.
        public double Pump(double requestedSeconds, int maximumCompletedSteps = 1,
            double milliseconds = 4, int maximumWorkSlices = 100000)
        {
            LastSubsteps = 0; double advanced = 0;
            long started = System.Diagnostics.Stopwatch.GetTimestamp(); int slices = 0;
            if(profileStarted==0)profileStarted=started;
            if (!PhysicsData.Finite(requestedSeconds) || requestedSeconds < 0) requestedSeconds = 0;
            while (slices < maximumWorkSlices && maximumCompletedSteps > LastSubsteps)
            {
                if (activeWork == null)
                {
                    if (Fault != null || ExpeditionWon || PendingAlert.Length>0 || requestedSeconds - advanced <= 1e-10) break;
                    finishedStepSeconds = 0;
                    ActiveStepSlices=0;
                    WaitingForPressureBackend=false;
                    activeStepStarted=System.Diagnostics.Stopwatch.GetTimestamp();
                    activeWork = StepSlices(requestedSeconds - advanced).GetEnumerator();
                }
                bool more;
                phaseClock=System.Diagnostics.Stopwatch.GetTimestamp();
                try { more = activeWork.MoveNext(); }
                catch(Exception error)
                {
                    FailPumpedStep(error,WorkPhase);
                    more=false;
                }
                finally { RecordPhaseTime(); phaseClock=0; }
                if(activeWork==null)break;
                slices++;
                ActiveStepSlices++;
                WaitingForPressureBackend=more && activeWork.Current<0;
                if (!more)
                {
                    activeWork.Dispose(); activeWork = null;
                    if (finishedStepSeconds > 0)
                    {
                        advanced+=finishedStepSeconds;LastSubsteps++;
                        profileSeconds+=finishedStepSeconds;profileSteps++;
                        profileMin=Math.Min(profileMin,finishedStepSeconds);profileMax=Math.Max(profileMax,finishedStepSeconds);
                        try { CompletedStep?.Invoke(); }
                        catch(Exception error)
                        {
                            FailPumpedStep(error,"Publishing completed step");
                            break;
                        }
                    }
                    else break;
                }
                if (WaitingForPressureBackend || ElapsedMilliseconds(started) >= Math.Max(0.01, milliseconds)) break;
            }
            PublishPerformanceSample();
            LastFrameWorkMilliseconds = ElapsedMilliseconds(started);
            return advanced;
        }
        private void FailPumpedStep(Exception error,string phase)
        {
            activeWork?.Dispose();
            activeWork=null;
            WaitingForPressureBackend=false;
            StepException=error;
            Fault=$"Simulation stopped during {phase}: {error.Message}";
            WorkPhase="Fault";
        }

        private static double ElapsedMilliseconds(long started)
        { return (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; }
        private System.Collections.Generic.IEnumerable<int> StepSlices(double requested)
        {
            WorkPhase = "Logic, wiring and ignition";
            TickLogic();BeginWireStep();IgniteHydrogen();
            WorkPhase = "Preparing transport";
            foreach (int slice in PrepareRatesSlices()) yield return slice;
            double viscousLimit = GasViscosity > 0 ? 0.2 * CellSize * CellSize / GasViscosity : MaximumStep;
            stepLimit=requested<Math.Min(MaximumStep,viscousLimit)?"Playback / requested time":
                viscousLimit<MaximumStep?"Gas viscosity":"Maximum world step";
            foreach (int slice in StableStepSlices(Math.Min(Math.Min(MaximumStep, viscousLimit), requested))) yield return slice;
            double dt = stableStepResult;
            if(GameplayMode && previousStep>0 && dt>previousStep*1.25)
            {dt=previousStep*1.25;stepLimit="Step growth after a smaller step";}
            bool accepted = false;
            for (int attempt = 0; attempt < 20 && dt >= 1e-9; attempt++)
            {
                WorkPhase = "Pressure solve";
                foreach (int slice in flow.PredictSlices(dt, pressure)) yield return slice;
                WorkPhase = "Checking transport limits";
                if(!UseLocalGas)foreach (int slice in PrepareGasRatesSlices()) yield return slice;
                foreach (int slice in StableStepSlices(dt)) yield return slice;
                double stable = stableStepResult;
                if (stable >= dt * (1 - 1e-9)) { accepted = true; break; }
                dt = Math.Min(stable * 0.9, dt * 0.5);
            }
            if (!accepted || !PhysicsData.Finite(dt) || dt < 1e-9)
            { Fault = "Step became too small. Pause and inspect highly compressed or very hot cells."; WorkPhase = "Fault"; yield break; }
            WorkPhase = "Moving heat and matter"; flow.Commit();
            foreach (int slice in ApplyTransfersSlices(dt)) yield return slice;
            if(UseLocalGas){WorkPhase="Local gas transport";foreach(int slice in LocalGasTransportSlices(dt))yield return slice;}else{LastGasFaceUpdates=LastGasActiveFaces=LastGasSubsteps=LastGasComponents=0;}
            WorkPhase = "Fans and molten material";
            PumpGas(dt);MoveMoltenMaterials(dt);
            if (GameplayMode) foreach (int slice in GameplayCouplingSlices(dt)) yield return slice;
            previousStep = dt;
            WorkPhase = "Device heat exchange";ExchangeBodies(dt);
            WorkPhase = "Pipes and vents";StepPipes(dt);
            WorkPhase = "Machines and electricity";
            foreach(int slice in StepDeviceIntervals(dt))yield return slice;
            foreach(int slice in StepScheduledChemistry(dt))yield return slice;
            WorkPhase = "Machines and electricity";
            StepExpedition(dt);
            StepPipeRuptures(dt);
            StepWireThermals(dt);DamageEquipment(dt);StepEquipmentMelting();
            WorkPhase = "Settling bubbles";
            foreach(int slice in SettleBasinGas(dt))yield return slice;
            WorkPhase = "Phase changes";
            bool hasCryogenicLiquid=false;
            for (int i = 0; i < Cells.Length; i++)
            {
                // Wet cells can run a 28-iteration equilibrium solve; keep these
                // work units smaller than the simpler pressure/vector scans.
                if ((i & 7) == 0) yield return 0;
                Cells[i].ResolveTemperature(); Cells[i].EquilibrateWater(dt, CellVolume, GameplayMode ? 0.02 : 2);
                var cell=Cells[i];
                cell.EquilibrateCryogenics(dt,CellVolume);
                hasCryogenicLiquid|=cell.CryogenicMoles!=null;
                bool frozen=cell.Solid==SolidKind.None && (cell.IceMass-cell.SnowMass)>=PhysicsData.IceDensity*CellVolume*(cell.FrozenTile?.90:.95)
                    && cell.CryogenicMass<=1e-12 && cell.LiquidMass<=PhysicsData.WaterDensity*CellVolume*(cell.FrozenTile?.05:.002);
                bool changed=cell.FrozenTile!=frozen;
                cell.FrozenTile=frozen;
                if(cell.LooseMaterial && cell.MeltFraction==0 && cell.GasMoles==0 &&
                    cell.LiquidMass==0 && cell.IceMass==0 && cell.CryogenicMoles==null && !cell.AllowsRoomAirflow(CellVolume))
                {
                    cell.LooseMaterial=false;
                    cell.SolidifiedDeposit=true;
                    changed=true;
                }
                cell.Energy -= changed?flow.ClearAt(i):flow.RefreshCell(i);
                cell.ResolveTemperature();
                if (!ValidCell(Cells[i]))
                { Fault = "Invalid state at (" + (i % Width) + ", " + (i / Width) + "). Reload or reset the sandbox."; WorkPhase = "Fault"; yield break; }
            }
            WorkPhase = "Settling snow and sediment";
            foreach(int slice in SettleSnow(dt))yield return slice;
            foreach(int slice in SettleCarbonate(dt))yield return slice;
            if(GameplayMode && hasCryogenicLiquid)foreach(int slice in CryogenicFlow(dt))yield return slice;
            WorkPhase = "Colonists and jobs";
            DiffuseDissolvedNitrogen(dt);foreach(Colonist colonist in Colonists)colonist.Tick(this,dt);
            Work.Tick(dt);
            WorkPhase = "Space, alerts and history";
            ApplySpaceBoundary(dt);
            EvaluateAlerts();
            Time += dt;
            RecordDeviceHistories();
            LastSimulationStep=dt;LastStepLimit=stepLimit;
            finishedStepSeconds = dt; CompletedSteps++; WorkPhase = "Idle";
        }
        private IEnumerable<int> CryogenicFlow(double dt)
        {
            if(Gravity<=0)yield break;
            double fraction=1-Math.Exp(-dt*4);
            // A drop falls as a parcel every quarter second, even on short world steps.
            bool dropTick=Math.Floor((Time+dt)*4)>Math.Floor(Time*4);
            // Bottom-up drainage avoids moving the same parcel down several
            // tiles in one molecular-equilibrium interval.
            for(int i=Width;i<Cells.Length;i++)
            {
                if((i&127)==0)yield return 0;
                double volume=Cells[i].CryogenicVolume;
                if(volume>1e-12 && (dropTick || volume>=.01*CellVolume) && CryogenicsCanDrain(i))
                    TransferCryogenics(i,i-Width,volume<.01*CellVolume?volume:volume*fraction);
            }
            // Compare each horizontal edge once, including empty cells on
            // either side of a pool. Prefer falling to spreading from a ledge.
            for(int i=0;i<Cells.Length;i++)
            {
                if((i&127)==0)yield return 0;
                if(i%Width+1==Width)continue;
                double difference=Cells[i].CryogenicVolume-Cells[i+1].CryogenicVolume;
                if(Math.Abs(difference)<=1e-12 || ClosedHatchFace(rightFaceIndex[i]))continue;
                int source=difference>0?i:i+1;
                int target=difference>0?i+1:i;
                if(!CryogenicsCanDrain(source))TransferCryogenics(source,target,.5*Math.Abs(difference)*fraction);
            }
        }

        internal bool CryogenicsCanDrain(int index)=>
            index>=Width && !ClosedHatchFace(topFaceIndex[index-Width]) && CryogenicRoom(index-Width)>1e-12;

        private double CryogenicRoom(int index)
        {
            var cell=Cells[index];
            return cell.IsSolid?0:Math.Max(0,cell.GasVolume(CellVolume)-CellVolume*.01);
        }

        private void TransferCryogenics(int source,int target,double volume)
        {
            var from=Cells[source];var to=Cells[target];
            if(from.IsSolid || to.IsSolid || from.CryogenicVolume<=0)return;
            volume=Math.Min(volume,CryogenicRoom(target));
            if(volume<=0)return;
            double fraction=Math.Min(1,volume/from.CryogenicVolume),energy=0,mass=0;
            DisplaceGas(source,target,volume);
            if(to.CryogenicMoles==null)to.CryogenicMoles=new double[PhysicsData.GasCount];
            for(int g=0;g<PhysicsData.GasCount;g++)
            {
                double n=from.CryogenicMoles[g]*fraction;
                from.CryogenicMoles[g]-=n;to.CryogenicMoles[g]+=n;
                mass+=n*PhysicsData.MolarMass[g];energy+=n*from.CryogenicEnergyPerMole(g);
            }
            from.Energy-=energy;
            to.Energy+=energy+mass*Gravity*CellSize*(source/Width-target/Width);
            RefreshFluid(from,source);RefreshFluid(to,target);
        }
        private void PrepareRates()
        { foreach (int slice in PrepareRatesSlices()) { } }
        private System.Collections.Generic.IEnumerable<int> PrepareRatesSlices()
        {
            NormalizeRtgBodies();DetachScrubbers();DetachPassableDevices();
            int sliceCounter = 0;
            Array.Clear(outgoingGas, 0, outgoingGas.Length); Array.Clear(outgoingWater, 0, outgoingWater.Length);
            Array.Clear(incomingWater, 0, incomingWater.Length); Array.Clear(conductance, 0, conductance.Length);
            for (int i = 0; i < Cells.Length; i++)
            {
                if ((++sliceCounter & 127) == 0) yield return 0;
 pressure[i] = Cells[i].Pressure(CellVolume); heatCapacity[i] = Cells[i].HeatCapacity; gasVolume[i] = Cells[i].GasVolume(CellVolume); }
            foreach (int slice in flow.PrepareSlices(pressure, gasVolume)) yield return slice;
            if(GameplayMode)yield break; // Heat and liquid coupling use bounded gameplay operators.
            for (int f = 0; f < faceA.Length; f++)
            {
                if ((++sliceCounter & 127) == 0) yield return 0;

                int a = faceA[f], b = faceB[f]; CellState ca = Cells[a], cb = Cells[b];
                double ka = ca.Conductivity(CellVolume), kb = cb.Conductivity(CellVolume);
                double g = ka > 0 && kb > 0 ? 2 * ka * kb / (ka + kb) * CellSize : 0;
                // Tuned contact exchange; still equal and opposite, with the same stability bound.
                if (ca.IsSolid != cb.IsSolid && !Insulates(ca.Solid) && !Insulates(cb.Solid)) g *= 8;
                conductance[a] += g; conductance[b] += g;
                heatRate[f] = g * (ca.Temperature - cb.Temperature); waterRate[f] = 0;
                if (!ca.IsSolid && !cb.IsSolid && !ClosedHatchFace(f)) PrepareWaterFace(f, ca, cb);
            }
        
        }
        private void PrepareGasRates()
        { foreach (int slice in PrepareGasRatesSlices()) { } }
        private System.Collections.Generic.IEnumerable<int> PrepareGasRatesSlices()
        {
            int sliceCounter = 0;
            Array.Clear(outgoingGas, 0, outgoingGas.Length);
            for (int f = 0; f < faceA.Length; f++)
            {
                if ((++sliceCounter & 127) == 0) yield return 0;

                int a = faceA[f], b = faceB[f]; double area = flow.OpenArea(f);
                double q = flow.Candidate[f] * area;
                CellState donor = q >= 0 ? Cells[a] : Cells[b];
                double donorVolume = q >= 0 ? gasVolume[a] : gasVolume[b];
                for (int species = 0; species < PhysicsData.GasCount; species++)
                {
                if ((++sliceCounter & 127) == 0) yield return 0;

                    double rate = area <= 0 ? 0 : q * donor.Moles[species] / donorVolume +
                        GasDiffusivity * area / CellSize * (Cells[a].Moles[species] / gasVolume[a] - Cells[b].Moles[species] / gasVolume[b]);
                    gasRate[f * PhysicsData.GasCount + species] = rate;
                    outgoingGas[(rate >= 0 ? a : b) * PhysicsData.GasCount + species] += Math.Abs(rate);
                }
            }
        
        }
        private void PrepareWaterFace(int f, CellState ca, CellState cb)
        {
            int a = faceA[f], b = faceB[f];
            double fillA = ca.LiquidMass / (PhysicsData.WaterDensity * CellVolume);
            double fillB = cb.LiquidMass / (PhysicsData.WaterDensity * CellVolume);
            double drive = pressure[a] - pressure[b] + PhysicsData.WaterDensity * Gravity * CellSize *
                (fillA - fillB - faceDY[f]);
            bool forward = drive >= 0;
            CellState source = forward ? ca : cb, target = forward ? cb : ca;
            double available = source.LiquidMass;
            double capacity = Math.Max(0, target.WaterCapacity(CellVolume) - target.LiquidMass);
            if (available <= 1e-12 || capacity <= 1e-12 || !CanReceiveFreeWater(forward?b:a)) return;
            // Water cannot climb into the cell above until it reaches the connecting face.
            if (faceDY[f] != 0 && forward && fillA < 0.98) return;
            double relaxation = Math.Max(0.05, WaterRelaxationTime);
            double rate = Math.Abs(drive) / Math.Max(1, PhysicsData.WaterDensity * Gravity * CellSize) *
                PhysicsData.WaterDensity * CellVolume / relaxation;
            rate = Math.Min(rate, Math.Min(available, capacity) / relaxation);
            waterRate[f] = forward ? rate : -rate;
            outgoingWater[forward ? a : b] += rate; incomingWater[forward ? b : a] += rate;
        }
        private double stableStepResult;
        private double StableStep(double requested)
        { foreach (int slice in StableStepSlices(requested)) { } return stableStepResult; }
        private System.Collections.Generic.IEnumerable<int> StableStepSlices(double requested)
        {
            if(UseLocalGas){stableStepResult=requested;yield break;}
            double dt=requested, fraction=PhysicsData.Clamp(TransportFraction,.05,.5);
            void Limit(double candidate,string reason,int index)
            {
                if(candidate>=dt*(1-1e-10))return;
                dt=candidate;stepLimit=$"{reason} at ({index%Width}, {index/Width})";
            }
            for(int i=0;i<Cells.Length;i++)
            {
                if((i&127)==0)yield return 0;
                if(!GameplayMode && conductance[i]>0 && heatCapacity[i]>0)
                    Limit(fraction*heatCapacity[i]/conductance[i],"Heat conduction",i);
                for(int gas=0;gas<PhysicsData.GasCount;gas++)
                {
                    double rate=outgoingGas[i*PhysicsData.GasCount+gas];
                    if(rate>0)Limit(fraction*Cells[i].Moles[gas]/rate,"Gas transport ("+PhysicsData.GasNames[gas]+")",i);
                }
                if(!GameplayMode && outgoingWater[i]>0)Limit(fraction*Cells[i].LiquidMass/outgoingWater[i],"Water outflow",i);
                if(!GameplayMode && incomingWater[i]>0)
                    Limit(fraction*Math.Max(0,Cells[i].WaterCapacity(CellVolume)-Cells[i].LiquidMass)/incomingWater[i],"Water receiving capacity",i);
            }
            stableStepResult=dt;
        }
        private void ApplyTransfers(double dt)
        { foreach (int slice in ApplyTransfersSlices(dt)) { } }
        private System.Collections.Generic.IEnumerable<int> ApplyTransfersSlices(double dt)
        {
            int sliceCounter = 0;
            lastAirPower=0;BeginNitrogenTransfers();
            Array.Clear(deltaEnergy, 0, deltaEnergy.Length); Array.Clear(deltaWater, 0, deltaWater.Length);
            Array.Clear(deltaGas, 0, deltaGas.Length);
            for (int f = 0; f < faceA.Length; f++)
            {
                if ((++sliceCounter & 127) == 0) yield return 0;

                int a = faceA[f], b = faceB[f];
                AirMover mover=EdgeMover(f);if(mover!=null)mover.LastVolumeFlow=flow.Candidate[f]*flow.OpenArea(f);
                if(mover!=null && !mover.IsHatch && mover.Enabled && mover.Integrity>0 && !mover.SealedMachine)
                {
                    double electrical;
                    if(WiringEnabled)
                    {
                        // Power uses the same signed current as the applied force.
                        // Positive pressure work is motor consumption; braking is generation.
                        double volumeFlow=flow.Candidate[f]*flow.OpenArea(f);mover.LastVolumeFlow=volumeFlow;
                        double voltage=DeviceVoltage(mover),charge=mover.TerminalPolarity*mover.TerminalCurrent*dt;
                        int node=PowerNode(mover);
                        double conservationCapacitance=node>=0?LocalCapacitance(node):WireCapacitance;
                        double nextVoltage=voltage+charge/conservationCapacitance;
                        double requested=charge*(voltage+nextVoltage)*.5;
                        if(requested>=0)
                        {
                            electrical=Math.Min(requested,.05*Math.Min(Cells[a].HeatCapacity*Math.Max(0,Cells[a].Temperature-1),Cells[b].HeatCapacity*Math.Max(0,Cells[b].Temperature-1)));
                            StoreElectricity(mover,electrical);
                            if(node>=0 && voltage==0)WireNegative[node]=nextVoltage<0;
                        }
                        else electrical=-DrawElectricity(mover,-requested);

                    }
                    else electrical=mover.Mode==AirMoverMode.Pump?
                        -Math.Abs(mover.PressureRisePa*mover.ElectricalScale*flow.Candidate[f]*flow.OpenArea(f)*dt)/Math.Max(.01,mover.Efficiency):mover.RecoveredWork*Math.Max(0,Math.Min(1,mover.Efficiency));
                    deltaEnergy[a]-=electrical*.5;deltaEnergy[b]-=electrical*.5;
                    if(!WiringEnabled)ExportedElectricity+=electrical;mover.LastElectricalWatts=electrical/dt;lastAirPower+=mover.LastElectricalWatts;
                }
                double heat = GameplayMode ? 0 : heatRate[f] * dt;
                deltaEnergy[a] -= heat; deltaEnergy[b] += heat;
                for (int s = 0; s < PhysicsData.GasCount; s++)
                {
                if ((++sliceCounter & 127) == 0) yield return 0;

                    double amount = UseLocalGas?0:gasRate[f * PhysicsData.GasCount + s] * dt;
                    if (amount == 0) continue;
                    double t = amount >= 0 ? Cells[a].Temperature : Cells[b].Temperature;
                    int donorIndex = amount >= 0 ? a : b;
                    double specificKinetic = flow.Kinetic[donorIndex] / Math.Max(1e-30, Cells[donorIndex].GasMass);
                    double energy = amount * (PhysicsData.MolarCv[s] * (t - PhysicsData.ReferenceTemperature) +
                        PhysicsData.MolarMass[s] * specificKinetic +
                        (s == 4 ? PhysicsData.WaterMolarMass * (PhysicsData.FusionHeat + PhysicsData.VaporizationHeat) : 0));
                    deltaGas[a * PhysicsData.GasCount + s] -= amount;
                    deltaGas[b * PhysicsData.GasCount + s] += amount;
                    deltaEnergy[a] -= energy; deltaEnergy[b] += energy;
                    // Gravitational work enters total cell energy; kinetic energy is separated below.
                    double work = amount * PhysicsData.MolarMass[s] * Gravity * CellSize * faceDY[f];
                    deltaEnergy[amount >= 0 ? b : a] -= work;
                }
                // Conservative pressure work. Together with advected internal and
                // kinetic energy this is the face enthalpy / total-energy flux.
                // Use the same upwind thermodynamic state as the mass flux.
                // The implicit pressure estimate can be nonzero in vacuum cells:
                // using it here transports finite work with vanishing mass.
                int workDonor = flow.Candidate[f] >= 0 ? a : b;
                double pressureWork = (UseLocalGas?0:Cells[workDonor].Pressure(CellVolume)) *
                    flow.Candidate[f] * flow.OpenArea(f) * dt;
                deltaEnergy[a] -= pressureWork; deltaEnergy[b] += pressureWork;
                if(GameplayMode && !UseLocalGas)
                {
                    int donor=flow.Candidate[f]>=0?a:b,receiver=donor==a?b:a;
                    double fog=Math.Min(Cells[donor].FogMass*0.2,
                        Math.Abs(flow.Candidate[f])*flow.OpenArea(f)*dt*Cells[donor].FogMass/Math.Max(1e-20,gasVolume[donor]));
                    double energy=fog*(PhysicsData.WaterCp*(Cells[donor].Temperature-PhysicsData.ReferenceTemperature)+PhysicsData.FusionHeat);
                    QueueNitrogenTransfer(donor,receiver,fog);
                    deltaWater[donor]-=fog;deltaWater[receiver]+=fog;deltaEnergy[donor]-=energy;deltaEnergy[receiver]+=energy;
                    deltaEnergy[receiver]-=fog*Gravity*CellSize*((receiver/Width)-(donor/Width));
                }
                double water = GameplayMode ? 0 : waterRate[f] * dt;
                if (water != 0)
                {
                    double t = water >= 0 ? Cells[a].Temperature : Cells[b].Temperature;
                    double energy = water * (PhysicsData.WaterCp * (t - PhysicsData.ReferenceTemperature) + PhysicsData.FusionHeat);
                    QueueNitrogenTransfer(water>0?a:b,water>0?b:a,Math.Abs(water));
                    deltaWater[a] -= water; deltaWater[b] += water;
                    deltaEnergy[a] -= energy; deltaEnergy[b] += energy;
                    deltaEnergy[water >= 0 ? b : a] -= water * Gravity * CellSize * faceDY[f];
                }
            }
            for (int i = 0; i < Cells.Length; i++)
            {
                if ((++sliceCounter & 127) == 0) yield return 0;

                Cells[i].Energy += deltaEnergy[i] + flow.Kinetic[i]; Cells[i].LiquidMass += deltaWater[i];Cells[i].DissolvedNitrogen+=deltaDissolvedNitrogen[i];Cells[i].DissolvedAmmonia+=deltaDissolvedAmmonia[i];Cells[i].DissolvedCO2=Math.Max(0,Cells[i].DissolvedCO2+deltaDissolvedCO2[i]);
                for (int s = 0; s < PhysicsData.GasCount; s++) { if ((++sliceCounter & 127) == 0) yield return 0; Cells[i].Moles[s] += deltaGas[i * PhysicsData.GasCount + s]; }
                flow.RefreshCell(i);
                Cells[i].Energy -= flow.Kinetic[i];
                Cells[i].ResolveTemperature();
            }
        
        }
        private IEnumerable<int> GameplayCouplingSlices(double dt)
        {
            WorkPhase = "Heat exchange";
            // Pairwise exponential heat exchange: bounded, conservative, no explicit
            // heat CFL restriction on the pressure solver. Reverse sweep reduces bias.
            for (int sweep=0;sweep<2;sweep++) for(int n=0;n<faceA.Length;n++)
            {
                if ((n & 63)==0) yield return 0;
                int f=sweep==0?n:faceA.Length-1-n, a=faceA[f], b=faceB[f];
                CellState ca=Cells[a], cb=Cells[b];
                if(BuoyancyEnabled && faceDY[f]>0)MixNarrowShaft(f,a,b,dt*.5);
                double cA=ca.HeatCapacity,cB=cb.HeatCapacity;
                if(cA<=1e-20 || cB<=1e-20) continue;
                double ka=ca.Conductivity(CellVolume),kb=cb.Conductivity(CellVolume);
                double g=ka>0 && kb>0 ? 2*ka*kb/(ka+kb)*CellSize : 0;
                bool insulated=Insulates(ca.Solid) || Insulates(cb.Solid);
                bool magmaWater=(ca.LooseMaterial && ca.MeltFraction>0 && (cb.BulkWater>0 || cb.IceMass>0)) ||
                    (cb.LooseMaterial && cb.MeltFraction>0 && (ca.BulkWater>0 || ca.IceMass>0));
                if(magmaWater && !ClosedHatchFace(f))
                {
                    var wet=ca.LooseMaterial?cb:ca;
                    double coverage=Math.Min(1,4*(wet.BulkWater/PhysicsData.WaterDensity+wet.IceMass/PhysicsData.IceDensity)/CellVolume);
                    g=Math.Max(g,coverage/(1/cA+1/cB)/Math.Max(.05,ContactTime));
                }
                else if(ca.IsSolid && cb.IsSolid && !insulated) g*=SolidConductionMultiplier;
                else if(ca.IsSolid != cb.IsSolid && !insulated)
                {
                    CellState fluid=ca.IsSolid?cb:ca;
                    // Only ordinary surfaces get accelerated contact; insulation uses material conductivity.
                    g=Math.Max(g*8,fluid.HeatCapacity/Math.Max(0.01,ContactTime));
                }
                else if(!ca.IsSolid && !cb.IsSolid)
                {
                    g*=4;
                    if(faceDY[f]>0 && ca.BulkWater>.005*PhysicsData.WaterDensity*CellVolume &&
                        cb.AllowsRoomAirflow(CellVolume) && !ClosedHatchFace(f))
                        g=Math.Max(g,5*CellSize*CellSize);
                    double wetA=ca.BulkWater/(PhysicsData.WaterDensity*CellVolume),wetB=cb.BulkWater/(PhysicsData.WaterDensity*CellVolume);
                    if(wetA>.001 && wetB>.001 && !ClosedHatchFace(f)){bool sideways=faceDY[f]==0;bool overturn=!sideways && ca.Temperature>cb.Temperature;if(sideways || overturn)g=Math.Max(g,(1/(1/cA+1/cB))/.5*Math.Min(1,Math.Min(wetA,wetB)*4));}
                }
                double inverse=1/cA+1/cB;
                double q=(cb.Temperature-ca.Temperature)/inverse*(1-Math.Exp(-g*inverse*dt*0.5));
                ca.Energy+=q;cb.Energy-=q;ca.ResolveTemperature();cb.ResolveTemperature();
            }
            WorkPhase = "Water flow and hydraulic head";
            foreach(int slice in CellularWaterSlices())yield return slice;
            foreach(int slice in WaterPressureSlices())yield return slice;
        }
        // Represent unresolved rising and sinking parcels across the same face.
        private void MixNarrowShaft(int face,int lower,int upper,double dt)
        {
            var a=Cells[lower];var b=Cells[upper];
            if(Gravity<=0 || a.IsSolid || b.IsSolid || ClosedHatchFace(face) ||
                a.LooseMaterial || b.LooseMaterial) return;
            double va=a.GasVolume(CellVolume),vb=b.GasVolume(CellVolume);
            if(Math.Min(va,vb)<.9*CellVolume)return;
            for(int direction=0;direction<2;direction++)
            {
                int l=PipeNeighbour(lower,direction),u=PipeNeighbour(upper,direction);
                if(l>=0 && u>=0 && !Cells[l].IsSolid && !Cells[u].IsSolid)return;
            }
            double lowerDensity=a.GasMass/va,upperDensity=b.GasMass/vb;
            if(lowerDensity<1e-5 || upperDensity<=lowerDensity)return;
            double speed=Math.Max(Math.Abs(velocityX[lower])+Math.Abs(velocityY[lower]),
                Math.Abs(velocityX[upper])+Math.Abs(velocityY[upper]));
            double calm=PhysicsData.Clamp(1-speed/.25,0,1);
            if(calm<=0)return;
            double turnover=.25*Math.Sqrt(Gravity*(upperDensity-lowerDensity)/(upperDensity*CellSize))*calm;
            double parcel=Math.Min(va,vb)*Math.Min(.15,turnover*dt);
            double energy=0;
            for(int g=0;g<PhysicsData.GasCount;g++)
            {
                double up=a.Moles[g]*parcel/va,down=b.Moles[g]*parcel/vb;
                a.Moles[g]+=down-up;b.Moles[g]+=up-down;
                energy+=down*GasThermalMole(b,g)-up*GasThermalMole(a,g);
            }
            a.Energy+=energy+(upperDensity-lowerDensity)*parcel*Gravity*CellSize;
            b.Energy-=energy;
            RefreshFluid(a,lower);RefreshFluid(b,upper);
        }
        private void PumpGas(double dt)
        {
            foreach(AirMover m in AirMovers)
            {
                if(m.IsHatch || !m.SealedMachine)continue;
                m.LastElectricalWatts=m.LastVolumeFlow=0;
                bool generating=m.Mode==AirMoverMode.ExpansionGenerator;
                if(WiringEnabled && PowerNode(m)<0)continue;
                if(!m.Enabled || m.Integrity<=0)continue;
                int a=Index(m.X,m.Y),b=a+(m.Vertical?Width:1),source=(m.PressureRisePa>=0)!=generating?a:b,target=source==a?b:a;
                CellState s=Cells[source],t=Cells[target];if(!s.AllowsRoomAirflow(CellVolume) || !t.AllowsRoomAirflow(CellVolume) || s.GasMoles<1e-15)continue;
                double ps=s.Pressure(CellVolume),pt=t.Pressure(CellVolume),head=Math.Abs(m.PressureRisePa);
                if(generating ? ps<=pt : pt-ps>=head || head<=0)continue;
                double volume=s.GasVolume(CellVolume);
                double fraction=Math.Min(.1,Math.Max(0,m.VolumePerSecond)*dt/volume);
                if(!generating)fraction*=Math.Max(0,1-Math.Max(0,pt-ps)/head);
                double efficiency=PhysicsData.Clamp(m.Efficiency,.01,1);
                double work=0;
                if(generating)
                {
                    // Ideal-mixture expansion work, limited to the swept parcel.
                    double cp=0;
                    for(int k=0;k<PhysicsData.GasCount;k++)cp+=s.Moles[k]*(PhysicsData.MolarCv[k]+PhysicsData.R);
                    double exponent=s.GasMoles*PhysicsData.R/cp;
                    work=-fraction*cp*s.Temperature*(1-Math.Pow(Math.Max(1,pt)/Math.Max(1,ps),exponent))*efficiency;
                    work=Math.Max(work,-fraction*(cp-s.GasMoles*PhysicsData.R)*Math.Max(0,s.Temperature-1));
                }
                else
                {
                    work=s.GasMoles*fraction*PhysicsData.R*s.Temperature*Math.Log(1+Math.Max(0,pt-ps)/Math.Max(1,ps))/efficiency;
                    if(WiringEnabled)
                    {
                        double drawn=DrawElectricity(m,work);
                        if(work>0)fraction*=drawn/work;
                        work=drawn;
                    }
                }
                double energy=0,mass=0;
                m.LastVolumeFlow=(source==a?1:-1)*volume*fraction/dt;
                double specificK=flow.Kinetic[source]/Math.Max(1e-30,s.GasMass);
                for(int k=0;k<PhysicsData.GasCount;k++)
                {double n=s.Moles[k]*fraction,kg=n*PhysicsData.MolarMass[k];mass+=kg;energy+=n*PhysicsData.MolarCv[k]*(s.Temperature-PhysicsData.ReferenceTemperature)+kg*specificK;if(k==4)energy+=kg*(PhysicsData.FusionHeat+PhysicsData.VaporizationHeat);s.Moles[k]-=n;t.Moles[k]+=n;}
                double fog=s.FogMass*fraction;MoveDissolvedNitrogen(s,t,fog,s.LiquidMass,source/Width,target/Width);s.LiquidMass-=fog;t.LiquidMass+=fog;mass+=fog;energy+=fog*(PhysicsData.WaterCp*(s.Temperature-PhysicsData.ReferenceTemperature)+PhysicsData.FusionHeat);
                s.Energy-=energy;t.Energy+=energy+work-mass*Gravity*CellSize*(target/Width-source/Width);
                s.Energy-=flow.RefreshCell(source);t.Energy-=flow.RefreshCell(target);s.ResolveTemperature();t.ResolveTemperature();
                if(!WiringEnabled)ExportedElectricity-=work;
                else if(generating)StoreElectricity(m,-work);
                m.LastElectricalWatts=-work/dt;lastAirPower+=m.LastElectricalWatts;
            }
        }
        internal void PrepareAirMovers()
        {
            if(edgeMovers==null)edgeMovers=new AirMover[faceA.Length];Array.Clear(edgeMovers,0,edgeMovers.Length);
            foreach(AirMover mover in AirMovers)
            {
                mover.RecoveredWork=0;mover.LastElectricalWatts=0;
                mover.PressureRisePa=PhysicsData.Clamp(mover.PressureRisePa,-mover.HeadLimit,mover.HeadLimit);
                int a=Index(mover.X,mover.Y),b=a+(mover.Vertical?Width:1);
                int f=mover.Vertical?topFaceIndex[a]:rightFaceIndex[a];
                mover.TerminalCurrent=!mover.IsHatch && mover.Enabled && mover.Integrity>0 && WiringEnabled && PowerNode(mover)>=0 && f>=0?(flow.Velocity[f]*flow.OpenArea(f)*24-mover.TerminalPolarity*mover.FanVoltage(DeviceVoltage(mover)))*.05:0;
                mover.ElectricalScale=WiringEnabled && mover.Mode!=AirMoverMode.Turbine?Math.Min(1,DeviceJoules(mover)/Math.Max(1e-9,Math.Abs(mover.PressureRisePa)*mover.VolumePerSecond*MaximumStep/Math.Max(.01,mover.Efficiency)*Math.Max(1,AirMovers.Count))):1;
                if(f>=0)edgeMovers[f]=mover;
                if(mover.Airlock)edgeMovers[rightFaceIndex[a+Width]]=mover;
            }
        }
        internal AirMover EdgeMover(int face){return edgeMovers==null?null:edgeMovers[face];}
        public double DrinkWater(int index,double amount)
        {
            CellState c=Cells[index];amount=Math.Min(Math.Max(0,amount),c.BulkWater);
            double energy=amount*(PhysicsData.WaterCp*(c.Temperature-PhysicsData.ReferenceTemperature)+PhysicsData.FusionHeat);
            if(c.Solid==SolidKind.None && c.CryogenicMoles==null && c.GasMass==0 && c.IceMass==0 && c.LiquidMass>0)energy=(c.Energy-(c.DissolvedNitrogen*PhysicsData.NitrogenCp+c.DissolvedAmmonia*PhysicsData.AmmoniaCp+c.SaltHeatCapacity+c.DissolvedCO2HeatCapacity)*(c.Temperature-PhysicsData.ReferenceTemperature))*(amount/c.LiquidMass);
            double fraction=amount/Math.Max(1e-12,c.LiquidMass),ammonia=c.DissolvedAmmonia*fraction;double nitrogen=c.DissolvedNitrogen*fraction;c.DissolvedAmmonia-=ammonia;energy+=ammonia*PhysicsData.AmmoniaCp*(c.Temperature-PhysicsData.ReferenceTemperature);c.DissolvedNitrogen-=nitrogen;energy+=nitrogen*PhysicsData.NitrogenCp*(c.Temperature-PhysicsData.ReferenceTemperature);c.LiquidMass-=amount;c.Energy-=energy;c.ResolveTemperature();EditedMass-=amount+NutrientMass(nitrogen)+ammonia;ExternalHeat-=energy+(nitrogen+ammonia/NutrientMassFactor)*NutrientChemicalPerKg+(amount+NutrientMass(nitrogen)+ammonia)*Gravity*CellSize*(index/Width);return nitrogen+ammonia/NutrientMassFactor;
        }
        public double ApplyBiology(int index,double oxygen,double water,double heat,double liquidSweat=0,Colonist source=null,double suitOxygen=0)
        {
            CellState c=Cells[index];double before=c.TotalMass;
            double bodyTemperature=source?.CoreTemperature ?? 310.15;
            double q=heat+liquidSweat*(PhysicsData.WaterCp*(bodyTemperature-PhysicsData.ReferenceTemperature)+PhysicsData.FusionHeat)-(oxygen-suitOxygen)*PhysicsData.MolarCv[0]*(c.Temperature-PhysicsData.ReferenceTemperature)
                +oxygen/.925*PhysicsData.MolarCv[3]*(bodyTemperature-PhysicsData.ReferenceTemperature)
                +water*(PhysicsData.MolarCv[4]/PhysicsData.WaterMolarMass*(bodyTemperature-PhysicsData.ReferenceTemperature)+PhysicsData.FusionHeat+PhysicsData.VaporizationHeat);
            c.LiquidMass+=liquidSweat;
            c.Moles[0]-=oxygen-suitOxygen;c.Moles[3]+=oxygen/.925;c.Moles[4]+=water/PhysicsData.WaterMolarMass;c.Energy+=q;
            c.Energy-=flow.RefreshCell(index);c.ResolveTemperature();
            double mass=c.TotalMass-before,spentMass=suitOxygen*PhysicsData.MolarMass[0];
            EditedMass+=mass-spentMass;
            ExternalHeat+=(source==null?q:0)+Gravity*CellSize*(mass*(index/Width)-spentMass*(source?.Y??0));
            return q;
        }
        private double WaterHead(int i)
        {
            CellState c=Cells[i];double fill=(c.LiquidMass/PhysicsData.WaterDensity+c.IceMass/PhysicsData.IceDensity+c.MineralVolume+c.CarbonateVolume)/CellVolume;
            int above=i+Width;
            double p=fill>.99 && above<Cells.Length && !Cells[above].IsSolid ? Cells[above].Pressure(CellVolume):c.Pressure(CellVolume);
            return i/Width+fill+p/Math.Max(1e-9,PhysicsData.WaterDensity*Gravity*CellSize);
        }
        private IEnumerable<int> WaterPressureSlices()
        {
            if(Gravity<=0)yield break;
            if(waterVisit==null){waterVisit=new int[Cells.Length];waterQueue=new int[Cells.Length];}
            Array.Clear(waterVisit,0,waterVisit.Length);
            int tag=0;
            for(int seed=0;seed<Cells.Length;seed++)
            {
                if((seed&127)==0)yield return 0;
                if(waterVisit[seed]!=0 || !CanReceiveFreeWater(seed) || Cells[seed].BulkWater<1e-6)continue;
                int count=1;waterQueue[0]=seed;waterVisit[seed]=++tag;
                for(int read=0;read<count;read++)
                {
                    if((read&127)==0)yield return 0;
                    int i=waterQueue[read];
                    for(int direction=0;direction<4;direction++)
                    {
                        int j=direction==0?i-Width:direction==1?i+Width:direction==2?i-1:i+1;
                        if(j<0 || j>=Cells.Length || (direction>=2 && j/Width!=i/Width))continue;
                        if(!HatchBetween(i%Width,i/Width,j%Width,j/Width) && waterVisit[j]==0 && CanReceiveFreeWater(j) && Cells[j].BulkWater>=1e-6)
                        {waterVisit[j]=tag;waterQueue[count++]=j;}
                    }
                }
                // Relax differences in hydraulic head between connected surfaces.
                // Bounded exchanges approximate communicating vessels, not waves.
                for(int trial=0;trial<(LiquidTransferFraction<1?4:16);trial++)
                {
                    yield return 0;
                    int high=-1,low=-1,receiver=-1;double max=double.NegativeInfinity,min=double.PositiveInfinity;
                    for(int k=0;k<count;k++)
                    {
                        if((k&127)==0)yield return 0;
                        int i=waterQueue[k],above=i+Width;
                        if(Cells[i].BulkWater<1e-6 || (above<Cells.Length && !HatchBetween(i%Width,i/Width,above%Width,above/Width) && waterVisit[above]==tag && Cells[above].BulkWater>=1e-6))continue;
                        while(above<Cells.Length && !HatchBetween(i%Width,i/Width,above%Width,above/Width) && CanReceiveFreeWater(above) && Cells[above].BulkWater>=1e-6)
                        {i=above;above+=Width;}
                        int target=Cells[i].LiquidMass<Cells[i].WaterCapacity(CellVolume)-1e-8?i:above;
                        double head=WaterHead(i);
                        if(head>max){max=head;high=i;}
                        if(target<Cells.Length && (target==i || !HatchBetween(i%Width,i/Width,target%Width,target/Width)) && CanReceiveFreeWater(target) && head<min){min=head;low=i;receiver=target;}
                    }
                    if(high<0 || low<0 || high==low || max-min<(LiquidTransferFraction<1?.02:1e-4))break;
                    double amount=Math.Min(Cells[high].BulkWater*.25,(max-min)*CellVolume*PhysicsData.WaterDensity*.25);
                    if(Cells[receiver].WaterCapacity(CellVolume)-Cells[receiver].LiquidMass<1e-10)break;
                    MoveWater(high,receiver,amount);
                }
            }
        }
        private bool CanReceiveFreeWater(int index)
        {
            var cell=Cells[index];
            if(cell.IsSolid || MobileMelt(cell))return false;
            // Leave a downward opening for the denser melt before water can
            // reach around it sideways or through a communicating reservoir.
            int above=index+Width;
            return Gravity<=0 || above>=Cells.Length || !MobileMelt(Cells[above]) ||
                !MeltCanDrain(above,Cells[above].Solid);
        }
        private bool CanDrain(int i)
        {
            return i>=Width && !HatchBetween(i%Width,i/Width,i%Width,i/Width-1) && CanReceiveFreeWater(i-Width) &&
                Cells[i-Width].WaterCapacity(CellVolume)-Cells[i-Width].LiquidMass>CellVolume*PhysicsData.WaterDensity*1e-6;
        }
        private void DisplaceGas(int liquidSource,int liquidTarget,double volume)
        {
            var from=Cells[liquidTarget];var to=Cells[liquidSource];
            double fraction=Math.Min(1,volume/from.GasVolume(CellVolume));
            double heat=0,mass=0;
            for(int species=0;species<PhysicsData.GasCount;species++)
            {
                double moved=from.Moles[species]*fraction;
                heat+=moved*GasThermalMole(from,species);
                mass+=moved*PhysicsData.MolarMass[species];
                from.Moles[species]-=moved;to.Moles[species]+=moved;
            }
            from.Energy-=heat;
            to.Energy+=heat-mass*Gravity*CellSize*(liquidSource/Width-liquidTarget/Width);
        }
        private void MoveWater(int source,int target,double amount,bool buoyantSwap=false)
        {
            if(!CanReceiveFreeWater(target))return;
            CellState a=Cells[source],b=Cells[target];
            amount=Math.Min(Math.Max(0,amount),Math.Min(a.BulkWater,Math.Max(0,b.WaterCapacity(CellVolume)-b.LiquidMass)));
            if(!buoyantSwap && LiquidTransferFraction<1 && waterBudget!=null)
            {
                amount=Math.Min(amount,Math.Min(waterBudget[source],waterBudget[target]));
                // Never evacuate all gas or all liquid in one damped exchange.
                amount=Math.Min(amount,Math.Min(a.BulkWater*.5,(b.WaterCapacity(CellVolume)-b.LiquidMass)*.5));
            }
            if(!(amount>1e-15) || !PhysicsData.Finite(amount))return;
            if(!buoyantSwap && LiquidTransferFraction<1 && waterBudget!=null){waterBudget[source]-=amount;waterBudget[target]-=amount;}
            double energy=amount*(PhysicsData.WaterCp*(a.Temperature-PhysicsData.ReferenceTemperature)+PhysicsData.FusionHeat);
            if(a.Solid==SolidKind.None && a.CryogenicMoles==null && a.GasMass==0 && a.IceMass==0 && a.LiquidMass>0)energy=(a.Energy-a.DissolvedNitrogen*DissolvedNitrogenSpecific(a)-a.DissolvedAmmonia*DissolvedAmmoniaSpecific(a)-a.AmmoniumCarbonate*CarbonateSpecific(a)-a.DissolvedCO2*DissolvedCO2Specific(a))*(amount/a.LiquidMass);
            DisplaceGas(source,target,amount/PhysicsData.WaterDensity);
            MoveDissolvedNitrogen(a,b,amount,a.LiquidMass,source/Width,target/Width);
            double collected=Math.Min(amount,a.CollectedWater);a.CollectedWater-=collected;b.CollectedWater+=collected;a.LiquidMass-=amount;b.LiquidMass+=amount;a.Energy-=energy;b.Energy+=energy;
            b.Energy-=amount*Gravity*CellSize*((target/Width)-(source/Width));
            a.Energy-=flow.RefreshCell(source);b.Energy-=flow.RefreshCell(target);
            if(target/Width<source/Width){a.FallingWaterMass=Math.Max(a.FallingWaterMass,amount);}
            a.ResolveTemperature();b.ResolveTemperature();
        }
        private IEnumerable<int> CellularWaterSlices()
        {
            int spillTransfers=0;
            if(waterBudget==null)waterBudget=new double[Cells.Length];
            for(int i=0;i<Cells.Length;i++){if((i&127)==0)yield return 0;Cells[i].FallingWaterMass=0;waterBudget[i]=CellVolume*PhysicsData.WaterDensity*PhysicsData.Clamp(LiquidTransferFraction,.01,1);}
            // Top-down scan lets falling water cascade to the lowest available cell
            // during one update. Only supported rows spread sideways.
            for(int pass=0;pass<2;pass++)
            {
                for(int y=Height-1;y>0;y--) for(int x=0;x<Width;x++)
                {
                    int i=Index(x,y);if((i&127)==0)yield return 0;
                    if(!Cells[i].IsSolid && CanDrain(i))MoveWater(i,i-Width,Cells[i].BulkWater);
                }
                for(int y=0;y<Height;y++)
                {
                    yield return 0;
                    int x=0;
                    while(x<Width)
                    {
                        int start=x;
                        while(x<Width && (x==start || !HatchBetween(x-1,y,x,y)) && CanReceiveFreeWater(Index(x,y)) && !CanDrain(Index(x,y)))x++;
                        int end=x;
                        if(end-start>1)
                        {
                            double sum=0;for(int k=start;k<end;k++)sum+=Cells[Index(k,y)].BulkWater;
                            double average=sum/(end-start);
                            // Sweep donors and receivers once: O(row length), no
                            // diffusion-like settling delay across a long basin.
                            int donor=start,receiver=start;
                            while(donor<end && receiver<end)
                            {
                                int a=Index(donor,y),b=Index(receiver,y);
                                double surplus=Cells[a].BulkWater-average;
                                double need=Math.Min(average-Cells[b].BulkWater,Cells[b].WaterCapacity(CellVolume)-Cells[b].LiquidMass);
                                if(!(surplus>1e-10)){donor++;continue;}
                                if(!(need>1e-10)){receiver++;continue;}
                                MoveWater(a,b,Math.Min(surplus,need));
                                // Phase changes and displaced fog can shift the level after
                                // transfer. Revisit it on the next sweep, never in this pair.
                                if(LiquidTransferFraction<1 || surplus<=need)donor++;
                                if(LiquidTransferFraction<1 || need<=surplus)receiver++;
                            }
                        }
                        // Supported water must be able to spill into an adjacent
                        // unsupported cell; falling cells themselves never spread.
                        int edge=-1;
                        if(start>0 && !HatchBetween(start-1,y,start,y) && CanReceiveFreeWater(Index(start-1,y)) && CanDrain(Index(start-1,y)))edge=Index(start-1,y);
                        if(end<Width && end>start && !HatchBetween(end-1,y,end,y) && CanReceiveFreeWater(Index(end,y)) && CanDrain(Index(end,y)))edge=Index(end,y);
                        if(edge>=0) for(int k=start;k<end;k++)
                        {
                            int donor=Index(k,y);
                            MoveWater(donor,edge,Cells[donor].BulkWater);
                            int falling=edge;
                            while(CanDrain(falling) && Cells[falling].BulkWater>1e-15)
                            {
                                if((++spillTransfers&63)==0)yield return 0;
                                MoveWater(falling,falling-Width,Cells[falling].BulkWater);
                                falling-=Width;
                            }
                        }
                        x=Math.Max(x,start+1);
                    }
                }
            }
        }
        private double[] deviceStepPower=Array.Empty<double>(),deviceStepProduction=Array.Empty<double>();
        private System.Collections.Generic.IEnumerable<int> StepDeviceIntervals(double dt)
        {
            int steps=PoweredSubsteps(dt);
            double interval=dt/steps,netPower=0;
            LastDeviceInterval=interval;
            // Smooth voltage-dependent loads and pipe transfers on the electrical
            // clock. Passive processes can integrate a longer physical interval.
            const double passiveStepLimit=.05;
            int passiveSteps=Math.Min(steps,(int)Math.Ceiling(dt/passiveStepLimit));
            int passiveStep=0,nextPassive=0;
            LastPassiveInterval=Math.Ceiling((double)steps/passiveSteps)*interval;
            industrialFeedReady=false;
            foreach(var battery in Devices)if(battery.Kind==DeviceKind.Battery)
            {battery.LastPower=0;battery.BatteryHeatingWatts=0;}
            if(steps>1)
            {
                if(deviceStepPower.Length<Devices.Count)
                {deviceStepPower=new double[Devices.Count];deviceStepProduction=new double[Devices.Count];}
                else
                {Array.Clear(deviceStepPower,0,Devices.Count);Array.Clear(deviceStepProduction,0,Devices.Count);}
            }
            for(int step=0;step<steps;step++)
            {
                WorkPhase = "Electricity solver";
                RegulateBatteries(interval*.5,dt);
                RelaxWireLinks(interval*.5);
                WorkPhase = "Machine processes";
                double passiveInterval=0;
                if(step==nextPassive)
                {
                    nextPassive=++passiveStep*steps/passiveSteps;
                    passiveInterval=(nextPassive-step)*interval;
                    if(steps>1)
                        foreach(int slice in ApplyDevicesSlices(passiveInterval,true))yield return slice;
                }
                foreach(int slice in ApplyDevicesSlices(interval,steps==1?(bool?)null:false))yield return slice;
                StepIndustry(interval);
                if(passiveInterval>0)StepSanitation(passiveInterval);
                StepAlgae(interval);
                WorkPhase = "Electricity solver";
                RegulateBatteries(interval*.5,dt);
                RelaxWireLinks(interval*.5);
                WorkPhase = "Machine processes";
                netPower+=LastElectricalPower/steps;
                if(steps==1)continue;
                for(int i=0;i<Devices.Count;i++)
                {
                    if(Devices[i].Kind==DeviceKind.Battery)continue;
                    deviceStepPower[i]+=Devices[i].LastPower/steps;
                    deviceStepProduction[i]+=Devices[i].LastProduction/steps;
                }
                yield return 0;
            }
            if(steps>1)
                for(int i=0;i<Devices.Count;i++)
                {
                    if(Devices[i].Kind==DeviceKind.Battery)continue;
                    Devices[i].LastPower=deviceStepPower[i];
                    Devices[i].LastProduction=deviceStepProduction[i];
                }
            LastElectricalPower=netPower;
        }

        private void ApplyDevices(double dt)
        { foreach(int slice in ApplyDevicesSlices(dt,null)) { } }
        private System.Collections.Generic.IEnumerable<int> ApplyDevicesSlices(double dt,bool? passive)
        {
            int sliceCounter = 0;
            if(passive!=true)LastElectricalPower = lastAirPower;
            for (int i = 0; i < Devices.Count; i++)
            {
                if ((++sliceCounter & 127) == 0) yield return 0;

                SimulationDevice d = Devices[i];
                bool passiveDevice=d.Kind==DeviceKind.Scrubber || d.Kind==DeviceKind.HeatSource;
                if(passive.HasValue && passive.Value!=passiveDevice)continue;
                if(d.Kind!=DeviceKind.Battery)d.LastPower=0;
                d.LastHeatFlow=0;
                if (!Contains(d.X, d.Y) || (!d.Enabled || d.Integrity<=0) && !(d.Kind==DeviceKind.HeatSource && d.Integrity<=0)) continue;
                CellState c = d.Kind==DeviceKind.Scrubber || d.Kind==DeviceKind.HeatSource && d.CartridgeBody!=null ?
                    d.CartridgeBody:At(d.X,d.Y);
                if(d.Kind==DeviceKind.Heater || d.Kind==DeviceKind.Dehumidifier)
                {
                    if(c.IsSolid || c.HeatCapacity<=1e-9)continue;
                    double requested=d.MaximumPower*dt;
                    double excess=0;
                    if(d.Kind==DeviceKind.Dehumidifier)
                    {
                        excess=Math.Max(0,c.Moles[4]-d.HumidityTarget/100*PhysicsData.SaturationPressure(c.Temperature)*c.GasVolume(CellVolume)/(PhysicsData.R*c.Temperature));
                        requested=Math.Min(requested,Math.Min(excess*PhysicsData.WaterMolarMass,Math.Max(0,c.WaterCapacity(CellVolume)-c.LiquidMass))*PhysicsData.VaporizationHeat/d.DryingCOP);
                    }
                    double work=WiringEnabled && d.Kind==DeviceKind.Heater?DrawWireHeater(d,dt):DrawElectricity(d,Math.Max(0,requested));
                    if(!WiringEnabled)ExportedElectricity-=work;
                    if(d.Kind==DeviceKind.Dehumidifier){double mass=Math.Min(excess*PhysicsData.WaterMolarMass,d.DryingCOP*work/PhysicsData.VaporizationHeat);mass=Math.Min(mass,c.WaterCapacity(CellVolume)-c.LiquidMass);mass=Math.Max(0,mass);c.Moles[4]-=mass/PhysicsData.WaterMolarMass;c.LiquidMass+=mass;c.CollectedWater+=mass;if(d.CartridgeBody!=null){double latent=mass*PhysicsData.VaporizationHeat;c.Energy-=latent;HeatDevice(d,latent);}d.LastHeatFlow=mass/Math.Max(dt,1e-12);}
                    HeatDevice(d,work);c.Energy-=flow.RefreshCell(Index(d.X,d.Y));c.ResolveTemperature();d.LastPower=-work/Math.Max(dt,1e-12);LastElectricalPower+=d.LastPower;continue;
                }
                if(d.Kind==DeviceKind.Scrubber)
                {
                    CellState local=At(d.X,d.Y);if(c==null || local.IsSolid)continue;
                    // Body-to-air exchange is shared by all passable structures.
                    double budget=Math.Max(0,d.ScrubRateKgPerSecond)*dt;
                    for(int direction=0;direction<1 && budget>1e-15;direction++)
                    {
                        int x=d.X,y=d.Y;
                        if(!Contains(x,y))continue;int index=Index(x,y);CellState gas=Cells[index];if(gas.IsSolid)continue;
                        double equilibrium=d.EquilibriumPressure(c.Temperature);
                        double target=equilibrium*gas.GasVolume(CellVolume)/(PhysicsData.R*Math.Max(1,gas.Temperature));
                        double requested=(gas.Moles[3]-target)*PhysicsData.MolarMass[3]*(1-Math.Exp(-dt/1));
                        double mass=PhysicsData.Clamp(requested,-Math.Min(budget,d.CapturedCO2Kg),Math.Min(budget,Math.Max(0,d.ScrubCapacityKg-d.CapturedCO2Kg)));
                        if(mass>0)mass=Math.Min(mass,gas.Moles[3]*PhysicsData.MolarMass[3]*.25);
                        if(mass<0)
                        {
                            double cost=d.BindingEnergyPerKg+PhysicsData.MolarCv[3]/PhysicsData.MolarMass[3]*Math.Max(0,c.Temperature-PhysicsData.ReferenceTemperature);
                            double available=Math.Max(0,c.HeatCapacity*(c.Temperature-1));
                            mass=-Math.Min(-mass,.1*available/Math.Max(1,cost));
                        }
                        if(Math.Abs(mass)<1e-15)continue;
                        double temperature=mass>0?gas.Temperature:c.Temperature;
                        double energy=mass/PhysicsData.MolarMass[3]*PhysicsData.MolarCv[3]*(temperature-PhysicsData.ReferenceTemperature);
                        double kinetic=flow.TotalKinetic;
                        gas.Moles[3]-=mass/PhysicsData.MolarMass[3];gas.Energy-=energy;flow.RefreshCell(index);gas.Energy-=flow.TotalKinetic-kinetic;
                        c.SolidMass+=mass;c.Energy+=energy+mass*Gravity*CellSize*(y-d.Y)+mass*d.BindingEnergyPerKg;
                        d.CapturedCO2Kg+=mass;d.LastHeatFlow+=mass*d.BindingEnergyPerKg/Math.Max(dt,1e-12);budget-=Math.Abs(mass);gas.ResolveTemperature();c.ResolveTemperature();
                    }
                }
                else if (d.Kind == DeviceKind.HeatSource)
                { d.LastHeatFlow=Math.Max(0,d.HeatPower);double q=d.LastHeatFlow*dt;c.Energy+=q;ExternalHeat+=q;c.ResolveTemperature(); }
                else if (d.Kind == DeviceKind.Generator)
                {
                    int dx = d.Horizontal ? 1 : 0, dy = d.Horizontal ? 0 : 1;
                    if (!Contains(d.X - dx, d.Y - dy) || !Contains(d.X + dx, d.Y + dy)) continue;
                    CellState a = At(d.X - dx, d.Y - dy), b = At(d.X + dx, d.Y + dy);
                    RunPeltier(d,a,b,dt);
                }
            }
            if(passive==true)yield break;
            // Reservoirs act last; their supplied/removed heat is explicitly accounted for.
            for (int i = 0; i < Devices.Count; i++)
            {
                if ((++sliceCounter & 127) == 0) yield return 0;

                SimulationDevice d = Devices[i];
                if (!d.Enabled || d.Kind != DeviceKind.Thermostat || !Contains(d.X, d.Y)) continue;
                CellState c = At(d.X, d.Y); double before = c.Energy;
                c.SetTemperature(d.TargetTemperature);
                ExternalHeat += c.Energy - before; d.LastHeatFlow = (c.Energy - before) / dt;
            }
        
        }
        private static bool Insulates(SolidKind kind)=>kind==SolidKind.Insulation || kind==SolidKind.Generator;

        private void RunPeltier(SimulationDevice device,CellState a,CellState b,double dt)
        {
            double ta=a.Temperature,tb=b.Temperature,ca=a.HeatCapacity,cb=b.HeatCapacity;
            device.LastHotTemperature=Math.Max(ta,tb);
            device.LastColdTemperature=Math.Min(ta,tb);
            if(ca<=1e-12 || cb<=1e-12 || dt<=0)return;
            double voltage=WiringEnabled?DeviceVoltage(device)*device.TerminalPolarity:0;
            double emf=Math.Max(.001,device.VoltagePerKelvin)*(ta-tb);
            if(WiringEnabled && Math.Abs(voltage-emf)<1e-9)return;
            bool generate=!WiringEnabled || voltage*(emf-voltage)>0 || voltage==0 && emf!=0;
            if(!generate && voltage==0)return;
            // The electrical polarity sets the pump's destination. Generation
            // always transfers heat from the warmer side to the cooler side.
            bool sourceIsA=generate?ta>=tb:voltage<0;
            CellState source=sourceIsA?a:b,target=sourceIsA?b:a;
            double ts=source.Temperature,tt=target.Temperature;
            double cs=source.HeatCapacity,ct=target.HeatCapacity;
            double entropyMax=Math.Max(0,device.HeatConductance)*dt;
            entropyMax=Math.Min(entropyMax,.15*Math.Min(cs,ct));
            if(!generate && ts>tt)return;
            if(entropyMax<=0)return;

            var cooling=new PeltierReservoir(source);
            var warming=new PeltierReservoir(target);
            double Removed(double entropy)=>-cooling.EnergyChange(-entropy,out _);
            double Added(double entropy)=>warming.EnergyChange(entropy,out _);
            if(generate)
            {
                bool BeforeCrossover(double entropy)
                {
                    cooling.EnergyChange(-entropy,out double sourceTemperature);
                    warming.EnergyChange(entropy,out double targetTemperature);
                    return sourceTemperature>=targetTemperature;
                }
                if(!BeforeCrossover(entropyMax))
                {
                    double min=0,max=entropyMax;
                    for(int n=0;n<44;n++)
                    {
                        double middle=(min+max)*.5;
                        if(BeforeCrossover(middle))min=middle;else max=middle;
                    }
                    entropyMax=min;
                }
            }
            double Work(double entropy)=>generate?Removed(entropy)-Added(entropy):Added(entropy)-Removed(entropy);
            double limit=Math.Min(Math.Max(0,device.MaximumPower)*dt,Work(entropyMax));
            if(limit<=0)return;
            double work;
            if(WiringEnabled)
                work=generate
                    ? CoupleVoltage(device,device.TerminalPolarity*emf,Math.Max(0,device.HeatConductance)/100,dt,limit,0)
                    : -DrawElectricity(device,limit);
            else
            {
                work=limit;
                ExportedElectricity+=work;
            }
            if(work==0)return;
            double low=0,high=entropyMax;
            for(int n=0;n<44;n++)
            {
                double middle=(low+high)*.5;
                if(Work(middle)<Math.Abs(work))low=middle;else high=middle;
            }
            double removal=Removed((low+high)*.5);
            double addition=removal-work;
            source.Energy-=removal;target.Energy+=addition;
            source.ResolveTemperature();target.ResolveTemperature();
            device.LastPower=work/dt;
            device.LastHeatFlow=(sourceIsA?1:-1)*(removal+addition)*.5/dt;
            LastElectricalPower+=device.LastPower;
        }
        // At fixed composition the cell has two sensible-heat branches
        // separated by an isothermal fusion plateau. Integrate dQ = T dS
        // across each branch so latent heat also respects the Carnot relation.
        private readonly struct PeltierReservoir
        {
            private readonly double temperature, energy, melting, meltStart, meltEnd;
            private readonly double solidCapacity, liquidCapacity;

            public PeltierReservoir(CellState cell)
            {
                temperature=cell.Temperature;
                energy=cell.Energy;
                double gasCapacity=cell.DissolvedNitrogen*PhysicsData.NitrogenCp+
                    cell.DissolvedAmmonia*PhysicsData.AmmoniaCp+cell.SaltHeatCapacity+cell.DissolvedCO2HeatCapacity;
                for(int g=0;g<PhysicsData.GasCount;g++)
                    gasCapacity+=cell.Moles[g]*PhysicsData.MolarCv[g];
                double vapor=cell.Moles[4]*PhysicsData.WaterMolarMass*
                    (PhysicsData.FusionHeat+PhysicsData.VaporizationHeat);
                if(cell.Solid==SolidKind.None)
                {
                    double water=cell.LiquidMass+cell.IceMass;
                    melting=PhysicsData.ReferenceTemperature;
                    meltStart=vapor;
                    meltEnd=meltStart+water*PhysicsData.FusionHeat;
                    solidCapacity=gasCapacity+water*PhysicsData.IceCp;
                    liquidCapacity=gasCapacity+water*PhysicsData.WaterCp;
                }
                else
                {
                    var material=PhysicsData.Solids[(int)cell.Solid];
                    solidCapacity=gasCapacity+cell.SolidMass*material.HeatCapacity;
                    melting=material.MeltingPoint;
                    meltStart=vapor+solidCapacity*(melting-PhysicsData.ReferenceTemperature);
                    meltEnd=meltStart+cell.SolidMass*material.FusionHeat;
                    liquidCapacity=meltEnd>meltStart
                        ?gasCapacity+cell.SolidMass*material.LiquidHeatCapacity:solidCapacity;
                }
            }

            public double EnergyChange(double entropy,out double finalTemperature)
            {
                finalTemperature=temperature;
                double currentEnergy=energy;
                if(meltEnd>meltStart)
                {
                    bool heating=entropy>0;
                    double entry=heating?meltStart:meltEnd;
                    double exit=heating?meltEnd:meltStart;
                    if(heating?currentEnergy<entry:currentEnergy>entry)
                    {
                        double capacity=heating?solidCapacity:liquidCapacity;
                        double toMelting=capacity*Math.Log(melting/temperature);
                        if(heating?entropy<=toMelting:entropy>=toMelting)
                            return SensibleHeat(entropy,capacity,ref finalTemperature);
                        entropy-=toMelting;
                        currentEnergy=entry;
                        finalTemperature=melting;
                    }
                    if(heating?currentEnergy<exit:currentEnergy>exit)
                    {
                        double toExit=(exit-currentEnergy)/melting;
                        if(heating?entropy<=toExit:entropy>=toExit)
                            return currentEnergy-energy+entropy*melting;
                        entropy-=toExit;
                        currentEnergy=exit;
                        finalTemperature=melting;
                    }
                    return currentEnergy-energy+
                        SensibleHeat(entropy,heating?liquidCapacity:solidCapacity,ref finalTemperature);
                }
                return SensibleHeat(entropy,solidCapacity,ref finalTemperature);
            }

            private static double SensibleHeat(double entropy,double capacity,ref double temperature)
            {
                double change=temperature*ExponentialIncrement(entropy/capacity);
                temperature+=change;
                return capacity*change;
            }
        }

        private static double ExponentialIncrement(double x)
        {
            return Math.Abs(x)<1e-5?x*(1+x*(.5+x/6)):Math.Exp(x)-1;
        }

        public static bool ValidCell(CellState c)
        {
            if (c == null || c.CryogenicMoles!=null && (c.CryogenicMoles.Length!=PhysicsData.GasCount || c.IsSolid || c.CryogenicMoles[4]!=0 || Array.Exists(c.CryogenicMoles,n=>!PhysicsData.Finite(n) || n<0)) || !c.Minerals.Valid || c.FrozenTile && c.Solid!=SolidKind.None || c.Moles == null || c.Moles.Length != PhysicsData.GasCount ||
                (int)c.Solid < 0 || (int)c.Solid >= PhysicsData.Solids.Length || c.Solid==SolidKind.WaterCargo ||
                c.LooseMaterial && c.Solid==SolidKind.None || !PhysicsData.Finite(c.OreGrade) || c.OreGrade<0 || c.OreGrade>1 || !PhysicsData.Finite(c.Energy) || !PhysicsData.Finite(c.Temperature) || c.Temperature < 0.99 ||
                c.Temperature > 1e7 || !PhysicsData.Finite(c.SolidMass) || c.SolidMass < 0 ||
                !PhysicsData.Finite(c.SnowMass) || c.SnowMass<0 || c.SnowMass>c.IceMass+1e-10 || !PhysicsData.Finite(c.DissolvedCO2) || c.DissolvedCO2<0 || !PhysicsData.Finite(c.AmmoniumCarbonate) || c.AmmoniumCarbonate<0 || !PhysicsData.Finite(c.DissolvedAmmonia) || c.DissolvedAmmonia<0 || !PhysicsData.Finite(c.DissolvedNitrogen) || c.DissolvedNitrogen<0 || !PhysicsData.Finite(c.LiquidMass) || c.LiquidMass < 0 || !PhysicsData.Finite(c.IceMass) || c.IceMass < 0) return false;
            for (int s = 0; s < PhysicsData.GasCount; s++) if (!PhysicsData.Finite(c.Moles[s]) || c.Moles[s] < 0) return false;
            return true;
        }
        private static void UpgradeRtgPower(SimulationDevice d,int version)
        {
            if(d?.Kind==DeviceKind.HeatSource && version<16 &&
                (d.HeatPower==2000 || version<4 && (d.HeatPower==200 || d.HeatPower==1000 || d.HeatPower==1000000)))
                d.HeatPower=DefaultRtgHeatPower;
        }
        public WorldSnapshot Capture()
        {
            if (IsBusy) throw new InvalidOperationException("Capture must wait for the active simulation step.");
            flow.EnsureInitialized();
            WorldSnapshot s = new WorldSnapshot(); s.Version = 19;s.PolymerLedgerIncluded=true;s.LocalGasTimesteps=LocalGasTimesteps;s.LavaFlowRate=LavaFlowRate;s.FoodNitrogen=FoodNitrogen;s.StoredWasteNitrogen=StoredWasteNitrogen;s.NeedsEnabled=NeedsEnabled;s.FoodCarbon=FoodCarbon;s.FoodEnergy=FoodEnergy;s.StoredWasteWater=StoredWasteWater;s.StoredWasteEnergy=StoredWasteEnergy;s.Alerts=Alerts.Copy(); s.GasPipes=CapturePipes(GasPipes);s.LiquidPipes=CapturePipes(LiquidPipes); s.LogicVariables=LogicVariables.ConvertAll(v=>v.Copy()).ToArray();s.NextLogicTime=nextLogicTime; s.Width = Width; s.Height = Height; s.CellSize = CellSize;
            s.Cells = new CellState[Cells.Length]; for (int i = 0; i < Cells.Length; i++) s.Cells[i] = Cells[i].Copy();
            s.AirMovers=AirMovers.ConvertAll(m=>m.Copy()).ToArray();
            s.Ladders=(bool[])Ladders.Clone();s.Platforms=(bool[])Platforms.Clone();s.Stairs=(int[])Stairs.Clone();s.Work=Work.Capture();
            s.Colonists=Colonists.ConvertAll(c=>c.Copy()).ToArray();
            s.Devices = new SimulationDevice[Devices.Count]; for (int i = 0; i < Devices.Count; i++) s.Devices[i] = Devices[i].Copy();
            s.WireSpans=Array.ConvertAll(WireSpans,span=>span?.Copy());s.WireAutoNodes=(bool[])WireAutoNodes.Clone();s.LocalWireCapacitors=true;s.WireFaulted=(bool[])WireFaulted.Clone();s.WireMetal=Array.ConvertAll(WireMetal,metal=>metal?.Copy());s.WireClosedEdges=(int[])WireClosedEdges.Clone();s.WireGauge=(int[])WireGauge.Clone();s.WireHeat=(double[])WireHeat.Clone();s.WireNegative=(bool[])WireNegative.Clone();s.WiringEnabled=WiringEnabled;s.WireStock=WireStock;s.Wires=(bool[])Wires.Clone();s.WireEnergy=(double[])WireEnergy.Clone();
            s.OpenTop=OpenTop;s.EscapedMass=EscapedMass;s.EscapedEnergy=EscapedEnergy;s.RadiatedEnergy=RadiatedEnergy;
            s.Time = Time; s.InitialEnergy = InitialEnergy; s.InitialMass = InitialMass;
            s.ExternalHeat = ExternalHeat; s.EditedEnergy = EditedEnergy; s.EditedMass = EditedMass; s.ExportedElectricity = ExportedElectricity;
            s.GasDiffusivity = GasDiffusivity; s.GasViscosity = GasViscosity;
            s.WaterRelaxationTime = WaterRelaxationTime; s.Gravity = Gravity; s.MaximumStep = MaximumStep;
            s.BuoyancyEnabled = BuoyancyEnabled;
            s.FaceVelocities = (double[])flow.Velocity.Clone(); s.DynamicPressure = (double[])flow.Pressure.Clone();
            return s;
        }
        public static EntropySimulation Restore(WorldSnapshot s)
        {
            if (s == null || (s.Version != 1 && s.Version != 2 && s.Version != 3 && s.Version != 4 && s.Version != 5 && s.Version != 6 && s.Version != 7 && s.Version != 8 && s.Version != 9 && s.Version != 10 && s.Version != 11 && s.Version != 12 && s.Version != 13 && s.Version != 14 && s.Version != 15 && s.Version != 16 && s.Version != 17 && s.Version != 18 && s.Version != 19) || s.Cells == null || s.Cells.Length != (long)s.Width * s.Height ||
                s.Devices == null || s.Devices.Length > s.Cells.Length) throw new ArgumentException("Unsupported or incomplete save.");
            if(s.Version<14)UpgradeGasArrays(s);
            EntropySimulation w = new EntropySimulation(s.Width, s.Height, s.CellSize);w.LocalGasTimesteps=s.Version<15?true:s.LocalGasTimesteps;
            double[] values = { s.Time, s.InitialEnergy, s.InitialMass, s.ExternalHeat, s.EditedEnergy, s.EditedMass,
                s.ExportedElectricity, s.GasDiffusivity, s.GasViscosity, s.WaterRelaxationTime, s.Gravity, s.MaximumStep };
            for (int i = 0; i < values.Length; i++) if (!PhysicsData.Finite(values[i])) throw new ArgumentException("Save contains non-finite values.");
            if (s.Time < 0 || s.InitialMass < 0 || s.GasDiffusivity < 0 || s.GasDiffusivity > 1 ||
                s.GasViscosity < 0 || s.GasViscosity > 1 || s.WaterRelaxationTime < 0.05 || s.Gravity < 0 || s.Gravity > 100 ||
                s.MaximumStep < 0.0001 || s.MaximumStep > 10) throw new ArgumentException("Invalid simulation settings in save.");
            for (int i = 0; i < s.Cells.Length; i++)
            {
                if (!ValidCell(s.Cells[i])) throw new ArgumentException("Invalid cell in save.");
                CellState c = s.Cells[i].Copy();
                // Frozen fluid tiles remain water, ice and potentially trapped
                // gas in the ledger. They block transport but have no solid rock mass.
                if ((c.Solid!=SolidKind.None && !c.LooseMaterial &&
                        (c.SolidMass<=0 || c.GasMoles>0 || c.LiquidMass>0 || c.IceMass>0)) ||
                    (c.Solid==SolidKind.None && c.SolidMass!=0))
                    throw new ArgumentException($"Inconsistent material state at ({i%s.Width}, {i/s.Width}).");
                c.ResolveTemperature(); if (!ValidCell(c)) throw new ArgumentException("Invalid energy in save.");
                w.Cells[i] = c;
            }
            bool[] occupied = new bool[w.Cells.Length];
            for (int i = 0; i < s.Devices.Length; i++)
            {
                SimulationDevice d = s.Devices[i];if(d!=null && d.TerminalPolarity==0){d=d.Copy();d.TerminalPolarity=1;}
                if(d!=null && s.Version<3){d=d.Copy();d.EquilibriumPressure293=10;d.EquilibriumTemperatureCoefficient=12000;}
                if (d == null || !w.Contains(d.X, d.Y) || (int)d.Kind < 1 || ((int)d.Kind > 5 && d.Kind!=DeviceKind.Battery && d.Kind!=DeviceKind.Heater && d.Kind!=DeviceKind.Dehumidifier && d.Kind!=DeviceKind.EnvironmentMonitor && d.Kind!=DeviceKind.Toilet && d.Kind!=DeviceKind.AlgaePlanter && d.Kind!=DeviceKind.FillingStation && d.Kind!=DeviceKind.GearWorkstation && d.Kind!=DeviceKind.RescueRocket && !IsIndustrialDevice(d.Kind)) ||
                    occupied[w.Index(d.X, d.Y)] || (d.Kind!=DeviceKind.Scrubber && d.Kind!=DeviceKind.Heater && d.Kind!=DeviceKind.Dehumidifier && d.Kind!=DeviceKind.EnvironmentMonitor && d.Kind!=DeviceKind.Battery && d.Kind!=DeviceKind.StarterStore && d.Kind!=DeviceKind.Toilet && d.Kind!=DeviceKind.AlgaePlanter && d.Kind!=DeviceKind.FillingStation && d.Kind!=DeviceKind.GearWorkstation && d.Kind!=DeviceKind.RescueRocket && !IsIndustrialDevice(d.Kind) &&
                    !(d.Kind==DeviceKind.HeatSource && d.ThermallyDestroyed && d.CartridgeBody!=null) && !w.At(d.X, d.Y).IsSolid) ||
                    !PhysicsData.Finite(d.ScrubCapacityKg) || d.ScrubCapacityKg<0 || !PhysicsData.Finite(d.CapturedCO2Kg) || d.CapturedCO2Kg<0 || d.CapturedCO2Kg>d.ScrubCapacityKg || !PhysicsData.Finite(d.ScrubRateKgPerSecond) || d.ScrubRateKgPerSecond<0 ||
                    !PhysicsData.Finite(d.HeatPower) || d.HeatPower < 0 || d.HeatPower > 1e7 ||
                    !PhysicsData.Finite(d.TargetTemperature) || d.TargetTemperature < 1 || d.TargetTemperature > 10000 ||
                    !PhysicsData.Finite(d.MaximumPower) || d.MaximumPower < 0 || d.MaximumPower > 1e7 ||
                    !PhysicsData.Finite(d.HeatConductance) || d.HeatConductance < 0 || d.HeatConductance > 1e6 ||
                    !PhysicsData.Finite(d.VoltagePerKelvin) || d.VoltagePerKelvin<0 || d.VoltagePerKelvin>1000 ||
                    !PhysicsData.Finite(d.VoltsPerKilopascal) || d.VoltsPerKilopascal<0 || d.VoltsPerKilopascal>1000 ||
                    !PhysicsData.Finite(d.OutputVoltage) || d.OutputVoltage<0 || d.OutputVoltage>2000 ||
                    !PhysicsData.Finite(d.CarnotFraction) || d.CarnotFraction < 0 || d.CarnotFraction > 1)
                    throw new ArgumentException("Invalid device in save.");
                if(!PhysicsData.Finite(d.EquilibriumPressure293) || d.EquilibriumPressure293<=0 || !PhysicsData.Finite(d.EquilibriumTemperatureCoefficient) || d.EquilibriumTemperatureCoefficient<=0 || d.EquilibriumTemperatureCoefficient>100000)throw new ArgumentException("Invalid sorbent settings");
                if(d.SpareCartridges!=null){if(d.SpareCartridges.Length>16)throw new ArgumentException("Too many cartridges");foreach(double mass in d.SpareCartridges)if(!PhysicsData.Finite(mass) || mass<0)throw new ArgumentException("Invalid cartridge");}
                if(d.CartridgeSlot<0 || d.StoredCO2>(d.CartridgeBody==null?w.At(d.X,d.Y):d.CartridgeBody).SolidMass)throw new ArgumentException("Invalid cartridge contents");
                if(d.Kind==DeviceKind.Battery && d.BatteryCapacity<=0)throw new ArgumentException("Invalid battery capacity");
                if(!PhysicsData.Finite(d.BatteryEnergy) || !PhysicsData.Finite(d.BatteryCapacity) || d.BatteryEnergy<0 || d.BatteryCapacity<d.BatteryEnergy || !PhysicsData.Finite(d.BatteryVoltage) || d.BatteryVoltage<0 || d.BatteryVoltage>10000 || Math.Abs(d.TerminalPolarity)!=1)throw new ArgumentException("Invalid electrical device");
                occupied[w.Index(d.X, d.Y)] = true; SimulationDevice copy=d.Copy();UpgradeFabricator(copy,s.Version);if(!PhysicsData.Finite(copy.RatedInputVoltage) || copy.RatedInputVoltage<0 || copy.RatedInputVoltage>2000)throw new ArgumentException("Invalid appliance voltage rating");if(copy.ConnectionSide<0 || copy.ConnectionSide>5)throw new ArgumentException("Invalid electrical port");ValidateLogic(copy.Logic);if(s.Version<10)copy.HumidityTarget=50;if(!PhysicsData.Finite(copy.HumidityTarget) || copy.HumidityTarget<0 || copy.HumidityTarget>100)throw new ArgumentException("Invalid humidity target");if(s.Version<9)copy.Integrity=1;if(!PhysicsData.Finite(copy.Integrity) || copy.Integrity<0 || copy.Integrity>1)throw new ArgumentException("Invalid equipment integrity");if(copy.Integrity==0)copy.Enabled=false;if(!PhysicsData.Finite(copy.ProcessingRate) || copy.ProcessingRate<0 || copy.ProcessingRate>100 || copy.Recipe<0 || copy.Recipe>(copy.Kind==DeviceKind.Refinery?3:copy.IsFabricator?0:2) || copy.PortMode<0 || copy.PortMode>2)throw new ArgumentException("Invalid processing settings");if(s.Version<6){copy.Enabled=true;copy.DryingCOP=50;}if(s.Version<6 && copy.Kind==DeviceKind.Dehumidifier){copy.DryingCOP=50;if(copy.MaximumPower==400)copy.MaximumPower=1200;}if(!PhysicsData.Finite(copy.DryingCOP) || copy.DryingCOP<1 || copy.DryingCOP>100)throw new ArgumentException("Invalid drying rate");if(s.Version<5 && copy.Kind==DeviceKind.Battery){copy.BatteryCapacity*=10;}if(copy.Kind==DeviceKind.StarterStore)copy.HeatPower=0;UpgradeRtgPower(copy,s.Version);if(copy.ScrubberSettingsVersion==0){if(copy.Kind==DeviceKind.Scrubber && copy.ScrubRateKgPerSecond==.001)copy.ScrubRateKgPerSecond=.01;copy.ScrubberSettingsVersion=1;}if(copy.IsVent && !copy.InlineValve && copy.Integrity<=0)
                {copy.Integrity=1;copy.Enabled=true;copy.PortMode=0;copy.ThermallyDestroyed=false;}
                w.Devices.Add(copy);
            }
            if(s.Ladders!=null){if(s.Ladders.Length!=w.Cells.Length)throw new ArgumentException("Invalid ladders");Array.Copy(s.Ladders,w.Ladders,s.Ladders.Length);}
            if(s.Platforms!=null){if(s.Platforms.Length!=w.Cells.Length)throw new ArgumentException("Invalid platforms");Array.Copy(s.Platforms,w.Platforms,s.Platforms.Length);}
            if(s.Stairs!=null){if(s.Stairs.Length!=w.Cells.Length)throw new ArgumentException("Invalid stairs");for(int i=0;i<s.Stairs.Length;i++){if(Math.Abs(s.Stairs[i])>1)throw new ArgumentException("Invalid stair direction");w.Stairs[i]=s.Stairs[i];}}
            w.Work.Restore(s.Work,s.Version,s.WireFaulted==null);
            if(s.AirMovers!=null)foreach(AirMover m in s.AirMovers)
            {
                if(m==null || !w.Contains(m.X,m.Y) || !w.Contains(m.X+(m.Vertical?0:1),m.Y+(m.Vertical?1:0)) || !PhysicsData.Finite(m.PressureRisePa) || Math.Abs(m.PressureRisePa)>2000000 || !PhysicsData.Finite(m.VolumePerSecond) || m.VolumePerSecond<0 || m.VolumePerSecond>10 || !PhysicsData.Finite(m.Drag) || m.Drag<0 || m.Drag>1000 || !PhysicsData.Finite(m.Efficiency) || m.Efficiency<=0 || m.Efficiency>1 || (int)m.Mode<0 || (int)m.Mode>3)throw new ArgumentException("Invalid air mover in save");
                if(m.Airlock && (!m.IsHatch || m.Vertical || !m.UpperEdge.Valid(w)))
                    throw new ArgumentException("Invalid airlock in save");
                if(w.EdgeBuildingAt(m.Edge)!=null || m.Airlock && w.EdgeBuildingAt(m.UpperEdge)!=null)
                    throw new ArgumentException("Duplicate edge building");
                AirMover restoredMover=m.Copy();if(restoredMover.ConnectionSide<0 || restoredMover.ConnectionSide>5)throw new ArgumentException("Invalid edge electrical port");ValidateLogic(restoredMover.Logic);if(s.Version<9)restoredMover.Integrity=1;if(!PhysicsData.Finite(restoredMover.Integrity) || restoredMover.Integrity<0 || restoredMover.Integrity>1)throw new ArgumentException("Invalid edge integrity");if(restoredMover.Integrity==0){restoredMover.Enabled=false;if(restoredMover.IsHatch)restoredMover.HatchOpen=true;}if(restoredMover.TerminalPolarity==0)restoredMover.TerminalPolarity=1;if(restoredMover.SettingsVersion==0){restoredMover.Enabled=true;if(restoredMover.VolumePerSecond<=0)restoredMover.VolumePerSecond=1;restoredMover.SettingsVersion=1;}
                w.AirMovers.Add(restoredMover);
            }
            double legacyColonistEnergy=0;
            if(s.Colonists!=null)foreach(Colonist c in s.Colonists)
            {
                if(c==null || !w.Contains(c.X,c.Y) || !PhysicsData.Finite(c.Health) || c.Health<0 || c.Health>100 || !PhysicsData.Finite(c.CoreTemperature) || c.CoreTemperature<1 || c.CoreTemperature>1000 || !PhysicsData.Finite(c.BodyWater) || c.BodyWater<0 || !PhysicsData.Finite(c.BodyCarbon) || c.BodyCarbon<0)throw new ArgumentException("Invalid colonist save");
                Colonist restored=c.Copy();if(s.Version<13){restored.BodyNitrogen=.1;restored.BladderNitrogen=restored.BladderWater*.01;}if(!PhysicsData.Finite(restored.BodyNitrogen) || restored.BodyNitrogen<0 || !PhysicsData.Finite(restored.BladderNitrogen) || restored.BladderNitrogen<0)throw new ArgumentException("Invalid colonist nitrogen");if(s.Version<12){restored.FoodReserve=1;restored.Hygiene=1;restored.BladderWater=0;}if(!PhysicsData.Finite(restored.FoodReserve) || restored.FoodReserve<0 || restored.FoodReserve>1 || !PhysicsData.Finite(restored.BladderWater) || restored.BladderWater<0 || restored.BladderWater>.5 || !PhysicsData.Finite(restored.Hygiene) || restored.Hygiene<0 || restored.Hygiene>1)throw new ArgumentException("Invalid colonist needs");if(s.Version<10 && restored.BaselineWaterLoss==.004)restored.BaselineWaterLoss=.0004;if(s.Version<9 && restored.WalkTilesPerSecond==1.5)restored.WalkTilesPerSecond=2.5;
                if(restored.PhysiologyVersion==0){restored.ThermalTimeScale=1200;restored.EvaporationEfficiency=1;restored.AcclimatizationSeconds=1800;restored.PhysiologyVersion=3;}
                if(restored.PhysiologyVersion==1){if(restored.ThermalTimeScale==20)restored.ThermalTimeScale=1200;restored.PhysiologyVersion=3;}
                if(restored.PhysiologyVersion==2){if(restored.ThermalTimeScale==120)restored.ThermalTimeScale=1200;restored.PhysiologyVersion=3;}
                if(restored.PhysiologyVersion<4){restored.AutonomyEnabled=true;restored.MetabolismScale=10;restored.BaselineWaterLoss=.0004;restored.PhysiologyVersion=4;}
                if(restored.PhysiologyVersion<5)
                {
                    if(restored.ThermalTimeScale==1200)restored.ThermalTimeScale=80;
                    restored.PhysiologyVersion=5;
                }
                var background=w.Work.Jobs.Find(j=>j.Background && j.Id==restored.WorkJobId && j.Worker==null);
                if(restored.Cargo!=null)
                {
                    w.Work.ValidateStack(restored.Cargo);
                    if(restored.Cargo.X!=restored.X || restored.Cargo.Y!=restored.Y)
                        throw new ArgumentException("Misplaced carried material");
                    if(background?.Kind!=ColonyJobKind.SupplyRefinery)
                    {w.Work.Drop(restored.Cargo);restored.Cargo=null;}
                }
                if(background!=null)background.Worker=restored;
                else if(restored.WorkJobId!=0){restored.WorkJobId=0;if(!restored.AutomaticOrder && !restored.InterruptWork)restored.HasOrder=false;restored.InterruptWork=false;}
                if(restored.Suit!=null)
                {
                    w.Work.ValidateStack(restored.Suit);
                    if(!ColonyWork.IsBreathingGear(restored.Suit.Equipment) || restored.Suit.X!=restored.X || restored.Suit.Y!=restored.Y)throw new ArgumentException("Invalid worn suit");
                }
                if(!PhysicsData.Finite(restored.EffectiveHeatCapacity) || restored.EffectiveHeatCapacity<=0 || !PhysicsData.Finite(restored.StoredEnergy))throw new ArgumentException("Invalid colonist thermal state");
                if(restored.PhysiologyVersion<6)
                {
                    legacyColonistEnergy+=restored.StoredEnergy;
                    restored.PhysiologyVersion=6;
                }
                if(restored.PhysiologyVersion<7)
                {
                    double oldEnergy=restored.StoredEnergy;
                    if(restored.ThermalTimeScale==80)restored.ThermalTimeScale=Colonist.DefaultThermalTimeScale;
                    legacyColonistEnergy+=restored.StoredEnergy-oldEnergy;
                    restored.PhysiologyVersion=7;
                }
                w.Colonists.Add(restored);
            }
            foreach(var d in w.Devices)if(d.CartridgeBody!=null && (!ValidCell(d.CartridgeBody) || !d.CartridgeBody.IsSolid))throw new ArgumentException("Invalid cartridge body");
            foreach(var d in w.Devices){ValidateCanister(d);ValidateRocket(d);}
            w.DetachScrubbers();w.DetachPassableDevices();
            if(s.Wires!=null){if(s.Wires.Length!=w.Cells.Length || s.WireEnergy==null || s.WireEnergy.Length!=w.Cells.Length || s.WireStock<0)throw new ArgumentException("Invalid wiring");for(int i=0;i<s.WireEnergy.Length;i++)if(!PhysicsData.Finite(s.WireEnergy[i]) || s.WireEnergy[i]<0)throw new ArgumentException("Invalid circuit energy");if(s.WireNegative!=null){if(s.WireNegative.Length!=w.Cells.Length)throw new ArgumentException("Invalid voltage signs");w.WireNegative=(bool[])s.WireNegative.Clone();}w.Wires=(bool[])s.Wires.Clone();w.WireEnergy=(double[])s.WireEnergy.Clone();w.WireStock=s.WireStock;w.WiringEnabled=s.WiringEnabled;}
            w.RestoreWireThermals(s.WireGauge,s.WireHeat);
            if(s.WireMetal!=null)
            {
                if(s.WireMetal.Length!=w.Cells.Length)throw new ArgumentException("Invalid wire materials");
                for(int i=0;i<s.WireMetal.Length;i++)
                {
                    var metal=s.WireMetal[i];
                    if(metal==null)continue;
                    w.Work.ValidateStack(metal);
                    if(!w.Wires[i] || metal.Kind!=SolidKind.Aluminium && metal.Kind!=SolidKind.Iron && metal.Kind!=SolidKind.Copper ||
                        metal.X!=i%w.Width || metal.Y!=i/w.Width || !w.ValidWireMaterials(metal,w.WireGauge[i],true))
                        throw new ArgumentException("Invalid wire metal");
                    w.WireMetal[i]=metal.Copy();
                }
            }
            for(int i=0;i<w.Cells.Length;i++)
                if(w.Wires[i] && w.WireTemperature(i)<1-1e-7)
                    throw new ArgumentException("Invalid wire temperature");
            if(s.WireClosedEdges!=null)
            {
                if(s.WireClosedEdges.Length!=w.Cells.Length || Array.Exists(s.WireClosedEdges,mask=>mask<0 || mask>15))
                    throw new ArgumentException("Invalid wire connections");
                w.WireClosedEdges=(int[])s.WireClosedEdges.Clone();
            }
            if(s.WireFaulted!=null)
            {
                if(s.WireFaulted.Length!=w.Wires.Length)throw new ArgumentException("Invalid wire failure data");
                for(int i=0;i<w.Wires.Length;i++)
                    if(s.WireFaulted[i] && (!w.Wires[i] || w.WireEnergy[i]!=0))throw new ArgumentException("Invalid failed wire");
                w.WireFaulted=(bool[])s.WireFaulted.Clone();
            }
            w.RestoreWireSpans(s.WireSpans,s.WireAutoNodes);
            w.OpenTop=s.OpenTop;w.EscapedMass=s.EscapedMass;w.EscapedEnergy=s.EscapedEnergy;w.RadiatedEnergy=s.RadiatedEnergy;
            if(!PhysicsData.Finite(w.EscapedMass) || w.EscapedMass<0 || !PhysicsData.Finite(w.EscapedEnergy) || !PhysicsData.Finite(w.RadiatedEnergy) || w.RadiatedEnergy<0)throw new ArgumentException("Invalid space budget");
            if(s.Alerts!=null){if(!PhysicsData.Finite(s.Alerts.CO2Percent) || s.Alerts.CO2Percent<=0 || s.Alerts.CO2Percent>100 || !PhysicsData.Finite(s.Alerts.TemperatureC) || s.Alerts.TemperatureC< -273 || s.Alerts.TemperatureC>10000)throw new ArgumentException("Invalid alert settings");w.Alerts=s.Alerts.Copy();}
            w.RestorePipes(s.GasPipes,s.LiquidPipes);w.UpgradePackedControls(s.Version);w.RestoreLogic(s.LogicVariables,s.NextLogicTime);
            w.LavaFlowRate=s.Version<13?.2:s.LavaFlowRate;if(!PhysicsData.Finite(w.LavaFlowRate) || w.LavaFlowRate<0 || w.LavaFlowRate>20)throw new ArgumentException("Invalid lava flow rate");w.FoodNitrogen=s.FoodNitrogen;w.StoredWasteNitrogen=s.StoredWasteNitrogen;w.NeedsEnabled=s.NeedsEnabled;w.FoodCarbon=s.FoodCarbon;w.FoodEnergy=s.FoodEnergy;w.StoredWasteWater=s.StoredWasteWater;w.StoredWasteEnergy=s.StoredWasteEnergy;
            if(!PhysicsData.Finite(w.FoodCarbon) || w.FoodCarbon<0 || !PhysicsData.Finite(w.FoodEnergy) || !PhysicsData.Finite(w.StoredWasteWater) || w.StoredWasteWater<0 || !PhysicsData.Finite(w.StoredWasteEnergy))throw new ArgumentException("Invalid food and sanitation stores");
            w.Time = s.Time; w.InitialEnergy = s.InitialEnergy + legacyColonistEnergy + (s.WireFaulted!=null && s.LocalWireCapacitors?0:w.MigrateWireCapacitance(!s.LocalWireCapacitors)); w.InitialMass = s.InitialMass;
            w.ExternalHeat = s.ExternalHeat; w.EditedEnergy = s.EditedEnergy; w.EditedMass = s.EditedMass;
            w.ExportedElectricity = s.ExportedElectricity; w.GasDiffusivity = s.GasDiffusivity;
            w.GasViscosity = s.Version == 1 ? 0.000015 : s.GasViscosity; w.WaterRelaxationTime = s.WaterRelaxationTime;
            w.Gravity = s.Gravity; w.MaximumStep = Math.Min(0.25, s.MaximumStep);
            w.BuoyancyEnabled = s.Version == 1 || s.BuoyancyEnabled;
            if (s.Version >= 2)
            {
                if (s.FaceVelocities == null || s.FaceVelocities.Length != w.faceA.Length ||
                    s.DynamicPressure == null || s.DynamicPressure.Length != w.Cells.Length)
                    throw new ArgumentException("Missing momentum state in save.");
                for (int i = 0; i < s.FaceVelocities.Length; i++)
                    if (!PhysicsData.Finite(s.FaceVelocities[i]) || Math.Abs(s.FaceVelocities[i]) > 10000)
                        throw new ArgumentException("Invalid velocity in save.");
                for (int i = 0; i < s.DynamicPressure.Length; i++)
                    if (!PhysicsData.Finite(s.DynamicPressure[i]) || Math.Abs(s.DynamicPressure[i]) > 1e16)
                        throw new ArgumentException("Invalid pressure in save.");
                w.flow.LoadState(s.FaceVelocities, s.DynamicPressure);
            }
            if(s.Version<3)foreach(var store in w.Devices)if(store.Kind==DeviceKind.StarterStore && store.HeatPower>0)
            {
                var cell=w.At(store.X,store.Y);
                if(cell.SolidMass-store.StoredCO2>=100)
                {
                    foreach(var kind in new[]{DeviceKind.HeatSource,DeviceKind.Scrubber,DeviceKind.Scrubber})
                    {double mass=kind==DeviceKind.HeatSource?50:10;double energy=cell.Energy*mass/cell.SolidMass;cell.Energy-=energy;cell.SolidMass-=mass;w.Work.Drop(new MaterialStack{Kind=SolidKind.Aluminium,Equipment=kind,X=store.X,Y=store.Y,Mass=mass,Energy=energy});}
                    store.HeatPower=0;cell.ResolveTemperature();
                }
            }
            if(s.Version<3)foreach(var d in w.Devices)if(d.Kind==DeviceKind.Scrubber || d.Kind==DeviceKind.StarterStore)w.InitialEnergy-=d.StoredCO2*d.BindingEnergyPerKg;
            foreach(var p in w.Work.Piles)UpgradeRtgPower(p.PackedDevice,s.Version);
            foreach(var j in w.Work.Jobs)UpgradeRtgPower(j.Delivered?.PackedDevice,s.Version);
            foreach(var c in w.Colonists)UpgradeRtgPower(c.Cargo?.PackedDevice,s.Version);
            if(s.Version<5){foreach(var p in w.Work.Piles)if(p.PackedDevice!=null && p.PackedDevice.Kind==DeviceKind.Battery)p.PackedDevice.BatteryCapacity*=10;foreach(var j in w.Work.Jobs)if(j.Delivered!=null && j.Delivered.PackedDevice!=null && j.Delivered.PackedDevice.Kind==DeviceKind.Battery)j.Delivered.PackedDevice.BatteryCapacity*=10;}
            if(s.Version<7)w.InitialEnergy+=w.ChemicalEnergy;
            if(!s.PolymerLedgerIncluded)w.InitialEnergy+=w.LegacyPolymerEnergy(s.Version<7);
            if(s.Version<14)w.MigrateBiochemistry();
            if(s.Version<12 && w.Devices.Exists(d=>d.Kind==DeviceKind.StarterStore)){w.NeedsEnabled=true;w.FoodCarbon=1;w.FoodEnergy=FoodChemicalPerKg;w.InitialMass+=w.FoodCarbon*FoodBaseMassPerCarbon;w.InitialEnergy+=w.FoodEnergy;}
            w.MigrateNutrients(s.Version);w.ValidateNeeds();w.NormalizeRtgBodies();
            w.MixConduits(true,0,true);
            return w;
        }
    }
    [Serializable]
    public sealed class WorldSnapshot
    {
        public ColonyAlertSettings Alerts;
        public Conduit[] GasPipes,LiquidPipes;
        public LogicVariable[] LogicVariables;public double NextLogicTime;
        public bool LocalWireCapacitors;
        public WireSpan[] WireSpans;public bool[] WireAutoNodes;
        public bool[] WireFaulted;
        public MaterialStack[] WireMetal;public int[] WireGauge,WireClosedEdges;public double[] WireHeat;public bool[] WireNegative;public bool WiringEnabled;public int WireStock;public bool[] Wires;public double[] WireEnergy;
        public bool OpenTop;public double EscapedMass,EscapedEnergy,RadiatedEnergy;
        public double LavaFlowRate,FoodNitrogen,StoredWasteNitrogen;
        public bool LocalGasTimesteps=true;public bool NeedsEnabled;public double FoodCarbon,FoodEnergy,StoredWasteWater,StoredWasteEnergy;
        public int Version, Width, Height;
        public int GuidePage; // Optional HUD bookmark. Zero for older saves.
        public string GuideLesson;
        public bool HasWorldSeed;
        public int WorldSeed;
        public bool PolymerLedgerIncluded;
        public double CellSize, Time, InitialEnergy, InitialMass, ExternalHeat, EditedEnergy, EditedMass, ExportedElectricity;
        public double GasDiffusivity, PressureRelaxationTime, WaterRelaxationTime, Gravity, MaximumStep;
        public bool BuoyantMixing; // Legacy version 1 field.
        public bool BuoyancyEnabled;
        public double GasViscosity;
        public double[] FaceVelocities, DynamicPressure;
        public CellState[] Cells;
        public SimulationDevice[] Devices;
        public Colonist[] Colonists;
        public AirMover[] AirMovers;
        public bool[] Ladders,Platforms;
        public int[] Stairs;
        public ColonyWorkSnapshot Work;
    }
}
