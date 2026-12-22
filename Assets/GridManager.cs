using System;
using System.Collections.Generic;
using System.Text;
using EntropyIncluded;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

public enum SandboxBrush { Inspect, Aluminium, Rock, Insulation, Ice, Water, Air, Vacuum, Oxygen, Hydrogen, Nitrogen, CarbonDioxide, Steam, HeatSource, Generator, Thermostat, Warm, Cool, Scrubber, Fan, Turbine, PressurePump, Ladder, Platform, MineJob, WallJob, LadderJob, PlatformJob, StairsJob, CancelJob, Stairs, RTGJob, ScrubberJob, AluminiumJob, InsulationJob, PeltierJob, AirMoverJob, WireJob, BatteryJob, HeaterJob, DehumidifierJob, MonitorJob, HatchJob, GasPipeJob, LiquidPipeJob, RefineryJob, ElectrolyserJob, FuelCellJob, GasPumpJob, LiquidPumpJob, IronJob, Iron, AluminiumOre, IronOre, GasVentJob, LiquidVentJob, ToiletJob, AlgaePlanterJob, StorageJob, RemoveEquipment, Pan, HaberBoschJob, AmmoniaCatalystJob, GasValve, WaterValve, VoltageRegulatorJob, GasCanisterJob, RecycleJob, EmptyGasCanisterJob, RemoveGasPipeJob, RemoveLiquidPipeJob, RemoveWireJob, CollectWaterJob, DumpWaterJob, AirlockJob, FabricatorJob, ChipFabricatorJob, SelectJobs, SpaceSuitJob, GearWorkstationJob, CylinderMaskJob, RescueRocketJob, AmmoniumCarbonate, FillingStationJob, AddCarbonateJob }
public enum PressureExecution { Auto, CPU, GPU }
public enum SandboxOverlay { Materials, Temperature, Pressure, Flow, Composition, Pipes, Electricity }

public partial class GridManager : MonoBehaviour
{
    public GameObject tilePrefab;
    public ButtonController buttonController;
    public TextMeshProUGUI hoverText;
    public int width = 70, height = 70;
    public bool isPaused = true;
    [Min(0.01f)] public float cellSize = 1f;
    [Min(0)] public float rtgHeatPower = EntropySimulation.DefaultRtgHeatPower;
    [Range(-10000,10000)] public float fanPressureRisePa=250;
    private readonly Dictionary<int,SpriteRenderer> scaffoldViews=new Dictionary<int,SpriteRenderer>();
    private readonly Dictionary<SimulationDevice,SpriteRenderer> cartridgeViews=new Dictionary<SimulationDevice,SpriteRenderer>();
    private Sprite[,] waterFillSprites=new Sprite[16,9];private Texture2D[,] waterFillTextures=new Texture2D[16,9];private readonly Dictionary<int,SpriteRenderer> flowDots=new Dictionary<int,SpriteRenderer>();
    private Sprite[] gasPipeSprites=new Sprite[16],liquidPipeSprites=new Sprite[16];private Texture2D[] gasPipeTextures=new Texture2D[16],liquidPipeTextures=new Texture2D[16];private readonly Dictionary<int,SpriteRenderer> pipeViews=new Dictionary<int,SpriteRenderer>();private Sprite ventSprite,gasPumpSprite,waterPumpSprite;private Texture2D gasPumpTexture,waterPumpTexture;private Texture2D ventTexture;private readonly Dictionary<DeviceKind,(Sprite sprite,Texture2D texture)> industrialSprites
        =new Dictionary<DeviceKind,(Sprite,Texture2D)>();
    private Sprite[] wireSprites=new Sprite[16];private Texture2D[] wireTextures=new Texture2D[16];
    private readonly Dictionary<SimulationDevice,SpriteRenderer> batteryBars=new Dictionary<SimulationDevice,SpriteRenderer>();
    private Sprite storageSprite,cartridgeSprite,batterySprite;private Texture2D batteryTexture;private Texture2D storageTexture,cartridgeTexture;
    private Sprite ladderSprite,platformSprite,stairsSprite,mineMarker,buildMarker,pileSprite;
    private Texture2D ladderTexture,platformTexture,stairsTexture,mineTexture,buildTexture,pileTexture;
    private Sprite canisterSprite;
    private Texture2D canisterTexture;
    private Material jobGhostMaterial;
    private readonly Dictionary<int,SpriteRenderer> jobPriorityViews=new Dictionary<int,SpriteRenderer>();
    private readonly Dictionary<int,Sprite> jobPrioritySprites=new Dictionary<int,Sprite>();
    private readonly Dictionary<int,SpriteRenderer> jobViews=new Dictionary<int,SpriteRenderer>();
    private readonly Dictionary<int,SpriteRenderer> plasticDepositViews=new Dictionary<int,SpriteRenderer>();
    private static readonly Color PlasticMarker=new Color(.30f,1f,.76f);
    private readonly Dictionary<MaterialStack,SpriteRenderer> pileViews=new Dictionary<MaterialStack,SpriteRenderer>();
    public bool TestingMode {get;private set;}
    public bool ColonyPanel;
    public void ToggleColonyPanel(){ColonyPanel=!ColonyPanel;PerformancePanel=false;}
    public void ToggleTestingMode(){TestingMode=!TestingMode;SetBrush(SandboxBrush.Inspect);buttonController.RefreshToolMode();Notify(TestingMode?"Testing tools edit instantly. They add/remove matter and energy.":"Colony mode: designate jobs; colonists do the work.");}
    private Sprite monitorSprite,hatchSprite;private Texture2D monitorTexture,hatchTexture;
    private Sprite edgeSprite;private Texture2D edgeTexture;
    private readonly Dictionary<AirMover,SpriteRenderer> airViews=new Dictionary<AirMover,SpriteRenderer>();
    private readonly Dictionary<Colonist,SpriteRenderer[]> people=new Dictionary<Colonist,SpriteRenderer[]>();
    [Range(1, 32)] public int maximumSubsteps = 8;
    [Range(1, 14)] public float physicsMillisecondsPerFrame = 10;
    [Range(0.1f, 0.5f)] public float transportFraction = 0.4f;
    public bool localGasTimesteps = true;
    [Range(2, 60)] public int visualUpdatesPerSecond = 30;
    [Range(0.02f, 2)] public float surfaceContactSeconds = 0.1f;
    [Range(1, 100000)] public float solidConductionMultiplier = 1000;
    [Range(1, 1000)] public float pressureToleranceMultiplier = 100;
    [Range(0.01f, 0.5f)] public float liquidTransferFraction = 0.2f;
    public int seed = 3812;
    public PressureExecution pressureExecution = PressureExecution.Auto;
    private NativeGpuPressure gpuPressure;
    public string PressureStatus { get { return gpuPressure != null ? gpuPressure.Status : "CPU (Auto uses CPU; GPU remains experimental)"; } }
    public SimulationDevice SelectedDevice;public AirMover SelectedAir;
    private int selectedPipeIndex=-1;
    private bool selectedWaterPipe;
    public bool HasSelectedPipe=>selectedPipeIndex>=0;
    public bool SelectedEquipmentBroken => (SelectedDevice!=null && SelectedDevice.Integrity<=0) ||
        (SelectedAir!=null && SelectedAir.Integrity<=0) ||
        (HasSelectedPipe && World.RupturedPipeAt(selectedPipeIndex,selectedWaterPipe));
    public string BuildingDescription {get{
        if(HasSelectedPipe)
            return (selectedWaterPipe?"WATER PIPE":"GAS PIPE")+"\n"+
                (SelectedEquipmentBroken?"Ruptured. Leaks wherever the opening is exposed.\nRepair to seal the opening.":"Pipe repaired.");
        if(SelectedEquipmentBroken)
            return SelectedDevice!=null?BrokenDescription(SelectedDevice):
                "BROKEN — "+(SelectedAir.IsHatch?"hatch stuck open":SelectedAir.Mode.ToString())+"\nUse Settings to repair this equipment.";
        if(SelectedDevice!=null){var d=SelectedDevice;return "Body mass: "+World.DeviceBody(d).TotalMass.ToString("0.00")+" kg | Heat capacity: "+(World.DeviceBody(d).HeatCapacity/1000).ToString("0.00")+" kJ/K\n"+(d.Kind==DeviceKind.Scrubber && World.DeviceBody(d).SolidMass-d.StoredCO2>10.1?"Oversized legacy housing: replace to use a 10 kg cartridge.\n":"")+"Body: "+(World.DeviceTemperature(d)-273.15).ToString("0.00")+" C | Cell: "+(World.At(d.X,d.Y).Temperature-273.15).ToString("0.00")+" C\n"+(EntropySimulation.NeedsElectricity(d.Kind)?"Wiring: "+(World.PowerNode(d)<0?"unconnected":World.DeviceVoltage(d).ToString("0.00")+" V")+"\n":"")+InputRatingDescription(d)+BuildingCoreDescription;}
        if(SelectedAir!=null){var m=SelectedAir;return "Edge: ("+m.X+", "+m.Y+") to ("+m.Edge.OtherX+", "+m.Edge.OtherY+")\n"+(m.Body!=null?"Body: "+(EntropySimulation.StackTemperature(m.Body)-273.15).ToString("0.00")+" C\n":"")+(!m.IsHatch?"Wiring: "+(World.PowerNode(m)<0?"unconnected":World.DeviceVoltage(m).ToString("0.00")+" V")+"\n":"")+BuildingCoreDescription;}return BuildingCoreDescription;
    }}
    private string InputRatingDescription(SimulationDevice device)
    {
        if(!EntropySimulation.HasRatedInput(device.Kind))return "";
        double setting=RatedVoltageSetting(device);
        string rating=setting>0
            ?setting.ToString("0.#")+" V | cutoff "+(1.2*setting).ToString("0.#")+" V"
            :"overvoltage cutoff disabled";
        string status=World.InputState(device)==InputPowerState.Overvoltage?" — overvoltage protection":
            World.InputState(device)==InputPowerState.Starved?" — power starved":"";
        return "Rated input: "+rating+status+"\n";
    }

    private string BuildingCoreDescription
    {get {
        if(SelectedAir?.Airlock==true)return "AUTOMATIC AIRLOCK\n"+
            (SelectedAir.Enabled?"Ready for colonists":"Locked")+
            "\nSeals two vertical tiles. About 20 L of air from each side per crossing at normal tile scale.";
        if(SelectedAir!=null && SelectedAir.IsHatch)return "EDGE HATCH\n"+(SelectedAir.HatchOpen?"OPEN: air, water and colonists can pass":"CLOSED: seals air/water and blocks colonists")+"\n"+(SelectedAir.AutomaticHatch?"Automatic passage enabled.":"Automatic passage disabled.")+"\nLogic: open = 1 holds open; open = 0 closes.\nNetwork: "+World.EdgeLogicName(SelectedAir);
        if(SelectedAir!=null){var m=SelectedAir;double flow=m.LastVolumeFlow;return (m.SealedMachine?"Legacy edge machine":"FAN")+"\n"+(m.SealedMachine?"Sealed high-head machine | flow limit "+m.VolumePerSecond.ToString("0.000")+" m³/s\n"+(m.Mode==AirMoverMode.ExpansionGenerator?"Flow reverses the pump direction. Drive from high pressure to low.\n":""):"")+"Circuit: "+World.DeviceVoltage(m).ToString("0.00")+" V\nPolarity: "+m.TerminalPolarity+"\nSigned flow: "+flow.ToString("0.000")+" m3/s\nBack voltage: "+(24*flow*m.TerminalPolarity).ToString("0.00")+" V\nElectrical power: "+SmoothReading(m,"power",m.LastElectricalWatts).ToString("0.0")+" W (+ generated / - consumed)\n"+(m.Enabled?"Enabled":"Stopped")+"\nIntegrity: "+(100*m.Integrity).ToString("0")+"% | stress: "+(m.LastStress/1000).ToString("0.0")+" kPa";}
        if(SelectedDevice!=null)
        {
            var d=SelectedDevice;if(d.Kind==DeviceKind.GearWorkstation)return "GEAR WORKSTATION\nUse the fabrication buttons to order suits and breathing masks.\nBuild a filling station nearby to charge cylinders. Select a colonist to choose gear, fill it and put it on.";if(d.Kind==DeviceKind.FillingStation)return "CYLINDER FILLING STATION\nConnect a gas pipe on this tile. Select a colonist within reach of both this station and their gear, then choose Fill cylinder.\nAll gases enter in pipe proportions. Check O2, CO2 and NH3 before use. Masks require ambient pressure.";if(d.Kind==DeviceKind.RescueRocket)return RocketDescription(d);if(d.Kind==DeviceKind.GasCanister)return World.CanisterDescription(d);if(d.Kind==DeviceKind.Toilet || d.Kind==DeviceKind.AlgaePlanter)return NeedsDeviceDescription(d);if(EntropySimulation.IsIndustrialDevice(d.Kind))return IndustryDescription(d)+(d.ManualControls?"\nManual controls":"")+"\nIntegrity: "+(d.Integrity*100).ToString("0")+"% | stress: "+(d.LastStress/1000).ToString("0.0")+" kPa";if(d.Kind==DeviceKind.EnvironmentMonitor){var readings=World.LogicReadings();string prefix=World.LogicDeviceName(d.Logic,d.X,d.Y);var text=new StringBuilder("ENVIRONMENT MONITOR\nNetwork: "+prefix+"\nUnits: C, Pa, RH %, gas %, kg, m/s\n");foreach(var reading in readings)if(reading.Key.StartsWith(prefix+".",StringComparison.Ordinal))text.Append(reading.Key).Append(": ").Append(reading.Value.ToString("0.####")).Append("\n");return text.ToString();}if(d.Kind==DeviceKind.StarterStore)return "EXTRADIMENSIONAL STASIS STORAGE\nPacked equipment stays inert until deployed. Only the cabinet exchanges heat with the room.\n"+NeedsStoreDescription();if(d.Kind==DeviceKind.HeatSource)return "RTG\nHeat output: "+d.HeatPower.ToString("0")+" W";
            if(d.Kind==DeviceKind.Heater || d.Kind==DeviceKind.Dehumidifier)return d.Kind+(d.Kind==DeviceKind.Heater?"\nPower rating at 24 V: ":"\nPower limit: ")+d.MaximumPower.ToString("0")+" W\nDraw: "+(-SmoothReading(d,"power",d.LastPower)).ToString("0.0")+" W\n"+(d.Kind==DeviceKind.Dehumidifier?"Target: "+d.HumidityTarget.ToString("0")+"% RH | Collected: "+(d.LastHeatFlow*3600).ToString("0.00")+" kg/h":"Resistive heating");if(d.Kind==DeviceKind.Battery)return "Battery\nSet voltage: "+d.BatteryVoltage.ToString("0.#")+" V open circuit\nInternal resistance: "+d.BatteryResistance.ToString("G3")+" Ω | heating: "+SmoothReading(d,"batteryHeat",d.BatteryHeatingWatts).ToString("0.#")+" W\nPower: "+SmoothReading(d,"power",d.LastPower).ToString("0.0")+" W (+ discharging / - charging)\nCharge: "+(100*d.BatteryEnergy/d.BatteryCapacity).ToString("0.0")+"%\nCapacity: "+(d.BatteryCapacity/1000).ToString("0")+" kJ\nCircuit: "+World.DeviceVoltage(d).ToString("0.0")+" V\nPolarity: "+d.TerminalPolarity;
            if(d.Kind==DeviceKind.Generator)return "REVERSIBLE PELTIER\nLimit "+d.MaximumPower.ToString("0.#")+" W  |  Rate "+d.HeatConductance.ToString("0.###")+" W/K\n"+PeltierDetails(d);
            if(d.Kind==DeviceKind.Thermostat)return "Thermal reservoir\nTarget: "+(d.TargetTemperature-273.15).ToString("0.0")+" C\nExchange: "+d.LastHeatFlow.ToString("0.0")+" W";
            return (d.Kind==DeviceKind.StarterStore?"Passive supply storage":"CO2 sorbent cartridge")+"\nSorption heat: "+(d.BindingEnergyPerKg/1e6).ToString("0.000")+" MJ/kg CO2\nReaction heat: "+d.LastHeatFlow.ToString("0.0")+" W (+ heats body)\nEquilibrium CO2: "+(d.EquilibriumPressure((d.CartridgeBody==null?World.At(d.X,d.Y):d.CartridgeBody).Temperature)).ToString("0.0")+" Pa.\nSaturation: "+(d.ScrubCapacityKg>0?100*d.CapturedCO2Kg/d.ScrubCapacityKg:0).ToString("0.0")+"%\nStored CO2 (all cartridges): "+d.StoredCO2.ToString("0.000")+" kg\nRate: "+d.ScrubRateKgPerSecond.ToString("0.0000")+" kg/s\nCaptured: "+d.CapturedCO2Kg.ToString("0.000")+" / "+d.ScrubCapacityKg.ToString("0.000")+" kg";
        }
        return "Select a building in Inspect mode";
    }}
    private bool ElectricalTerminal(int x,int y){int i=World.Index(x,y);return World.Devices.Exists(d=>(EntropySimulation.NeedsElectricity(d.Kind) && World.PowerNode(d)==i || d.Kind==DeviceKind.VoltageRegulator && World.RegulatorPort(d,true)==i)) || World.AirMovers.Exists(m=>!m.IsHatch && World.PowerNode(m)==i);}
    private static string BrokenDescription(SimulationDevice device)
    {
        if(device.ThermallyDestroyed)return device.Kind==DeviceKind.HeatSource?
            "RTG HOUSING MELTED\nThe exposed core still releases heat.":"MELTED — "+device.Kind;
        return "BROKEN — "+device.Kind+"\nUse Settings to repair this equipment."+
            (device.Kind==DeviceKind.HeatSource?" The source still releases heat.":"");
    }
    private readonly Sprite[,] cornerPumpSprites=new Sprite[5,16];
    private readonly Texture2D[,] cornerPumpTextures=new Texture2D[5,16];
    private Sprite PumpVisual(SimulationDevice d,out float angle)
    {
        World.PumpPorts(d,out int inlet,out int outlet);
        bool liquid=d.Kind==DeviceKind.LiquidPump;
        if((inlet^1)==outlet)
        {
            angle=OutletAngle(outlet);
            return liquid?waterPumpSprite:gasPumpSprite;
        }
        angle=0;
        int mask=(1<<inlet)|(1<<outlet),layer=liquid?outlet+1:0;
        if(cornerPumpSprites[layer,mask]==null)
            cornerPumpSprites[layer,mask]=AirMoverSprite.CreatePump(liquid,out cornerPumpTextures[layer,mask],mask,outlet);
        return cornerPumpSprites[layer,mask];
    }
    private static float PumpAngle(SimulationDevice d)
    {
        int direction=EntropySimulation.PumpDirection(d);
        return direction==0?180:direction==1?0:direction==2?-90:90;
    }
    internal string PumpModeLabel(SimulationDevice d)
    {
        if(d.Kind==DeviceKind.LiquidPump && d.PortMode==2)return "Condensate drain";
        if(!d.IsInlinePump && d.Kind!=DeviceKind.VoltageRegulator)return d.PortMode==0?"Room → pipe":"Pipe → room";
        if(d.IsInlinePump)
        {
            World.PumpPorts(d,out int inlet,out int outlet);
            return PipePortNames[inlet]+" → "+PipePortNames[outlet];
        }
        int direction=EntropySimulation.PumpDirection(d);
        return direction==0?"Right → left":direction==1?"Left → right":
            direction==2?"Top → bottom":"Bottom → top";
    }
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<object,Dictionary<string,(double value,float frame)>> displayReadings=
        new System.Runtime.CompilerServices.ConditionalWeakTable<object,Dictionary<string,(double value,float frame)>>();
    private double SmoothReading(object device,string key,double value)
    {
        var buildingReadings=displayReadings.GetOrCreateValue(device);
        float frame=Time.unscaledTime;
        if(buildingReadings.TryGetValue(key,out var prior))
        {
            if(prior.frame==frame)return prior.value;
            value=prior.value+(value-prior.value)*(1-Math.Exp(-Time.unscaledDeltaTime/.12));
        }
        buildingReadings[key]=(value,frame);
        return value;
    }
    private static string JobDisplayName(ColonyJobKind kind)
        => kind==ColonyJobKind.AddCarbonate?"Add carbonate":kind==ColonyJobKind.DumpWater?"Dump stored water":kind==ColonyJobKind.ChipFabricator?"Microcontroller maker":kind.ToString();
    private string IndustryDescription(SimulationDevice d)
    {
        if(d.Kind==DeviceKind.ChipFabricator)
            return "MICROCONTROLLER MAKER\n"+d.ProcessStatus+
                "\nNext microcontroller: "+Math.Min(99,(int)(d.MicrocontrollerProgress*100))+"% | Draw: "+(-d.LastPower).ToString("0")+" W"+
                "\nPer unit: 0.6 kg metal-free rock, 0.2 kg copper, 0.2 kg plastic. Feed from piles within 3 tiles.";
        if(EntropySimulation.HasGasReactorPorts(d.Kind))
        {
            bool plastic=d.Kind==DeviceKind.Fabricator;
            return (plastic?"PLASTIC REACTOR":"AMMONIA REACTOR")+"\n"+d.ProcessStatus+
                "\nOutput: "+(d.LastProduction*3600).ToString("0.###")+" kg/h | Total: "+
                d.TotalProduction.ToString("0.###")+" kg | Draw: "+(-d.LastPower).ToString("0")+" W"+
                (plastic?"\nCO2 + 3 H2 → plastic (CH2) + 2 H2O":"\nN2 + 3 H2 → 2 NH3")+
                "\nH2 in "+Side(0)+" | "+(plastic?"CO2":"N2")+" in "+Side(1)+
                "\nExhaust "+Side(2)+" | "+(plastic?"H2O":"NH3")+" out "+Side(3)+
                (plastic?"\nUse a liquid pipe at H2O, or drain into the room.":"")+
                "\nChoose directions in Ports. Gas pipes connect across the port edge. Open gas ports use room air.";
            string Side(int port)=>PipePortNames[EntropySimulation.ReactorPortSide(d,port)];
        }
        if(EntropySimulation.HasWaterMachinePorts(d.Kind))
        {
            string Side(int role)=>MachinePortSideName(EntropySimulation.MachinePortSide(d,role));
            return d.ProcessStatus+"\nPower "+d.LastPower.ToString("0.0")+" W | Flow "+
                EntropySimulation.TraceReading(d.LastProduction)+" kg/s"+
                "\nH2 "+Side(0)+" | O2 "+Side(1)+" | Water "+Side(2)+
                "\nPipes take priority over room exchange. Choose directions in Ports.";
        }
        if(d.Kind==DeviceKind.AmmoniaCatalyst)return d.Kind+"\n"+d.ProcessStatus+
            "\nNH3 output (+ synthesis / − decomposition): "+d.LastProduction.ToString("0.000000")+
            " kg/s\nUses a gas pipe on this tile, otherwise room air. Heat NH3 at low pressure to produce N2 and H2.";
        if(d.IsVent)
        {
            string forward=d.InlineValve?(d.Horizontal?"Bottom → top":"Left → right"):"Pipe → room";
            string reverse=d.InlineValve?(d.Horizontal?"Top → bottom":"Right → left"):"Room → pipe";
            string mode=d.PortMode==1?forward:d.PortMode==2?reverse:"Both directions";
            return (d.InlineValve?"Inline "+(d.Kind==DeviceKind.GasVent?"gas":"water")+" valve":d.Kind.ToString())+
                "\n"+(d.Enabled?mode:"Closed")+"\n"+d.ProcessStatus+"\nThroughput: "+EntropySimulation.TraceReading(d.LastProduction)+" kg/s"+
                "\nCycle mode sets direction. Enable / stop opens or closes."+
                "\nLogic: open = 0 closes; mode = 0 both, 1 forward, 2 reverse."+
                "\nReadings: self.pipe_pressure, self.inlet_pressure, self.outlet_pressure (Pa).";
        }
        if(d.Kind==DeviceKind.VoltageRegulator)
            return "VOLTAGE REGULATOR\n"+d.ProcessStatus+"\nTarget: "+d.OutputVoltage.ToString("0.0")+" V\n"+
                "Delivered: "+d.LastProduction.ToString("0.0")+" W | limit "+d.MaximumPower.ToString("0")+" W\n"+
                PumpModeLabel(d)+" | 95% efficiency\nWire the two sides on separate circuits.";
        if(d.IsPump)
            return (d.Kind==DeviceKind.LiquidPump?(d.SmallLiquidPump?"Circulation pump":"Transfer pump"):d.HasGasPumpPreset?GasPumpSpec.For(d.PumpModel).Name:"GAS PUMP")+" — "+PumpModeLabel(d)+
                (d.HasGasPumpPreset && !d.IsSteamTurbine?" | "+(GasPumpSpec.For(d.PumpModel).RatedHead/1e5).ToString("0")+" bar rated head":"")+
                "\n"+d.ProcessStatus+(d.IsSteamTurbine?"\nTerminal power (step avg): ":"\nPower: ")+
                (d.IsSteamTurbine?d.LastPower:SmoothReading(d,"power",d.LastPower)).ToString("+0.0;-0.0;0.0")+" W (+ generates, − draws)"+
                (World.UsesShaftPump(d) && !d.IsSteamTurbine?"":" | limit "+d.MaximumPower.ToString("0")+" W")+
                (d.IsSteamTurbine?"\nRotor: "+d.LastHeatFlow.ToString("0.#")+" V | best at this expansion: "+d.TurbineBestEmf.ToString("0.#")+" V"+
                    "\nElectric yield: "+(d.LastProduction>0?d.LastPower/d.LastProduction/1000:0).ToString("0.#")+" kJ/kg | copper loss: "+d.PumpCopperLoss.ToString("0.#")+" W":d.IsInlinePump && d.PortMode!=2?"\nBack EMF at socket: "+SmoothReading(d,"emf",d.LastHeatFlow*d.TerminalPolarity).ToString("0.0")+" V | "+(100*d.VoltsPerKilopascal).ToString("0.#")+" V at rated flow | "+SmoothReading(d,"copper",d.PumpCopperLoss).ToString("0.#")+" W copper loss":"")+
                "\nHead (in − out): "+(SmoothReading(d,"head",d.PumpPressureDropPa)/1000).ToString("+0.00;-0.00;0.00")+" kPa"+
                "\nFlow: "+EntropySimulation.TraceReading(SmoothReading(d,"mass",d.LastProduction))+" kg/s | "+
                EntropySimulation.TraceReading(d.ProcessingRate)+(d.Kind==DeviceKind.LiquidPump && World.UsesShaftPump(d)?" kg/s target | ":World.UsesShaftPump(d) && !d.IsSteamTurbine?" kg/s at rated shaft speed | ":" kg/s limit | ")+
                (1000*SmoothReading(d,"volume",d.PumpVolumeRate)).ToString("0.##")+" L/s at inlet"+
                (d.IsInlinePump && d.PortMode!=2?"\nConnect matching pipes on both sides. Use vents to exchange with the room.":"");
        return d.Kind+"\n"+d.ProcessStatus+"\nPower: "+SmoothReading(d,"power",d.LastPower).ToString("0.0")+" W (+ generated / - consumed)\nLimit: "+d.MaximumPower.ToString("0")+" W | rate cap "+d.ProcessingRate.ToString("0.###")+" kg/s\nOutput / throughput: "+d.LastProduction.ToString("0.00000")+" kg/s\n"+(d.Kind==DeviceKind.Refinery?"Recipe: "+EntropySimulation.RefineryRecipeName(d.Recipe)+"\nMatching feed in range: "+World.Work.RefineryStock(d).ToString("0.#")+" kg\nFeed: loose ore within 3 tiles. Oxygen: right port.\nMetal and rock: loose output here.\nOre colours: aluminium blue, iron rust, copper teal, uranium lime.":d.Kind==DeviceKind.GasVent || d.Kind==DeviceKind.LiquidVent?"Passive outlet: matching pipe -> environment\nRequires no power; gas stops at ambient pressure.":d.Kind==DeviceKind.GasPump || d.Kind==DeviceKind.LiquidPump?"Mode: "+(d.PortMode==0?"Room -> pipe":d.PortMode==2?"Gas condensate -> liquid pipe":"Pipe -> room")+"\nNeeds matching pipe in this tile.":"Water: centre; H2: "+(d.Horizontal?"bottom":"left")+"; O2: "+(d.Horizontal?"top":"right")+"\nPipes preferred; otherwise exchanges with the open cell.")+"\nCycle mode changes recipe / intake-outlet. Change axis rotates reaction ports.";
    }
    private string PeltierDetails(SimulationDevice d)
    {
        int dx=d.Horizontal?1:0,dy=d.Horizontal?0:1;
        if(!World.Contains(d.X-dx,d.Y-dy) || !World.Contains(d.X+dx,d.Y+dy))return "Neighbour pair outside world";
        double a=World.At(d.X-dx,d.Y-dy).Temperature,b=World.At(d.X+dx,d.Y+dy).Temperature;
        string sideA=d.Horizontal?"left":"bottom",sideB=d.Horizontal?"right":"top";
        double power=SmoothReading(d,"power",d.LastPower), heat=SmoothReading(d,"heat",d.LastHeatFlow);
        double fromA=heat+power*.5,toB=heat-power*.5;
        string performance="";
        if(power>0)
            performance="\nThermal efficiency: "+(100*power/Math.Max(Math.Abs(fromA),Math.Abs(toB))).ToString("0.00")+"%";
        else if(power<0)
            performance="\nCooling COP: "+(Math.Min(Math.Abs(fromA),Math.Abs(toB))/-power).ToString("0.000");
        return sideA+": "+a.ToString("0.00")+" K | "+sideB+": "+b.ToString("0.00")+" K"+
            "\nBack voltage: "+(d.VoltagePerKelvin*(a-b)*d.TerminalPolarity).ToString("0.0")+" V | "+d.VoltagePerKelvin.ToString("0.###")+" V/K"+
            "\n"+Math.Abs(fromA).ToString("0.0")+" W "+(fromA>=0?"from ":"to ")+sideA+
            "\n"+Math.Abs(toB).ToString("0.0")+" W "+(toB>=0?"to ":"from ")+sideB+
            "\n"+Math.Abs(power).ToString("0.0")+" W "+(power>=0?"to electricity":"from electricity")+performance;
    }
    public bool SelectedManualControls=>SelectedDevice?.ManualControls??SelectedAir?.ManualControls??false;
    public DeviceLogic SelectedLogic=>SelectedManualControls?null:SelectedDevice?.Logic??SelectedAir?.Logic;
    public string SelectedNetworkName {get{return SelectedDevice!=null?World.LogicDeviceName(SelectedDevice.Logic,SelectedDevice.X,SelectedDevice.Y):SelectedAir!=null?World.EdgeLogicName(SelectedAir):"";}}
    public void SaveSelectedLogic(string name,string source,bool running)
    {
        if(SelectedManualControls)return;
        var device=SelectedDevice;var mover=SelectedAir;bool paused=isPaused;
        AtBoundary(()=>{try{var program=new DeviceLogic{Name=name.Trim(),Source=source,Running=running};EntropySimulation.ValidateLogic(program);
            if(device!=null && World.Devices.Contains(device))device.Logic=program;else if(mover!=null && World.AirMovers.Contains(mover))mover.Logic=program;else return;
            Notify("Logic saved. It runs twice per simulated second.");}catch(ArgumentException e){Notify(e.Message);}isPaused=paused;});
    }
    private readonly Dictionary<SimulationDevice,double> pendingVoltageSettings=new Dictionary<SimulationDevice,double>();
    public double RatedVoltageSetting(SimulationDevice device)
        =>pendingVoltageSettings.TryGetValue(device,out double pending)?pending:device.RatedInputVoltage;

