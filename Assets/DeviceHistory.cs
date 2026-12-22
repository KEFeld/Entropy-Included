using System;
using System.Collections.Generic;

namespace EntropyIncluded
{
    internal sealed class DeviceHistory
    {
        public const double SampleInterval=2;
        const int Capacity=901; // 30 simulated minutes, including both end points.
        public readonly struct Sample
        {
            public readonly double Time;
            readonly float a,b,c,d,e,f;

            public Sample(double time,double a,double b=0,double c=0,double d=0,double e=0,double f=0)
            {
                Time=time;
                this.a=(float)a;this.b=(float)b;this.c=(float)c;
                this.d=(float)d;this.e=(float)e;this.f=(float)f;
            }

            public float Value(int index)
            {
                switch(index)
                {
                    case 0:return a;
                    case 1:return b;
                    case 2:return c;
                    case 3:return d;
                    case 4:return e;
                    default:return f;
                }
            }
        }

        readonly List<Sample> samples=new List<Sample>();
        int start;
        public readonly string[] Metrics;
        public int Count=>samples.Count;
        public Sample this[int i]=>samples[(start+i)%samples.Count];
        public DeviceHistory(string[] metrics){Metrics=metrics;}
        public void Add(Sample sample)
        {
            if(samples.Count<Capacity) samples.Add(sample);
            else
            {
                samples[start]=sample;
                start=(start+1)%Capacity;
            }
        }
    }

    public sealed partial class EntropySimulation
    {
        static readonly string[] ThermalHistory={"Body temperature (°C)"};
        static readonly string[] PoweredHistory={"Power (W)","Circuit voltage (V)","Body temperature (°C)"};
        static readonly string[] BatteryHistory={"Charge (%)","Power (W)","Circuit voltage (V)","Body temperature (°C)","Internal heating (W)"};
        static readonly string[] RefineryHistory={"Metal output (kg/h)","Power (W)","Circuit voltage (V)","Body temperature (°C)","Total metal (kg)"};
        static readonly string[] AlgaeHistory={"Food carbon (kg/h)","Power (W)","Circuit voltage (V)","Body temperature (°C)"};
        static readonly string[] DryerHistory={"Water collected (kg/h)","Power (W)","Circuit voltage (V)","Body temperature (°C)"};
        static readonly string[] ChemicalHistory={"Throughput (kg/h)","Power (W)","Circuit voltage (V)","Body temperature (°C)","Accumulated production (kg)"};
        static readonly string[] PumpHistory={"Flow (kg/h)","Head in − out (kPa)","Power (W)","Circuit voltage (V)","Body temperature (°C)"};
        static readonly string[] FanHistory={"Flow (m³/s)","Power (W)","Circuit voltage (V)","Body temperature (°C)"};
        static readonly string[] MonitorHistory={"Air temperature (°C)","Pressure (kPa)","Oxygen (%)","CO2 (%)","Humidity (%)","Ammonia (ppm)"};
        static readonly string[] HeatHistory={"Heat to room (W)","Body temperature (°C)"};
        static readonly string[] PeltierHistory={"Power (W)","Circuit voltage (V)","Body temperature (°C)","Heat flow (W)"};
        static readonly string[] CanisterHistory={"Stored gas (kg)","Pressure (kPa)","Gas temperature (°C)","Body temperature (°C)"};
        static readonly string[] ScrubberHistory={"Saturation (%)","Captured CO2 (kg)","Body temperature (°C)"};
        static readonly string[] ToiletHistory={"Wastewater (kg)","Waste nitrogen (kg)","Body temperature (°C)"};
        static readonly string[] RegulatorHistory={"Delivered power (W)","Net power (W)","Circuit voltage (V)","Body temperature (°C)"};
        static readonly string[] VentHistory={"Flow (kg/h)","Body temperature (°C)"};
        static readonly string[] HatchHistory={"Open (0 or 1)","Body temperature (°C)"};

        internal const int CustomHistoryLimit=32;
        internal sealed class CustomHistory
        {
            public readonly object Owner;
            public readonly string Name;
            public readonly DeviceHistory History;
            public double Pending=double.NaN;

