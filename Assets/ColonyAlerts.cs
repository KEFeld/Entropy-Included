using System;
using System.Collections.Generic;
namespace EntropyIncluded
{
    [Serializable] public sealed class ColonyAlertSettings
    {
        public bool HighCO2,HighTemperature;
        public double CO2Percent=1,TemperatureC=35;public string CO2Message="High CO2",TemperatureMessage="High temperature";
        public string[] MutedWarnings=new string[0];
        public ColonyAlertSettings Copy(){var copy=(ColonyAlertSettings)MemberwiseClone();copy.MutedWarnings=(string[])(MutedWarnings??new string[0]).Clone();return copy;}
    }
    public sealed partial class EntropySimulation
    {
        public ColonyAlertSettings Alerts=new ColonyAlertSettings();
        public string PendingAlert="";
        readonly List<(int x,int y)> pendingAlertLocations=new List<(int x,int y)>();
        public IReadOnlyList<(int x,int y)> PendingAlertLocations=>pendingAlertLocations;
        void AddAlertLocation((int x,int y)? location)
        {
            if(location.HasValue && Contains(location.Value.x,location.Value.y) && !pendingAlertLocations.Contains(location.Value))
                pendingAlertLocations.Add(location.Value);
        }
        readonly HashSet<string> activeAlerts=new HashSet<string>(),seenAlertKeys=new HashSet<string>();
        readonly HashSet<string> pendingWarningKinds=new HashSet<string>();
        readonly Dictionary<string,double> warningCooldowns=new Dictionary<string,double>();
        const double WarningCooldown=60;
        public void AcknowledgeAlerts(bool mute=false)
        {
            var muted=new HashSet<string>(Alerts.MutedWarnings??new string[0]);
            foreach(var kind in pendingWarningKinds)
            {
                warningCooldowns[kind]=Time+WarningCooldown;
                if(mute)muted.Add(kind);
            }
            Alerts.MutedWarnings=new List<string>(muted).ToArray();
            pendingWarningKinds.Clear();
            pendingAlertLocations.Clear();
            PendingAlert="";
        }
        void QueueWarning(string kind,string message,(int x,int y)? location=null)
        {
            if(Array.IndexOf(Alerts.MutedWarnings??new string[0],kind)>=0 ||
                warningCooldowns.TryGetValue(kind,out double until) && Time<until || PendingAlert.Length>=1800)return;
            pendingWarningKinds.Add(kind);
            AddAlertLocation(location);
            PendingAlert+=(PendingAlert.Length==0?"":"\n\n")+message;
        }
        void AlertCondition(string key,bool condition,string message,string kind=null,(int x,int y)? location=null)
        {
            seenAlertKeys.Add(key);
            if(!condition){activeAlerts.Remove(key);return;}
            string category=kind??key;
            if(warningCooldowns.TryGetValue(category,out double until) && Time<until)return;
            if(!activeAlerts.Add(key))return;
            QueueWarning(category,message,location);
        }
        void EvaluateLogicCalls(DeviceLogic logic,int x,int y)
        {
            if(logic==null || !logic.Running || !string.IsNullOrEmpty(logic.Error) || logic.ActiveCalls==null)return;
            foreach(var call in logic.ActiveCalls)
            {
                seenAlertKeys.Add(call.Key);
                if(activeAlerts.Add(call.Key))QueueWarning(call.Key,call.Value,(x,y));
            }
        }
        public void EvaluateAlerts()
        {
            seenAlertKeys.Clear();
            for(int i=0;i<Colonists.Count;i++){var c=Colonists[i];AlertCondition("critical"+i,c.Condition==ColonistCondition.Critical,c.Name+" is CRITICAL at ("+c.X+", "+c.Y+"). "+c.Hazard+" | core "+(c.CoreTemperature-273.15).ToString("0.0")+" C | health "+c.Health.ToString("0")+"%",location:(c.X,c.Y));AlertCondition("dead"+i,c.Condition==ColonistCondition.Dead,c.Name+" has died at ("+c.X+", "+c.Y+").",location:(c.X,c.Y));}
            for(int i=0;i<Colonists.Count;i++)
            {
                var person=Colonists[i];
                if(person.Condition==ColonistCondition.Dead || !Contains(person.X,person.Y+1))continue;
                var air=At(person.X,person.Y+1);
                double oxygen=person.Inspired(air,CellVolume,0);
                AlertCondition("altitude_strain"+i,person.AltitudeStress>=.25 && oxygen<15500,
                    person.Name+" is getting headaches and short of breath in thin air ("+(oxygen/1000).ToString("0.0")+" kPa O2).","altitude_strain",(person.X,person.Y));
                AlertCondition("altitude_danger"+i,person.AltitudeStress>=.65 && oxygen<12500,
                    person.Name+"'s altitude sickness is severe. Get them to better air.","altitude_danger",(person.X,person.Y));
                double pressure=person.Inspired(air,CellVolume,5);
                double ppm=person.UsingCylinder(air,CellVolume)?1e6*person.Suit.CylinderMoles(5)/person.Suit.CylinderTotal:
                    air.GasMoles>0?1e6*air.Moles[5]/air.GasMoles:0;
                string location=person.Name+" at ("+person.X+", "+person.Y+"), "+ppm.ToString("0.##")+" ppm ("+pressure.ToString("0.##")+" Pa).";
                AlertCondition("ammonia_warning"+i,pressure>=Colonist.AmmoniaWarningPa,person.Name+" is complaining about the smell at ("+person.X+", "+person.Y+"). Ammonia: "+ppm.ToString("0.##")+" ppm.","ammonia_smell",(person.X,person.Y));
                AlertCondition("ammonia_injury"+i,pressure>=Colonist.AmmoniaInjuryPa,"Ammonia is high enough to injure "+location,"ammonia_danger",(person.X,person.Y));
            }
            AlertCondition("food_low",NeedsEnabled && FoodCarbon<.1,"Food supplies are low. Build and power algae planters or reduce consumption.");
            foreach(var d in Devices)if(d.Kind==DeviceKind.EnvironmentMonitor)
            {
                var c=At(d.X,d.Y);string name=LogicDeviceName(d.Logic,d.X,d.Y);double co2=c.GasMoles>0?100*c.Moles[3]/c.GasMoles:0;
                AlertCondition("co2"+d.X+","+d.Y,Alerts.HighCO2 && d.Enabled && co2>=Alerts.CO2Percent,(string.IsNullOrWhiteSpace(Alerts.CO2Message)?"High CO2":Alerts.CO2Message)+" — "+name+" ("+co2.ToString("0.00")+"%) at ("+d.X+", "+d.Y+").",location:(d.X,d.Y));
                AlertCondition("heat"+d.X+","+d.Y,Alerts.HighTemperature && d.Enabled && c.Temperature-273.15>=Alerts.TemperatureC,(string.IsNullOrWhiteSpace(Alerts.TemperatureMessage)?"High temperature":Alerts.TemperatureMessage)+" — "+name+" ("+(c.Temperature-273.15).ToString("0.0")+" C) at ("+d.X+", "+d.Y+").",location:(d.X,d.Y));
            }
            foreach(var d in Devices)if(!d.ManualControls && d.Logic!=null)AlertCondition("logic:"+LogicDeviceName(d.Logic,d.X,d.Y),d.Logic.AlertSignal,(string.IsNullOrWhiteSpace(d.Logic.AlertMessage)?"Logic alert":d.Logic.AlertMessage)+" — "+LogicDeviceName(d.Logic,d.X,d.Y)+" at ("+d.X+", "+d.Y+").",location:(d.X,d.Y));
            foreach(var m in AirMovers)if(!m.ManualControls && m.Logic!=null)AlertCondition("edge:"+EdgeLogicName(m),m.Logic.AlertSignal,(string.IsNullOrWhiteSpace(m.Logic.AlertMessage)?"Logic alert":m.Logic.AlertMessage)+" — "+EdgeLogicName(m)+".",location:(m.X,m.Y));
            foreach(var d in Devices)if(!d.ManualControls)EvaluateLogicCalls(d.Logic,d.X,d.Y);
            foreach(var m in AirMovers)if(!m.ManualControls)EvaluateLogicCalls(m.Logic,m.X,m.Y);
            activeAlerts.RemoveWhere(key=>!seenAlertKeys.Contains(key));
        }
    }
}