    internal void ConfigureMachinePort(int role,int side)
    {
        var device=SelectedDevice;
        if(device==null || device.Integrity<=0)return;
        var world=World;
        bool paused=isPaused;
        AtBoundary(()=>
        {
            if(World!=world || !world.Devices.Contains(device))return;
            isPaused=paused;
            if(!EntropySimulation.AssignMachinePort(device,role,side))return;
            dirty=immediateVisualRefresh=true;
            nextInterface=0;
        });
    }

    public void ConfigureBuilding(int action)
    {
        var equipment=SelectedDevice;
        if((action==12 || action==13) && equipment!=null && equipment.Integrity>0 && EntropySimulation.HasRatedInput(equipment.Kind))
        {
            double next=SimulationDevice.StepVoltageSetting(RatedVoltageSetting(equipment),action==13);
            if(!World.IsBusy)equipment.RatedInputVoltage=next;
            else
            {
                if(!pendingVoltageSettings.ContainsKey(equipment))
                {
                    var world=World;
                    boundaryActions.Enqueue(()=>
                    {
                        if(pendingVoltageSettings.TryGetValue(equipment,out double setting) && World==world && world.Devices.Contains(equipment))
                            equipment.RatedInputVoltage=setting;
                        pendingVoltageSettings.Remove(equipment);
                    });
                }
                pendingVoltageSettings[equipment]=next;
            }
            buttonController?.RefreshRatedVoltage();
            return;
        }
        bool paused=isPaused;AtBoundary(()=>{
            if(HasSelectedPipe)
            {
                if(action==3 && SelectedEquipmentBroken)
                {
                    int x=selectedPipeIndex%World.Width,y=selectedPipeIndex/World.Width;
                    int layer=selectedWaterPipe?2:1;
                    bool repaired=TestingMode?World.RepairEquipment(x,y,null,layer):World.Work.DesignateRepair(x,y,null,layer);
                    Notify(repaired?(TestingMode?"Pipe sealed.":"Pipe repair queued."):"An order already occupies this tile.");
                }
                isPaused=paused;dirty=immediateVisualRefresh=true;return;
            }
            if(action==3 && SelectedEquipmentBroken)
            {
                var mover=SelectedAir;
                int x=mover!=null?mover.X:SelectedDevice.X,y=mover!=null?mover.Y:SelectedDevice.Y;
                bool done=TestingMode?World.RepairEquipment(x,y,mover):World.Work.DesignateRepair(x,y,mover);
                Notify(done?(TestingMode?"Equipment repaired. Enable it when ready.":"Repair queued."):"An order already occupies this target.");
                isPaused=paused;dirty=immediateVisualRefresh=true;return;
            }
            if(SelectedAir!=null)
            {
                var m=SelectedAir;if(action==1){Notify("Dismantle and place on another edge to move it.");isPaused=paused;return;}if(m.IsHatch)
                {
                    if(action==3){if(m.Airlock)m.Enabled=!m.Enabled;else m.HatchOpen=!m.HatchOpen;}
                    if(action==2 && !m.Airlock)m.AutomaticHatch=!m.AutomaticHatch;
                    World.Work.RecheckAccessibility();dirty=immediateVisualRefresh=true;isPaused=paused;return;}if(action==9)m.TerminalPolarity=-m.TerminalPolarity;
                if(action==0){m.PressureRisePa=-m.PressureRisePa;if(World.WiringEnabled)m.TerminalPolarity=-m.TerminalPolarity;}
                if(action==2 && !m.SealedMachine)m.Mode=m.Mode==AirMoverMode.Pump?AirMoverMode.Turbine:AirMoverMode.Pump;
                if(action==3)m.Enabled=!m.Enabled;
                if(action==4 || action==5)m.PressureRisePa=PhysicsData.Clamp(m.PressureRisePa*(action==4?.5:2),-m.HeadLimit,m.HeadLimit);
                if(action==6 || action==7)m.VolumePerSecond=PhysicsData.Clamp(m.VolumePerSecond*(action==6?.5:2),.000001,10);
            }
            else if(SelectedDevice!=null)
            {
                var d=SelectedDevice;
                if(action==0 && d.Kind==DeviceKind.Generator)
                {
                    d.SetRtgDefaults();
                    isPaused=paused;dirty=immediateVisualRefresh=true;nextInterface=0;
                    return;
                }
                if(d.Kind==DeviceKind.FillingStation)
                {
                    if(action==3)d.Enabled=!d.Enabled;
                    isPaused=paused;dirty=immediateVisualRefresh=true;return;
                }
                if(d.Kind==DeviceKind.GearWorkstation)
                {
                    isPaused=paused;
                    if(action!=0 && action!=1)return;
                    var kind=action==0?ColonyJobKind.SpaceSuit:ColonyJobKind.CylinderMask;
                    if(World.Work.Designate(kind,d.X,d.Y))
                    {
                        WarnConstructionShortage(World.Work.LatestAt(d.X,d.Y));
                        dirty=true;
                        nextInterface=0;
                    }
                    else Notify(World.Work.PlacementBlocker(kind,d.X,d.Y));
                    return;
                }
                if(d.Kind==DeviceKind.RescueRocket)
                {
                    isPaused=paused;
                    if(action==4)Notify(World.LoadRocketFood(d)?"Food transferred to the rocket.":"Food manifest is full or no colony food is available.");
                    if(action==3)
                    {
                        if(World.LaunchRocket(d))
                        {
                            isPaused=true;Notify(World.PendingAlert);buttonController?.ShowAlarm(World.PendingAlert);
                        }
                        else Notify(World.LaunchBlocker(d));
                    }
                    lastInspection=BuildInspection();nextInterface=0;
                    return;
                }
                if(d.Kind==DeviceKind.GasCanister)
                {
                    if(action==3)d.Enabled=!d.Enabled;
                    if(action==2)d.PortMode=(d.PortMode+1)%3;
                    isPaused=paused;dirty=immediateVisualRefresh=true;return;
                }
                if(action!=12 && action!=13 && ConfigureNeedsDevice(d,action)){isPaused=paused;dirty=immediateVisualRefresh=true;return;}if(action==12 || action==13)
                {
                    double scale=action==12?.8:1.25;
                    if(d.IsPump)d.VoltsPerKilopascal=PhysicsData.Clamp(d.VoltsPerKilopascal*scale,.001,1000);
                    else if(d.Kind==DeviceKind.Generator)d.VoltagePerKelvin=PhysicsData.Clamp(d.VoltagePerKelvin*scale,.001,1000);
                    else if(d.Kind==DeviceKind.VoltageRegulator)d.OutputVoltage=SimulationDevice.StepVoltageSetting(d.OutputVoltage,action==13);
                    d.ClampGasPumpSettings();
                    isPaused=paused;dirty=immediateVisualRefresh=true;return;
                }
                if(EntropySimulation.IsIndustrialDevice(d.Kind)){if(action==3)d.Enabled=!d.Enabled;if(action==1){if(EntropySimulation.HasGasReactorPorts(d.Kind))d.ReactorPortRotation=(d.ReactorPortRotation+1)%4;else d.Horizontal=!d.Horizontal;}if(action==2){if(d.Kind==DeviceKind.Refinery)d.Recipe=(d.Recipe+1)%4;else if(!d.IsFabricator && !EntropySimulation.HasGasReactorPorts(d.Kind))d.PortMode=(d.PortMode+1)%(d.Kind==DeviceKind.LiquidPump || d.IsVent?3:2);}if(action==4 || action==5)d.MaximumPower=PhysicsData.Clamp(d.MaximumPower*(action==4?.5:2),0,1e7);if(action==6 || action==7)
                {
                    if(d.Kind==DeviceKind.LiquidPump && d.IsInlinePump && d.PortMode!=2)
                    {
                        double minimum=d.LiquidRatedFlow/128;
                        double next=action==6?d.ProcessingRate*.5:Math.Max(minimum,d.ProcessingRate*2);
                        d.ProcessingRate=next<minimum?0:Math.Min(100,next);
                    }
                    else d.ProcessingRate=PhysicsData.Clamp(d.ProcessingRate*(action==6?.5:2),.00001,100);
                }if(action==9)d.TerminalPolarity=-d.TerminalPolarity;d.ClampGasPumpSettings();isPaused=paused;dirty=immediateVisualRefresh=true;return;}if(action==3)d.Enabled=!d.Enabled;if(action==9)d.TerminalPolarity=-d.TerminalPolarity;if(d.Kind==DeviceKind.Battery && (action==4 || action==5)){d.StepBatteryVoltage(action==5);isPaused=paused;return;}if(action==1 && d.Kind==DeviceKind.Generator)d.Horizontal=!d.Horizontal;if(action==2 && d.Kind==DeviceKind.Generator)d.CoolingMode=!d.CoolingMode;if(action==8)d.SwapCartridge();double factor=action==4?.5:2;
                if(action==4 || action==5){if(d.Kind==DeviceKind.HeatSource)d.HeatPower=PhysicsData.Clamp(d.HeatPower*factor,0,1e7);else if(d.Kind==DeviceKind.Generator || d.Kind==DeviceKind.Heater || d.Kind==DeviceKind.Dehumidifier)d.MaximumPower=PhysicsData.Clamp(d.MaximumPower*factor,0,1e7);else if(d.Kind==DeviceKind.Thermostat)d.TargetTemperature=PhysicsData.Clamp(d.TargetTemperature+(action==4?-10:10),1,10000);else d.ScrubRateKgPerSecond*=factor;}
                if(action==6 || action==7){factor=action==6?.5:2;if(d.Kind==DeviceKind.Scrubber || d.Kind==DeviceKind.StarterStore)d.ScrubCapacityKg=Math.Max(d.StoredCO2,d.ScrubCapacityKg*factor);else if(d.Kind==DeviceKind.Dehumidifier)d.HumidityTarget=PhysicsData.Clamp(d.HumidityTarget+(action==6?-5:5),0,100);else if(d.Kind==DeviceKind.Generator)d.HeatConductance=PhysicsData.Clamp(d.HeatConductance*factor,0,1e6);}
            }
            isPaused=paused;dirty=immediateVisualRefresh=true;
        });
    }
    private bool InspectBuilding(int x,int y,bool show=true)
    {
        SelectedDevice=World.DeviceAt(x,y)??World.RocketAt(x,y);SelectedAir=null;selectedPipeIndex=-1;
        if(Overlay==SandboxOverlay.Pipes || Overlay==SandboxOverlay.Pressure)
        {
            int i=World.Index(x,y);
            bool gas=World.RupturedPipeAt(i,false),water=World.RupturedPipeAt(i,true);
            if(gas || water)
            {
                Vector3 point=Camera.main.ScreenToWorldPoint(Input.mousePosition);
                selectedPipeIndex=i;
                selectedWaterPipe=water && (!gas || point.x-x>point.y-y);
                SelectedDevice=null;
                if(show)buttonController.ShowBuilding();
                return true;
            }
        }
        Vector3 p=Camera.main.ScreenToWorldPoint(Input.mousePosition);double best=.4;
        foreach(var m in World.AirMovers){double dx=p.x-(m.X+(m.Vertical?0:.5)),dy=p.y-(m.Y+(m.Vertical?.5:0));double dist=Math.Abs(m.Vertical?dy:dx);bool onEdge=(m.Airlock?dy>=-.5 && dy<=1.5:Math.Abs(m.Vertical?dx:dy)<=.5) && dist<.22;if(onEdge && dist<best){best=dist;SelectedAir=m;SelectedDevice=null;}}
        if(SelectedAir==null && SelectedDevice==null)return false;if(show)buttonController.ShowBuilding();return true;
    }
    public void CyclePressureExecution()
    {
        AtBoundary(() => {
            pressureExecution = pressureExecution == PressureExecution.Auto ? PressureExecution.GPU :
                pressureExecution == PressureExecution.GPU ? PressureExecution.CPU : PressureExecution.Auto;
            AttachPressureBackend(); Notify("Pressure mode: " + pressureExecution + ". " + PressureStatus);
        });
    }
    private void AttachPressureBackend()
    {
        ReleasePressureBackend();foreach(var view in connectorViews.Values)if(view!=null)Destroy(view.gameObject);connectorViews.Clear();SelectedDevice=null;SelectedAir=null;selectedPipeIndex=-1;foreach(var v in cartridgeViews.Values)if(v!=null)Destroy(v.gameObject);cartridgeViews.Clear();rocketTankViews.Clear();
        foreach(var view in jobViews.Values)if(view!=null)Destroy(view.gameObject);jobViews.Clear();
        foreach(var view in jobPriorityViews.Values)if(view!=null)Destroy(view.gameObject);jobPriorityViews.Clear();
        foreach(var view in pileViews.Values)if(view!=null)Destroy(view.gameObject);pileViews.Clear();
        if(buttonController!=null)buttonController.HideBuilding();
        foreach(var view in scaffoldViews.Values)if(view!=null)Destroy(view.gameObject);scaffoldViews.Clear();
        foreach(var view in airViews.Values)if(view!=null)Destroy(view.gameObject);airViews.Clear();
        foreach(var pair in people)foreach(var sprite in pair.Value)if(sprite!=null)Destroy(sprite.gameObject);people.Clear();personMotion.Clear();
        if (World != null)
        {
            World.OpenTop=true;World.WiringEnabled=true;World.TransportFraction = transportFraction;
            World.LocalGasTimesteps=localGasTimesteps;World.GameplayMode = true; World.LiquidTransferFraction = liquidTransferFraction; World.WaterRelaxationTime = 0.05;
            World.PressureToleranceMultiplier = pressureToleranceMultiplier;
            World.ContactTime = surfaceContactSeconds; World.SolidConductionMultiplier = solidConductionMultiplier;
            World.CompletedStep = () => { CaptureVisualSnapshot(); dirty = physicsVisualPending = true; };
        }
        if (World == null || pressureExecution != PressureExecution.GPU) return;
        gpuPressure = new NativeGpuPressure(pressureExecution == PressureExecution.Auto);
        World.PressureAccelerator = gpuPressure;
    }
    private void ReleasePressureBackend()
    {
        if (World != null) World.PressureAccelerator = null;
        if (gpuPressure != null) { gpuPressure.Dispose(); gpuPressure = null; }
    }
    private void OnDestroy() {
        if(richCrystalSprite!=null){Destroy(richCrystalSprite.texture);Destroy(richCrystalSprite);}
        if(crystalSprite!=null){Destroy(crystalSprite.texture);Destroy(crystalSprite);}
        foreach(var marker in brokenMarkers.Values)Destroy(marker.gameObject);
        if(brokenSprite!=null)Destroy(brokenSprite);
        if(brokenTexture!=null)Destroy(brokenTexture);
        
        foreach(var marker in powerDots.Values)Destroy(marker.gameObject);
        foreach(var sprite in thickWireSprites.Values)Destroy(sprite);
        foreach(var sprite in insulatedPipeSprites.Values)Destroy(sprite);
        foreach(var texture in utilityTextures)Destroy(texture);
        foreach(var sprite in cornerPumpSprites)if(sprite!=null)Destroy(sprite);
        foreach(var texture in cornerPumpTextures)if(texture!=null)Destroy(texture);
        DisposeNeedsSprites();DisposePlacementPreview();if(canisterSprite!=null)Destroy(canisterSprite);if(canisterTexture!=null)Destroy(canisterTexture);if(jobGhostMaterial!=null)Destroy(jobGhostMaterial);foreach(var view in connectorViews.Values)if(view!=null)Destroy(view.gameObject);foreach(var view in batteryBars.Values)if(view!=null)Destroy(view.gameObject);if(ventSprite!=null)Destroy(ventSprite);if(ventTexture!=null)Destroy(ventTexture);foreach(var dot in flowDots.Values)if(dot!=null)Destroy(dot.gameObject);foreach(var v in waterFillSprites)if(v!=null)Destroy(v);foreach(var v in waterFillTextures)if(v!=null)Destroy(v);foreach(var view in pipeViews.Values)if(view!=null)Destroy(view.gameObject);foreach(var sprite in gasPipeSprites)if(sprite!=null)Destroy(sprite);foreach(var sprite in liquidPipeSprites)if(sprite!=null)Destroy(sprite);foreach(var texture in gasPipeTextures)if(texture!=null)Destroy(texture);foreach(var texture in liquidPipeTextures)if(texture!=null)Destroy(texture);if(gasPumpSprite!=null)Destroy(gasPumpSprite);if(waterPumpSprite!=null)Destroy(waterPumpSprite);if(gasPumpTexture!=null)Destroy(gasPumpTexture);if(waterPumpTexture!=null)Destroy(waterPumpTexture);foreach(var art in industrialSprites.Values){Destroy(art.sprite);Destroy(art.texture);} foreach(var sprite in wireSprites)if(sprite!=null)Destroy(sprite);foreach(var texture in wireTextures)if(texture!=null)Destroy(texture); foreach(var v in jobViews.Values)if(v!=null)Destroy(v.gameObject);foreach(var v in jobPriorityViews.Values)if(v!=null)Destroy(v.gameObject);foreach(var label in jobPrioritySprites.Values)Destroy(label);if(rocketSprite!=null)Destroy(rocketSprite);foreach(var v in plasticDepositViews.Values)if(v!=null)Destroy(v.gameObject);foreach(var v in pileViews.Values)if(v!=null)Destroy(v.gameObject);foreach(var v in new Sprite[]{stairsSprite,mineMarker,buildMarker,pileSprite})if(v!=null)Destroy(v);foreach(var v in new Texture2D[]{stairsTexture,mineTexture,buildTexture,pileTexture})if(v!=null)Destroy(v); foreach(var view in scaffoldViews.Values)if(view!=null)Destroy(view.gameObject);if(ladderSprite!=null)Destroy(ladderSprite);if(platformSprite!=null)Destroy(platformSprite);if(ladderTexture!=null)Destroy(ladderTexture);if(platformTexture!=null)Destroy(platformTexture); foreach(var view in airViews.Values)if(view!=null)Destroy(view.gameObject);if(edgeSprite!=null)Destroy(edgeSprite);if(edgeTexture!=null)Destroy(edgeTexture); foreach(var pair in people)foreach(var sprite in pair.Value)if(sprite!=null)Destroy(sprite.gameObject); ReleasePressureBackend(); if(surface!=null)surface.Dispose(); foreach(var r in solidSprites.Values)if(r!=null)Destroy(r.gameObject);solidSprites.Clear(); }
    public EntropySimulation World { get; private set; }
    public SandboxBrush Brush { get; private set; }
    public SandboxOverlay Overlay { get; private set; }
    public float PlaybackSpeed { get; private set; } = 1;
    public double BrushTemperature { get; private set; } = 293.15;
    public int BrushRadius { get; private set; }
    public bool HorizontalGenerator { get; private set; }
    private int liquidPumpBuildDirection=3;
    internal string LiquidPumpBuildDirectionLabel=>PipePortNames[liquidPumpBuildDirection];
    private readonly HashSet<SandboxOverlay> autoScaledOverlays=new HashSet<SandboxOverlay>();
    public bool AutomaticScale=>autoScaledOverlays.Contains(Overlay);
    public double ScaleMin { get; private set; }
    public double ScaleMax { get; private set; }
    private readonly Dictionary<SandboxOverlay,(double min,double max)> overlayRanges=new Dictionary<SandboxOverlay,(double,double)>();
    private readonly HashSet<SandboxOverlay> logarithmicOverlays=new HashSet<SandboxOverlay>();
    public bool ScaleLogarithmic=>logarithmicOverlays.Contains(Overlay) && !(Overlay==SandboxOverlay.Temperature && LivableScale);
    public bool ElectricalByCurrent {get;private set;}
    public bool ElectricalAuto {get;private set;}
    public double VoltageLimit {get;private set;}=48;
    public double CurrentLimit {get;private set;}=100;
    public double DisplayVoltageLimit {get;private set;}=48;
    public double DisplayCurrentLimit {get;private set;}=100;
    public bool HasCustomScale=>overlayRanges.ContainsKey(Overlay);
    public bool HasOverlayScale=>Overlay==SandboxOverlay.Temperature || Overlay==SandboxOverlay.Pressure ||
        Overlay==SandboxOverlay.Flow || Overlay==SandboxOverlay.Electricity;
    public void ToggleElectricalColour()
    {
        ElectricalByCurrent=!ElectricalByCurrent;dirty=immediateVisualRefresh=true;
    }
    public void ToggleScaleCurve()
    {
        if(!logarithmicOverlays.Add(Overlay))logarithmicOverlays.Remove(Overlay);
        if(Overlay==SandboxOverlay.Temperature)LivableScale=false;
        dirty=immediateVisualRefresh=true;
    }
    public (double lower,double upper) ScaleInputs()
    {
        if(Overlay==SandboxOverlay.Electricity)return (VoltageLimit,CurrentLimit);
        var range=overlayRanges.TryGetValue(Overlay,out var custom)?custom:DefaultRange(Overlay);
        if(Overlay==SandboxOverlay.Temperature)return (range.Item1-273.15,range.Item2-273.15);
        if(Overlay==SandboxOverlay.Pressure)return (range.Item1/1000,range.Item2/1000);
        return range;
    }
    private static (double,double) DefaultRange(SandboxOverlay mode)=>mode==SandboxOverlay.Temperature?(200,600):
        mode==SandboxOverlay.Pressure?(0,200000):(0,.5);
    public bool UseCustomScale(double lower,double upper)
    {
        if(!HasOverlayScale || !PhysicsData.Finite(lower) || !PhysicsData.Finite(upper) ||
            Math.Abs(lower)>1e9 || Math.Abs(upper)>1e9)return false;
        if(Overlay==SandboxOverlay.Electricity)
        {
            if(lower<=0 || upper<=0)return false;
            VoltageLimit=lower;CurrentLimit=upper;ElectricalAuto=false;
        }
        else
        {
            double floor=Overlay==SandboxOverlay.Temperature?-272.15:0;
            if(lower<floor || upper<=lower)return false;
            if(Overlay==SandboxOverlay.Temperature){lower+=273.15;upper+=273.15;}
            if(Overlay==SandboxOverlay.Pressure){lower*=1000;upper*=1000;}
            if(upper<=lower)return false;
            overlayRanges[Overlay]=(lower,upper);
            autoScaledOverlays.Remove(Overlay);
            if(Overlay==SandboxOverlay.Temperature)LivableScale=false;
        }
        dirty=immediateVisualRefresh=true;
        return true;
    }
    private double OverlayFraction(double value,double min,double max)
    {
        double fraction=PhysicsData.Clamp((value-min)/(max-min),0,1);
        return ScaleLogarithmic?Math.Log(1+99*fraction)/Math.Log(100):fraction;
    }
    public bool IsDrawing { get { return dragging; } }
    public string Message { get; private set; }

    private GridSurface surface;
    private SimulationDevice[] visualDeviceMap;private bool[] visualTerminalFlags;private int[] visualEdgeMasks;
    private readonly Dictionary<int,SpriteRenderer> solidSprites=new Dictionary<int,SpriteRenderer>();
    private Color[] surfaceData,dirtData;
    private struct CellVisual
    {
        public bool IsSolid;
        public SolidKind Solid;
        public bool CryoRain,Magma,SolidifiedDeposit,CarbonateCrust,RichCarbonate;public double Dirtiness;public double Temperature, Pressure, Mass, GasMoles, IceFraction, LiquidFraction, MineralFraction, CryogenicFraction, MeltFraction, WindX, WindY;
        public Color Composition,OreTint,AirTint;
        public double Mist, Falling,Snow,CarbonateLayer;
    }
    private CellVisual[] visualCells;
    private Sprite[] targetSprites;
    private Color[] targetColours, blendFromColours;
    private float[] targetAngles, blendFromAngles;
    public bool SmoothDisplay { get; private set; } = true;
    private float blendStarted, blendDuration, lastCompletedVisualTime = -1;
    private bool hasVisualTargets, immediateVisualRefresh = true, physicsVisualPending;