            public CustomHistory(object owner,string name)
            {
                Owner=owner;Name=name;History=new DeviceHistory(new[]{name});
            }
        }
        internal readonly List<CustomHistory> CustomHistories=new List<CustomHistory>();

        internal void ClearDeviceHistories()
        {
            deviceHistories.Clear();CustomHistories.Clear();nextHistorySample=0;
        }

        void CommitCustomLogs(object owner,Dictionary<string,double> readings)
        {
            int total=CustomHistories.Count;
            foreach(var reading in readings)
                if(!CustomHistories.Exists(log=>ReferenceEquals(log.Owner,owner) && log.Name==reading.Key))total++;
            if(total>CustomHistoryLimit)throw new ArgumentException("Maximum "+CustomHistoryLimit+" custom history series");
            foreach(var reading in readings)
            {
                var log=CustomHistories.Find(series=>ReferenceEquals(series.Owner,owner) && series.Name==reading.Key);
                if(log==null)
                {
                    log=new CustomHistory(owner,reading.Key);
                    CustomHistories.Add(log);
                }
                log.Pending=reading.Value;
            }
        }

        readonly Dictionary<object,DeviceHistory> deviceHistories=new Dictionary<object,DeviceHistory>();
        readonly HashSet<object> installedEquipment=new HashSet<object>();
        readonly List<object> removedEquipment=new List<object>();
        double nextHistorySample;

        internal DeviceHistory HistoryFor(object equipment)
        {
            if(equipment!=null && deviceHistories.TryGetValue(equipment,out var history))return history;
            return null;
        }

        void RecordDeviceHistories()
        {
            if(Time+1e-9<nextHistorySample)return;
            nextHistorySample=Time+DeviceHistory.SampleInterval;
            installedEquipment.Clear();
            foreach(var device in Devices)
            {
                if(!deviceHistories.TryGetValue(device,out var history))
                    deviceHistories.Add(device,history=new DeviceHistory(HistoryMetrics(device.Kind)));
                history.Add(ReadHistory(device));
                installedEquipment.Add(device);
            }
            foreach(var mover in AirMovers)
            {
                if(!deviceHistories.TryGetValue(mover,out var history))
                    deviceHistories.Add(mover,history=new DeviceHistory(mover.IsHatch?HatchHistory:FanHistory));
                double temperature=StackTemperature(mover.Body)-273.15;
                history.Add(mover.IsHatch
                    ?new DeviceHistory.Sample(Time,mover.HatchOpen?1:0,temperature)
                    :new DeviceHistory.Sample(Time,mover.LastVolumeFlow,mover.LastElectricalWatts,DeviceVoltage(mover),temperature));
                installedEquipment.Add(mover);
            }
            removedEquipment.Clear();
            foreach(var item in deviceHistories.Keys)
                if(!installedEquipment.Contains(item))removedEquipment.Add(item);
            foreach(var item in removedEquipment)deviceHistories.Remove(item);
            CustomHistories.RemoveAll(log=>!installedEquipment.Contains(log.Owner));
            foreach(var log in CustomHistories)log.History.Add(new DeviceHistory.Sample(Time,log.Pending));
            removedEquipment.Clear();
        }

        static string[] HistoryMetrics(DeviceKind kind)
        {
            switch(kind)
            {
                case DeviceKind.Battery:return BatteryHistory;
                case DeviceKind.Refinery:return RefineryHistory;
                case DeviceKind.AlgaePlanter:return AlgaeHistory;
                case DeviceKind.Dehumidifier:return DryerHistory;
                case DeviceKind.Electrolyser:case DeviceKind.FuelCell:
                case DeviceKind.HaberBosch:case DeviceKind.AmmoniaCatalyst:case DeviceKind.Fabricator:case DeviceKind.ChipFabricator:return ChemicalHistory;
                case DeviceKind.GasPump:case DeviceKind.LiquidPump:return PumpHistory;
                case DeviceKind.EnvironmentMonitor:return MonitorHistory;
                case DeviceKind.HeatSource:case DeviceKind.Thermostat:return HeatHistory;
                case DeviceKind.Generator:return PeltierHistory;
                case DeviceKind.GasCanister:return CanisterHistory;
                case DeviceKind.Scrubber:return ScrubberHistory;
                case DeviceKind.Toilet:return ToiletHistory;
                case DeviceKind.VoltageRegulator:return RegulatorHistory;
                case DeviceKind.GasVent:case DeviceKind.LiquidVent:return VentHistory;
                case DeviceKind.StarterStore:return ThermalHistory;
                default:return PoweredHistory;
            }
        }

