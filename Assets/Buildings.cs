using System;

namespace EntropyIncluded
{
    public enum GasPumpModel { Legacy, Utility, Booster, HighPressure, SteamTurbine }

    public readonly struct GasPumpSpec
    {
        public readonly string Name;
        public readonly double RatedHead, RatedFlow, Power, Gearing, Iron, Copper;
        public readonly int Chips;

        private GasPumpSpec(string name,double outletLimit,double ratedFlow,double power,double gearing,
            double iron,double copper,int chips)
        {
            Name=name;RatedHead=outletLimit;RatedFlow=ratedFlow;Power=power;Gearing=gearing;
            Iron=iron;Copper=copper;Chips=chips;
        }

        public static GasPumpSpec For(GasPumpModel model)
        {
            switch(model)
            {
                case GasPumpModel.SteamTurbine:return new GasPumpSpec("Steam turbine",30e6,.45,30000,.48,46,10,3);
                case GasPumpModel.Booster:return new GasPumpSpec("Gas booster",5e6,.065,1200,.48,20,4,2);
                case GasPumpModel.HighPressure:return new GasPumpSpec("High-pressure compressor",30e6,.035,3000,.96,36,7,3);
                default:return new GasPumpSpec("Utility gas pump",1e6,.125,200,.24,10,2,1);
            }
        }
    }