    private readonly List<PlacementRequest> waitingPaint = new List<PlacementRequest>();
    private readonly Queue<Action> boundaryActions = new Queue<Action>();
    private bool strokeHasSnapshot;
    private double manualStepRemaining;
    private string lastInspection = "";
    public int PhysicsStepsThisFrame { get; private set; }
    public double PhysicsWorkMilliseconds { get; private set; }
    public float RenderFramesPerSecond { get; private set; }
    public double MeasuredPlayback { get; private set; }
    private float rateWindowStart;
    private int rateWindowFrames;
    private float playbackSampleTime;
    private double playbackSampleSimulation;
    public string PlaybackReadout
    {
        get
        {
            if(isPaused)return "Paused";
            if(MeasuredPlayback<=0)return "Measuring…";
            return MeasuredPlayback.ToString(MeasuredPlayback<.01?"0.0000":"0.000")+"x actual";
        }
    }
    private void ResetPlaybackMeasurement()
    {
        playbackSampleTime=Time.unscaledTime;
        playbackSampleSimulation=World.Time;
        MeasuredPlayback=0;
    }

    private Sprite[] waterSprites;
    private Sprite white, iceSprite, arrow;
    private readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
    private readonly HashSet<int> painted = new HashSet<int>();
    private readonly List<WorldSnapshot> undo = new List<WorldSnapshot>(), redo = new List<WorldSnapshot>();
    private readonly StringBuilder inspect = new StringBuilder(1500);
    private bool dragging, dirty = true;
    private int lastX = -1, lastY = -1;
    private int hoverX = -1, hoverY = -1, inspectedX=-1,inspectedY=-1;
    internal bool InspectionPinned=>pinned;
    internal CellState InspectionCell(out int x,out int y)
    {
        x=pinned?inspectedX:hoverX;
        y=pinned?inspectedY:hoverY;
        return World.Contains(x,y)?World.At(x,y):null;
    }
    private bool pinned;
    private int inspectedUtilityLayer;
    private GridEdge inspectedWireEdge;
    private Colonist inspectedColonist,commandColonist;
    public Colonist GearTarget=>pinned && World.Colonists.Contains(inspectedColonist)?inspectedColonist:null;
    private int inspectedDeliveryId;
    internal List<ColonyJob> DeliveriesAt(ColonyJob job)
        =>World.Work.Jobs.FindAll(j=>j.IsDelivery && j.X==job.X && j.Y==job.Y);
    internal void CycleDelivery()
    {
        var current=PriorityTarget;
        if(current?.IsDelivery!=true)return;
        var jobs=DeliveriesAt(current);
        inspectedDeliveryId=jobs[(jobs.IndexOf(current)+1)%jobs.Count].Id;
        if(!World.IsBusy)lastInspection=BuildInspection();
        buttonController.ResetInspectionScroll();
        nextInterface=0;
    }
    internal void EditDelivery(ColonyJob order,int units)
    {
        if(units<=0 || units>ColonyWork.MaxDeliveryUnits)
        {Notify("Enter 0.001 to 200, up to three decimals.");return;}
        bool paused=isPaused;
        AtBoundary(()=>
        {
            isPaused=paused;
            if(order==null || !World.Work.Jobs.Contains(order))
            {Notify("That delivery has already ended.");return;}
            if(units==order.DeliveryUnits)return;
            strokeHasSnapshot=false;EnsureStrokeSnapshot();
            World.Work.EditDelivery(order,units);
            dirty=immediateVisualRefresh=true;nextInterface=0;lastInspection=BuildInspection();
            Notify("Delivery updated to "+order.DeliveryLabel+".");
        },false);
    }

    public ColonyJob PriorityTarget
    {
        get
        {
            if(!pinned || GearTarget!=null || !World.Contains(inspectedX,inspectedY))return null;
            if(inspectedDeliveryId!=0)
            {
                var selected=World.Work.Jobs.Find(j=>j.Id==inspectedDeliveryId && j.IsDelivery &&
                    j.X==inspectedX && j.Y==inspectedY);
                if(selected!=null)return selected;
            }
            if(inspectedUtilityLayer==3 && World.Work.WireOrder(inspectedWireEdge) is ColonyJob wire)return wire;
            if((inspectedUtilityLayer==1 || inspectedUtilityLayer==2) &&
                World.Work.PipeOrder(inspectedWireEdge,inspectedUtilityLayer==2) is ColonyJob pipe)return pipe;
            if(SelectedAir!=null)return World.Work.EdgeAt(SelectedAir.Edge);
            var tile=World.Work.UtilityOrder(inspectedX,inspectedY,inspectedUtilityLayer)??World.Work.LatestAt(inspectedX,inspectedY);
            return tile??World.Work.EdgeAt(new GridEdge(inspectedX,inspectedY,true))
                ??World.Work.EdgeAt(new GridEdge(inspectedX,inspectedY,false));
        }
    }

    public bool HasPriorityTargets=>PriorityTarget is ColonyJob target && !target.Background ||
        selectedJobIds.Count!=0 && World.Work.Jobs.Exists(job=>selectedJobIds.Contains(job.Id));

    private string PriorityLabel(ColonyJob job)=>(World.Work.DispatchPriority(job)/10.0).ToString("0.#");

    public void ChangeJobPriority(int delta)
    {
        var target=PriorityTarget;
        var jobs=target!=null?new List<ColonyJob>{target}:World.Work.Jobs.FindAll(job=>selectedJobIds.Contains(job.Id));
        ChangeJobPriorities(jobs,delta);
    }

    private void ChangeJobPriorities(List<ColonyJob> jobs,int delta)
    {
        jobs.RemoveAll(job=>job.Background || job.Priority+delta < -2 || job.Priority+delta > 2);
        if(jobs.Count==0)return;
        bool paused=isPaused;
        AtBoundary(()=>
        {
            isPaused=paused;strokeHasSnapshot=false;
            int changed=0;
            foreach(var job in jobs)
            {
                if(!World.Work.Jobs.Contains(job))continue;
                int priority=(int)PhysicsData.Clamp(job.Priority+delta,-2,2);
                if(priority==job.Priority)continue;
                EnsureStrokeSnapshot();
                job.Priority=priority;
                changed++;
            }
            if(changed==0)return;
            dirty=immediateVisualRefresh=true;
            World.Work.RecheckAccessibility();
            lastInspection=BuildInspection();nextInterface=0;
            Notify(changed==1 && jobs.Count==1?"Job priority: "+PriorityLabel(jobs[0])+" / 5":
                "Updated priority for "+changed+" orders.");
        });
    }

    public void ToggleColonistGear(bool winter)
    {
        var target=GearTarget;
        if(target==null || target.Condition==ColonistCondition.Dead)return;
        AtBoundary(()=>
        {
            if(!World.Colonists.Contains(target) || target.Condition==ColonistCondition.Dead)return;
            strokeHasSnapshot=false;EnsureStrokeSnapshot();
            bool equip=winter?!target.WinterClothing:!target.BreathingMask;
            foreach(var person in World.Colonists)
            {
                if(winter)
                {
                    if(person==target || person.WinterClothing)person.ManualWinterGear=person==target;
                    person.WinterClothing=equip && person==target;
                }
                else
                {
                    if(person==target || person.BreathingMask)person.ManualMask=person==target;
                    person.BreathingMask=equip && person==target;
                }
            }
            World.Work.RecheckAccessibility();
        });
    }

    private Vector3 rightClickStart,inspectPress,inspectAnchor;
    private bool inspectHeld,inspectPanning;
    internal static bool InspectDragStarted(Vector3 origin,Vector3 pointer)
    {
        float x=pointer.x-origin.x,y=pointer.y-origin.y;
        return x*x+y*y>=25;
    }
    private void HandleInspectPointer(bool located,int x,int y)
    {
        if(Brush!=SandboxBrush.Inspect || !Application.isFocused || buttonController.TypingLogic)
        {inspectHeld=inspectPanning=false;return;}
        var camera=Camera.main;
        if(camera==null)return;
        if(Input.GetMouseButtonDown(0) && (EventSystem.current==null || !EventSystem.current.IsPointerOverGameObject()))
        {
            inspectHeld=true;inspectPanning=false;
            inspectPress=Input.mousePosition;inspectAnchor=camera.ScreenToWorldPoint(inspectPress);
        }
        if(!inspectHeld)return;
        inspectPanning|=InspectDragStarted(inspectPress,Input.mousePosition);
        if(inspectPanning)camera.transform.position+=inspectAnchor-camera.ScreenToWorldPoint(Input.mousePosition);
        if(Input.GetMouseButtonUp(0))
        {
            if(!inspectPanning && located)SelectInspection(x,y);
            inspectHeld=inspectPanning=false;
        }
        else if(!Input.GetMouseButton(0))inspectHeld=inspectPanning=false;
    }
    private void EscapeToInspection()
    {
        SetBrush(SandboxBrush.Inspect);
        pinned=false;inspectedColonist=null;SelectedDevice=null;SelectedAir=null;
        selectedPipeIndex=-1;inspectedUtilityLayer=0;ColonyPanel=PerformancePanel=false;
        buttonController.CloseWindows();
        nextInterface=0;
    }
    public bool PerformancePanel;
    public void TogglePerformance(){PerformancePanel=!PerformancePanel;ColonyPanel=false;}
    internal string SelectedEquipmentTitle
    {
        get
        {
            if (HasSelectedPipe) return selectedWaterPipe ? "Liquid pipe" : "Gas pipe";
            if (SelectedAir != null) return SelectedAir.Airlock ? "Airlock" : SelectedAir.IsHatch ? "Hatch" : "Fan";
            if (SelectedDevice == null) return "Equipment";
            if (SelectedDevice.Kind == DeviceKind.GasPump) return GasPumpSpec.For(SelectedDevice.PumpModel).Name;
            switch (SelectedDevice.Kind)
            {
                case DeviceKind.HeatSource: return "RTG";
                case DeviceKind.Generator: return "Peltier generator";
                case DeviceKind.StarterStore: return "Stasis storage";
                case DeviceKind.Scrubber: return "CO2 scrubber";
                case DeviceKind.ChipFabricator: return "Microcontroller maker";
                case DeviceKind.Fabricator: return "Plastic reactor";
                case DeviceKind.LiquidPump: return "Liquid pump";
                case DeviceKind.GasCanister: return "Gas canister";
                case DeviceKind.GasVent: return SelectedDevice.InlineValve ? "Gas inline valve" : "Gas vent";
                case DeviceKind.LiquidVent: return SelectedDevice.InlineValve ? "Liquid inline valve" : "Liquid vent";
                case DeviceKind.AlgaePlanter: return "Algae planter";
                case DeviceKind.VoltageRegulator: return "Voltage regulator";
                case DeviceKind.EnvironmentMonitor: return "Environment monitor";
                case DeviceKind.FillingStation: return "Cylinder filling station";
                case DeviceKind.GearWorkstation: return "Gear workstation";
                case DeviceKind.RescueRocket: return "Rescue rocket";
                case DeviceKind.FuelCell: return "Fuel cell";
                case DeviceKind.HaberBosch: return "Ammonia reactor";
                case DeviceKind.AmmoniaCatalyst: return "NH3 catalyst";
                default: return SelectedDevice.Kind.ToString();
            }
        }
    }

    internal void SelectCrewMember(int index)
    {
        if (index < 0 || index >= World.Colonists.Count) return;
        var person = World.Colonists[index];
        pinned = true;
        inspectedColonist = commandColonist = person;
        inspectedX = person.X;
        inspectedY = person.Y;
        SelectedAir = null;
        SelectedDevice = null;
        selectedPipeIndex = -1;
        inspectedUtilityLayer = 0;
        ColonyPanel = PerformancePanel = false;
        buttonController.HideBuilding();
        buttonController.ResetInspectionScroll();
        nextInterface = 0;
    }

    private void SelectInspection(int x,int y)
    {
        bool wasPinned=pinned;int oldX=inspectedX,oldY=inspectedY;
        var oldWireEdge=inspectedWireEdge;
        int oldPipe=selectedPipeIndex,oldLayer=inspectedUtilityLayer;bool oldWaterPipe=selectedWaterPipe;
        Colonist oldPerson=inspectedColonist;AirMover oldAir=SelectedAir;SimulationDevice oldDevice=SelectedDevice;
        buttonController.ResetInspectionScroll();buttonController.HideBuilding();PerformancePanel=ColonyPanel=false;
        inspectedColonist=null;SelectedAir=null;SelectedDevice=null;selectedPipeIndex=-1;
        Vector3 p=Camera.main.ScreenToWorldPoint(Input.mousePosition);
        inspectedUtilityLayer=OverlayRemovalLayer(x,y,p);
        inspectedWireEdge=GridEdge.Nearest(p.x,p.y);
        foreach(var c in World.Colonists)if(PersonHit(c,p)){inspectedColonist=c;break;}
        inspectedDeliveryId=0;
        var marked=World.Work.LatestAt(x,y);
        if(marked?.IsDelivery==true && inspectedUtilityLayer==0)
        {inspectedDeliveryId=marked.Id;inspectedColonist=null;}
        else if(inspectedColonist==null)InspectBuilding(x,y,false);
        bool same=wasPinned && oldLayer==inspectedUtilityLayer && (inspectedUtilityLayer==0 || oldWireEdge.Equals(inspectedWireEdge)) && (inspectedColonist!=null?inspectedColonist==oldPerson:SelectedAir!=null?SelectedAir==oldAir:SelectedDevice!=null?SelectedDevice==oldDevice:HasSelectedPipe?oldPipe==selectedPipeIndex && oldWaterPipe==selectedWaterPipe:oldPipe<0 && oldPerson==null && oldAir==null && oldDevice==null && x==oldX && y==oldY);
        if(same){pinned=false;inspectedColonist=null;SelectedAir=null;SelectedDevice=null;selectedPipeIndex=-1;return;}
        pinned=true;inspectedX=SelectedAir==null?x:SelectedAir.X;inspectedY=SelectedAir==null?y:SelectedAir.Y;
        if(inspectedColonist!=null)commandColonist=inspectedColonist;
        else if(SelectedAir!=null || SelectedDevice!=null || HasSelectedPipe)buttonController.ShowBuilding();
    }
    private double pendingTime;
    private float nextVisual, nextInterface, messageUntil;