        DeviceHistory.Sample ReadHistory(SimulationDevice device)
        {
            double temperature=DeviceTemperature(device)-273.15;
            double power=device.LastPower,voltage=DeviceVoltage(device),production=device.LastProduction*3600;
            switch(device.Kind)
            {
                case DeviceKind.Battery:
                    return new DeviceHistory.Sample(Time,100*device.BatteryEnergy/device.BatteryCapacity,power,voltage,temperature,device.BatteryHeatingWatts);
                case DeviceKind.AlgaePlanter:
                    return new DeviceHistory.Sample(Time,production,power,voltage,temperature);
                case DeviceKind.Refinery:case DeviceKind.Electrolyser:
                case DeviceKind.FuelCell:case DeviceKind.HaberBosch:case DeviceKind.AmmoniaCatalyst:case DeviceKind.Fabricator:case DeviceKind.ChipFabricator:
                    return new DeviceHistory.Sample(Time,production,power,voltage,temperature,device.TotalProduction);
                case DeviceKind.Dehumidifier:
                    return new DeviceHistory.Sample(Time,device.LastHeatFlow*3600,power,voltage,temperature);
                case DeviceKind.GasPump:case DeviceKind.LiquidPump:
                    return new DeviceHistory.Sample(Time,production,device.PumpPressureDropPa/1000,power,voltage,temperature);
                case DeviceKind.EnvironmentMonitor:
                    var cell=At(device.X,device.Y);
                    double moles=cell.GasMoles,kelvin=Math.Max(1,cell.Temperature);
                    double humidity=100*cell.Moles[4]*PhysicsData.R*kelvin/
                        (cell.GasVolume(CellVolume)*Math.Max(1e-20,PhysicsData.SaturationPressure(kelvin)));
                    return new DeviceHistory.Sample(Time,cell.Temperature-273.15,cell.Pressure(CellVolume)/1000,
                        moles>0?100*cell.Moles[0]/moles:0,moles>0?100*cell.Moles[3]/moles:0,
                        Math.Min(1e12,humidity),moles>0?1e6*cell.Moles[5]/moles:0);
                case DeviceKind.HeatSource:case DeviceKind.Thermostat:
                    return new DeviceHistory.Sample(Time,device.LastHeatFlow,temperature);
                case DeviceKind.Generator:
                    return new DeviceHistory.Sample(Time,power,voltage,temperature,device.LastHeatFlow);
                case DeviceKind.GasCanister:
                    var gas=device.CanisterGas;
                    return new DeviceHistory.Sample(Time,gas?.GasMass??0,(gas?.Pressure(CanisterVolume)??0)/1000,
                        (gas?.Temperature??273.15)-273.15,temperature);
                case DeviceKind.Scrubber:
                    double saturation=device.ScrubCapacityKg>0?100*device.CapturedCO2Kg/device.ScrubCapacityKg:0;
                    return new DeviceHistory.Sample(Time,saturation,device.CapturedCO2Kg,temperature);
                case DeviceKind.Toilet:
                    return new DeviceHistory.Sample(Time,device.WasteWater,device.WasteNitrogen,temperature);
                case DeviceKind.VoltageRegulator:
                    return new DeviceHistory.Sample(Time,device.LastProduction,power,voltage,temperature);
                case DeviceKind.GasVent:case DeviceKind.LiquidVent:
                    return new DeviceHistory.Sample(Time,production,temperature);
                case DeviceKind.StarterStore:
                    return new DeviceHistory.Sample(Time,temperature);
                default:
                    return new DeviceHistory.Sample(Time,power,voltage,temperature);
            }
        }
    }
}