    public enum DeviceKind { None, HeatSource, Generator, Thermostat, Scrubber, StarterStore, AirMoverKit, Battery, Heater, Dehumidifier, EnvironmentMonitor, Refinery, Electrolyser, FuelCell, GasPump, LiquidPump, GasVent, LiquidVent, Toilet, AlgaePlanter, HaberBosch, AmmoniaCatalyst, VoltageRegulator, GasCanister, Fabricator, ChipFabricator, SpaceSuit, GearWorkstation, CylinderMask, RescueRocket, FillingStation }
    [Serializable]
    public sealed class SimulationDevice
    {
        public RocketCargo Rocket;
        public DeviceKind Kind;
        public bool InlineValve; // Inline plumbing mounting, retained in existing saves.
        public bool IsFabricator => Kind==DeviceKind.Fabricator || Kind==DeviceKind.ChipFabricator;
        public bool IsPump => Kind==DeviceKind.GasPump || Kind==DeviceKind.LiquidPump;
        public bool IsInlinePump => IsPump && InlineValve;
        public bool IsVent {get{return Kind==DeviceKind.GasVent || Kind==DeviceKind.LiquidVent;}}
        public double MicrocontrollerProgress;
        public int Recipe,PortMode;public double ProcessingRate=1;
        [NonSerialized] public string ProcessStatus="";
        public int ReactorPortLayout,ReactorPortRotation;
        public bool CustomWaterMachinePorts, WaterPortOnEdge;
        public double TotalProduction;
        [NonSerialized] public double LastProduction, PumpHeadPa, PumpVolumeRate, PumpCopperLoss;
        public double PumpPressureDropPa => -PumpHeadPa;
        [NonSerialized] public double TurbineBestEmf;
        public bool SmallLiquidPump;
        public double LiquidRatedFlow => SmallLiquidPump?.1:2;
        public DeviceLogic Logic=new DeviceLogic();public bool Enabled=true;
        public double DryingCOP=50,HumidityTarget=50;
        public double WasteNitrogen;
        public double WasteWater,WasteEnergy,WasteCapacity=1;
        public bool ThermallyDestroyed;
        public double Integrity=1;[NonSerialized] public double LastStress;
        public int ConnectionSide; // 0 auto, 1 left, 2 right, 3 down, 4 up, 5 disconnected
        public int TerminalPolarity=1;public double BatteryVoltage=24,BatteryCapacity=10000000,BatteryEnergy=5000000;
        // Rewiring a fixed inventory of cells changes pack resistance as voltage squared.
        public double BatteryResistance => .008*(BatteryVoltage/24)*(BatteryVoltage/24);
        [NonSerialized] public double BatteryHeatingWatts;
        static readonly double[] BatteryTaps={0,1,1.5,2,3,4.5,6,9,12,18,24,36,48,72,96,144,192,288,384,576,768,1000,1500,2000};
        public static double StepVoltageSetting(double voltage,bool increase)
        {
            int i=Array.BinarySearch(BatteryTaps,voltage);
            int next=i>=0?i+(increase?1:-1):~i-(increase?0:1);
            return BatteryTaps[Math.Max(0,Math.Min(BatteryTaps.Length-1,next))];
        }
        public void StepBatteryVoltage(bool increase)=>BatteryVoltage=StepVoltageSetting(BatteryVoltage,increase);
        public CellState CartridgeBody;
        public int X, Y;
        public bool Horizontal,CoolingMode;
        public int ScrubberSettingsVersion=1;
        public double ScrubCapacityKg=1, CapturedCO2Kg, ScrubRateKgPerSecond=.01;
        public double[] SpareCartridges=new double[2];
        public int CartridgeSlot;
        public bool SwapCartridge()
        {
            if(SpareCartridges==null || SpareCartridges.Length==0)return false;
            int slot=CartridgeSlot%SpareCartridges.Length;double old=CapturedCO2Kg;CapturedCO2Kg=SpareCartridges[slot];SpareCartridges[slot]=old;CartridgeSlot=(slot+1)%SpareCartridges.Length;return true;
        }
        public double StoredCO2 {get {double mass=CapturedCO2Kg;if(SpareCartridges!=null)foreach(double m in SpareCartridges)mass+=m;return mass;}}
        public double EquilibriumPressure293=10,EquilibriumTemperatureCoefficient=12000;
        public double EquilibriumPressure(double temperature){return EquilibriumPressure293*Math.Exp(PhysicsData.Clamp(EquilibriumTemperatureCoefficient*(1/293.15-1/Math.Max(1,temperature)),-80,80));}
        public double BindingEnergyPerKg {get{return PhysicsData.R*EquilibriumTemperatureCoefficient/PhysicsData.MolarMass[3];}}
        public double HeatPower = EntropySimulation.DefaultRtgHeatPower;
        public double TargetTemperature = 293.15;
        public double MaximumPower = 400;
        public double HeatConductance = 20;
        public void SetRtgDefaults(){MaximumPower=8000;HeatConductance=1280;VoltagePerKelvin=.2;}
        public static SimulationDevice NewPeltier(){var d=new SimulationDevice{Kind=DeviceKind.Generator};d.SetRtgDefaults();return d;}
        public double VoltagePerKelvin=.2;
        public double VoltsPerKilopascal=.24;
        public double OutputVoltage=24;
        public double RatedInputVoltage;
        public double CarnotFraction = 0.15;
        [NonSerialized] public double LastPower, LastHeatFlow, LastColdTemperature, LastHotTemperature;
        public double CopperParts,SilicaParts,ChipParts,PlasticParts;
        public bool ManualControls;
        public GasPumpModel PumpModel;
        public bool IsSteamTurbine=>Kind==DeviceKind.GasPump && PumpModel==GasPumpModel.SteamTurbine;
        public bool HasGasPumpPreset=>Kind==DeviceKind.GasPump && PumpModel!=GasPumpModel.Legacy;
        public void ClampGasPumpSettings()
        {
            if(!HasGasPumpPreset)return;
            var spec=GasPumpSpec.For(PumpModel);
            ProcessingRate=PhysicsData.Clamp(ProcessingRate,0,spec.RatedFlow);
            MaximumPower=PhysicsData.Clamp(MaximumPower,0,spec.Power);
            VoltsPerKilopascal=PhysicsData.Clamp(VoltsPerKilopascal,spec.Gearing*(IsSteamTurbine?.05:.5),spec.Gearing*(IsSteamTurbine?8:2));
        }
        // Leakage through the compressor's clearances grows with differential
        // pressure. This is the equivalent rotor voltage needed to replace it.
        internal double CompressorSlipVoltage(double head)
        {
            if(!HasGasPumpPreset || head<=0)return 0;
            return 12*head/GasPumpSpec.For(PumpModel).RatedHead;
        }
        public CellState CanisterGas;
        public SimulationDevice Copy() { var d=(SimulationDevice)MemberwiseClone();d.Logic=Logic==null?new DeviceLogic():Logic.Copy();d.CartridgeBody=CartridgeBody==null?null:CartridgeBody.Copy();d.CanisterGas=CanisterGas?.Copy();d.Rocket=Rocket?.Copy();d.SpareCartridges=SpareCartridges==null?new double[0]:(double[])SpareCartridges.Clone();return d; }
    }
}