    private void Start()
    {
        try
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            if(rtgHeatPower==1000000 || rtgHeatPower==1000 || rtgHeatPower==2000)rtgHeatPower=EntropySimulation.DefaultRtgHeatPower;
            if(solidConductionMultiplier==20000 || solidConductionMultiplier==5000 || solidConductionMultiplier==2500)solidConductionMultiplier=1000;
            cellSize=1;
            width = Mathf.Clamp(width, 16, 200); height = Mathf.Clamp(height, 16, 200);
            if (buttonController == null) buttonController = FindObjectOfType<ButtonController>();
            if (tilePrefab == null || buttonController == null) throw new InvalidOperationException("Assign the tile prefab and ButtonController on GridManager.");
            for(int mask=0;mask<16;mask++){wireSprites[mask]=AirMoverSprite.CreateWire(mask,out wireTextures[mask]);gasPipeSprites[mask]=AirMoverSprite.CreatePipe(mask,false,out gasPipeTextures[mask]);liquidPipeSprites[mask]=AirMoverSprite.CreatePipe(mask,true,out liquidPipeTextures[mask]);}for(int mask=0;mask<16;mask++)for(int level=0;level<=8;level++)waterFillSprites[mask,level]=AirMoverSprite.CreatePipe(mask,true,out waterFillTextures[mask,level],level/8f);ventSprite=AirMoverSprite.CreateVent(out ventTexture);canisterSprite=AirMoverSprite.CreateCanister(out canisterTexture);var ghostShader=Shader.Find("EntropyIncluded/JobGhost");if(ghostShader!=null)jobGhostMaterial=new Material(ghostShader);gasPumpSprite=AirMoverSprite.CreatePump(false,out gasPumpTexture);waterPumpSprite=AirMoverSprite.CreatePump(true,out waterPumpTexture);monitorSprite=AirMoverSprite.CreateControl(false,out monitorTexture);hatchSprite=AirMoverSprite.CreateControl(true,out hatchTexture);edgeSprite=AirMoverSprite.Create(out edgeTexture);batterySprite=AirMoverSprite.CreateBattery(out batteryTexture);storageSprite=AirMoverSprite.CreateEquipment(false,out storageTexture);cartridgeSprite=AirMoverSprite.CreateEquipment(true,out cartridgeTexture);
            ladderSprite=AirMoverSprite.CreateScaffold(true,out ladderTexture);platformSprite=AirMoverSprite.CreateScaffold(false,out platformTexture);
            stairsSprite=AirMoverSprite.CreateColonyIcon(3,out stairsTexture);mineMarker=AirMoverSprite.CreateColonyIcon(0,out mineTexture);buildMarker=AirMoverSprite.CreateColonyIcon(1,out buildTexture);pileSprite=AirMoverSprite.CreateColonyIcon(2,out pileTexture);
            white = LoadSprite("white"); iceSprite = LoadSprite("ice"); arrow = LoadSprite("arrow");
            waterSprites = new Sprite[10]; for (int i = 0; i < 10; i++) waterSprites[i] = LoadSprite("water" + ((i + 1) * 10));
            for (int i = 1; i < PhysicsData.Solids.Length; i++) LoadSprite(PhysicsData.Solids[i].SpriteName);
            initialWidth=width;initialHeight=height;initialSeed=seed;
            isPaused=true;
            GenerateColony(seed); CreateVisuals(); FocusStarter();
            buttonController.Initialize(this, hoverText != null ? hoverText.font : TMP_Settings.defaultFontAsset);
            buttonController.CaptureCommittedStatistics(); lastInspection = BuildInspection();
            SetOverlay(SandboxOverlay.Materials);
            buttonController.Refresh(lastInspection);
            buttonController.OpenColonyMenu(true,false);

        }
        catch (Exception ex) { Debug.LogException(ex, this); enabled = false; }
    }
    internal Sprite BuildMenuSprite(SandboxBrush brush)
    {
        switch (brush)
        {
            case SandboxBrush.WallJob: return LoadSprite("rock");
            case SandboxBrush.AluminiumJob: case SandboxBrush.IronJob: return LoadSprite("metal");
            case SandboxBrush.InsulationJob: return LoadSprite("rockwool");
            case SandboxBrush.LadderJob: return ladderSprite;
            case SandboxBrush.PlatformJob: return platformSprite;
            case SandboxBrush.StairsJob: return stairsSprite;
            case SandboxBrush.RTGJob: return LoadSprite("RTG100");
            case SandboxBrush.PeltierJob: return LoadSprite("peltier");
            case SandboxBrush.ScrubberJob: return cartridgeSprite;
            case SandboxBrush.BatteryJob: return batterySprite;
            case SandboxBrush.GasCanisterJob: case SandboxBrush.EmptyGasCanisterJob: return canisterSprite;
            case SandboxBrush.AirMoverJob: return edgeSprite;
            case SandboxBrush.MonitorJob: return monitorSprite;
            case SandboxBrush.HatchJob: case SandboxBrush.AirlockJob: return hatchSprite;
            case SandboxBrush.WireJob: return wireSprites[3];
            case SandboxBrush.GasPipeJob: return gasPipeSprites[3];
            case SandboxBrush.LiquidPipeJob: return liquidPipeSprites[3];
            case SandboxBrush.GasPumpJob: return gasPumpSprite;
            case SandboxBrush.LiquidPumpJob: return waterPumpSprite;
            case SandboxBrush.GasVentJob: case SandboxBrush.LiquidVentJob:
            case SandboxBrush.GasValve: case SandboxBrush.WaterValve: return ventSprite;
            case SandboxBrush.StorageJob: return storageSprite;
            case SandboxBrush.ToiletJob: case SandboxBrush.AlgaePlanterJob:
                EnsureNeedsSprites();
                return brush == SandboxBrush.ToiletJob ? toiletSprite : algaeSprite;
            case SandboxBrush.FillingStationJob: return IndustrialSprite(DeviceKind.FillingStation);
            case SandboxBrush.AddCarbonateJob: return null;
            case SandboxBrush.RescueRocketJob: return RocketSprite();
            case SandboxBrush.Water: case SandboxBrush.CollectWaterJob: case SandboxBrush.DumpWaterJob:
                return waterSprites[waterSprites.Length-1];
            case SandboxBrush.Ice: return iceSprite;
            case SandboxBrush.AluminiumOre: return LoadSprite(PhysicsData.Solids[(int)SolidKind.AluminiumOre].SpriteName);
            case SandboxBrush.IronOre: return LoadSprite(PhysicsData.Solids[(int)SolidKind.IronOre].SpriteName);
            default:
                return TryColonyPlacement(brush,0,0,out var kind,out _) &&
                    (ColonyWork.IsIndustry(kind) || kind==ColonyJobKind.GearWorkstation)
                    ? IndustrialSprite(kind==ColonyJobKind.GearWorkstation?DeviceKind.GearWorkstation:ColonyWork.IndustryKind(kind))
                    : null;
        }
    }

    private Sprite IndustrialSprite(DeviceKind kind)
    {
        if(!industrialSprites.TryGetValue(kind,out var art))
        {
            var sprite=AirMoverSprite.CreateIndustrial(kind,out var texture);
            art=(sprite,texture);
            industrialSprites.Add(kind,art);
        }
        return art.sprite;
    }

    private Sprite LoadSprite(string name)
    {
        Sprite s;
        if (!sprites.TryGetValue(name, out s)) { s = Resources.Load<Sprite>(name); sprites.Add(name, s); }
        return s;
    }
    private void ClearWorldSelection()
    {
        pinned = false;
        inspectedColonist = commandColonist = null;
        SelectedDevice = null;
        SelectedAir = null;
        selectedPipeIndex = -1;
        inspectedUtilityLayer = 0;
        inspectedDeliveryId=0;
        hoverX = hoverY = inspectedX = inspectedY = -1;
        if (buttonController == null) return;
        buttonController.HideAlarm();
        buttonController.HideBuilding();
        buttonController.ResetInspectionScroll();
    }

    private void GenerateColony(int newSeed)
    {
        var generated=new EntropySimulation(initialWidth,initialHeight,1);
        ColonyWorldGenerator.Generate(generated,newSeed);
        InstallWorld(generated,true);
    }
    private void InstallWorld(EntropySimulation next,bool fresh)
    {
        bool resize=World!=null && (World.Width!=next.Width || World.Height!=next.Height);
        ReleasePressureBackend();
        selectedJobIds.Clear();
        World=next;
        width=next.Width;height=next.Height;cellSize=(float)next.CellSize;
        if(!fresh)localGasTimesteps=World.LocalGasTimesteps;
        ClearWorldSelection();
        AttachPressureBackend();
        if(fresh)World.ResetLedger();
        if(resize)CreateVisuals();
        physicsVisualPending=false;
        dirty=immediateVisualRefresh=true;
        lastCompletedVisualTime=-1;
        pendingTime=manualStepRemaining=0;
        waitingPaint.Clear();boundaryActions.Clear();pendingVoltageSettings.Clear();
        undo.Clear();redo.Clear();
        rateWindowStart = Time.unscaledTime; rateWindowFrames = 0;
        ResetPlaybackMeasurement();
        CaptureVisualSnapshot();
    }
    private void PlaceInitial(int x, int y, CellState cell, SimulationDevice device = null)
    {
        if (!World.Contains(x, y)) return;
        World.Cells[World.Index(x, y)] = cell;
        if (device != null) { device.X = x; device.Y = y; World.Devices.Add(device); }
    }
    private void Line(int from, int to, int y, SolidKind kind, double t)
    { for (int x = from; x <= to; x++) PlaceInitial(x, y, MakeSolid(kind, t)); }
    private CellState MakeSolid(SolidKind kind, double t)
    {
        CellState c = new CellState { Solid = kind, SolidMass = PhysicsData.Solids[(int)kind].Density * World.CellVolume };
        c.SetTemperature(t); return c;
    }
    private CellState MakeAir(double t, int y)
    {
        CellState c = new CellState();
        double p = 101325 * Math.Exp(-0.029 * World.Gravity * y * World.CellSize / (PhysicsData.R * t));
        double vapourPressure = Math.Min(p * 0.03, PhysicsData.SaturationPressure(t) * 0.35);
        double dry = (p - vapourPressure) * World.CellVolume / (PhysicsData.R * t);
        c.Moles[0] = dry * 0.21; c.Moles[2] = dry * 0.7896; c.Moles[3] = dry * 0.0004;
        c.Moles[4] = vapourPressure * World.CellVolume / (PhysicsData.R * t);
        c.SetTemperature(t); return c;
    }
    private void CreateVisuals()
    {
        foreach(var marker in plasticDepositViews.Values)Destroy(marker.gameObject);
        plasticDepositViews.Clear();
        if(surface!=null)surface.Dispose(); foreach(var r in solidSprites.Values)if(r!=null)Destroy(r.gameObject);solidSprites.Clear();
        surface=new GridSurface(World.Width,World.Height,transform);
        int count=World.Cells.Length;
        surfaceData=new Color[count];dirtData=new Color[count];
        targetSprites=new Sprite[count];targetColours=new Color[count];blendFromColours=new Color[count];
        targetAngles=new float[count];blendFromAngles=new float[count];hasVisualTargets=false;
        immediateVisualRefresh=true;
        dirty = true;
    }
    internal static int PriorityShortcut(string typed,bool increase,bool decrease)
    {
        foreach(char key in typed??"")
        {
            increase|=key=='+';
            decrease|=key=='-';
        }
        return (increase?1:0)-(decrease?1:0);
    }

    private MaterialStack selectedGear;
    private Sprite rocketSprite;
    private readonly Dictionary<SimulationDevice,SpriteRenderer[]> rocketTankViews=
        new Dictionary<SimulationDevice,SpriteRenderer[]>();
    private void RefreshRocketTanks(SimulationDevice device,SpriteRenderer hull)
    {
        if(device.Rocket==null)return;
        if(!rocketTankViews.TryGetValue(device,out var tanks))
        {
            tanks=new SpriteRenderer[2];
            for(int i=0;i<tanks.Length;i++)
            {
                var obj=new GameObject(i==0?"Liquid oxygen level":"Liquid hydrogen level",typeof(SpriteRenderer));
                obj.transform.SetParent(hull.transform,false);
                tanks[i]=obj.GetComponent<SpriteRenderer>();
                tanks[i].sprite=white;
                tanks[i].color=i==0?new Color(.28f,.80f,1):new Color(.78f,.48f,1);
            }
            rocketTankViews.Add(device,tanks);
        }
        SetLevel(tanks[0],-15/32f,device.Rocket.OxygenKg/EntropySimulation.RocketOxygenKg);
        SetLevel(tanks[1],15/32f,device.Rocket.HydrogenKg/EntropySimulation.RocketHydrogenKg);
        void SetLevel(SpriteRenderer tank,float x,double fraction)
        {
            float height=(float)PhysicsData.Clamp(fraction,0,1)*(54/32f);
            tank.gameObject.SetActive(height>0);
            tank.transform.localPosition=new Vector3(x,-29/32f+height/2,-.01f);
            tank.transform.localScale=new Vector3(18/32f,height,1);
        }
    }
    private Sprite RocketSprite()
    {
        if(rocketSprite!=null)return rocketSprite;
        rocketSprite=AirMoverSprite.CreateRocket(out var texture);
        utilityTextures.Add(texture);
        return rocketSprite;
    }
    private static string GearName(MaterialStack gear)=>gear.Equipment==DeviceKind.SpaceSuit?"space suit":"cylinder mask";
    private static string TankLabel(MaterialStack gear)=>
        gear.CylinderTotal<=0?"Empty":$"{gear.CylinderTotal/Colonist.SuitOxygenCapacity:P0} full"+
        $"\nO2 {gear.SuitOxygen/gear.CylinderTotal:P1} | CO2 {gear.CylinderMoles(3)/gear.CylinderTotal:P2} | NH3 {1e6*gear.CylinderMoles(5)/gear.CylinderTotal:0.#} ppm"+
        $"\nN2 {gear.CylinderMoles(2)/gear.CylinderTotal:P1} | H2 {gear.CylinderMoles(1)/gear.CylinderTotal:P1} | H2O {gear.CylinderMoles(4)/gear.CylinderTotal:P1}";

    private MaterialStack GearSelection(List<MaterialStack> choices)
        =>choices.Contains(selectedGear)?selectedGear:choices.Count>0?choices[0]:null;

    private string GearSelectionDescription(Colonist person)
    {
        var choices=World.Work.GearWithinReach(person);
        var gear=GearSelection(choices);
        return gear==null?"":"\nSelected gear "+(choices.IndexOf(gear)+1)+"/"+choices.Count+
            ": "+GearName(gear)+" | "+TankLabel(gear);
    }

    public void CycleColonistGear()
    {
        var person=GearTarget;
        if(person==null || person.Suit!=null)return;
        var choices=World.Work.GearWithinReach(person);
        if(choices.Count==0){Notify("Move within reach of gear at a filling station, workbench or storage.");return;}
        selectedGear=choices[(choices.IndexOf(GearSelection(choices))+1)%choices.Count];
        lastInspection=BuildInspection();nextInterface=0;
    }

    public void FillColonistCylinder()
    {
        var person=GearTarget;
        if(person==null || person.Suit!=null)return;
        var gear=GearSelection(World.Work.GearWithinReach(person));
        bool paused=isPaused;
        AtBoundary(()=>
        {
            isPaused=paused;
            World.FillGearCylinder(person,gear,out string message);
            Notify(message);
            lastInspection=BuildInspection();nextInterface=0;
        });
    }

    public void ToggleColonistSuit()
    {
        var person=GearTarget;
        if(person==null)return;
        var gear=GearSelection(World.Work.GearWithinReach(person));
        bool paused=isPaused;
        AtBoundary(()=>
        {
            isPaused=paused;
            var worn=person.Suit;
            if(!World.Work.ToggleSuit(person,gear))
            {
                Notify(worn!=null?"Return to a filling station, workbench or storage cabinet to remove the gear.":
                    "Select gear with a charged cylinder within reach.");
                return;
            }
            selectedGear=person.Suit??worn;
            lastInspection=BuildInspection();nextInterface=0;
            Notify(person.Suit!=null?"Equipped "+GearName(person.Suit)+".":"Gear returned.");
        });
    }

    private string RocketDescription(SimulationDevice device)
    {
        var cargo=device.Rocket;
        if(cargo==null)return "RESCUE ROCKET";
        if(cargo.Launched)return "EXPEDITION COMPLETE\nThe crew is on its way home.";
        return $"RESCUE ROCKET\nLiquid oxygen {cargo.OxygenKg:0.##} / {EntropySimulation.RocketOxygenKg} kg (bottom left inlet)"+
            $"\nLiquid hydrogen {cargo.HydrogenKg:0.##} / {EntropySimulation.RocketHydrogenKg} kg (bottom right inlet)"+
            $"\nClean water {cargo.Water.LiquidMass:0.##} / {EntropySimulation.RocketWaterKg} kg (bottom centre inlet)"+
            $"\nFood {cargo.FoodCarbon:0.##} / {EntropySimulation.RocketFoodCarbon} kg of food carbon"+
            "\nLoad food from colony reserves. Bring all surviving colonists within reach to launch.\n"+
            World.LaunchBlocker(device);
    }

    internal static Color MaterialsAirTint(CellState air,double volume)
    {
        double scale=PhysicsData.R*air.Temperature/air.GasVolume(volume);
        double oxygen=air.Moles[0]*scale;
        float breathable=(float)PhysicsData.Clamp(oxygen/18000,0,1);
        var neutral=Color.Lerp(new Color(.53f,.56f,.59f),new Color(.66f,.82f,.86f),breathable);
        double hazard=Math.Max((air.Moles[3]*scale-500)/4500,
            Math.Max((air.Moles[5]*scale-2)/18,(oxygen-60000)/40000));
        var airTint=Color.Lerp(neutral,new Color(.78f,.60f,.40f),(float)PhysicsData.Clamp(hazard,0,1));
        float density=(float)PhysicsData.Clamp(air.Pressure(volume)/10000,0,1);
        return Color.Lerp(new Color(.025f,.031f,.04f),airTint,density);
    }

    private void RefreshJobPriorityBadge(ColonyJob job,int stackIndex)
    {
        int rank=World.Work.DispatchPriority(job);
        if(rank<=0 || stackIndex>=9)
        {
            if(jobPriorityViews.TryGetValue(job.Id,out var old))old.sprite=null;
            return;
        }
        if(!jobPrioritySprites.TryGetValue(rank,out var badge))
        {
            badge=AirMoverSprite.CreatePriorityBadge(rank,out var texture);
            jobPrioritySprites.Add(rank,badge);utilityTextures.Add(texture);
        }
        if(!jobPriorityViews.TryGetValue(job.Id,out var view))
        {
            view=new GameObject("Job priority",typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            jobPriorityViews.Add(job.Id,view);
        }
        view.sprite=badge;
        float x=job.X+(job.OnEdge && !job.EdgeVertical?.5f:.30f)-.30f*(stackIndex%3);
        float y=job.Y+(job.OnEdge && job.EdgeVertical?.5f:.32f)-.27f*(stackIndex/3);
        // Keep the badge upright for rotated placements, pipes and wires.
        view.transform.position=new Vector3(x,y,-.31f);
        view.transform.localScale=new Vector3(.33f,.33f,1);
        view.color=selectedJobIds.Contains(job.Id)?new Color(.62f,.94f,1):Color.white;
    }

    private void Update()
    {
        if (World == null || buttonController == null) return;
        if(buttonController.MenuOpen)
        {
            CameraController.InputBlocked=true;
            if(Input.GetKeyDown(KeyCode.Escape))buttonController.MenuBack();
            return;
        }
        if(buttonController.GuideModal)
        {
            CameraController.InputBlocked=true;
            if(Input.GetKeyDown(KeyCode.Escape))buttonController.DismissGuideModal();
            return;
        }
        bool escape=Input.GetKeyDown(KeyCode.Escape);
        if(escape)EscapeToInspection();
        CameraController.InputBlocked=buttonController.TypingLogic;
        if(!buttonController.TypingLogic){
        if (Input.GetKeyDown(KeyCode.Space)) TogglePause();
        if (Input.GetKeyDown(KeyCode.Period)) Step();
        if (Input.GetKeyDown(KeyCode.C)) SetBrush(SandboxBrush.Inspect);
        if (Input.GetKeyDown(KeyCode.R)) RotateGenerator();
        if (Input.GetKeyDown(KeyCode.Home)) FitCamera();
        if (Input.GetKeyDown(KeyCode.Alpha1)) SetOverlay(SandboxOverlay.Materials);
        if (Input.GetKeyDown(KeyCode.Alpha2)) SetOverlay(SandboxOverlay.Temperature);
        if (Input.GetKeyDown(KeyCode.Alpha3)) SetOverlay(SandboxOverlay.Pressure);
        if (Input.GetKeyDown(KeyCode.Alpha4)) SetOverlay(SandboxOverlay.Flow);
        if (Input.GetKeyDown(KeyCode.Alpha5)) SetOverlay(SandboxOverlay.Composition);
        if (Input.GetKeyDown(KeyCode.Alpha6)) SetOverlay(SandboxOverlay.Pipes);if(Input.GetKeyDown(KeyCode.Alpha7))SetOverlay(SandboxOverlay.Electricity);
        bool modifier = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) || Input.GetKey(KeyCode.LeftCommand);
        if(modifier && Input.GetKeyDown(KeyCode.S))Save();
        if(modifier && Input.GetKeyDown(KeyCode.L))Load();
        if(buttonController.MenuOpen)return;
        if (modifier && Input.GetKeyDown(KeyCode.Z)) Undo();
        if (modifier && Input.GetKeyDown(KeyCode.Y)) Redo();
        }
        int x, y; bool located = Locate(out x, out y);
        if(located){hoverX=x;hoverY=y;}else if(EventSystem.current==null || !EventSystem.current.IsPointerOverGameObject()){hoverX=hoverY=-1;}
        int priorityDelta=PriorityShortcut(Input.inputString,
            Input.GetKeyDown(KeyCode.KeypadPlus) || Input.GetKeyDown(KeyCode.RightBracket),
            Input.GetKeyDown(KeyCode.KeypadMinus) || Input.GetKeyDown(KeyCode.LeftBracket));
        if(!buttonController.TypingLogic && priorityDelta!=0 && (located || HasPriorityTargets))
        {
            int delta=priorityDelta;
            if(HasPriorityTargets)ChangeJobPriority(delta);
            else
            {
                var at=Camera.main.ScreenToWorldPoint(Input.mousePosition);
                var edge=GridEdge.Nearest(at.x,at.y);
                int layer=OverlayRemovalLayer(x,y,at);
                var job=(Overlay==SandboxOverlay.Electricity?World.Work.WireOrder(edge):null)??
                    (layer!=0?World.Work.UtilityOrder(x,y,layer):World.Work.At(x,y))??World.Work.EdgeAt(edge);
                if(job!=null)ChangeJobPriorities(new List<ColonyJob>{job},delta);
            }
        }
        if(TestingMode && located && Input.GetKeyDown(KeyCode.N))
        {
            int px=x,py=y;bool paused=isPaused;
            AtBoundary(()=>{if(Colonist.Fits(World,px,py))World.SpawnColonist(px,py);else Notify("A colonist needs two clear tiles.");isPaused=paused;});
        }
        if(!escape)HandleInspectPointer(located,x,y);
        if(Input.GetMouseButtonDown(1))rightClickStart=Input.mousePosition;
        if(Input.GetMouseButtonUp(1) && located && Brush==SandboxBrush.Inspect && Math.Abs(Input.mousePosition.x-rightClickStart.x)+Math.Abs(Input.mousePosition.y-rightClickStart.y)<5)
        {
            Colonist person=commandColonist??(World.Colonists.Count>0?World.Colonists[0]:null);int px=x,py=y;bool paused=isPaused;
            if(person!=null)AtBoundary(()=>{person.OrderMove(px,py);isPaused=paused;});
        }
        if (Input.GetMouseButtonDown(0) && located && Brush != SandboxBrush.Inspect)
        {
            if (waitingPaint.Count == 0) strokeHasSnapshot = false;
            painted.Clear();paintedEdges.Clear(); dragging = true; lastX = lastY = -1;
            StartUtilityStroke(x,y);
            StartRectangle(x,y);
        }
        if (dragging && Input.GetMouseButton(0))
        {
            if(rectangleStroke)
            {
                if(located){rectangleEndX=x;rectangleEndY=y;}
            }
            else if(utilityStrokeLayer!=0)
            {
                if(located)SampleUtilityStroke(x,y,Camera.main.ScreenToWorldPoint(Input.mousePosition));
                else utilityPointerValid=false;
            }
            else if (located) { PaintLine(lastX < 0 ? x : lastX, lastY < 0 ? y : lastY, x, y); lastX = x; lastY = y; }
            else lastX = lastY = -1;
        }
        if (Input.GetMouseButtonUp(0))
        {
            if(dragging && utilityStrokeLayer!=0 && located)
                SampleUtilityStroke(x,y,Camera.main.ScreenToWorldPoint(Input.mousePosition));
            if(dragging && rectangleStroke)
            {
                if(located){rectangleEndX=x;rectangleEndY=y;}
                FinishRectangle(located);
            }
            else if(dragging)FinishUtilityStroke();
            dragging=false;
        }
        if (!Application.isFocused) { dragging=false;rectangleStroke=false;utilityStrokeLayer=0; }
        RunBoundaryWork();
        if(buttonController.MenuOpen)return;
        PumpPhysics();
        RunBoundaryWork();
        if(buttonController.MenuOpen)return;
        UpdateFrameRates();
        if (World.Fault==null && dirty && Time.unscaledTime >= nextVisual)
        { RefreshVisuals(); nextVisual = Time.unscaledTime + 1f / visualUpdatesPerSecond; dirty = false; }
        AnimatePipeFeedback();
        if (Time.unscaledTime >= nextInterface)
        {
            nextInterface = Time.unscaledTime + 0.15f;
            if (Message != null && Time.unscaledTime > messageUntil) Message = null;
            if (!World.IsBusy && World.Fault==null) lastInspection = BuildInspection();
            buttonController.Refresh(lastInspection);
        }
    }
    public void ResetMutedWarnings(){World.Alerts.MutedWarnings=new string[0];Notify("Muted warnings restored.");}
    public void AcknowledgeAlarm(bool resume,bool mute=false){World.AcknowledgeAlerts(mute);buttonController.HideAlarm();isPaused=World.ExpeditionWon || !resume;pendingTime=manualStepRemaining=0;}
    public void SaveAlertMessages(string co2,string heat){bool paused=isPaused;AtBoundary(()=>{World.Alerts.CO2Message=(co2??"").Substring(0,Math.Min(240,(co2??"").Length));World.Alerts.TemperatureMessage=(heat??"").Substring(0,Math.Min(240,(heat??"").Length));isPaused=paused;Notify("Alert messages saved.");});}
    public void ConfigureAlert(int action){bool paused=isPaused;AtBoundary(()=>{var a=World.Alerts;if(action==0)a.HighCO2=!a.HighCO2;if(action==1)a.HighTemperature=!a.HighTemperature;if(action==2 || action==3)a.CO2Percent=PhysicsData.Clamp(a.CO2Percent+(action==2?-.1:.1),.1,100);if(action==4 || action==5)a.TemperatureC=PhysicsData.Clamp(a.TemperatureC+(action==4?-1:1),-100,1000);isPaused=paused;});}
    internal string SimulationWorkStatus
    {
        get
        {
            if(World.Fault!=null)return World.Fault;
            if(World.PendingAlert.Length>0)return "Paused for an alert";
            if(World.ExpeditionWon)return "Expedition complete";
            if(World.IsBusy)
            {
                string activity=World.WaitingForPressureBackend?"Waiting for pressure backend":World.WorkPhase;
                return $"{activity} | active step {World.ActiveStepWallSeconds:0.00} s wall time | {World.ActiveStepSlices:N0} work slices";
            }
            if(dragging)return "Waiting for placement drag to finish";
            if(waitingPaint.Count>0 || boundaryActions.Count>0)return "Applying queued edits";
            return isPaused?"Paused":"Between simulation steps";
        }
    }

    private void PumpPhysics()
    {
        PhysicsStepsThisFrame = 0; PhysicsWorkMilliseconds = 0;
        if (World.Fault != null || World.ExpeditionWon) return;
        bool running = !isPaused && !dragging && waitingPaint.Count == 0 && boundaryActions.Count == 0;
        if (running) pendingTime = Math.Min(pendingTime + Time.unscaledDeltaTime * PlaybackSpeed, PlaybackSpeed * 0.2 + 1);
        if (!World.IsBusy && !running && manualStepRemaining <= 1e-10) return;
        double request = manualStepRemaining > 0 ? manualStepRemaining : running ? pendingTime : 0;
        
        double advanced = World.Pump(request, maximumSubsteps, physicsMillisecondsPerFrame);
        if (manualStepRemaining > 0) manualStepRemaining = Math.Max(0, manualStepRemaining - advanced);
        else pendingTime = Math.Max(0, pendingTime - advanced);
        PhysicsStepsThisFrame = World.LastSubsteps; PhysicsWorkMilliseconds = World.LastFrameWorkMilliseconds;
        // Completed snapshots are captured before Pump starts the next step.
        if(World.PendingAlert.Length>0){isPaused=true;pendingTime=manualStepRemaining=0;buttonController.ShowAlarm(World.PendingAlert);}
        if (World.Fault != null)
        {
            isPaused=true;
            pendingTime=manualStepRemaining=0;
            if(World.StepException!=null)Debug.LogException(World.StepException,this);
            Notify(World.Fault);
        }
    }
    private void UpdateFrameRates()
    {
        float now=Time.unscaledTime;
        double sampleSeconds=now-playbackSampleTime;
        if(sampleSeconds>0)
        {
            double delta=World.Time-playbackSampleSimulation;
            double retention=Math.Exp(-sampleSeconds/5);
            MeasuredPlayback=isPaused?0:MeasuredPlayback*retention+Math.Max(0,delta)/sampleSeconds*(1-retention);
            playbackSampleTime=now;
            playbackSampleSimulation=World.Time;
        }
        rateWindowFrames++; float elapsed = Time.unscaledTime - rateWindowStart;
        if (elapsed < 0.75f) return;
        RenderFramesPerSecond = rateWindowFrames / elapsed;
        rateWindowFrames = 0; rateWindowStart = Time.unscaledTime;
    }
    private void AtBoundary(Action action,bool notify=true)
    {
        if (!World.IsBusy) { action(); return; }
        isPaused = true; manualStepRemaining = pendingTime = 0;
        boundaryActions.Enqueue(action);
        if(notify)Notify("Finishing the current step before applying that action.");
    }
    private void RunBoundaryWork()
    {
        if (World.IsBusy) return;
        if (waitingPaint.Count > 0)
        {
            EnsureStrokeSnapshot();
            for (int i = 0; i < waitingPaint.Count; i++) ApplyPlacement(waitingPaint[i]);
            waitingPaint.Clear(); CaptureVisualSnapshot(); dirty = true;
        }
        while (!World.IsBusy && boundaryActions.Count > 0) boundaryActions.Dequeue()();
    }
    private void EnsureStrokeSnapshot()
    {
        if (strokeHasSnapshot) return;
        PushHistory(undo, World.Capture()); redo.Clear(); strokeHasSnapshot = true;
    }
    private bool Locate(out int x, out int y)
    {
        x = y = -1;
        if (Camera.main == null || (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())) return false;
        Vector3 p = Camera.main.ScreenToWorldPoint(Input.mousePosition);
        // Tiles are centred on integer positions, with edges at half-integers.
        x = Mathf.FloorToInt(p.x + 0.5f); y = Mathf.FloorToInt(p.y + 0.5f);
        return World.Contains(x, y);
    }
    private readonly HashSet<GridEdge> paintedEdges=new HashSet<GridEdge>();
    private bool PaintEdgePointer()
    {
        bool edgeTool=Brush==SandboxBrush.AirMoverJob || Brush==SandboxBrush.HatchJob || Brush==SandboxBrush.AirlockJob || Brush==SandboxBrush.Fan || Brush==SandboxBrush.Turbine || Brush==SandboxBrush.PressurePump;
        if(!edgeTool && Brush!=SandboxBrush.MineJob && Brush!=SandboxBrush.RecycleJob && Brush!=SandboxBrush.RemoveEquipment && Brush!=SandboxBrush.CancelJob)return false;
        var p=Camera.main.ScreenToWorldPoint(Input.mousePosition);
        if(Brush==SandboxBrush.CancelJob && Overlay==SandboxOverlay.Electricity)
        {
            var wireEdge=GridEdge.Nearest(p.x,p.y);
            if(World.Work.WireOrder(wireEdge)!=null)
            {
                if(paintedEdges.Add(wireEdge))
                {
                    bool paused=isPaused;
                    AtBoundary(()=>{EnsureStrokeSnapshot();World.Work.CancelWireOrder(wireEdge);
                        isPaused=paused;dirty=immediateVisualRefresh=true;},notify:false);
                }
                return true;
            }
        }
        if(Brush==SandboxBrush.CancelJob && (Overlay==SandboxOverlay.Pipes || Overlay==SandboxOverlay.Pressure) &&
            Locate(out int pipeX,out int pipeY))
        {
            int layer=OverlayRemovalLayer(pipeX,pipeY,p);
            var pipeEdge=GridEdge.Nearest(p.x,p.y);
            if(layer!=0 && World.Work.PipeOrder(pipeEdge,layer==2)!=null)
            {
                if(paintedEdges.Add(pipeEdge))
                {
                    bool paused=isPaused;
                    AtBoundary(()=>{EnsureStrokeSnapshot();World.Work.CancelPipeOrder(pipeEdge,layer==2);
                        isPaused=paused;dirty=immediateVisualRefresh=true;},notify:false);
                }
                return true;
            }
        }
        if(Brush==SandboxBrush.CancelJob && Locate(out int x,out int y) && OverlayRemovalLayer(x,y,p)!=0)return false;
        GridEdge edge=PlacementEdge(p,Brush==SandboxBrush.AirlockJob);if(!edge.Valid(World)){if(edgeTool)Notify("Outside the map");return edgeTool;}
        double distance=edge.Vertical?Math.Abs(p.y-edge.Y-.5):Math.Abs(p.x-edge.X-.5);
        if(!edgeTool && (BrushRadius>0 || distance>.2 || World.EdgeBuildingAt(edge)==null && World.Work.EdgeAt(edge)==null))return false;
        if(!paintedEdges.Add(edge))return true;var brush=Brush;bool testing=TestingMode;float head=fanPressureRisePa;bool manual=ManualBuildFor(brush);
        Action apply=()=>{EnsureStrokeSnapshot();
            if(brush==SandboxBrush.CancelJob)World.Work.CancelEdge(edge);
            else if(testing && (brush==SandboxBrush.MineJob || brush==SandboxBrush.RemoveEquipment))World.RemoveTestingEdge(edge);
            else if(brush==SandboxBrush.MineJob || brush==SandboxBrush.RecycleJob)
            {
                if(!World.Work.DesignateEdge(ColonyJobKind.RemoveEdge,edge))Notify(World.Work.EdgeBlocker(edge));
                else World.Work.EdgeAt(edge).Recycle=brush==SandboxBrush.RecycleJob;
            }
            else if(testing)
            {
                if(!World.OverrideTestingEdge(new AirMover{Edge=edge,IsHatch=brush==SandboxBrush.HatchJob || brush==SandboxBrush.AirlockJob,Airlock=brush==SandboxBrush.AirlockJob,ManualControls=manual,
                    Mode=brush==SandboxBrush.Turbine?AirMoverMode.Turbine:AirMoverMode.Pump,
                    PressureRisePa=head,
                    VolumePerSecond=1}))Notify(brush==SandboxBrush.AirlockJob?"Airlock needs two clear side-by-side columns, two tiles high.":"This edge cannot hold the machine.");
            }
            else if(!World.Work.DesignateEdge(brush==SandboxBrush.HatchJob || brush==SandboxBrush.AirlockJob?ColonyJobKind.Hatch:ColonyJobKind.AirMover,edge,brush==SandboxBrush.AirlockJob,manual))
                Notify(brush==SandboxBrush.AirlockJob?"Airlock needs two clear side-by-side columns, two tiles high.":World.Work.EdgeBlocker(edge));
            else WarnConstructionShortage(World.Work.EdgeAt(edge));
            CaptureVisualSnapshot();dirty=immediateVisualRefresh=true;};
        if(World.IsBusy)boundaryActions.Enqueue(apply);else apply();return true;
    }
    private void PaintLine(int x0, int y0, int x1, int y1)
    {
        if(PaintEdgePointer())return;
        int dx = Math.Abs(x1 - x0), sx = x0 < x1 ? 1 : -1;
        int dy = -Math.Abs(y1 - y0), sy = y0 < y1 ? 1 : -1, error = dx + dy;
        for (;;)
        {
            for (int oy = -BrushRadius; oy <= BrushRadius; oy++) for (int ox = -BrushRadius; ox <= BrushRadius; ox++)
            {
                int x = x0 + ox, y = y0 + oy;
                if (World.Contains(x, y) && painted.Add(World.Index(x, y)))
                {
                    if (World.IsBusy) waitingPaint.Add(CapturePlacement(x,y));
                    else { EnsureStrokeSnapshot(); PaintCell(x, y); }
                }
            }
            if (x0 == x1 && y0 == y1) break;
            int twice = 2 * error;
            if (twice >= dy) { error += dy; x0 += sx; }
            if (twice <= dx) { error += dx; y0 += sy; }
        }
        if (!World.IsBusy) CaptureVisualSnapshot();
        dirty = true;
    }
    internal bool CollectOnce;
    internal int CarbonateGrams=100,WaterMillilitres=200000;
    internal static int ParseDeliveryUnits(string value)
    {
        if(!decimal.TryParse((value??"").Trim().Replace(',','.'),System.Globalization.NumberStyles.AllowDecimalPoint,
            System.Globalization.CultureInfo.InvariantCulture,out decimal amount) ||
            amount<.001m || amount>ColonyWork.MaxDeliveryUnits/1000m)return 0;
        decimal units=amount*1000;
        return units==decimal.Truncate(units)?(int)units:0;
    }
    public int WireBuildGauge;
    public bool WireBuildInsulated,WireBuildHighVoltage;
    private readonly HashSet<SandboxBrush> manualBuildTools=new HashSet<SandboxBrush>();
    private static bool IsOpeningBrush(SandboxBrush tool)=>tool==SandboxBrush.GasVentJob || tool==SandboxBrush.LiquidVentJob;
    public bool ManualBuildFor(SandboxBrush tool)=>IsOpeningBrush(tool)!=manualBuildTools.Contains(tool);
    public void SetManualBuild(SandboxBrush tool,bool manual)
    {
        if(manual!=IsOpeningBrush(tool))manualBuildTools.Add(tool);else manualBuildTools.Remove(tool);
    }
    public static bool HasControlOptions(SandboxBrush tool)
        =>tool==SandboxBrush.HatchJob || tool==SandboxBrush.AirlockJob || tool==SandboxBrush.AirMoverJob ||
          tool==SandboxBrush.GasVentJob || tool==SandboxBrush.LiquidVentJob || tool==SandboxBrush.GasValve || tool==SandboxBrush.WaterValve;
    public SolidKind WireBuildMaterial=SolidKind.Copper;
    public SolidKind PipeBuildMaterial=SolidKind.Aluminium;
    public bool PipeBuildInsulated;
    public bool SmallLiquidPumpBuild;
    public GasPumpModel GasPumpBuildModel=GasPumpModel.Utility;
    internal static readonly string[] PipePortNames={"Left","Right","Bottom","Top"};
    internal static string MachinePortSideName(int side)=>side==EntropySimulation.CentrePort?"Centre":PipePortNames[side];
    internal static string MachinePortName(DeviceKind kind,int role)
    {
        if(EntropySimulation.HasWaterMachinePorts(kind))
        {
            bool electrolyser=kind==DeviceKind.Electrolyser;
            string flow=(role<2)==electrolyser?" out":" in";
            return (role==0?"Hydrogen":role==1?"Oxygen":"Water")+flow;
        }
        if(role==0)return "Hydrogen in";
        if(role==2)return "Exhaust";
        bool plastic=kind==DeviceKind.Fabricator;
        return role==1?(plastic?"CO2 in":"Nitrogen in"):(plastic?"Water out":"Ammonia out");
    }
    private int QueuedConnectionMask(ColonyJob job)
    {
        int layer=ColonyWork.UtilityLayer(job.Kind);
        if(layer==0)return 0;
        int mask=0;
        for(int side=0;side<4;side++)
        {
            int x=job.X+(side==0?-1:side==1?1:0),y=job.Y+(side==2?-1:side==3?1:0);
            if(World.Contains(x,y) && (UtilityMask(World.Index(x,y),layer)&(1<<(side^1)))==0)
                mask|=1<<side;
        }
        return mask;
    }

    public string BuildCost()
    {
        if(!Locate(out int x,out int y))return "";
        return BuildMenuCost(Brush,x,y);
    }
    public string BuildMenuCost(SandboxBrush tool,int x=0,int y=0)
    {
        if(World==null || !TryColonyPlacement(tool,x,y,out var kind,out var material))return "";
        if(tool==SandboxBrush.DumpWaterJob)return WaterMillilitres>0?(WaterMillilitres*.001).ToString("0.###")+" L / tile":"Enter amount";
        if(tool==SandboxBrush.AddCarbonateJob)return CarbonateGrams>0?(CarbonateGrams*.001).ToString("0.###")+" kg / tile":"Enter amount";
        if(tool==SandboxBrush.WireJob)material=WireBuildMaterial;
        if(tool==SandboxBrush.GasPipeJob || tool==SandboxBrush.LiquidPipeJob)
        {
            kind=tool==SandboxBrush.GasPipeJob?ColonyJobKind.GasPipe:ColonyJobKind.LiquidPipe;
            material=PipeBuildMaterial;
        }
        else if(kind>=ColonyJobKind.RTG && kind!=ColonyJobKind.Wire)material=ColonyWork.ConstructionMetal(kind);
        return World.Work.RecipeLabel(new ColonyJob{X=x,Y=y,Kind=kind,Material=material,
            ManualControls=ManualBuildFor(tool),ModernRecipe=true,WireGauge=WireBuildGauge,WireInsulated=WireBuildInsulated,HighVoltageWire=WireBuildHighVoltage,
            Airlock=tool==SandboxBrush.AirlockJob,SmallLiquidPump=SmallLiquidPumpBuild,PipeInsulated=PipeBuildInsulated,PumpModel=GasPumpBuildModel,UseRecipe=true,BuildEmptyCanister=tool==SandboxBrush.EmptyGasCanisterJob});
    }
    private void ConfigurePipeJob(ColonyJob job)
    {
        if(job==null)return;
        job.ManualControls=ManualBuildFor(Brush);job.ModernRecipe=true;
        if(job.Kind==ColonyJobKind.LiquidPump)
        {
            job.SmallLiquidPump=SmallLiquidPumpBuild;
            job.Horizontal=liquidPumpBuildDirection<2;
            job.ReverseLiquidPump=(liquidPumpBuildDirection&1)==0;
        }
        if(job.Kind==ColonyJobKind.GasPump)job.PumpModel=GasPumpBuildModel;
        if(job.Kind==ColonyJobKind.GasCanister)job.BuildEmptyCanister=Brush==SandboxBrush.EmptyGasCanisterJob;
        if(job.Kind==ColonyJobKind.GasPump || job.Kind==ColonyJobKind.VoltageRegulator)job.Horizontal=HorizontalGenerator;
        if(Brush==SandboxBrush.GasValve || Brush==SandboxBrush.WaterValve)
        {
            job.InlineValve=true;
            job.Horizontal=HorizontalGenerator;
        }
        if(!ColonyWork.IsNetwork(job.Kind))return;
        job.Material=PipeBuildMaterial;
        job.ExplicitPipeMaterial=true;
        job.PipeInsulated=PipeBuildInsulated;
        job.PipeClosedEdges=15;
    }

    private void PaintCell(int x, int y)
    {
        immediateVisualRefresh = true;
        World.Work.RecheckAccessibility();
        if(Brush==SandboxBrush.RemoveGasPipeJob || Brush==SandboxBrush.RemoveLiquidPipeJob || Brush==SandboxBrush.RemoveWireJob)
        {
            RemoveUtilityTile(World.Index(x,y),BrushUtilityLayer(Brush),TestingMode);
            return;
        }
        if(Brush==SandboxBrush.RemoveEquipment){World.RemoveTestingEquipment(x,y);return;}
        if(Brush==SandboxBrush.CancelJob)
        {
            int layer=Camera.main!=null?OverlayRemovalLayer(x,y,Camera.main.ScreenToWorldPoint(Input.mousePosition)):0;
            if(layer!=0)World.Work.CancelUtilityOrder(x,y,layer);
            else World.Work.Cancel(x,y);
            return;
        }
        if(Brush==SandboxBrush.WireJob)
        {
            var edge=new GridEdge(x,y,false);
            if(edge.Valid(World))ApplyWireStrokeEdge(CapturePlacement(x,y),edge,false);
            return;
        }
        ColonyJobKind kind;SolidKind material;
        if(Brush==SandboxBrush.RecycleJob)
        {
            var recycleTarget=World.DeviceAt(x,y);
            if(recycleTarget==null || recycleTarget.Kind==DeviceKind.HeatSource || recycleTarget.Kind==DeviceKind.Scrubber || recycleTarget.Kind==DeviceKind.Generator)
            {Notify("Select recyclable machinery. RTGs, Peltiers and scrubbers can only be packed.");return;}
            if(World.Work.Designate(ColonyJobKind.Mine,x,y))World.Work.LatestAt(x,y).Recycle=true;
            else Notify(World.Work.PlacementBlocker(ColonyJobKind.Mine,x,y));
            return;
        }
        if(TryColonyPlacement(Brush,x,y,out kind,out material))
        {
            if(ColonyWork.IsDelivery(kind))
            {
                bool water=kind==ColonyJobKind.DumpWater;
                if((water?WaterMillilitres:CarbonateGrams)<=0)
                {Notify("Enter 0.001 to 200 "+(water?"L":"kg")+" per tile, up to three decimals.");return;}
                if(!World.Work.Designate(kind,x,y,carbonateGrams:CarbonateGrams,waterMillilitres:WaterMillilitres))
                    Notify("Choose an open tile. Water and carbonate can share a destination.");
                return;
            }
            if(ColonyWork.IsGearOrder(kind))
            {
                if(World.Work.Designate(kind,x,y))WarnConstructionShortage(World.Work.LatestAt(x,y));
                else Notify(World.Work.PlacementBlocker(kind,x,y));
                return;
            }
            if(ColonyWork.IsWaterOrder(kind))
            {
                if(World.At(x,y).BulkWater>1e-8)
                {
                    if(!World.Work.Designate(kind,x,y,material))Notify("Choose an open tile without another order.");
                    else World.Work.LatestAt(x,y).CollectOnce=CollectOnce;
                }
                return;
            }
            if(TestingMode)
            {
                if(kind==ColonyJobKind.RescueRocket && !World.RocketSite(x,y))Notify(World.Work.PlacementBlocker(kind,x,y));
                else PlaceTestingOrder(kind,x,y,material);
                return;
            }
            int layer=BrushUtilityLayer(Brush);
            bool replace=layer!=0 && BuiltUtility(World.Index(x,y),layer) && UtilityDiffers(World.Index(x,y),layer,CapturePlacement(x,y));
            if(World.Work.Designate(kind,x,y,material,replace,Brush==SandboxBrush.EmptyGasCanisterJob))
            {
                var job=World.Work.LatestAt(x,y);ConfigurePipeJob(job);if(job!=null && (kind==ColonyJobKind.Peltier || kind==ColonyJobKind.Electrolyser || kind==ColonyJobKind.FuelCell))job.Horizontal=HorizontalGenerator;
                WarnConstructionShortage(job);
            }
            else Notify(World.Work.PlacementBlocker(kind,x,y));
            return;
        }
        if(!TestingMode)return;
        if(Brush==SandboxBrush.AmmoniumCarbonate)
        {
            if(!World.AddCarbonateDepositForTesting(x,y))Notify("Choose rock or an open tile for the deposit.");
            return;
        }
        // An instant edit supersedes a designation; recover any delivered supplies.
        World.Work.Cancel(x,y);
        if (Brush == SandboxBrush.Warm || Brush == SandboxBrush.Cool)
        { World.AddHeat(World.Index(x, y), World.At(x, y).HeatCapacity * (Brush == SandboxBrush.Warm ? 10 : -10)); return; }
        if(Brush==SandboxBrush.Ladder || Brush==SandboxBrush.Platform || Brush==SandboxBrush.Stairs)
        {
            if(World.At(x,y).IsSolid)return;int i=World.Index(x,y);
            bool remove=Brush==SandboxBrush.Ladder?World.Ladders[i]:Brush==SandboxBrush.Platform?World.Platforms[i]:World.Stairs[i]!=0;
            if(World.Work.Structures[i]!=null){World.Work.Drop(World.Work.Structures[i]);World.Work.Structures[i]=null;}
            World.Ladders[i]=World.Platforms[i]=false;World.Stairs[i]=0;
            if(!remove){if(Brush==SandboxBrush.Ladder)World.Ladders[i]=true;else if(Brush==SandboxBrush.Platform)World.Platforms[i]=true;else World.Stairs[i]=HorizontalGenerator?-1:1;}return;
        }
        CellState c; SimulationDevice device = null;
        if (Brush == SandboxBrush.Aluminium || Brush == SandboxBrush.Rock || Brush == SandboxBrush.Insulation || Brush==SandboxBrush.Iron || Brush==SandboxBrush.AluminiumOre || Brush==SandboxBrush.IronOre)
        {
            SolidKind solid = Brush==SandboxBrush.Iron?SolidKind.Iron:Brush==SandboxBrush.AluminiumOre?SolidKind.AluminiumOre:Brush==SandboxBrush.IronOre?SolidKind.IronOre:Brush == SandboxBrush.Aluminium ? SolidKind.Aluminium : Brush == SandboxBrush.Rock ? SolidKind.Rock : SolidKind.Insulation;
            c = MakeSolid(solid, BrushTemperature);
        }
        else if (Brush == SandboxBrush.HeatSource || Brush == SandboxBrush.Generator || Brush == SandboxBrush.Thermostat || Brush == SandboxBrush.Scrubber)
        {
            c = MakeSolid(Brush == SandboxBrush.Generator ? SolidKind.Generator : Brush==SandboxBrush.Scrubber?SolidKind.Aluminium:SolidKind.Machine, BrushTemperature);if(Brush==SandboxBrush.Scrubber){c.SolidMass=10;c.SetTemperature(BrushTemperature);}if(Brush==SandboxBrush.HeatSource){c.SolidMass=10;c.SetTemperature(BrushTemperature);}
            device = new SimulationDevice { SpareCartridges=new double[0], Kind = Brush == SandboxBrush.HeatSource ? DeviceKind.HeatSource :
                Brush == SandboxBrush.Generator ? DeviceKind.Generator : Brush==SandboxBrush.Scrubber?DeviceKind.Scrubber:DeviceKind.Thermostat,
                HeatPower=rtgHeatPower, Horizontal = HorizontalGenerator, TargetTemperature = BrushTemperature };
            if(device.Kind==DeviceKind.Generator)device.SetRtgDefaults();
        }
        else if (Brush == SandboxBrush.Ice || Brush == SandboxBrush.Water)
        {
            c = new CellState();
            if (Brush == SandboxBrush.Ice) { c.IceMass = PhysicsData.IceDensity * World.CellVolume; c.SetTemperature(Math.Min(PhysicsData.ReferenceTemperature, BrushTemperature)); }
            else
            {
                c = MakeAir(BrushTemperature, y); c.LiquidMass = PhysicsData.WaterDensity * World.CellVolume * 0.7;
                for (int s = 0; s < PhysicsData.GasCount; s++) c.Moles[s] *= 0.3;
                c.SetTemperature(BrushTemperature);
            }
        }
        else if (Brush == SandboxBrush.Air) c = MakeAir(BrushTemperature, y);
        else
        {
            c = new CellState();
            int species = Brush == SandboxBrush.Oxygen ? 0 : Brush == SandboxBrush.Hydrogen ? 1 :
                Brush == SandboxBrush.Nitrogen ? 2 : Brush == SandboxBrush.CarbonDioxide ? 3 : Brush == SandboxBrush.Steam ? 4 : -1;
            double t = Brush == SandboxBrush.Steam ? Math.Max(373.15, BrushTemperature) : BrushTemperature;
            if (species >= 0) c.Moles[species] = 101325 * World.CellVolume / (PhysicsData.R * t);
            c.SetTemperature(t);
        }
        int cellIndex=World.Index(x,y);
        if(World.Work.Structures[cellIndex]!=null){World.Work.Drop(World.Work.Structures[cellIndex]);World.Work.Structures[cellIndex]=null;}
        World.Ladders[cellIndex]=World.Platforms[cellIndex]=false;World.Stairs[cellIndex]=0;
        if(device!=null && device.Kind==DeviceKind.Scrubber)
        {
            if(World.At(x,y).IsSolid || World.DeviceAt(x,y)!=null)return;
            device.X=x;device.Y=y;device.CartridgeBody=c;
            // Testing placement is an explicit external addition.
            var snapshot=World.Capture();snapshot.EditedMass+=c.TotalMass;snapshot.EditedEnergy+=c.Energy+c.TotalMass*World.Gravity*y*World.CellSize;
            var list=new List<SimulationDevice>(snapshot.Devices);list.Add(device);snapshot.Devices=list.ToArray();ReleasePressureBackend();World=EntropySimulation.Restore(snapshot);AttachPressureBackend();return;
        }
        World.ReplaceCell(x, y, c, device);
    }
    public void SetBrush(SandboxBrush brush)
    {
        if(brush==SandboxBrush.Pan)brush=SandboxBrush.Inspect;
        if (brush == SandboxBrush.Inspect) waitingPaint.Clear();
        else if (waitingPaint.Count > 0 && World.IsBusy) { AtBoundary(() => SetBrush(brush)); return; }
        if(!TestingMode && brush!=SandboxBrush.Inspect && !IsColonyBrush(brush))return;
        if(brush!=SandboxBrush.SelectJobs && selectedJobIds.Count!=0)
        {
            selectedJobIds.Clear();dirty=immediateVisualRefresh=true;nextInterface=0;
        }
        Brush=brush;dragging=rectangleStroke=inspectHeld=inspectPanning=false;utilityStrokeLayer=0;
        buttonController.RefreshSelection();
    }
    public void SetOverlay(SandboxOverlay overlay) { Overlay = overlay; buttonController?.ObserveGuideView(overlay); dirty = immediateVisualRefresh = true; if (buttonController != null) buttonController.RefreshSelection(); }
    public void TogglePause() { if(World.ExpeditionWon || World.Fault!=null)return;isPaused = !isPaused; ResetPlaybackMeasurement(); if (!isPaused) lastCompletedVisualTime = Time.unscaledTime; pendingTime = manualStepRemaining = 0; }
    public void SetSpeed(float value) { PlaybackSpeed = Mathf.Clamp(value, 0.25f, 10); pendingTime = 0; }
    public void SetBrushTemperature(double value) { BrushTemperature = PhysicsData.Clamp(value, 1, 2000); }
    public void CycleBrushSize() { BrushRadius = (BrushRadius + 1) % 3; }
    public void RotateGenerator()
    {
        if(Brush==SandboxBrush.LiquidPumpJob)
            liquidPumpBuildDirection=liquidPumpBuildDirection==3?0:liquidPumpBuildDirection==0?2:
                liquidPumpBuildDirection==2?1:3;
        else HorizontalGenerator=!HorizontalGenerator;
        dirty=true;
    }
    private static float OutletAngle(int outlet)=>outlet==0?180:outlet==1?0:outlet==2?-90:90;
    public bool LivableScale;
    public void ToggleScale()
    {
        if(!HasOverlayScale)return;
        if(Overlay==SandboxOverlay.Electricity)ElectricalAuto=!ElectricalAuto;
        else if(overlayRanges.Remove(Overlay))autoScaledOverlays.Add(Overlay);
        else if(Overlay!=SandboxOverlay.Temperature){if(!autoScaledOverlays.Add(Overlay))autoScaledOverlays.Remove(Overlay);}
        else if(!AutomaticScale && !LivableScale)autoScaledOverlays.Add(Overlay);
        else if(AutomaticScale){autoScaledOverlays.Remove(Overlay);LivableScale=true;}
        else LivableScale=false;
        dirty=immediateVisualRefresh=true;
    }
    public void ToggleSmoothDisplay() { SmoothDisplay = !SmoothDisplay; if (!SmoothDisplay) blendDuration = 0; }
    public void Step()
    {
        if(World.Fault!=null || World.ExpeditionWon)return;
        if (World.IsBusy) { AtBoundary(Step); return; }
        isPaused = true; pendingTime = 0; manualStepRemaining += 0.05;
    }
    public void ResetWorld() => OpenColonyMenu(false,true);
    private static void PushHistory(List<WorldSnapshot> list, WorldSnapshot state)
    { if (list.Count >= 8) list.RemoveAt(0); list.Add(state); }
    public void Undo() { RestoreHistory(undo, redo); }
    public void Redo() { RestoreHistory(redo, undo); }
    private void RestoreHistory(List<WorldSnapshot> from, List<WorldSnapshot> to)
    {
        if (World.IsBusy) { AtBoundary(() => RestoreHistory(from, to)); return; }
        if (from.Count == 0) { Notify("No saved edit to restore."); return; }
        EntropySimulation restored;
        try { restored = EntropySimulation.Restore(from[from.Count - 1]); }
        catch (ArgumentException error)
        {
            Notify("Could not restore edit. "+error.Message);
            return;
        }
        if(World.Fault==null)PushHistory(to, World.Capture());
        selectedJobIds.Clear();ReleasePressureBackend(); World = restored;ClearWorldSelection();AttachPressureBackend();from.RemoveAt(from.Count - 1);
        isPaused = true; ResetPlaybackMeasurement(); dragging = false; pendingTime = 0; dirty = immediateVisualRefresh = true; CaptureVisualSnapshot();
        Notify("Restored the whole sandbox to that edit. Simulation is paused.");
    }
    public void FitCamera()
    {
        Camera c = Camera.main; if (c == null) return;
        c.transform.position = new Vector3((width - 1) * 0.5f, (height - 1) * 0.5f, -10);
        c.orthographicSize = Mathf.Max(height * 0.58f, width / Mathf.Max(0.1f, c.aspect) * 0.7f);
    }
    public void FocusAlertLocation(int x,int y)
    {
        Camera camera=Camera.main;
        if(camera==null || !World.Contains(x,y))return;
        // Offset to leave the target visible beside the centered alert dialog.
        float dialogOffset=Mathf.Min(.65f*camera.orthographicSize*camera.aspect,8);
        camera.transform.position=new Vector3(x+dialogOffset,y,camera.transform.position.z);
    }
    public void FocusStarter()
    {
        Camera c=Camera.main;if(c==null)return;c.transform.position=new Vector3(width/2,height/2,-10);c.orthographicSize=10;
    }
    private void WarnConstructionShortage(ColonyJob job)
    {
        if(TestingMode)return;
        string shortage=World.Work.ConstructionShortage(job);
        if(shortage.Length>0)Notify("Order queued — short of "+shortage+".");
    }

    public void Notify(string text) { Message = text; messageUntil = Time.unscaledTime + 8; }
    private void OnApplicationFocus(bool focus) { if (!focus) { dragging = false; isPaused = true; pendingTime = 0; } }
    private void OnApplicationPause(bool pause) { if (pause) { dragging = false; isPaused = true; pendingTime = 0; } }
    private void CaptureVisualSnapshot()
    {
        if (World == null || World.IsBusy) return;
        World.RefreshRoomFluidPressure();
        if (visualCells == null || visualCells.Length != World.Cells.Length) visualCells = new CellVisual[World.Cells.Length];
        for (int i = 0; i < visualCells.Length; i++)
        {
            CellState c = World.Cells[i];
            visualCells[i] = new CellVisual { IsSolid = c.IsSolid, Magma=c.LooseMaterial,SolidifiedDeposit=c.SolidifiedDeposit,RichCarbonate=c.AmmoniumCarbonate>=40*World.CellVolume,CarbonateCrust=c.Solid!=SolidKind.None && !c.LooseMaterial && c.AmmoniumCarbonate>.02,Dirtiness=c.Dirtiness,AirTint=MaterialsAirTint(c,World.CellVolume), Solid = c.Solid, Temperature = c.Temperature,
                Pressure = World.RoomFluidPressure(i), Mass = c.TotalMass, GasMoles = c.GasMoles,
                IceFraction = (c.IceMass-c.SnowMass) / PhysicsData.IceDensity / World.CellVolume,
                Snow=c.SnowMass/World.CellVolume,
                CarbonateLayer=c.Solid==SolidKind.None && c.AmmoniumCarbonate>1e-8 &&
                    World.Gravity>0 && World.CarbonateSpaceBelow(i,out _)<=1e-8*World.CellVolume?
                    c.CarbonateVolume/World.CellVolume:0,
                CryogenicFraction = c.CryogenicVolume/World.CellVolume,
                CryoRain=c.CryogenicVolume>0 && World.Gravity>0 && World.CryogenicsCanDrain(i),
                LiquidFraction = c.BulkWater / PhysicsData.WaterDensity / World.CellVolume,
                MineralFraction = c.MineralVolume/World.CellVolume,
                MeltFraction = c.MeltFraction, WindX = World.WindX(i), WindY = World.WindY(i), Composition = CompositionColour(c), OreTint=OreTint(c), Falling = c.FallingWaterMass / PhysicsData.WaterDensity / World.CellVolume, Mist = 1-Math.Exp(-4000*c.FogMass/World.CellVolume) };
        }
        lastInspection = BuildInspection();
        if (buttonController != null) buttonController.CaptureCommittedStatistics();
    }
    private void PrepareBuildingVisualMap()
    {
        int count=World.Cells.Length;if(visualDeviceMap==null || visualDeviceMap.Length!=count){visualDeviceMap=new SimulationDevice[count];visualTerminalFlags=new bool[count];visualEdgeMasks=new int[count];}
        Array.Clear(visualDeviceMap,0,count);Array.Clear(visualTerminalFlags,0,count);Array.Clear(visualEdgeMasks,0,count);
        foreach(var d in World.Devices){int i=World.Index(d.X,d.Y);visualDeviceMap[i]=d;visualTerminalFlags[i]=EntropySimulation.NeedsElectricity(d.Kind);}
        
    }
    private void RefreshVisuals()
    {
        PrepareBuildingVisualMap();
        float previousBlend = blendDuration > 0 ? Mathf.Clamp01((Time.unscaledTime - blendStarted) / blendDuration) : 1;
        float newDuration = SmoothDisplay && hasVisualTargets && !immediateVisualRefresh && physicsVisualPending && lastCompletedVisualTime >= 0
            ? Mathf.Clamp(Time.unscaledTime - lastCompletedVisualTime, 0.05f, 5f) : 0;
        (ScaleMin,ScaleMax)=DefaultRange(Overlay);
        if(overlayRanges.TryGetValue(Overlay,out var custom))(ScaleMin,ScaleMax)=custom;
        if(LivableScale && Overlay==SandboxOverlay.Temperature){ScaleMin=273.15;ScaleMax=313.15;}
        if (AutomaticScale && !HasCustomScale && Overlay != SandboxOverlay.Materials && Overlay != SandboxOverlay.Composition && Overlay!=SandboxOverlay.Pipes && Overlay!=SandboxOverlay.Electricity)
        {
            double low = double.PositiveInfinity, high = double.NegativeInfinity;
            for (int i = 0; i < visualCells.Length; i++)
            {
                CellVisual c = visualCells[i];
                if (c.Mass <= 1e-20 || (Overlay != SandboxOverlay.Temperature && c.IsSolid)) continue;
                double v = OverlayValue(i); low = Math.Min(low, v); high = Math.Max(high, v);
            }
            if(Overlay==SandboxOverlay.Pressure)
                for(int i=0;i<World.Cells.Length;i++)
                {
                    if(World.GasPipes[i]!=null)IncludePressure(World.ConduitPressure(i,false));
                    if(World.LiquidPipes[i]!=null)IncludePressure(World.ConduitPressure(i,true));
                }
            void IncludePressure(double pressure)
            {
                low=Math.Min(low,pressure);high=Math.Max(high,pressure);
            }
            if (PhysicsData.Finite(low) && PhysicsData.Finite(high)) { ScaleMin = low; ScaleMax = Math.Max(low + 0.000001, high); }
        }
        for (int i = 0; i < visualCells.Length; i++)
        {
            RefreshPlasticMarker(i);
            CellVisual c = visualCells[i]; Sprite sprite = white; Color colour = new Color(0.54f, 0.57f, 0.60f);
            double iceFraction = c.IceFraction;
            double fill = c.LiquidFraction+c.CryogenicFraction+c.MineralFraction;
            if (c.IsSolid) { sprite = c.Solid==SolidKind.None?iceSprite:sprites[PhysicsData.Solids[(int)c.Solid].SpriteName]; colour = Color.white;if(Overlay==SandboxOverlay.Materials){if(c.Solid==SolidKind.AluminiumOre)colour=new Color(.9f,.7f,.4f);if(c.Solid==SolidKind.IronOre)colour=new Color(.75f,.28f,.17f);if(c.Solid==SolidKind.Iron)colour=new Color(.5f,.6f,.67f);}}
            else if (iceFraction > 0.95) { sprite = iceSprite; colour = Color.white; }
            
            else if (c.GasMoles < 1e-12) colour = new Color(0.10f, 0.12f, 0.16f);
            if (Overlay == SandboxOverlay.Composition && !c.IsSolid) colour = c.Composition;
            else if (Overlay != SandboxOverlay.Materials && Overlay != SandboxOverlay.Composition && Overlay!=SandboxOverlay.Pipes && Overlay!=SandboxOverlay.Electricity)
            {
                if (Overlay != SandboxOverlay.Flow || !c.IsSolid)
                {
                    float fraction = (float)OverlayFraction(OverlayValue(i),ScaleMin,ScaleMax);
                    colour = Color.HSVToRGB((1 - fraction) * 0.66f, 0.85f, 1);
                }
            }
            float angle = 0;
            if (Overlay == SandboxOverlay.Flow && !c.IsSolid && c.GasMoles > 1e-15 && fill < 0.05 && iceFraction < 0.05)
            {
                sprite = arrow; angle = Mathf.Atan2((float)c.WindY, (float)c.WindX) * Mathf.Rad2Deg;
            }
            if (Overlay == SandboxOverlay.Materials && c.Solid==SolidKind.MixedRock)colour=c.OreTint;
            if(Overlay==SandboxOverlay.Materials && c.IsSolid && c.CarbonateCrust)
                colour=Color.Lerp(colour,new Color(.77f,.83f,.9f),c.RichCarbonate?.46f:.28f);
            if (c.Mass <= 1e-20) { colour = new Color(0.10f, 0.12f, 0.16f); sprite = white; angle = 0; }
            if(Overlay==SandboxOverlay.Materials && !c.IsSolid && iceFraction<=.95)colour=c.AirTint;

            blendFromColours[i] = hasVisualTargets ? Color.Lerp(blendFromColours[i], targetColours[i], previousBlend) : colour;
            blendFromAngles[i] = hasVisualTargets ? Mathf.LerpAngle(blendFromAngles[i], targetAngles[i], previousBlend) : angle;
            if(Overlay==SandboxOverlay.Materials && !c.IsSolid && c.Mist>0)
                colour=Color.Lerp(colour,new Color(.95f,.96f,.97f),(float)c.Mist);
            if(LivableScale && Overlay==SandboxOverlay.Temperature && c.Mass>1e-20){double degrees=c.Temperature-273.15;float fraction=(float)PhysicsData.Clamp(degrees<=20?degrees/40:degrees<=30?.5+(degrees-20)*.04:.9+(degrees-30)*.01,0,1);colour=Color.HSVToRGB((1-fraction)*.66f,.85f,1);}
            bool falling=!c.IsSolid && i>=width && !visualCells[i-width].IsSolid && visualCells[i-width].LiquidFraction<.999 && (c.LiquidFraction>0 || c.Falling>0 || c.CryoRain || c.MineralFraction>0);
            dirtData[i]=new Color((float)PhysicsData.Clamp(c.Dirtiness/(Overlay==SandboxOverlay.Materials?.0001:.01),0,1),(float)(Overlay==SandboxOverlay.Pipes || Overlay==SandboxOverlay.Electricity?0:c.CryogenicFraction),(float)iceFraction,Overlay==SandboxOverlay.Materials?(float)c.CarbonateLayer:0);surfaceData[i]=new Color((float)c.WindX,(float)c.WindY,c.IsSolid?1:falling && iceFraction<.01?2:-(float)iceFraction,(float)(falling?Math.Max(c.LiquidFraction,c.Falling):c.LiquidFraction));
            if(Overlay==SandboxOverlay.Pipes || Overlay==SandboxOverlay.Electricity){colour=new Color(.2f,.22f,.26f);surfaceData[i]=new Color(0,0,c.IsSolid?1:0,0);}
            bool showCooledDeposit=Overlay==SandboxOverlay.Materials && c.SolidifiedDeposit;
            if((c.Magma || showCooledDeposit) && Overlay!=SandboxOverlay.Pipes && Overlay!=SandboxOverlay.Electricity)
                surfaceData[i]=new Color((float)c.LiquidFraction,(float)c.MeltFraction,3,(float)c.MineralFraction);
            SpriteRenderer solidRenderer;
            if(c.IsSolid && !showCooledDeposit || !c.Magma && iceFraction>.95)
            {
                if(!solidSprites.TryGetValue(i,out solidRenderer))
                {
                    GameObject obj=Instantiate(tilePrefab,new Vector3(i%width,i/width,-.01f),Quaternion.identity,transform);
                    solidRenderer=obj.GetComponent<SpriteRenderer>();solidSprites.Add(i,solidRenderer);
                    Collider2D collider=obj.GetComponent<Collider2D>();if(collider!=null)collider.enabled=false;
                }
                var building=visualDeviceMap[i];
                if(building!=null && (building.Kind==DeviceKind.HeatSource || building.Kind==DeviceKind.Scrubber))sprite=LoadSprite("RTG100");
                if(building!=null && building.Kind==DeviceKind.Generator)sprite=LoadSprite("peltier");
                if(building!=null && building.Kind==DeviceKind.Battery)sprite=batterySprite;
                if(building!=null && building.Kind==DeviceKind.StarterStore)sprite=storageSprite;
                if(building!=null && building.Kind==DeviceKind.Scrubber)sprite=cartridgeSprite;
                solidRenderer.transform.rotation=Quaternion.Euler(0,0,building!=null && building.Kind==DeviceKind.Generator && building.Horizontal?90:0);solidRenderer.sprite=sprite;solidRenderer.color=Overlay==SandboxOverlay.Temperature && building!=null?TemperatureTint(World.DeviceTemperature(building)):colour;
            }
            else if(solidSprites.TryGetValue(i,out solidRenderer)) {Destroy(solidRenderer.gameObject);solidSprites.Remove(i);}
            for(int kind=0;kind<3;kind++)
            {
                int key=i*3+kind;bool exists=kind==0?World.Ladders[i]:kind==1?World.Platforms[i]:World.Stairs[i]!=0;SpriteRenderer view;
                if(exists && (!c.IsSolid || kind==1))
                {
                    if(!scaffoldViews.TryGetValue(key,out view)){GameObject obj=new GameObject(kind==0?"Ladder":kind==1?"Platform":"Stairs",typeof(SpriteRenderer));view=obj.GetComponent<SpriteRenderer>();view.sprite=kind==0?ladderSprite:kind==1?platformSprite:stairsSprite;scaffoldViews.Add(key,view);}
                    double mist=Overlay==SandboxOverlay.Materials?c.Mist:0;
                    view.color=new Color(1,1,1,1-.63f*(float)mist);
                    view.transform.position=new Vector3(i%width,i/width+(kind==1?.45f:0),-.04f);view.transform.localScale=new Vector3(kind==2 && World.Stairs[i]<0?-1:1,1,1);
                }
                else if(scaffoldViews.TryGetValue(key,out view)){Destroy(view.gameObject);scaffoldViews.Remove(key);}
            }
            targetSprites[i] = sprite; targetColours[i] = colour; targetAngles[i] = angle;
        }
        RefreshWorkVisuals();
        surface.Upload(targetColours,surfaceData,dirtData,previousBlend,Overlay==SandboxOverlay.Flow,Overlay==SandboxOverlay.Materials,Overlay==SandboxOverlay.Temperature || Overlay==SandboxOverlay.Pressure || Overlay==SandboxOverlay.Flow);
        if (physicsVisualPending) lastCompletedVisualTime = Time.unscaledTime;
        blendStarted = Time.unscaledTime; blendDuration = newDuration; hasVisualTargets = true;
        immediateVisualRefresh = physicsVisualPending = false;
    }
    private readonly Dictionary<int,Sprite> insulatedPipeSprites=new Dictionary<int,Sprite>();
    private readonly Dictionary<int,Sprite> thickWireSprites=new Dictionary<int,Sprite>();
    private readonly List<Texture2D> utilityTextures=new List<Texture2D>();
    private readonly Dictionary<int,SpriteRenderer> powerDots=new Dictionary<int,SpriteRenderer>();

    private Sprite WireSprite(int mask,int gauge,bool insulated=false)
    {
        if(gauge==0 && !insulated)return wireSprites[mask];
        int key=mask+16*(gauge+(insulated?3:0));
        if(thickWireSprites.TryGetValue(key,out var sprite))return sprite;
        sprite=AirMoverSprite.CreateWire(mask,out var texture,gauge,insulated);
        thickWireSprites.Add(key,sprite);utilityTextures.Add(texture);
        return sprite;
    }

    private Sprite WireSpanSprite(int gauge,bool insulated)
    {
        int key=96+gauge+(insulated?3:0);
        if(thickWireSprites.TryGetValue(key,out var sprite))return sprite;
        sprite=AirMoverSprite.CreateWire(3,out var texture,gauge,insulated,true);
        thickWireSprites.Add(key,sprite);utilityTextures.Add(texture);
        return sprite;
    }

    private static Vector3 WireSpanCenter(GridEdge edge,float depth)
        =>new Vector3(edge.X+(edge.Vertical?0:.5f),edge.Y+(edge.Vertical?.5f:0),depth);

    private void RefreshWireSpanVisual(int i,bool vertical)
    {
        int slot=2*i+(vertical?1:0),key=8*World.Cells.Length+slot;
        var span=World.WireSpans[slot];
        if(span==null)
        {
            if(scaffoldViews.TryGetValue(key,out var old)){Destroy(old.gameObject);scaffoldViews.Remove(key);}
            return;
        }
        if(!scaffoldViews.TryGetValue(key,out var view))
        {
            view=new GameObject("Wire link",typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            scaffoldViews.Add(key,view);
        }
        view.sprite=WireSpanSprite(span.Gauge,span.Insulated);
        var edge=new GridEdge(i%width,i/width,vertical);
        view.transform.position=WireSpanCenter(edge,-.175f);
        view.transform.rotation=Quaternion.Euler(0,0,vertical?90:0);
        double reading=ElectricalByCurrent?Math.Abs(vertical?World.WireCurrentUp[i]:World.WireCurrentRight[i]):
            .5*Math.Abs(World.LocalWireVoltage(i)+World.LocalWireVoltage(World.Index(edge.OtherX,edge.OtherY)));
        double fraction=OverlayFraction(reading,0,ElectricalByCurrent?DisplayCurrentLimit:DisplayVoltageLimit);
        var tint=span.Metal.Kind==SolidKind.Aluminium?new Color(.62f,.86f,1,.72f):
            span.Metal.Kind==SolidKind.Iron?new Color(.65f,.64f,.60f,.72f):new Color(1,1,1,.72f);
        view.color=Overlay==SandboxOverlay.Electricity?(span.Faulted?new Color(1,.17f,.25f):
            Color.HSVToRGB((float)(.66*(1-fraction)),.8f,1)):
            Overlay==SandboxOverlay.Temperature?TemperatureTint(span.Temperature):
            Overlay==SandboxOverlay.Materials?(span.Faulted?new Color(1,.17f,.25f):tint):new Color(0,0,0,0);
    }

    private Sprite PipeSprite(int mask,bool liquid,int level,bool insulated,bool ruptured=false,bool pressure=false)
    {
        if(!insulated && !ruptured && !pressure)return liquid?waterFillSprites[mask,level]:gasPipeSprites[mask];
        int key=mask+16*(liquid?level+1:0)+(insulated?0:256)+(ruptured?512:0)+(pressure?1024:0);
        if(insulatedPipeSprites.TryGetValue(key,out var sprite))return sprite;
        sprite=AirMoverSprite.CreatePipe(mask,liquid,out var texture,level/8f,insulated,ruptured,pressure);
        insulatedPipeSprites.Add(key,sprite);utilityTextures.Add(texture);
        return sprite;
    }

    private static Color OreTint(CellState cell)
    {
        if(cell.Solid!=SolidKind.MixedRock)return Color.white;
        var mix=cell.Minerals;
        double aluminium=mix.Alumina,iron=mix.IronOxide,copper=mix.CopperOxide,uranium=10*mix.UraniumOxide;
        double sum=aluminium+iron+copper+uranium;
        if(sum<=0)return Color.white;
        var tint=new Color(
            (float)((.42*aluminium+iron+.25*copper+.71*uranium)/sum),
            (float)((.68*aluminium+.33*iron+.95*copper+.98*uranium)/sum),
            (float)((aluminium+.20*iron+.65*copper+.22*uranium)/sum));
        return Color.Lerp(Color.white,tint,(float)PhysicsData.Clamp(.24+2*sum,0,1));
    }

    private static Color PipeMaterialTint(SolidKind material)
    {
        switch(material)
        {
            case SolidKind.Rock:return new Color(1,.83f,.65f);
            case SolidKind.Iron:return new Color(.77f,.83f,.88f);
            case SolidKind.HeatResistantAlloy:return new Color(.87f,.63f,1);
            case SolidKind.Copper:return new Color(1,.70f,.46f);
            default:return new Color(.94f,1,1);
        }
    }

    private readonly Dictionary<InputPowerState,Sprite> inputStatusSprites=new Dictionary<InputPowerState,Sprite>();
    private Sprite InputStatusSprite(InputPowerState state)
    {
        if(inputStatusSprites.TryGetValue(state,out var sprite))return sprite;
        sprite=AirMoverSprite.CreateInputStatus(state,out var texture);
        inputStatusSprites.Add(state,sprite);utilityTextures.Add(texture);
        return sprite;
    }

    private double LinkCurrentPeak(int i)
    {
        double peak=Math.Max(Math.Abs(World.WireCurrentRight[i]),Math.Abs(World.WireCurrentUp[i]));
        if(i%World.Width>0)peak=Math.Max(peak,Math.Abs(World.WireCurrentRight[i-1]));
        if(i>=World.Width)peak=Math.Max(peak,Math.Abs(World.WireCurrentUp[i-World.Width]));
        return peak;
    }
    private Color ElectricityTint(int i,double voltage)
    {
        if(World.WireFaulted[i])return new Color(1,.20f,.25f);
        double fraction=ElectricalByCurrent?OverlayFraction(LinkCurrentPeak(i),0,DisplayCurrentLimit):
            OverlayFraction(Math.Abs(voltage),0,DisplayVoltageLimit);
        return Color.HSVToRGB((float)(.66*(1-fraction)),.8f,1);
    }

    private void UpdatePowerMarker(int i,bool vertical)
    {
        int key=i*2+(vertical?1:0);
        double watts=vertical?World.WirePowerUp[i]:World.WirePowerRight[i];
        double amps=vertical?World.WireCurrentUp[i]:World.WireCurrentRight[i];
        int direction=vertical?3:1;
        bool connected=(World.WireConnections(i%World.Width,i/World.Width)&(1<<direction))!=0;
        if(!connected || Math.Abs(amps)<.001)
        {
            if(powerDots.TryGetValue(key,out var old))old.color=new Color(0,0,0,0);
            return;
        }
        if(!powerDots.TryGetValue(key,out var marker))
        {
            marker=new GameObject("Power flow",typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            marker.sprite=arrow;
            powerDots.Add(key,marker);
        }
        bool forward=watts==0?amps>0:watts>0;
        double phase=AdvanceMarker(powerMarkerPhases,key,Math.Abs(amps),100);
        float position=(float)(forward?phase:1-phase);
        marker.transform.position=new Vector3(i%width+(vertical?0:position),i/width+(vertical?position:0),-.28f);
        float size=.12f+.26f*(float)(Math.Abs(amps)/(Math.Abs(amps)+DisplayCurrentLimit));
        marker.transform.localScale=new Vector3(size,size,1);
        marker.transform.rotation=Quaternion.Euler(0,0,(vertical?90:0)+(forward?0:180));
        marker.color=new Color(1,.97f,.75f);
    }

    private readonly Dictionary<int,double> pipeMarkerPhases=new Dictionary<int,double>();
    private readonly Dictionary<int,double> powerMarkerPhases=new Dictionary<int,double>();
    private double AdvanceMarker(Dictionary<int,double> phases,int key,double magnitude,double reference)
    {
        if(!phases.TryGetValue(key,out double phase))phase=(key*.13)%1;
        if(!isPaused)
        {
            // Compress the range so high flows remain readable at normal frame rates.
            double speed=4*magnitude/(magnitude+reference);
            phase=(phase+Time.unscaledDeltaTime*speed)%1;
        }
        phases[key]=phase;
        return phase;
    }
    private void AnimatePipeFeedback()
    {
        if(Overlay==SandboxOverlay.Electricity)
        {
            for(int i=0;i<World.Cells.Length;i++)
            {
                if(World.Wires[i] || powerDots.ContainsKey(i*2) || powerDots.ContainsKey(i*2+1))
                {UpdatePowerMarker(i,false);UpdatePowerMarker(i,true);}
            }
        }
        else foreach(var marker in powerDots.Values)marker.color=new Color(0,0,0,0);
        foreach(var pair in flowDots){int i=pair.Key/2;bool liquid=pair.Key%2==1;if(i>=World.Cells.Length)continue;var p=(liquid?World.LiquidPipes:World.GasPipes)[i];if(p==null)continue;double x,y;bool moving=p.MarkerPosition(AdvanceMarker(pipeMarkerPhases,pair.Key,p.FlowRate,liquid?1:.1),World.PipeConnections(i,liquid),out x,out y);pair.Value.color=Overlay==SandboxOverlay.Pipes && moving?Color.white:new Color(0,0,0,0);pair.Value.transform.position=new Vector3(i%width+(liquid?.12f:-.12f)+(float)x,i/width+(liquid?-.12f:.12f)+(float)y,-.27f);}
    }
    private sealed class PersonMotion {public Vector3 From,To,Draw;public float Elapsed,Duration=.25f,Changed;}
    private readonly Dictionary<Colonist,PersonMotion> personMotion=new Dictionary<Colonist,PersonMotion>();
    private bool PersonHit(Colonist c,Vector3 p){PersonMotion motion;var at=personMotion.TryGetValue(c,out motion)?motion.Draw:new Vector3(c.X,c.Y,0);return Math.Abs(p.x-at.x)<.5 && p.y>=at.y-.5 && p.y<=at.y+1.5;}
    private void AnimateColonists()
    {
        foreach(var pair in people)
        {
            var c=pair.Key;var target=new Vector3(c.X,c.Y,0);PersonMotion motion;
            if(!personMotion.TryGetValue(c,out motion)){motion=new PersonMotion{From=target,To=target,Draw=target,Changed=Time.unscaledTime};personMotion.Add(c,motion);}
            if(motion.To.x!=target.x || motion.To.y!=target.y){motion.From=motion.Draw;motion.To=target;motion.Duration=Mathf.Clamp(Time.unscaledTime-motion.Changed,.2f,.6f);motion.Changed=Time.unscaledTime;motion.Elapsed=0;}
            if(isPaused)motion.Draw=target;else {motion.Elapsed+=Time.unscaledDeltaTime;float t=Mathf.Clamp01(motion.Elapsed/motion.Duration);motion.Draw=motion.From+(motion.To-motion.From)*t;}
            var at=motion.Draw;var parts=pair.Value;parts[0].transform.position=at+new Vector3(0,.15f,-.1f);parts[1].transform.position=at+(c.Condition==ColonistCondition.Dead?new Vector3(.65f,.15f,-.1f):new Vector3(0,1.2f,-.1f));parts[2].transform.position=at+new Vector3(.28f,.5f,-.16f);for(int k=3;k<6;k++)parts[k].transform.position=at+new Vector3(0,1.6f+(k-3)*.13f,-.18f);
            bool alive=c.Condition!=ColonistCondition.Dead;
            bool suited=alive && c.Suit?.Equipment==DeviceKind.SpaceSuit;
            bool coat=alive && c.WinterClothing && !suited,mask=alive && !suited && (c.BreathingMask || c.Suit?.Equipment==DeviceKind.CylinderMask);
            parts[0].color=!alive?new Color(.3f,.3f,.3f):suited?new Color(.85f,.89f,.90f):coat?new Color(.25f,.41f,.80f):
                c.Condition==ColonistCondition.Healthy?new Color(.25f,.8f,.4f):new Color(.95f,.4f,.2f);
            parts[0].transform.localScale=!alive?new Vector3(1,.35f,1):new Vector3(coat?.72f:.55f,1.3f,1);
            if(suited)
            {
                Dress(14,true,new Vector3(0,1.21f,-.085f),new Vector3(.63f,.59f,1),new Color(.84f,.91f,.94f));
                Dress(15,true,new Vector3(0,1.21f,-.19f),new Vector3(.47f,.28f,1),new Color(.10f,.37f,.53f));
                Dress(16,true,new Vector3(.34f,.58f,-.08f),new Vector3(.28f,.75f,1),new Color(.55f,.65f,.75f));
            }
            else
            {
                Dress(14,coat,new Vector3(0,1.22f,-.085f),new Vector3(.57f,.55f,1),new Color(.20f,.32f,.65f));
                Dress(15,coat,new Vector3(0,.79f,-.19f),new Vector3(.72f,.11f,1),new Color(.70f,.83f,1));
                Dress(16,coat,new Vector3(0,.28f,-.19f),new Vector3(.045f,.91f,1),new Color(.70f,.83f,1));
            }
            Dress(17,mask,new Vector3(0,1.119f,-.22f),new Vector3(.43f,.17f,1),new Color(.15f,.25f,.27f));
            Dress(18,mask,new Vector3(0,1.105f,-.24f),new Vector3(.15f,.12f,1),c.Suit?.Equipment==DeviceKind.CylinderMask?new Color(.95f,.7f,.31f):new Color(.32f,.91f,.81f));

            void Dress(int index,bool visible,Vector3 offset,Vector3 scale,Color color)
            {
                var view=parts[index];
                view.sprite=visible?white:null;
                if(!visible)return;
                view.transform.position=at+offset;
                view.transform.localScale=scale;
                view.color=color;
            }

        }
    }
    private readonly Dictionary<string,SpriteRenderer> connectorViews=new Dictionary<string,SpriteRenderer>();
    private readonly HashSet<string> liveConnectors=new HashSet<string>();
    private void Connector(string key,Vector3 a,Vector3 b,Color colour,float thickness)
    {
        liveConnectors.Add(key);SpriteRenderer view;if(!connectorViews.TryGetValue(key,out view)){var obj=new GameObject("Utility connector",typeof(SpriteRenderer));view=obj.GetComponent<SpriteRenderer>();view.sprite=white;connectorViews.Add(key,view);}
        view.transform.position=(a+b)*.5f;view.transform.localScale=new Vector3(Math.Max(thickness,Math.Abs(a.x-b.x)),Math.Max(thickness,Math.Abs(a.y-b.y)),1);view.color=colour;
    }
    private void RefreshConnectors()
    {
        liveConnectors.Clear();bool pipes=Overlay==SandboxOverlay.Pipes || Overlay==SandboxOverlay.Materials,wires=Overlay==SandboxOverlay.Electricity || Overlay==SandboxOverlay.Materials;
        foreach(var d in World.Devices)
        {
            int index=World.Index(d.X,d.Y);
            if(wires && d.Kind==DeviceKind.VoltageRegulator)
            {
                for(int port=0;port<2;port++)
                {
                    int node=World.RegulatorPort(d,port==1);
                    if(node>=0)Connector("regulator_"+index+"_"+port,new Vector3(d.X,d.Y,-.28f),
                        new Vector3(node%width,node/width,-.28f),port==0?new Color(.65f,.4f,1):new Color(.25f,.85f,1),.055f);
                }
            }
            if(!pipes)continue;
            bool reactor=EntropySimulation.HasGasReactorPorts(d.Kind);
            bool waterMachine=EntropySimulation.HasWaterMachinePorts(d.Kind);
            int ports=EntropySimulation.MachinePortCount(d.Kind);
            for(int port=0;port<ports;port++)
            {
                int side=EntropySimulation.MachinePortSide(d,port);
                bool liquid=waterMachine?port==2:d.Kind==DeviceKind.Fabricator && port==3;
                Color colour=MachinePortColour(d.Kind,port);
                string key="machine_port_"+index+"_"+port;
                if(side==EntropySimulation.CentrePort)
                {
                    var centre=new Vector3(d.X+.21f,d.Y-.21f,-.27f);
                    Connector(key,centre,centre,colour,.14f);
                    continue;
                }
                int dx=EntropySimulation.PortX(side),dy=EntropySimulation.PortY(side);
                var rim=new Vector3(d.X+dx*.5f,d.Y+dy*.5f,-.27f);
                Connector(key,new Vector3(d.X+dx*.32f,d.Y+dy*.32f,-.27f),rim,colour,.14f);
                bool connected=reactor?World.ReactorPipeConnected(d,side,liquid):
                    World.Contains(d.X+dx,d.Y+dy) &&
                    (liquid?World.LiquidPipes:World.GasPipes)[World.Index(d.X+dx,d.Y+dy)]!=null;
                if(connected)PortLead(key,rim,dx,dy,liquid,colour);
            }
            if(d.Kind==DeviceKind.Refinery)
            {
                var rim=new Vector3(d.X+.5f,d.Y,-.27f);
                Connector("refinery_oxygen_"+index,new Vector3(d.X+.32f,d.Y,-.27f),rim,FluidColours[0],.14f);
                if(World.Contains(d.X+1,d.Y) && World.GasPipes[World.Index(d.X+1,d.Y)]!=null)
                    PortLead("refinery_oxygen_"+index,rim,1,0,false,FluidColours[0]);
            }

            void PortLead(string key,Vector3 rim,int dx,int dy,bool liquid,Color colour)
            {
                float offset=liquid?.12f:-.12f;
                var joint=new Vector3(d.X+dx+offset,d.Y+dy-offset,-.27f);
                var elbow=dx==0?new Vector3(rim.x,joint.y,-.27f):new Vector3(joint.x,rim.y,-.27f);
                Connector(key+"a",rim,elbow,colour,.09f);
                Connector(key+"b",elbow,joint,colour,.09f);
            }
        }
        foreach(string key in new List<string>(connectorViews.Keys))if(!liveConnectors.Contains(key)){Destroy(connectorViews[key].gameObject);connectorViews.Remove(key);}
    }
    private Color TemperatureTint(double kelvin)
    {
        double degrees=kelvin-273.15;
        double fraction=LivableScale
            ? (degrees<=20?degrees/40:degrees<=30?.5+(degrees-20)*.04:.9+(degrees-30)*.01)
            : OverlayFraction(kelvin,ScaleMin,ScaleMax);
        return Color.HSVToRGB((1-(float)PhysicsData.Clamp(fraction,0,1))*.66f,.85f,1);
    }
    private void RefreshPipeVisuals()
    {
        for(int i=0;i<World.Cells.Length;i++)for(int layer=0;layer<2;layer++)
        {
            bool liquid=layer==1;var p=(liquid?World.LiquidPipes:World.GasPipes)[i];int key=i*2+layer;SpriteRenderer view;
            if(p==null || p.DisplayWall==null){SpriteRenderer dot;if(flowDots.TryGetValue(key,out dot)){Destroy(dot.gameObject);flowDots.Remove(key);pipeMarkerPhases.Remove(key);}if(pipeViews.TryGetValue(key,out view)){Destroy(view.gameObject);pipeViews.Remove(key);}continue;}
            if(!pipeViews.TryGetValue(key,out view)){var obj=new GameObject(liquid?"Liquid pipe":"Gas pipe",typeof(SpriteRenderer));view=obj.GetComponent<SpriteRenderer>();pipeViews.Add(key,view);}
            int mask=World.PipeConnections(i,liquid);int level=(int)Math.Ceiling(8*PhysicsData.Clamp((p.Contents.LiquidMass+p.Contents.IceMass)/10+p.Contents.CryogenicVolume/EntropySimulation.LiquidPipeVolume,0,1));view.sprite=PipeSprite(mask,liquid,level,p.DisplayInsulated,p.Ruptured,Overlay==SandboxOverlay.Pressure);view.transform.position=new Vector3(i%width+(liquid?.12f:-.12f),i/width+(liquid?-.12f:.12f),Overlay==SandboxOverlay.Pipes || Overlay==SandboxOverlay.Pressure?-.24f:-.035f);view.transform.localScale=Vector3.one;
            view.color=p.Contents.IceMass>1e-6 && liquid?new Color(.8f,.95f,1,Overlay==SandboxOverlay.Pipes?1:Overlay==SandboxOverlay.Materials?.5f:0):new Color(1,1,1,Overlay==SandboxOverlay.Pipes?1:Overlay==SandboxOverlay.Materials?.5f:0);
            Color finish=PipeMaterialTint(p.DisplayWall?.Kind??SolidKind.Aluminium);
            finish.a=view.color.a;view.color=finish;
            if(Overlay==SandboxOverlay.Pressure)
            {
                double fraction=OverlayFraction(World.ConduitPressure(i,liquid),ScaleMin,ScaleMax);
                view.color=Color.HSVToRGB((1-(float)PhysicsData.Clamp(fraction,0,1))*.66f,.85f,1);
            }
            else if(p.Ruptured && (Overlay==SandboxOverlay.Pipes || Overlay==SandboxOverlay.Materials))view.color=Color.white;
            else if(Overlay==SandboxOverlay.Temperature && p.DisplayWall!=null)
                view.color=TemperatureTint(EntropySimulation.StackTemperature(p.DisplayWall));
            else if(Overlay==SandboxOverlay.Pipes && p.Valve!=PipeValve.None)
                view.color=p.Valve==PipeValve.Closed?new Color(1,.35f,.35f):new Color(.55f,1,.7f);
            SpriteRenderer dotView;if(!flowDots.TryGetValue(key,out dotView)){var obj=new GameObject("Pipe flow indicator",typeof(SpriteRenderer));dotView=obj.GetComponent<SpriteRenderer>();dotView.sprite=white;flowDots.Add(key,dotView);}
            double magnitude=Math.Sqrt(p.FlowX*p.FlowX+p.FlowY*p.FlowY),phase=(World.Time*1.5+i*.13)%1-.5;bool moving=Overlay==SandboxOverlay.Pipes && p.FlowRate>1e-8 && magnitude>1e-10;
            dotView.color=moving?Color.white:new Color(0,0,0,0);dotView.transform.localScale=new Vector3(.08f,.08f,1);dotView.transform.position=new Vector3(i%width+(liquid?.12f:-.12f)+(float)(magnitude>0?p.FlowX/magnitude*phase*.8:0),i/width+(liquid?-.12f:.12f)+(float)(magnitude>0?p.FlowY/magnitude*phase*.8:0),-.27f);
        }
    }
    private readonly Dictionary<int,SpriteRenderer> brokenMarkers=new Dictionary<int,SpriteRenderer>();
    private Sprite brokenSprite;
    private Texture2D brokenTexture;
    private void MarkBroken(int key,float x,float y)
    {
        if(brokenSprite==null)brokenSprite=AirMoverSprite.CreateBroken(out brokenTexture);
        if(!brokenMarkers.TryGetValue(key,out var marker))
        {
            marker=new GameObject("Broken equipment",typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            marker.sprite=brokenSprite;
            brokenMarkers.Add(key,marker);
        }
        marker.transform.position=new Vector3(x,y,-.42f);
        marker.transform.localScale=new Vector3(.48f,.48f,1);
        marker.gameObject.SetActive(true);
    }

    private void RefreshWorkVisuals()
    {
        foreach(var d in new List<SimulationDevice>(batteryBars.Keys))if(!World.Devices.Contains(d)){Destroy(batteryBars[d].gameObject);batteryBars.Remove(d);}
        RefreshConnectors();RefreshPipeVisuals();
        var wireVoltages=Overlay==SandboxOverlay.Electricity?World.WireVoltages():null;
        if(wireVoltages!=null)
        {
            DisplayVoltageLimit=VoltageLimit;DisplayCurrentLimit=CurrentLimit;
            if(ElectricalAuto)
            {
                double peakVolts=0,peakAmps=0;
                for(int i=0;i<wireVoltages.Length;i++)
                {
                    if(!World.Wires[i])continue;
                    peakVolts=Math.Max(peakVolts,Math.Abs(wireVoltages[i]));
                    peakAmps=Math.Max(peakAmps,LinkCurrentPeak(i));
                }
                if(peakVolts>1e-6)DisplayVoltageLimit=peakVolts;
                if(peakAmps>1e-6)DisplayCurrentLimit=peakAmps;
            }
        }
        for(int i=0;i<World.Cells.Length;i++)
        {
            int key=World.Cells.Length*4+i;SpriteRenderer view;
            if(World.Wires[i]){if(!scaffoldViews.TryGetValue(key,out view)){var obj=new GameObject("Copper wire",typeof(SpriteRenderer));view=obj.GetComponent<SpriteRenderer>();scaffoldViews.Add(key,view);}int mask=World.WireConnections(i%width,i/width)|visualEdgeMasks[i];for(int side=0;side<4;side++)if(World.WireSpanAt(i,side)!=null)mask&=~(1<<side);view.sprite=WireSprite(mask,World.WireGauge[i],World.WireInsulated(i));view.transform.position=new Vector3(i%width,i/width,-.18f);view.transform.localScale=new Vector3(1,1,1);view.color=Overlay==SandboxOverlay.Electricity?ElectricityTint(i,wireVoltages[i]):Overlay==SandboxOverlay.Temperature && !World.WireAutoNodes[i]?TemperatureTint(World.WireTemperature(i)):new Color(1,1,1,Overlay==SandboxOverlay.Materials?.6f:0);}
            else if(scaffoldViews.TryGetValue(key,out view)){Destroy(view.gameObject);scaffoldViews.Remove(key);}
            RefreshWireSpanVisual(i,false);RefreshWireSpanVisual(i,true);
            int padKey=World.Cells.Length*6+i;
            if(visualTerminalFlags[i])
            {
                if(!scaffoldViews.TryGetValue(padKey,out view))
                {
                    view=new GameObject("Electrical connector",typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
                    scaffoldViews.Add(padKey,view);
                }
                var device=visualDeviceMap[i];
                if(Overlay==SandboxOverlay.Electricity && EntropySimulation.HasRatedInput(device.Kind))
                {
                    var state=World.InputState(device);
                    view.sprite=InputStatusSprite(state);
                    view.transform.position=new Vector3(i%width+.31f,i/width+.31f,-.29f);
                    view.transform.localScale=new Vector3(.38f,.38f,1);
                    view.color=Color.white;
                }
                else
                {
                    view.sprite=white;
                    view.transform.position=new Vector3(i%width,i/width,-.21f);
                    view.transform.localScale=new Vector3(.16f,.16f,1);
                    view.color=World.PowerNode(device)>=0?new Color(.2f,1,1):new Color(1,.25f,.1f);
                }
            }
            else if(scaffoldViews.TryGetValue(padKey,out view)){Destroy(view.gameObject);scaffoldViews.Remove(padKey);}
        }
        var ids=new HashSet<int>();
        var liveJobs=new HashSet<int>();
        var badgeStacks=new Dictionary<int,int>();
        foreach(var job in World.Work.Jobs)
        {
            int badgeLocation=World.Index(job.X,job.Y)*3+(job.OnEdge?(job.EdgeVertical?1:2):0);
            badgeStacks.TryGetValue(badgeLocation,out int stackIndex);
            badgeStacks[badgeLocation]=stackIndex+1;
            liveJobs.Add(job.Id);
            RefreshJobPriorityBadge(job,stackIndex);
            if(job.Background)continue;
            ids.Add(job.Id);SpriteRenderer view;
            if(!jobViews.TryGetValue(job.Id,out view)){var obj=new GameObject("Job "+job.Id,typeof(SpriteRenderer));view=obj.GetComponent<SpriteRenderer>();jobViews.Add(job.Id,view);}
            bool removal=job.Kind==ColonyJobKind.Mine || job.Kind==ColonyJobKind.RemoveEdge || ColonyWork.IsRemoval(job.Kind);
            var tool=GhostTool(job);
            bool previousAxis=HorizontalGenerator;
            int previousPumpDirection=liquidPumpBuildDirection;
            if(job.Kind==ColonyJobKind.LiquidPump)
                liquidPumpBuildDirection=(job.Horizontal?0:2)+(job.ReverseLiquidPump?0:1);
            HorizontalGenerator=job.Kind==ColonyJobKind.StairsLeft || job.Horizontal;
            bool hasGhost=PreviewAppearance(tool,job.X,job.Y,out var sprite,out var offset,out var scale,out float angle,out _);
            HorizontalGenerator=previousAxis;
            liquidPumpBuildDirection=previousPumpDirection;
            if(ColonyWork.IsNetwork(job.Kind))
            {
                bool liquid=job.Kind==ColonyJobKind.LiquidPipe;
                sprite=PipeSprite(QueuedConnectionMask(job)&~job.PipeClosedEdges,liquid,8,job.PipeInsulated);
            }
            if(job.Kind==ColonyJobKind.Wire && !job.OnEdge)sprite=WireSprite(QueuedConnectionMask(job)&~job.PipeClosedEdges,job.WireGauge,job.WireInsulated);
            if(job.OnEdge)
            {
                offset=new Vector3(job.EdgeVertical?0:.5f,job.EdgeVertical?.5f:0,0);
                angle=job.EdgeVertical?90:0;
                if(job.Airlock){offset+=new Vector3(0,.5f,0);scale=new Vector3(.35f,2,1);}
            }
            if(job.IsWireEdgeOrder && !removal)
            {
                sprite=WireSpanSprite(job.WireGauge,job.WireInsulated);
                scale=Vector3.one;hasGhost=true;
            }
            if(job.IsPipeEdgeOrder)
            {
                bool liquid=ColonyWork.UtilityLayer(job.Kind)==2;
                if(!removal){sprite=white;scale=new Vector3(.92f,job.PipeInsulated?.17f:.11f,1);hasGhost=true;}
                offset+=liquid?new Vector3(.12f,-.12f,0):new Vector3(-.12f,.12f,0);
            }
            if((job.IsWireEdgeOrder || job.IsPipeEdgeOrder) && removal)scale=new Vector3(.5f,.5f,1);
            view.sprite=removal?mineMarker:hasGhost?sprite:buildMarker;
            if(!removal && hasGhost && jobGhostMaterial!=null)view.sharedMaterial=jobGhostMaterial;
            view.transform.position=new Vector3(job.X,job.Y,-.22f)+offset;
            view.transform.localScale=scale;
            view.transform.rotation=Quaternion.Euler(0,0,angle);
            view.color=selectedJobIds.Contains(job.Id)?new Color(.35f,.95f,1,1):removal?new Color(1,.62f,.25f):job.Worker!=null?new Color(.5f,1,.7f,.72f):new Color(.7f,.9f,1,.72f);
        }
        foreach(int id in new List<int>(jobPriorityViews.Keys))if(!liveJobs.Contains(id)){Destroy(jobPriorityViews[id].gameObject);jobPriorityViews.Remove(id);}
        foreach(int id in new List<int>(jobViews.Keys))if(!ids.Contains(id)){Destroy(jobViews[id].gameObject);jobViews.Remove(id);}
        foreach(var p in World.Work.Piles)
        {
            SpriteRenderer view;if(!pileViews.TryGetValue(p,out view)){var obj=new GameObject("Recovered "+p.Kind,typeof(SpriteRenderer));view=obj.GetComponent<SpriteRenderer>();view.sprite=pileSprite;pileViews.Add(p,view);}
            view.transform.position=new Vector3(p.X,p.Y-.25f,-.08f);view.transform.localScale=new Vector3(.7f,.4f,1);
            view.color=p.Kind==SolidKind.Plastic?PlasticMarker:p.Kind==SolidKind.Aluminium?new Color(.75f,.85f,.95f):p.Kind==SolidKind.Insulation?new Color(.9f,.85f,.45f):new Color(.65f,.55f,.45f);
        }
        foreach(var p in new List<MaterialStack>(pileViews.Keys))if(!World.Work.Piles.Contains(p)){Destroy(pileViews[p].gameObject);pileViews.Remove(p);}
    }
    private void RefreshPlasticMarker(int index)
    {
        bool show=(Overlay==SandboxOverlay.Materials || Overlay==SandboxOverlay.Electricity) &&
            EntropySimulation.PlasticDeposit(World.Cells[index]);
        if(show)
        {
            if(!plasticDepositViews.TryGetValue(index,out var marker))
            {
                marker=new GameObject("Recoverable plastic",typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
                plasticDepositViews.Add(index,marker);
                marker.sprite=pileSprite;
                marker.transform.localScale=new Vector3(.52f,.44f,1);
                marker.color=PlasticMarker;
            }
            marker.transform.position=new Vector3(index%width+.22f,index/width-.27f,-.31f);
        }
        else if(plasticDepositViews.TryGetValue(index,out var marker))
        {
            Destroy(marker.gameObject);
            plasticDepositViews.Remove(index);
        }
    }

    private readonly Dictionary<int,SpriteRenderer> precipitationViews=new Dictionary<int,SpriteRenderer>();
    private Sprite[] snowFrames;
    private Sprite crystalSprite,richCrystalSprite;
    private void RenderPrecipitationAndCrystals()
    {
        if(visualCells==null)return;
        int frame=(int)(World.Time*6)%8;
        for(int i=0;i<visualCells.Length;i++)
        {
            var cell=visualCells[i];
            bool crystals=Overlay==SandboxOverlay.Materials && cell.CarbonateCrust;
            bool snow=Overlay==SandboxOverlay.Materials && cell.Snow>1e-8 && !cell.IsSolid;
            if(!crystals && !snow)
            {
                if(precipitationViews.TryGetValue(i,out var old))old.sprite=null;
                continue;
            }
            if(!precipitationViews.TryGetValue(i,out var view))
            {
                view=new GameObject("Snow or carbonate crystals",typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
                view.transform.SetParent(transform,false);
                view.transform.position=new Vector3(i%width,i/width,-.19f);
                precipitationViews.Add(i,view);
            }
            if(crystals && cell.RichCarbonate && richCrystalSprite==null)richCrystalSprite=AirMoverSprite.CreatePrecipitation(-2);
            if(crystals && crystalSprite==null)crystalSprite=AirMoverSprite.CreatePrecipitation(-1);
            if(snow && snowFrames==null)
            {
                snowFrames=new Sprite[8];
                for(int k=0;k<snowFrames.Length;k++)snowFrames[k]=AirMoverSprite.CreatePrecipitation(k);
            }
            view.sprite=crystals?(cell.RichCarbonate?richCrystalSprite:crystalSprite):snowFrames[(frame+i%8)%8];
            view.color=new Color(1,1,1,crystals?1:(float)(1-Math.Exp(-5000*cell.Snow)));
        }
    }
    private void LateUpdate()
    {
        if(surface==null || !hasVisualTargets || buttonController.MenuOpen)return;
        RenderPlacementPreview();
        RenderPrecipitationAndCrystals();
        EnsureNeedsSprites();
        foreach(var d in World.Devices)if(d.Kind==DeviceKind.Battery)
        {
            SpriteRenderer view;if(!batteryBars.TryGetValue(d,out view)){var obj=new GameObject("Battery charge",typeof(SpriteRenderer));view=obj.GetComponent<SpriteRenderer>();view.sprite=white;batteryBars.Add(d,view);}float charge=(float)PhysicsData.Clamp(d.BatteryEnergy/d.BatteryCapacity,0,1);view.transform.position=new Vector3(d.X+.38f,d.Y-.4f+charge*.4f,-.16f);view.transform.localScale=new Vector3(.1f,.8f*charge,1);view.color=new Color(.25f,.95f,.4f);
        }
        foreach(var d in World.Devices)if(d.Kind==DeviceKind.Scrubber || d.Kind==DeviceKind.Heater || d.Kind==DeviceKind.Dehumidifier || d.Kind==DeviceKind.EnvironmentMonitor || d.Kind==DeviceKind.Battery || d.Kind==DeviceKind.StarterStore || d.Kind==DeviceKind.FillingStation || d.Kind==DeviceKind.GearWorkstation || d.Kind==DeviceKind.RescueRocket || d.Kind==DeviceKind.Toilet || d.Kind==DeviceKind.AlgaePlanter || EntropySimulation.IsIndustrialDevice(d.Kind))
        {
            SpriteRenderer view;if(!cartridgeViews.TryGetValue(d,out view)){var obj=new GameObject("CO2 cartridge",typeof(SpriteRenderer));view=obj.GetComponent<SpriteRenderer>();view.sprite=d.Kind==DeviceKind.RescueRocket?RocketSprite():(d.Kind==DeviceKind.FillingStation || d.Kind==DeviceKind.GearWorkstation)?IndustrialSprite(d.Kind):d.Kind==DeviceKind.GasCanister?canisterSprite:d.IsVent && d.InlineValve?ventSprite:d.Kind==DeviceKind.Toilet?toiletSprite:d.Kind==DeviceKind.AlgaePlanter?algaeSprite:d.Kind==DeviceKind.GasPump?gasPumpSprite:d.Kind==DeviceKind.LiquidPump?waterPumpSprite:d.Kind==DeviceKind.Battery?batterySprite:d.Kind==DeviceKind.StarterStore?storageSprite:d.Kind==DeviceKind.GasVent || d.Kind==DeviceKind.LiquidVent?ventSprite:EntropySimulation.IsIndustrialDevice(d.Kind)?IndustrialSprite(d.Kind):d.Kind==DeviceKind.EnvironmentMonitor?monitorSprite:cartridgeSprite;cartridgeViews.Add(d,view);}view.transform.position=new Vector3(d.X+(d.Kind==DeviceKind.GasVent || d.Kind==DeviceKind.GasPump?-.12f:d.Kind==DeviceKind.LiquidVent || d.Kind==DeviceKind.LiquidPump?.12f:0),d.Y+(d.Kind==DeviceKind.GasVent || d.Kind==DeviceKind.GasPump?.12f:d.Kind==DeviceKind.LiquidVent || d.Kind==DeviceKind.LiquidPump?-.12f:0),d.IsVent || d.IsPump?-.31f:-.15f);view.transform.localScale=d.Kind==DeviceKind.RescueRocket && d.Rocket?.LargeHull!=true?new Vector3(1.3f/3,2.2f/5,1):d.IsVent && d.InlineValve?new Vector3(.52f,.30f,1):Vector3.one;
            if(d.Kind==DeviceKind.RescueRocket)
            {
                view.transform.position+=new Vector3(0,d.Rocket?.LargeHull==true?2:.50f,0);
                RefreshRocketTanks(d,view);
            }
            float angle=d.Kind==DeviceKind.VoltageRegulator?PumpAngle(d):d.IsVent && d.InlineValve && d.Horizontal?90:0;
            if(d.IsInlinePump)view.sprite=PumpVisual(d,out angle);
            view.transform.rotation=Quaternion.Euler(0,0,angle);
            view.color=d.IsVent && d.InlineValve?(d.Enabled?new Color(.45f,1,.6f):new Color(1,.35f,.35f)):
                d.Kind==DeviceKind.GasVent?OtherFluidColour:d.Kind==DeviceKind.LiquidVent?FluidColours[4]:Color.white;
        }
        if(Overlay==SandboxOverlay.Temperature)
            foreach(var pair in cartridgeViews)pair.Value.color=TemperatureTint(World.DeviceTemperature(pair.Key));
        foreach(var d in new List<SimulationDevice>(cartridgeViews.Keys))if(!World.Devices.Contains(d)){Destroy(cartridgeViews[d].gameObject);cartridgeViews.Remove(d);rocketTankViews.Remove(d);}
        foreach(var m in World.AirMovers)
        {
            SpriteRenderer view;if(!airViews.TryGetValue(m,out view))
            {GameObject obj=new GameObject("Edge "+m.Mode,typeof(SpriteRenderer));view=obj.GetComponent<SpriteRenderer>();view.sprite=edgeSprite;airViews.Add(m,view);}
            view.transform.position=new Vector3(m.X+(m.Vertical?0:.5f),m.Y+(m.Vertical || m.Airlock?.5f:0),-.12f);
            view.sprite=m.IsHatch?hatchSprite:edgeSprite;view.transform.localScale=m.Airlock?new Vector3(.35f,2,1):m.IsHatch?new Vector3(m.HatchOpen?.12f:.3f,1,1):new Vector3(.45f,1,1);
            view.transform.rotation=Quaternion.Euler(0,0,(m.Vertical?90:0)+((m.SealedMachine?((m.PressureRisePa<0)!=(m.Mode==AirMoverMode.ExpansionGenerator)):World.WiringEnabled?m.TerminalPolarity<0:m.Mode!=AirMoverMode.Turbine && m.PressureRisePa<0)?180:0));
            view.color=m.Airlock?new Color(.25f,.85f,1):m.AutomaticHatch && !m.HatchOpen?new Color(.3f,.75f,1):m.IsHatch?(m.HatchOpen?new Color(.3f,1,.6f):new Color(1,.6f,.2f)):m.Mode==AirMoverMode.Turbine || m.Mode==AirMoverMode.ExpansionGenerator?new Color(1,.75f,.3f):Color.white;
            if(Overlay==SandboxOverlay.Temperature && m.Body!=null)view.color=TemperatureTint(EntropySimulation.StackTemperature(m.Body));
        }
        foreach(var m in new List<AirMover>(airViews.Keys))if(!World.AirMovers.Contains(m)){Destroy(airViews[m].gameObject);airViews.Remove(m);}
        foreach(var marker in brokenMarkers.Values)marker.gameObject.SetActive(false);
        foreach(var d in World.Devices)
            if(d.Integrity<=0)MarkBroken(World.Index(d.X,d.Y)*3,d.X,d.Y);
        foreach(var m in World.AirMovers)
            if(m.Integrity<=0)MarkBroken(World.Index(m.X,m.Y)*3+(m.Vertical?2:1),m.X+(m.Vertical?0:.5f),m.Y+(m.Vertical?.5f:0));
        foreach(var old in new List<Colonist>(people.Keys))if(!World.Colonists.Contains(old)){foreach(var part in people[old])Destroy(part.gameObject);people.Remove(old);personMotion.Remove(old);}
        foreach(Colonist c in World.Colonists)
        {
            SpriteRenderer[] parts;
            if(!people.TryGetValue(c,out parts))
            {
                parts=new SpriteRenderer[19];
                for(int k=0;k<parts.Length;k++){GameObject person=new GameObject("Colonist "+c.Name+" "+k,typeof(SpriteRenderer));parts[k]=person.GetComponent<SpriteRenderer>();parts[k].sprite=white;}
                people.Add(c,parts);
            }
            Color colour=c.Condition==ColonistCondition.Dead?new Color(.3f,.3f,.3f):c.Condition==ColonistCondition.Healthy?new Color(.25f,.8f,.4f):new Color(.95f,.4f,.2f);
            parts[0].transform.position=new Vector3(c.X,c.Y+.15f,-.1f);parts[0].transform.localScale=new Vector3(.55f,1.3f,1);parts[0].color=colour;
            parts[2].sprite=c.Cargo==null?null:pileSprite;parts[2].transform.position=new Vector3(c.X+.28f,c.Y+.5f,-.16f);parts[2].transform.localScale=new Vector3(.35f,.45f,1);parts[2].color=new Color(.7f,.6f,.45f);
            for(int k=3;k<6;k++){parts[k].transform.position=new Vector3(c.X,c.Y+1.6f+(k-3)*.13f,-.18f);parts[k].transform.localScale=new Vector3(k==3?(float)(.7*c.Health/100):k==4?(float)(.7*PhysicsData.Clamp(c.BodyWater/20,0,1)):.16f,.08f,1);}
            parts[3].color=c.Condition==ColonistCondition.Critical?new Color(1,0,0):colour;parts[4].color=new Color(.2f,.65f,1);parts[5].color=c.Condition==ColonistCondition.Dead?new Color(.3f,.3f,.3f):c.Condition==ColonistCondition.Critical?new Color(1,0,0):c.IsDrinking || c.BodyWater<19.8?new Color(.2f,.7f,1):c.AutomaticOrder?new Color(1,.7f,.2f):c.WorkJobId!=0?new Color(1,.9f,.4f):new Color(.4f,1,.5f);
            var activeJob=c.WorkJobId==0?null:World.Work.Jobs.Find(j=>j.Id==c.WorkJobId);
            bool working=activeJob!=null && !c.HasOrder && activeJob.WorkDone>0 &&
                ColonyWork.InReach(World,c.X,c.Y,activeJob.X,activeJob.Y) &&
                (c.Goal=="Mining / packing" || c.Goal=="Recycling" || c.Goal=="Repairing equipment" || c.Goal=="Collecting water" || c.Goal=="Dumping stored water" || c.Goal=="Excavating build site" || c.Goal.StartsWith("Building "));
            for(int k=6;k<14;k++)
            {
                var dot=parts[k];dot.sprite=working?white:null;
                if(!working)continue;
                float t=(k-5)/9f;
                double wave=.09*Math.Sin(t*10-World.Time*12)*Math.Sin(t*Math.PI);
                dot.transform.position=new Vector3(c.X+(activeJob.X-c.X)*t,c.Y+.7f+(activeJob.Y-c.Y-.7f)*t+(float)wave,-.32f);
                dot.transform.localScale=new Vector3(.10f,.055f,1);
                dot.color=new Color(1,.82f,.32f,.9f);
            }
            if(c.Condition==ColonistCondition.Dead){parts[0].transform.localScale=new Vector3(1,.35f,1);parts[1].color=new Color(.4f,.4f,.4f);}
            parts[1].transform.position=c.Condition==ColonistCondition.Dead?new Vector3(c.X+.65f,c.Y+.15f,-.1f):new Vector3(c.X,c.Y+1.2f,-.1f);parts[1].transform.localScale=new Vector3(.45f,.45f,1);parts[1].color=c.Condition==ColonistCondition.Dead?new Color(.4f,.4f,.4f):c.CoreTemperature>311.15?new Color(1,.35f,.25f):c.CoreTemperature<308.15?new Color(.35f,.65f,1):new Color(.9f,.73f,.6f);
        }
        // Run after sprite refresh: LateUpdate must not restore grid positions over interpolation.
        AnimateColonists();
        surface.Blend(blendDuration>0?Mathf.Clamp01((Time.unscaledTime-blendStarted)/blendDuration):1);
    }
    private double OverlayValue(int i)
    {
        CellVisual c = visualCells[i];
        return Overlay == SandboxOverlay.Temperature ? c.Temperature : Overlay == SandboxOverlay.Pressure ? c.Pressure :
            Math.Sqrt(c.WindX * c.WindX + c.WindY * c.WindY);
    }
    // PhysicsData gas order: oxygen, hydrogen, nitrogen, carbon dioxide,
    // water vapour, ammonia. Liquid water uses the same colour as its vapour.
    internal static readonly Color[] FluidColours={
        new Color(.38f,.82f,1f), new Color(.98f,.24f,.78f),
        new Color(.31f,.79f,.36f), new Color(1f,.48f,.14f),
        new Color(.16f,.36f,.81f), new Color(1f,.88f,.19f)
    };
    internal static readonly Color OtherFluidColour=new Color(.66f,.69f,.72f);
    internal static Color MachinePortColour(DeviceKind kind,int role)
    {
        if(EntropySimulation.HasWaterMachinePorts(kind))return FluidColours[role==0?1:role==1?0:4];
        if(role==0)return FluidColours[1];
        if(role==2)return OtherFluidColour;
        bool plastic=kind==DeviceKind.Fabricator;
        return FluidColours[role==1?(plastic?3:2):(plastic?4:5)];
    }
    // Atmospheric colours are independent of the machine connector palette.
    internal static readonly Color CO2Tint=new Color(1,.25f,.04f),AmmoniaTint=new Color(1,.9f,.1f);
    internal static readonly Color[] GasColours = { new Color(0.25f, 0.65f, 1), new Color(0.85f, 0.35f, 0.95f),
        new Color(0.55f, 0.8f, 0.55f), new Color(1, 0.55f, 0.2f), new Color(0.3f, 0.95f, 0.9f),new Color(1,.9f,.15f) };
    private static Color CompositionColour(CellState c)
    {
        double total = c.GasMoles; if (total <= 1e-15) return new Color(0.1f, 0.12f, 0.16f);
        Color colour = Color.black; for (int s = 0; s < PhysicsData.GasCount; s++) colour += GasColours[s] * (float)(c.Moles[s] / total);
        // Deliberately nonlinear CO2 warning tint: 0.5% already stands out.
        colour=Color.Lerp(colour,CO2Tint,(float)PhysicsData.Clamp(c.Moles[3]/total/.02,0,1));
        colour=Color.Lerp(colour,AmmoniaTint,(float)PhysicsData.Clamp(c.Moles[5]/total/.001,0,1));colour.a = 1; return colour;
    }
    private void AppendColonists()
    {
        inspect.Append("\n\nCOLONISTS — N: spawn at pointer\nInspect + left-click: move first colonist\nRTG heat: ").Append(rtgHeatPower.ToString("0")).Append(" W");
        foreach(Colonist c in World.Colonists)inspect.Append("\n").Append(c.Name).Append(": ").Append(c.Condition).Append(" ").Append(c.Health.ToString("0")).Append("%\nCore: ").Append((c.CoreTemperature-273.15).ToString("0.0")).Append(" C | Water: ").Append(c.BodyWater.ToString("0.0")).Append(" kg\n").Append("Acclimatized: ").Append((c.Acclimatization*100).ToString("0")).Append("% | Sweat: ").Append((c.LastSweatRate*3600).ToString("0.00")).Append(" kg/h\n").Append(c.Goal).Append(" | ").Append(c.Hazard).Append(" | ").Append(c.OrderStatus);
    }
    internal bool HasPinnedPlasticDeposit => pinned && GearTarget==null && World.Contains(inspectedX,inspectedY) &&
        EntropySimulation.PlasticDeposit(World.At(inspectedX,inspectedY)) &&
        World.At(inspectedX,inspectedY).MeltFraction==0;

    internal void QueuePlasticRecovery()
    {
        if(!HasPinnedPlasticDeposit)return;
        int x=inspectedX,y=inspectedY;
        var world=World;
        bool paused=isPaused;
        AtBoundary(()=>
        {
            isPaused=paused;
            if(World!=world)return;
            if(!world.Work.CanDesignate(ColonyJobKind.Mine,x,y,SolidKind.Plastic) ||
                !EntropySimulation.PlasticDeposit(world.At(x,y)) || world.At(x,y).MeltFraction>0)
            {
                Notify("Can't queue plastic recovery on this tile.");
                return;
            }
            strokeHasSnapshot=false;
            EnsureStrokeSnapshot();
            if(world.Work.Designate(ColonyJobKind.Mine,x,y,SolidKind.Plastic))
            {
                dirty=immediateVisualRefresh=true;nextInterface=0;
            }
        },notify:false);
    }

    private string BuildInspection()
    {
        inspect.Length = 0;
        if(World.ExpeditionWon)inspect.Append("EXPEDITION COMPLETE — crew on its way home.\n\n");
        if(Brush==SandboxBrush.SelectJobs && !ColonyPanel && !PerformancePanel)
        {
            int count=0,min=50,max=10;
            foreach(var job in World.Work.Jobs)
            {
                if(!selectedJobIds.Contains(job.Id))continue;
                count++;
                int rank=World.Work.DispatchPriority(job);
                min=Math.Min(min,rank);max=Math.Max(max,rank);
            }
            if(count==0)return "Drag a rectangle around the jobs you want to select.";
            return count+" selected "+(count==1?"job":"jobs")+"\nPriority "+(min/10.0).ToString("0.#")+(min==max?"":"–"+(max/10.0).ToString("0.#"))+
                " / 5\nPress − or + to adjust the selection.";
        }
        if(ColonyPanel)
        {
            foreach (var person in World.Colonists)
                inspect.Append(person.Name).Append(" · ").Append(person.Condition).Append(" · ").Append(person.Goal).Append("\n");
            inspect.Append("\n").Append(World.Work.Jobs.Count).Append(" pending jobs\n");
            foreach(var j in World.Work.Jobs)inspect.Append("\n").Append(j.IsDelivery?j.DeliveryLabel:JobDisplayName(j.Kind)).Append(" (").Append(j.X).Append(", ").Append(j.Y).Append(")\n").Append(j.Status).Append(" | ").Append((100*j.WorkDone/World.Work.WorkSeconds(j)).ToString("0")).Append("%");
            return inspect.ToString();
        }
        if(inspectedColonist!=null && World.Colonists.Contains(inspectedColonist))
        {
            var person = inspectedColonist;
            inspect.Append(person.Condition).Append(" · Health ").Append(person.Health.ToString("0.0")).Append("%")
                .Append("\nCore ").Append((person.CoreTemperature-273.15).ToString("0.0")).Append(" °C")
                .Append(" · Performance ").Append((person.Performance*100).ToString("0")).Append("%")
                .Append("\n").Append(person.Goal);
            if (!string.IsNullOrEmpty(person.Hazard)) inspect.Append("\n").Append(person.Hazard);
            if (!string.IsNullOrEmpty(person.OrderStatus)) inspect.Append("\n").Append(person.OrderStatus);
            inspect.Append("\n\nFood ").Append(person.FoodPercent.ToString("0")).Append("% · Bladder ")
                .Append(person.SanitationPercent.ToString("0")).Append("%")
                .Append("\nBody water ").Append(person.BodyWater.ToString("0.00")).Append(" kg")
                .Append("\nAltitude strain ").Append((person.AltitudeStress*100).ToString("0")).Append("%")
                .Append("\nAcclimatization ").Append((person.Acclimatization*100).ToString("0")).Append("%")
                .Append("\n\nGear: ").Append(person.WinterClothing ? "winter clothing" : "no winter clothing")
                .Append(person.BreathingMask ? ", breathing mask" : "")
                .Append(person.Suit == null ? GearSelectionDescription(person) : "\nWearing " + GearName(person.Suit) + " · " + TankLabel(person.Suit))
                .Append("\nLocation ").Append(person.X).Append(", ").Append(person.Y);
            if (person.Cargo != null)
                inspect.Append("\nCarrying ").Append(person.Cargo.Kind == SolidKind.Chip
                    ? person.Cargo.Mass.ToString("0")+" microcontrollers"
                    : person.Cargo.Mass.ToString("0.0")+" kg "+person.Cargo.Kind);
            inspect.Append("\n\nRight-click a destination to order movement.");
            return inspect.ToString();
        }
        int ix=pinned?inspectedX:hoverX,iy=pinned?inspectedY:hoverY;
        if (!World.Contains(ix, iy))
        {
            inspect.Append("Point at a tile to see its readings. Click to pin the inspection.\n\nDrag to pan. Scroll to zoom.");
            return inspect.ToString();
        }
        var relevant=World.At(ix,iy);int cellIndex=World.Index(ix,iy);
        if(EntropySimulation.PlasticDeposit(relevant))
            inspect.Append("Plastic deposit · ").Append(relevant.SolidMass.ToString("0.###")).Append(" kg\n")
                .Append(relevant.MeltFraction>0?"Recoverable once it cools.":"Click to pin this tile, then choose Recover plastic.").Append("\n\n");
        if(Overlay==SandboxOverlay.Materials)inspect.Append(relevant.Solid!=SolidKind.None?PhysicsData.Solids[(int)relevant.Solid].Name+(relevant.LooseMaterial?(relevant.MeltFraction>.01?" (molten)":" (cooled deposit)"):""):"Fluid / gas").Append("\nBulk water: ").Append(relevant.BulkWater.ToString("0.###")).Append(" kg\n\n");
        if(Overlay==SandboxOverlay.Temperature)inspect.Append("TEMPERATURE: ").Append((relevant.Temperature-273.15).ToString("0.00")).Append(" C / ").Append(relevant.Temperature.ToString("0.00")).Append(" K\n\n");
        if(Overlay==SandboxOverlay.Pressure)
        {
            inspect.Append("Room pressure: ").Append((World.RoomFluidPressure(cellIndex)/1000).ToString("0.000")).Append(" kPa\n");
            if(World.GasPipes[cellIndex]!=null)inspect.Append("Gas pipe: ").Append((World.ConduitPressure(cellIndex,false)/1000).ToString("0.000")).Append(" kPa\n");
            if(World.LiquidPipes[cellIndex]!=null)inspect.Append("Liquid pipe: ").Append((World.ConduitPressure(cellIndex,true)/1000).ToString("0.000")).Append(" kPa\n");
            inspect.Append("\n");
        }
        if(Overlay==SandboxOverlay.Flow)inspect.Append("FLOW: ").Append(Math.Sqrt(Math.Pow(World.WindX(cellIndex),2)+Math.Pow(World.WindY(cellIndex),2)).ToString("0.000")).Append(" m/s\nX: ").Append(World.WindX(cellIndex).ToString("0.000")).Append(" | Y: ").Append(World.WindY(cellIndex).ToString("0.000")).Append(" m/s\n\n");
        if(Overlay==SandboxOverlay.Composition){inspect.Append("GAS MIXTURE\n");for(int g=0;g<PhysicsData.GasCount;g++)inspect.Append(PhysicsData.GasNames[g]).Append(": ").Append(EntropySimulation.TraceReading(relevant.GasMoles>0?100*relevant.Moles[g]/relevant.GasMoles:0)).Append("%\n");inspect.Append("\n");}
        if(Overlay==SandboxOverlay.Pipes)inspect.Append(World.ConduitDescription(cellIndex,false)).Append("\n").Append(World.ConduitDescription(cellIndex,true)).Append("\n");
        if(Overlay==SandboxOverlay.Electricity && !World.Wires[cellIndex])inspect.Append("ELECTRICITY\nNo wire on this tile.\n\n");
        relevant.PhaseVolumeFractions(World.CellVolume,out double solidFraction,out double liquidFraction,out double gasFraction);
        inspect.Append("Tile volume\nSolid: ").Append((100*solidFraction).ToString("0.##"))
            .Append("% | Liquid: ").Append((100*liquidFraction).ToString("0.##"))
            .Append("% | Gas space: ").Append((100*gasFraction).ToString("0.##")).Append("%");
        if(gasFraction>0 && relevant.GasMoles<=1e-12)inspect.Append(" (vacuum)");
        inspect.Append("\n\n");
        ColonyJob selectedJob=PriorityTarget??World.Work.LatestAt(ix,iy);
        if(selectedJob?.Background==true)inspect.Append(selectedJob.Kind==ColonyJobKind.SupplyRefinery?
            "BACKGROUND JOB: Supply machine\n":"BACKGROUND JOB: Repair\n").Append("Priority ").Append(PriorityLabel(selectedJob)).Append(" / 5\n").Append(selectedJob.Status).Append("\n\n");
        else if(selectedJob!=null)inspect.Append("JOB: ").Append(selectedJob.Kind==ColonyJobKind.Mine && selectedJob.Material==SolidKind.Plastic?"Recover plastic":JobDisplayName(selectedJob.Kind)).Append(selectedJob.NeedsMining?" (mine first)":"").Append("\n").Append(selectedJob.Status).Append("\nPriority: ").Append(PriorityLabel(selectedJob)).Append(" / 5\nProgress: ").Append((selectedJob.WorkDone/World.Work.WorkSeconds(selectedJob)*100).ToString("0")).Append("%\n").Append(World.Work.SupplyProgress(selectedJob)).Append("\n");
        if(selectedJob?.Kind==ColonyJobKind.CollectWater)
            inspect.Append(selectedJob.CollectOnce?"One trip · up to 200 L\n":"Drain tile · repeat until dry\n");
        if(selectedJob?.IsDelivery==true)
        {
            var stack=DeliveriesAt(selectedJob);
            if(stack.Count>1)
            {
                inspect.Append("Deliveries here (").Append(stack.Count).Append(")\n");
                foreach(var j in stack)inspect.Append(j==selectedJob?"•  ":"   ").Append(j.DeliveryLabel).Append("   P").Append(PriorityLabel(j)).Append("\n");
                inspect.Append("\n");
            }
        }
        bool storageTile=World.DeviceAt(ix,iy)?.Kind==DeviceKind.StarterStore;
        foreach(var stack in World.Work.Piles)if(!storageTile && stack.X==ix && stack.Y==iy)
        {
            if(stack.Kind==SolidKind.Plastic && stack.Equipment==DeviceKind.None)
            {inspect.Append("Loose plastic · ").Append(stack.Mass.ToString("0.###")).Append(" kg available for construction\n");continue;}
            if(stack.Kind==SolidKind.Chip && stack.Equipment==DeviceKind.None)
            {inspect.Append("Loose microcontrollers: ").Append(stack.Mass.ToString("0")).Append("\n");continue;}
            inspect.Append("Loose ").Append(stack.Equipment==DeviceKind.None?(stack.Kind==SolidKind.WaterCargo?"Water":stack.Kind.ToString()):stack.Equipment.ToString()+" kit").Append(": ").Append(stack.Mass.ToString(stack.Kind==SolidKind.Plastic?"0.###":"0.0")).Append(PhysicsData.IsOre(stack.Kind)?" kg | "+(100*stack.OreGrade).ToString("0.0")+"% oxide\n":" kg\n");
        }
        if(pinned && (SelectedAir!=null || SelectedDevice!=null && SelectedDevice.Kind==DeviceKind.EnvironmentMonitor))inspect.Append(BuildingDescription).Append("\n\n");
        int pi=cellIndex;
        if(World.Wires[pi])
        {
            inspect.Append("WIRING\nLocal voltage: ").Append(World.LocalWireVoltage(pi).ToString("0.000"))
                .Append(" V | Network: ").Append(World.CircuitSize(ix,iy)).Append(" cells")
                .Append("\nStored network energy: ").Append(World.CircuitJoules(ix,iy).ToString("0.00"))
                .Append(" J\nEquipment connected: ").Append(ElectricalTerminal(ix,iy)?"YES":"no")
                .Append("\nWire heating near this tile: ").Append(World.WireLoss[pi].ToString("0.000")).Append(" W\n");
            if(!World.WireAutoNodes[pi])
            {
                inspect.Append("Legacy wire: ").Append(World.WireMetal[pi]?.Kind??SolidKind.Copper)
                    .Append(" | ").Append(World.WireResistancePerMeter(pi).ToString("0.######")).Append(" Ω/m")
                    .Append(" | ").Append(World.WireRatedVoltage(pi).ToString("0")).Append(" V rated")
                    .Append(" | ").Append((World.WireTemperature(pi)-273.15).ToString("0.00")).Append(" °C\n");
                if(World.WireFaulted[pi])inspect.Append("Legacy wire failed — colony repair waits for safe conditions.\n");
            }
            int links=World.WireConnections(ix,iy);
            for(int side=0;side<4;side++)
            {
                var span=World.WireSpanAt(pi,side);
                bool connected=(links&(1<<side))!=0;
                if(span==null && !connected)continue;
                var edge=new GridEdge(ix-(side==0?1:0),iy-(side==2?1:0),side>=2);
                inspect.Append(PipePortNames[side]).Append(": ");
                if(span!=null)
                {
                    inspect.Append(new[]{"Light","Medium","Heavy"}[span.Gauge]).Append(' ').Append(span.Metal.Kind)
                        .Append(span.Insulated?", insulated":", bare").Append(" | ").Append(span.RatedVoltage.ToString("0"))
                        .Append(" V rated / ").Append(World.WireSpanBreakdownVoltage(edge,span).ToString("0.#"))
                        .Append(" V breakdown\n").Append(span.ResistancePerMeter.ToString("0.######")).Append(" Ω/m | ")
                        .Append((span.Temperature-273.15).ToString("0.0")).Append(" °C");
                    if(!connected){inspect.Append(span.Faulted?" | FAILED — replace this link\n":" | disconnected\n");continue;}
                    inspect.Append(" | ");
                }
                int start=World.Index(edge.X,edge.Y);
                int sign=(side&1)==0?-1:1;
                double amps=sign*(side<2?World.WireCurrentRight[start]:World.WireCurrentUp[start]);
                double watts=sign*(side<2?World.WirePowerRight[start]:World.WirePowerUp[start]);
                inspect.Append(EntropySimulation.TraceReading(amps)).Append(" A, ")
                    .Append(EntropySimulation.TraceReading(watts)).Append(" W (+ outward, step average)\n");
            }
            if(Math.Abs(World.WireChargingPower[pi])>=.1)
                inspect.Append("Local capacitor: ").Append(EntropySimulation.TraceReading(Math.Abs(World.WireChargingPower[pi])))
                    .Append(World.WireChargingPower[pi]>0?" W charging\n":" W discharging\n");
        }
        if(Overlay!=SandboxOverlay.Pipes)
        {
            if(World.GasPipes[pi]!=null)inspect.Append(World.ConduitDescription(pi,false)).Append("\n\n");
            if(World.LiquidPipes[pi]!=null)inspect.Append(World.ConduitDescription(pi,true)).Append("\n\n");
        }
        CellState c = World.At(ix, iy);if(c.Minerals.Grade>0)inspect.Append(c.Minerals).Append("\n");else if(PhysicsData.IsOre(c.Solid))inspect.Append("Ore grade: ").Append((100*c.OreGrade).ToString("0.0")).Append("% oxide by mass\n");
        inspect.Append(pinned?"Selected cell (":"Cell (").Append(ix).Append(", ").Append(iy).Append(")\n")
            .Append(c.IsSolid ? c.FrozenTile?"Solid ice":PhysicsData.Solids[(int)c.Solid].Name : c.TotalMass <= 1e-20 ? "Vacuum" : c.IceMass > 0 ? "Water / ice / gas" : "Fluid / gas");
        if (c.HeatCapacity > 1e-20)
            inspect.Append("\n\nTemperature: ").Append((c.Temperature - 273.15).ToString("0.00")).Append(" C\n")
                .Append(c.Temperature.ToString("0.00")).Append(" K");
        else inspect.Append("\n\nTemperature: undefined in a vacuum");
        inspect.Append("\nMass: ").Append(c.TotalMass.ToString("0.######")).Append(" kg")
            .Append("\nHeat capacity: ").Append(c.HeatCapacity.ToString("0.###")).Append(" J/K")
            .Append("\nInternal energy: ").Append((c.Energy / 1000).ToString("0.###")).Append(" kJ");
        if(c.AmmoniumCarbonate>0 || c.DissolvedCO2>0)inspect.Append("\n").Append(EntropySimulation.CarbonateDescription(c));
        if (c.LooseMaterial || c.MeltFraction>0 || c.SolidifiedDeposit)
            inspect.Append("\nSolidified: ").Append(((1-c.MeltFraction)*100).ToString("0.0")).Append(" %");
        if(c.FrozenTile)inspect.Append("\nIce mass: ").Append(c.IceMass.ToString("0.###")).Append(" kg");
        if(c.Solid!=SolidKind.None && PhysicsData.Solids[(int)c.Solid].FusionHeat>0)
            inspect.Append("\nStored heat of fusion: ").Append((c.SolidMass*c.MeltFraction*PhysicsData.Solids[(int)c.Solid].FusionHeat/1000).ToString("0.##")).Append(" kJ");
        if (!c.IsSolid)
        {
            inspect.Append("\nPressure: ").Append((World.RoomFluidPressure(cellIndex) / 1000).ToString("0.###")).Append(" kPa")
                .Append("\nBulk water: ").Append(c.BulkWater.ToString("0.########")).Append(" kg\nDissolved N: ").Append(c.DissolvedNitrogen.ToString("0.######")).Append(" kg\nDissolved NH3: ").Append(c.DissolvedAmmonia.ToString("0.######")).Append(" kg | Dirtiness: ").Append((Math.Min(1e9,c.Dirtiness*1e6)).ToString("0.0")).Append(" mg N/L\nFog: ").Append(c.FogMass.ToString("0.########"))
                .Append(" kg\nFog capacity: ").Append((c.GasMass*.001).ToString("0.########")).Append(" kg")
                .Append("\nIce: ").Append((c.IceMass-c.SnowMass).ToString("0.######")).Append(" kg");
            if(c.SnowMass>0)inspect.Append("\nFalling snow: ").Append(EntropySimulation.TraceReading(c.SnowMass)).Append(" kg");
            inspect.Append("\n\nGases (mole fraction):");
            double n = c.GasMoles;
            for (int s = 0; s < PhysicsData.GasCount; s++) inspect.Append("\n").Append(PhysicsData.GasNames[s]).Append(": ")
                .Append(EntropySimulation.TraceReading(n > 0 ? c.Moles[s] / n * 100 : 0)).Append(" %");
            if(c.CryogenicMass>0)
            {
                inspect.Append("\n\nCryogenic liquid: ").Append(c.CryogenicMass.ToString("0.########"))
                    .Append(" kg | ").Append((100*c.CryogenicVolume/World.CellVolume).ToString("0.######")).Append("% of tile");
                double liquidMoles=0;
                foreach(double moles in c.CryogenicMoles)liquidMoles+=moles;
                for(int g=0;g<PhysicsData.GasCount;g++)if(c.CryogenicMoles[g]>0)
                    inspect.Append("\n").Append(PhysicsData.GasNames[g]).Append(": ")
                        .Append(EntropySimulation.TraceReading(100*c.CryogenicMoles[g]/liquidMoles)).Append(" mol %");
            }
            double relative = c.Moles[4] * PhysicsData.R * c.Temperature / c.GasVolume(World.CellVolume) /
                Math.Max(1e-20, PhysicsData.SaturationPressure(c.Temperature));
            inspect.Append("\nGas speed: ").Append(Math.Sqrt(World.WindX(World.Index(ix, iy)) * World.WindX(World.Index(ix, iy)) + World.WindY(World.Index(ix, iy)) * World.WindY(World.Index(ix, iy))).ToString("0.000")).Append(" m/s").Append("\nRelative humidity: ").Append((PhysicsData.Finite(relative) && relative>=0 && relative<10000 ? (relative * 100).ToString("0.0") : ">1,000,000")).Append(" %");
        }
        foreach(AirMover m in World.AirMovers)if(m.X==ix && m.Y==iy)inspect.Append(m.Integrity<=0?"\n\nBROKEN edge ":"\n\nEdge ").Append(m.IsHatch?"Hatch":m.SealedMachine?"Legacy edge machine":"Fan").Append(m.Vertical?" upward":" rightward").Append("\nElectricity: ").Append(SmoothReading(m,"power",m.LastElectricalWatts).ToString("0.0")).Append(" W (+ generated / - consumed)");
        var scaffold=World.Work.Structures[World.Index(ix,iy)];if(scaffold!=null)inspect.Append("\nStructure temperature: ").Append((EntropySimulation.StackTemperature(scaffold)-273.15).ToString("0.00")).Append(" C");
        SimulationDevice d = World.DeviceAt(ix, iy)??World.RocketAt(ix,iy);
        if(d!=null && d.Integrity<=0)inspect.Append("\n\n").Append(BrokenDescription(d));
        else if (d != null)
        {inspect.Append("\nBody mass: ").Append(World.DeviceBody(d).TotalMass.ToString("0.00")).Append(" kg\nHeat capacity: ").Append((World.DeviceBody(d).HeatCapacity/1000).ToString("0.00")).Append(" kJ/K\nBody temperature: ").Append((World.DeviceTemperature(d)-273.15).ToString("0.00")).Append(" C\nEquipment integrity: ").Append((100*d.Integrity).ToString("0")).Append("% | stress: ").Append((d.LastStress/1000).ToString("0.0")).Append(" kPa");
            inspect.Append("\n\n").Append(d.Kind == DeviceKind.HeatSource ? "Radioisotope heat source" : d.Kind == DeviceKind.Generator ? "Thermoelectric generator" : d.Kind==DeviceKind.Scrubber?"CO2 scrubber":d.Kind==DeviceKind.StarterStore?"Supply storage":d.Kind==DeviceKind.Heater?"Ohmic space heater":d.Kind==DeviceKind.Dehumidifier?"Dehumidifier":d.Kind==DeviceKind.EnvironmentMonitor?"Environmental monitoring station":d.Kind==DeviceKind.ChipFabricator?"Microcontroller maker":EntropySimulation.IsIndustrialDevice(d.Kind)?d.Kind.ToString():"External thermal reservoir");
            if(d.Kind==DeviceKind.Toilet || d.Kind==DeviceKind.AlgaePlanter)inspect.Append("\n").Append(NeedsDeviceDescription(d));
            if(d.Kind==DeviceKind.RescueRocket)inspect.Append("\n").Append(RocketDescription(d));
            else if(d.Kind==DeviceKind.FillingStation)inspect.Append("\nFilling station | Select nearby crew to fill cylinders.");
            else if(d.Kind==DeviceKind.GearWorkstation)inspect.Append("\nGear workstation: use its fabrication buttons to order gear.");
            else if(d.Kind==DeviceKind.GasCanister)inspect.Append("\n").Append(World.CanisterDescription(d));
            else if(EntropySimulation.IsIndustrialDevice(d.Kind))inspect.Append("\n").Append(IndustryDescription(d));
            if(d.Kind==DeviceKind.Generator)inspect.Append("\n\n").Append(PeltierDetails(d));
            if(d.Kind==DeviceKind.StarterStore)inspect.Append("\nClick the storage cabinet to open its inventory.");
            else if(d.Kind==DeviceKind.Battery)inspect.Append("\nNet power: ").Append(SmoothReading(d,"power",d.LastPower).ToString("0.0")).Append(" W (+ discharge / - charge)\nCharge: ").Append((100*d.BatteryEnergy/d.BatteryCapacity).ToString("0.0")).Append("%");
            else if (d.Kind == DeviceKind.HeatSource) inspect.Append("\nHeat input: ").Append(d.HeatPower.ToString("0")).Append(" W");
            else if(d.Kind==DeviceKind.Scrubber)inspect.Append("\nEquilibrium CO2 pressure: ").Append(d.EquilibriumPressure(World.DeviceTemperature(d)).ToString("0.00")).Append(" Pa\nSaturation: ").Append((d.ScrubCapacityKg>0?100*d.CapturedCO2Kg/d.ScrubCapacityKg:0).ToString("0.0")).Append("%\nCO2 captured: ").Append(d.CapturedCO2Kg.ToString("0.000")).Append(" / ").Append(d.ScrubCapacityKg.ToString("0.000")).Append(" kg").Append(d.CapturedCO2Kg>=d.ScrubCapacityKg?" — EXHAUSTED":"");
            else if(d.Kind==DeviceKind.Heater || d.Kind==DeviceKind.Dehumidifier)inspect.Append("\nElectrical draw: ").Append((-SmoothReading(d,"power",d.LastPower)).ToString("0.0")).Append(" W\nRating: ").Append(d.MaximumPower.ToString("0")).Append(d.Kind==DeviceKind.Heater?" W at 24 V":" W maximum; target "+d.HumidityTarget.ToString("0")+"% RH").Append(d.Kind==DeviceKind.Dehumidifier?"\nWater output: "+(d.LastHeatFlow*3600).ToString("0.00")+" kg/h":"");
            else if (d.Kind == DeviceKind.Thermostat) inspect.Append("\nTarget: ").Append(d.TargetTemperature.ToString("0.0")).Append(" K\nHeat exchange: ").Append(d.LastHeatFlow.ToString("0.0")).Append(" W");
            else if(d.Kind!=DeviceKind.Generator && !EntropySimulation.IsIndustrialDevice(d.Kind) && d.Kind!=DeviceKind.Toilet && d.Kind!=DeviceKind.AlgaePlanter)inspect.Append(d.Horizontal ? "\nLeft / right" : "\nUp / down").Append("\nElectrical output: ")
                .Append(SmoothReading(d,"power",d.LastPower).ToString("0.00")).Append(" W\nHot-side heat: ").Append(d.LastHeatFlow.ToString("0.00")).Append(" W\nEfficiency: ")
                .Append((d.LastHotTemperature > 0 ? d.CarnotFraction * (1 - d.LastColdTemperature / d.LastHotTemperature) * 100 : 0).ToString("0.00")).Append(" %");
        }
        return inspect.ToString();
    }
    public float[,] GenerateFractalNoise(int w, int h, int octaves, float scale, float lacunarity, float persistence, int noiseSeed)
    {
        float[,] result = new float[w, h]; System.Random rng = new System.Random(noiseSeed);
        Vector2[] offsets = new Vector2[octaves]; for (int o = 0; o < octaves; o++) offsets[o] = new Vector2(rng.Next(-100000, 100000), rng.Next(-100000, 100000));
        float low = float.MaxValue, high = float.MinValue;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            float amplitude = 1, frequency = 1, value = 0;
            for (int o = 0; o < octaves; o++)
            {
                value += (Mathf.PerlinNoise((x - w * 0.5f + offsets[o].x) / Mathf.Max(0.001f, scale) * frequency,
                    (y - h * 0.5f + offsets[o].y) / Mathf.Max(0.001f, scale) * frequency) * 2 - 1) * amplitude;
                amplitude *= persistence; frequency *= lacunarity;
            }
            low = Mathf.Min(low, value); high = Mathf.Max(high, value); result[x, y] = value;
        }
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) result[x, y] = Mathf.InverseLerp(low, high, result[x, y]);
        return result;
    }
}
