using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace EntropyIncluded
{
    [Serializable] public sealed class DeviceLogic
    {
        public string Name="",Source="";public bool AlertSignal;public string AlertMessage="";
        public bool Running=true;
        [NonSerialized] public string Error="";
        [NonSerialized] internal Dictionary<string,string> ActiveCalls;
        public DeviceLogic Copy(){var copy=(DeviceLogic)MemberwiseClone();copy.ActiveCalls=null;return copy;}
    }
    [Serializable] public sealed class LogicVariable
    {
        public string Name;public double Value;
        public LogicVariable Copy(){return (LogicVariable)MemberwiseClone();}
    }
    // Deliberately bounded: no loops, functions, recursion, allocation instructions,
    // reflection or host-language evaluation. Each device commits atomically.
    internal sealed class LogicExpression
    {
        readonly List<string> tokens=new List<string>();int at,depth;
        readonly Dictionary<string,double> values;
        public LogicExpression(string source,Dictionary<string,double> vars)
        {
            values=vars;int p=0;
            while(p<source.Length)
            {
                if(char.IsWhiteSpace(source[p])){p++;continue;}
                Match m=Regex.Match(source.Substring(p),@"^(?:[A-Za-z_][A-Za-z_0-9.]*|(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?|<=|>=|==|!=|&&|\|\||[+*/%()!<>-])");
                if(!m.Success || tokens.Count>=256)throw new ArgumentException("Invalid expression or too many tokens");
                tokens.Add(m.Value);p+=m.Length;
            }
        }
        bool Take(string s){if(at<tokens.Count && tokens[at]==s){at++;return true;}return false;}
        public double Evaluate(){double v=Expr(0);if(at!=tokens.Count || !PhysicsData.Finite(v))throw new ArgumentException("Invalid or non-finite expression");return v;}
        int Priority(string t){return t=="||" || t=="or"?1:t=="&&" || t=="and"?2:t=="==" || t=="!="?3:t=="<" || t==">" || t=="<=" || t==">="?4:t=="+" || t=="-"?5:t=="*" || t=="/" || t=="%"?6:-1;}
        double Expr(int min)
        {
            if(++depth>32)throw new ArgumentException("Expression nesting too deep");
            double a;
            if(Take("-") )a=-Expr(7);else if(Take("+"))a=Expr(7);else if(Take("!") || Take("not"))a=Expr(7)==0?1:0;
            else if(Take("(")){a=Expr(0);if(!Take(")"))throw new ArgumentException("Missing )");}
            else
            {
                if(at>=tokens.Count)throw new ArgumentException("Missing value");string t=tokens[at++];
                if(t=="true")a=1;else if(t=="false")a=0;else if(!double.TryParse(t,NumberStyles.Float,CultureInfo.InvariantCulture,out a) && !values.TryGetValue(t,out a))throw new ArgumentException("Unknown variable: "+t);
            }
            while(at<tokens.Count && Priority(tokens[at])>=min)
            {
                string op=tokens[at++];double b=Expr(Priority(op)+1);
                switch(op){case "+":a+=b;break;case "-":a-=b;break;case "*":a*=b;break;case "/":if(b==0)throw new ArgumentException("Division by zero");a/=b;break;case "%":if(b==0)throw new ArgumentException("Division by zero");a%=b;break;case "<":a=a<b?1:0;break;case ">":a=a>b?1:0;break;case "<=":a=a<=b?1:0;break;case ">=":a=a>=b?1:0;break;case "==":a=a==b?1:0;break;case "!=":a=a!=b?1:0;break;case "and":case "&&":a=a!=0 && b!=0?1:0;break;case "or":case "||":a=a!=0 || b!=0?1:0;break;}
            }
            depth--;if(!PhysicsData.Finite(a) || Math.Abs(a)>1e15)throw new ArgumentException("Expression out of range");return a;
        }
    }
    public sealed partial class EntropySimulation
    {
        public readonly List<LogicVariable> LogicVariables=new List<LogicVariable>();
        double nextLogicTime;
        public static bool LogicNameValid(string name){return name!=null && name.Length<=40 && Regex.IsMatch(name,@"^[A-Za-z_][A-Za-z_0-9]*$") && name!="self" && name!="time" && name!="true" && name!="false";}
        public static void ValidateLogic(DeviceLogic p)
        {if(p==null)return;if(p.Name==null || p.Source==null || p.Name.Length>40 || p.Source.Length>4096 || p.Name.Length>0 && !LogicNameValid(p.Name))throw new ArgumentException("Invalid logic program metadata");}
        internal void RestoreLogic(LogicVariable[] vars,double next)
        {
            if(!PhysicsData.Finite(next) || next<0)throw new ArgumentException("Invalid logic clock");nextLogicTime=next;
            if(vars==null)return;if(vars.Length>256)throw new ArgumentException("Too many shared variables");var names=new HashSet<string>();
            foreach(var v in vars){if(v==null || !LogicNameValid(v.Name) || !names.Add(v.Name) || !PhysicsData.Finite(v.Value) || Math.Abs(v.Value)>1e15)throw new ArgumentException("Invalid shared variable");LogicVariables.Add(v.Copy());}
        }
        public string LogicDeviceName(DeviceLogic p,int x,int y,bool edge=false)
        {return p!=null && !string.IsNullOrEmpty(p.Name)?p.Name:(edge?"edge_":"device_")+x+"_"+y;}
        public string EdgeLogicName(AirMover m){return m.Logic!=null && !string.IsNullOrEmpty(m.Logic.Name)?m.Logic.Name:"edge_"+m.X+"_"+m.Y+(m.Vertical?"_up":"_right");}
        void EnvironmentValues(Dictionary<string,double> v,string name,int x,int y)
        {
            var c=At(x,y);string n=name+".";double volume=c.GasVolume(CellVolume),t=Math.Max(1,c.Temperature),moles=c.GasMoles;
            v[n+"temperature"]=t-273.15;v[n+"kelvin"]=t;v[n+"pressure"]=c.Pressure(CellVolume);v[n+"humidity"]=PhysicsData.Clamp(100*c.Moles[4]*PhysicsData.R*t/volume/Math.Max(1e-20,PhysicsData.SaturationPressure(t)),0,1e12);
            v[n+"wind_x"]=velocityX[Index(x,y)];v[n+"wind_y"]=velocityY[Index(x,y)];
            v[n+"mass"]=c.TotalMass;v[n+"gas_mass"]=c.GasMass;v[n+"density"]=c.GasMass/volume;v[n+"dissolved_ammonia"]=c.DissolvedAmmonia;v[n+"dissolved_nitrogen"]=c.DissolvedNitrogen;v[n+"dissolved_co2"]=c.DissolvedCO2;v[n+"carbonate_residue"]=c.AmmoniumCarbonate;v[n+"dirtiness"]=Math.Min(1e12,c.Dirtiness*1e6);v[n+"bulk_water"]=c.BulkWater;v[n+"fog"]=c.FogMass;v[n+"ice"]=c.IceMass-c.SnowMass;v[n+"snow"]=c.SnowMass;
            v[n+"liquid_fraction"]=PhysicsData.Clamp(c.LiquidMass/PhysicsData.WaterDensity/CellVolume,0,1);v[n+"gas_fraction"]=volume/CellVolume;
            int nearby=0;foreach(var person in Colonists)if(person.Condition!=ColonistCondition.Dead && Math.Abs(person.X-x)<=2 && Math.Abs(person.Y-y)<=2)nearby++;v[n+"people"]=nearby;
            v[n+"energy"]=c.Energy;v[n+"heat_capacity"]=c.HeatCapacity;v[n+"speed"]=Math.Sqrt(velocityX[Index(x,y)]*velocityX[Index(x,y)]+velocityY[Index(x,y)]*velocityY[Index(x,y)]);
            string[] gas={"oxygen","hydrogen","nitrogen","co2","vapor","ammonia"};for(int i=0;i<PhysicsData.GasCount;i++){v[n+gas[i]]=moles>0?100*c.Moles[i]/moles:0;v[n+gas[i]+"_pressure"]=c.Moles[i]*PhysicsData.R*t/volume;}
        }
        public Dictionary<string,double> LogicReadings()
        {
            var v=new Dictionary<string,double>(StringComparer.Ordinal);foreach(var a in LogicVariables)v[a.Name]=a.Value;v["time"]=Time;v["food_nitrogen"]=FoodNitrogen;v["food_carbon"]=FoodCarbon;v["stored_waste_water"]=StoredWasteWater;
            foreach(var d in Devices)
            {
                if(d.ManualControls)continue;
                string name=LogicDeviceName(d.Logic,d.X,d.Y),n=name+".";
                v[n+"body_temperature"]=DeviceTemperature(d)-273.15;v[n+"body_kelvin"]=DeviceTemperature(d);v[n+"saturation"]=d.ScrubCapacityKg>0?100*d.CapturedCO2Kg/d.ScrubCapacityKg:0;v[n+"co2_capacity"]=d.ScrubCapacityKg;v[n+"equilibrium_co2_pressure"]=d.EquilibriumPressure(DeviceTemperature(d));
                v[n+"waste_nitrogen"]=d.WasteNitrogen;v[n+"waste_water"]=d.WasteWater;v[n+"waste_fill"]=d.WasteCapacity>0?100*d.WasteWater/d.WasteCapacity:0;v[n+"humidity_target"]=d.HumidityTarget;v[n+"production"]=d.LastProduction;v[n+"rate"]=d.ProcessingRate;v[n+"recipe"]=d.Recipe;v[n+"mode"]=d.PortMode;
                v[n+"enabled"]=d.Enabled?1:0;v[n+"power"]=d.LastPower;v[n+"power_limit"]=d.Kind==DeviceKind.HeatSource?d.HeatPower:d.MaximumPower;v[n+"voltage"]=DeviceVoltage(d);
                v[n+"heat_flow"]=d.LastHeatFlow;v[n+"integrity"]=d.Integrity;
                v[n+"pressure_drop"]=d.PumpPressureDropPa;
                v[n+"charge"]=d.Kind==DeviceKind.Battery?100*d.BatteryEnergy/d.BatteryCapacity:0;v[n+"captured_co2"]=d.CapturedCO2Kg;
                if(d.Kind==DeviceKind.EnvironmentMonitor && d.Enabled)EnvironmentValues(v,name,d.X,d.Y);
            }
            var edgeCounts=new Dictionary<int,int>();foreach(var m in AirMovers){if(m.ManualControls)continue;int i=Index(m.X,m.Y),count;edgeCounts.TryGetValue(i,out count);edgeCounts[i]=count+1;}
            foreach(var m in AirMovers)
            {
                if(m.ManualControls)continue;
                var names=new List<string>{EdgeLogicName(m)+"."};if((m.Logic==null || string.IsNullOrEmpty(m.Logic.Name)) && edgeCounts[Index(m.X,m.Y)]==1)names.Add("edge_"+m.X+"_"+m.Y+".");
                foreach(string n in names){v[n+"enabled"]=m.Enabled?1:0;v[n+"open"]=m.HatchOpen?1:0;v[n+"flow"]=m.LastVolumeFlow;v[n+"power"]=m.LastElectricalWatts;v[n+"voltage"]=DeviceVoltage(m);if(m.Body!=null)v[n+"body_temperature"]=StackTemperature(m.Body)-273.15;v[n+"pressure_difference"]=At(m.X,m.Y).Pressure(CellVolume)-At(m.Edge.OtherX,m.Edge.OtherY).Pressure(CellVolume);}
            }
            string[] pipeSpecies={"oxygen","hydrogen","nitrogen","co2","vapor","ammonia"};
            for(int i=0;i<GasPipes.Length;i++)for(int layer=0;layer<2;layer++)
            {bool liquid=layer==1;var p=(liquid?LiquidPipes:GasPipes)[i];if(p==null)continue;string n=(liquid?"waterpipe_":"gaspipe_")+(i%Width)+"_"+(i/Width)+".";v[n+"dissolved_ammonia"]=p.Contents.DissolvedAmmonia;v[n+"dissolved_nitrogen"]=p.Contents.DissolvedNitrogen;v[n+"dissolved_co2"]=p.Contents.DissolvedCO2;v[n+"carbonate_residue"]=p.Contents.AmmoniumCarbonate;v[n+"dirtiness"]=Math.Min(1e12,p.Contents.Dirtiness*1e6);v[n+"flow"]=p.FlowRate;v[n+"mass"]=p.Contents.TotalMass;v[n+"temperature"]=p.Contents.Temperature-273.15;v[n+"pressure"]=p.Contents.Pressure(liquid?LiquidPipeVolume:GasPipeVolume);v[n+"fill"]=liquid?100*(p.Contents.LiquidMass+p.Contents.IceMass)/(PhysicsData.WaterDensity*LiquidPipeVolume):0;for(int g=0;g<PhysicsData.GasCount;g++)v[n+pipeSpecies[g]]=p.Contents.GasMoles>0?100*p.Contents.Moles[g]/p.Contents.GasMoles:0;}
            var used=new HashSet<string>();var duplicate=new HashSet<string>();
            foreach(var d in Devices){if(d.ManualControls)continue;string name=LogicDeviceName(d.Logic,d.X,d.Y);if(!used.Add(name))duplicate.Add(name);}
            foreach(var m in AirMovers){if(m.ManualControls)continue;string name=EdgeLogicName(m);if(!used.Add(name))duplicate.Add(name);}
            foreach(string name in duplicate)foreach(string key in new List<string>(v.Keys))if(key.StartsWith(name+".",StringComparison.Ordinal))v.Remove(key);
            return v;
        }
        public void TickLogic()
        {
            if(Time+1e-9<nextLogicTime)return;nextLogicTime=Time+.5;
            foreach(var log in CustomHistories)log.Pending=double.NaN;
            var vars=LogicReadings();var names=new HashSet<string>();var duplicates=new HashSet<string>();
            foreach(var d in Devices){if(d.ManualControls)continue;string n=LogicDeviceName(d.Logic,d.X,d.Y);if(!names.Add(n))duplicates.Add(n);}
            foreach(var m in AirMovers){if(m.ManualControls)continue;string n=EdgeLogicName(m);if(!names.Add(n))duplicates.Add(n);}
            foreach(var d in Devices){if(d.ManualControls)continue;if(duplicates.Contains(LogicDeviceName(d.Logic,d.X,d.Y)))d.Logic.Error="Duplicate network name";RunLogic(d.Logic,d,null,vars,duplicates);}
            foreach(var m in AirMovers){if(m.ManualControls)continue;if(duplicates.Contains(EdgeLogicName(m)))m.Logic.Error="Duplicate network name";RunLogic(m.Logic,null,m,vars,duplicates);}
        }
        public string LogicVariableReference(SimulationDevice d,AirMover m)
        {
            if(d==null && m==null)return "";
            var readings=LogicContext(d?.Logic??m?.Logic,d,m,LogicReadings());
            var names=new List<string>(readings.Keys);
            names.Sort(StringComparer.Ordinal);
            var writable=new List<string>();
            foreach(string name in names)
            {
                if(!ControlKey(name))continue;
                bool active=name=="alert" || name=="enabled" || name=="polarity" ||
                    (m!=null && (m.IsHatch?name=="open" && !m.Airlock:name=="head" || name=="flow_limit")) ||
                    (d!=null && (d.IsVent && (name=="open" || name=="mode" || name=="rate") ||
                    d.IsPump && (name=="rate" || name=="mode" || name=="volts_per_kpa") ||
                    d.Kind==DeviceKind.Generator && name=="volts_per_kelvin" ||
                    d.Kind==DeviceKind.VoltageRegulator && name=="output_voltage" ||
                    d.Kind==DeviceKind.Dehumidifier && (name=="humidity_target" || name=="power") ||
                    d.Kind==DeviceKind.Thermostat && name=="target" ||
                    d.Kind==DeviceKind.Battery && name=="voltage" ||
                    (d.Kind==DeviceKind.Refinery || d.Kind==DeviceKind.AmmoniaCatalyst) && name=="recipe" ||
                    (d.Kind==DeviceKind.HeatSource || d.Kind==DeviceKind.Heater || IsIndustrialDevice(d.Kind)) && name=="power" && !d.IsVent && !d.IsPump ||
                    IsIndustrialDevice(d.Kind) && name=="rate"));
                if(active)writable.Add(name);
            }
            names.RemoveAll(ControlKey);
            return "Writable controls (also readable)\n"+string.Join(", ",writable)+
                "\nalert_message = \"text\""+
                "\n\nReadings and shared variables\n"+string.Join("\n",names);
        }

        private Dictionary<string,double> LogicContext(DeviceLogic program,SimulationDevice d,AirMover m,
            Dictionary<string,double> network)
        {
            var vars=new Dictionary<string,double>(network,StringComparer.Ordinal);
            vars["humidity_target"]=d!=null?d.HumidityTarget:50;vars["alert"]=(program?.AlertSignal??false)?1:0;
            vars["enabled"]=d!=null?(d.Enabled?1:0):(m.Enabled?1:0);vars["power"]=d!=null?(d.Kind==DeviceKind.HeatSource?d.HeatPower:d.MaximumPower):0;
            vars["target"]=d!=null?d.TargetTemperature-273.15:0;vars["voltage"]=d!=null?d.BatteryVoltage:0;vars["polarity"]=d!=null?d.TerminalPolarity:m.TerminalPolarity;vars["open"]=d!=null && d.IsVent?(d.Enabled?1:0):m!=null && m.HatchOpen?1:0;
            vars["head"]=m!=null?m.PressureRisePa:0;vars["flow_limit"]=m!=null?m.VolumePerSecond:0;
            if(m!=null && m.Body!=null)vars["self.body_temperature"]=StackTemperature(m.Body)-273.15;
            // Local device feedback is read-only; environmental readings require a station.
            if(d!=null){vars["volts_per_kpa"]=d.VoltsPerKilopascal;vars["volts_per_kelvin"]=d.VoltagePerKelvin;vars["output_voltage"]=d.OutputVoltage;}
            vars["rate"]=d!=null?d.ProcessingRate:0;vars["recipe"]=d!=null?d.Recipe:0;vars["mode"]=d!=null?d.PortMode:0;
            vars["self.power"]=d!=null?d.LastPower:m.LastElectricalWatts;vars["self.voltage"]=d!=null?DeviceVoltage(d):DeviceVoltage(m);
            if(d!=null && d.IsVent)
            {
                bool water=d.Kind==DeviceKind.LiquidVent;
                var pipes=water?LiquidPipes:GasPipes;
                int center=Index(d.X,d.Y), negative=PipeNeighbour(center,d.Horizontal?2:0),positive=PipeNeighbour(center,d.Horizontal?3:1);
                double volume=water?LiquidPipeVolume:GasPipeVolume;
                vars["self.pipe_pressure"]=pipes[center]?.Contents.Pressure(volume)??0;
                vars["self.inlet_pressure"]=d.InlineValve && negative>=0?(pipes[negative]?.Contents.Pressure(volume)??0):vars["self.pipe_pressure"];
                vars["self.outlet_pressure"]=d.InlineValve && positive>=0?(pipes[positive]?.Contents.Pressure(volume)??0):Cells[center].Pressure(CellVolume);
            }
            if(d!=null){vars["self.body_temperature"]=DeviceTemperature(d)-273.15;vars["self.body_kelvin"]=DeviceTemperature(d);vars["self.saturation"]=d.ScrubCapacityKg>0?100*d.CapturedCO2Kg/d.ScrubCapacityKg:0;vars["self.captured_co2"]=d.CapturedCO2Kg;vars["self.co2_capacity"]=d.ScrubCapacityKg;vars["self.equilibrium_co2_pressure"]=d.EquilibriumPressure(DeviceTemperature(d));}
            vars["self.charge"]=d!=null && d.Kind==DeviceKind.Battery?100*d.BatteryEnergy/d.BatteryCapacity:0;
            return vars;
        }
        void RunLogic(DeviceLogic program,SimulationDevice d,AirMover m,Dictionary<string,double> network,HashSet<string> duplicates)
        {
            if(program==null || !program.Running || string.IsNullOrWhiteSpace(program.Source))return;
            try
            {
                ValidateLogic(program);string name=d!=null?LogicDeviceName(program,d.X,d.Y):EdgeLogicName(m);
                if(duplicates.Contains(name))throw new ArgumentException("Duplicate network name: "+name);
                var vars=LogicContext(program,d,m,network);
                string message=program.AlertMessage??"";var changed=new HashSet<string>();string[] lines=SplitLogicStatements(program.Source);if(lines.Length>64)throw new ArgumentException("Maximum 64 statements");
                Dictionary<string,string> calls=null;
                Dictionary<string,double> logs=null;
                string callScope=d!=null?"device:"+d.X+","+d.Y:"edge:"+m.X+","+m.Y+","+m.Vertical;
                for(int i=0;i<lines.Length;i++)
                {
                    string line=lines[i].Trim();if(line.Length==0)continue;
                    bool execute=true;
                    if(line.StartsWith("if ",StringComparison.Ordinal))
                    {int then=line.IndexOf(" then ",StringComparison.Ordinal);if(then<0)throw new ArgumentException("Use: if condition then action");execute=new LogicExpression(line.Substring(3,then-3),vars).Evaluate()!=0;line=line.Substring(then+6).Trim();}
                    var call=Regex.Match(line,@"^alert\s*\(");
                    if(call.Success)
                    {
                        if(!line.EndsWith(")",StringComparison.Ordinal))throw new ArgumentException("Use: alert(\"message\") on statement "+(i+1));
                        string alert=ParseAlertMessage(line.Substring(call.Length,line.Length-call.Length-1).Trim());
                        if(execute)
                        {
                            if(calls==null)calls=new Dictionary<string,string>();
                            calls.Add("logic-call:"+callScope+":"+i+":"+alert,
                                (string.IsNullOrWhiteSpace(alert)?"Logic alert":alert)+" — "+name+
                                (d!=null?" at ("+d.X+", "+d.Y+").":"."));
                        }
                        continue;
                    }
                    var logCall=Regex.Match(line,@"^log\s*\(");
                    if(logCall.Success)
                    {
                        var argument=Regex.Match(line.Substring(logCall.Length),@"^\s*""([^""]{1,60})""\s*,");
                        if(!argument.Success || !line.EndsWith(")",StringComparison.Ordinal))
                            throw new ArgumentException("Use log(\"Name\", expression) on statement "+(i+1));
                        string label=argument.Groups[1].Value.Trim();
                        if(label.Length==0)throw new ArgumentException("A log needs a name");
                        if(execute)
                        {
                            if(logs==null)logs=new Dictionary<string,double>(StringComparer.Ordinal);
                            int expressionStart=logCall.Length+argument.Length;
                            string formula=line.Substring(expressionStart,line.Length-expressionStart-1);
                            logs[label]=new LogicExpression(formula,vars).Evaluate();
                        }
                        continue;
                    }
                    int equals=line.IndexOf('=');if(equals<1 || equals+1>=line.Length)throw new ArgumentException("Expected assignment on statement "+(i+1));
                    string target=line.Substring(0,equals).Trim();if(target=="alert_message"){string parsed=ParseAlertMessage(line.Substring(equals+1).Trim());if(execute)message=parsed;continue;}if(!LogicNameValid(target))throw new ArgumentException("Readings are read-only; invalid variable: "+target);
                    if(execute){double value=new LogicExpression(line.Substring(equals+1),vars).Evaluate();vars[target]=value;changed.Add(target);}
                }
                int globals=LogicVariables.Count;
                foreach(string key in changed)if(!ControlKey(key) && !LogicVariables.Exists(v=>v.Name==key))globals++;
                if(globals>256)throw new ArgumentException("Maximum 256 global variables");
                if(logs!=null)CommitCustomLogs((object)d??m,logs);
                foreach(string key in changed)
                {
                    double value=vars[key];if(key=="alert"){program.AlertSignal=value!=0;continue;}if(ControlKey(key)){ApplyControl(d,m,key,value);continue;}
                    var old=LogicVariables.Find(v=>v.Name==key);if(old==null)LogicVariables.Add(new LogicVariable{Name=key,Value=value});else old.Value=value;network[key]=value;
                }
                program.AlertMessage=message;program.ActiveCalls=calls;program.Error="";
            }
            catch(ArgumentException e){program.Error=e.Message;}
        }
        static string ParseAlertMessage(string quoted)
        {
            if(quoted.Length<2 || quoted[0]!='"' || quoted[quoted.Length-1]!='"')
                throw new ArgumentException("Alert needs a quoted message");
            string result=quoted.Substring(1,quoted.Length-2);
            if(result.Contains("\"") || result.Length>240)
                throw new ArgumentException("Alert message: maximum 240 characters, no embedded quotes");
            return result;
        }
        static string[] SplitLogicStatements(string source)
        {
            var lines=new List<string>();
            int start=0;
            bool quote=false;
            for(int i=0;i<source.Length;i++)
            {
                if(source[i]=='"')quote=!quote;
                if(quote)continue;
                if(source[i]=='#')
                {
                    lines.Add(source.Substring(start,i-start));
                    while(i<source.Length && source[i]!='\n')i++;
                    start=i+1;
                }
                else if(source[i]=='\n' || source[i]==';')
                {
                    lines.Add(source.Substring(start,i-start));
                    start=i+1;
                }
            }
            if(quote)throw new ArgumentException("Unclosed message quote");
            if(start<=source.Length)lines.Add(source.Substring(start));
            return lines.ToArray();
        }
        static bool ControlKey(string k){return k=="volts_per_kpa" || k=="volts_per_kelvin" || k=="output_voltage" || k=="humidity_target" || k=="alert" || k=="enabled" || k=="power" || k=="target" || k=="voltage" || k=="polarity" || k=="open" || k=="head" || k=="flow_limit" || k=="rate" || k=="recipe" || k=="mode";}
        void ApplyControl(SimulationDevice d,AirMover m,string key,double v)
        {
            if(key=="open" && d!=null && d.IsVent)d.Enabled=v!=0;
            if(key=="enabled"){if(d!=null)d.Enabled=v!=0;else m.Enabled=v!=0;}
            if(key=="polarity"){if(d!=null)d.TerminalPolarity=v<0?-1:1;else m.TerminalPolarity=v<0?-1:1;}
            if(d!=null){if(key=="volts_per_kpa")d.VoltsPerKilopascal=PhysicsData.Clamp(v,.001,1000);if(key=="volts_per_kelvin")d.VoltagePerKelvin=PhysicsData.Clamp(v,.001,1000);if(key=="output_voltage")d.OutputVoltage=PhysicsData.Clamp(v,0,2000);if(key=="humidity_target")d.HumidityTarget=PhysicsData.Clamp(v,0,100);if(key=="rate")d.ProcessingRate=PhysicsData.Clamp(v,0,100);if(key=="recipe" && !d.IsFabricator)d.Recipe=(int)PhysicsData.Clamp(v,0,d.Kind==DeviceKind.Refinery?3:2);if(key=="mode")d.PortMode=(int)PhysicsData.Clamp(v,0,d.Kind==DeviceKind.GasPump?1:2);if(key=="power"){if(d.Kind==DeviceKind.HeatSource)d.HeatPower=PhysicsData.Clamp(v,0,1e7);else d.MaximumPower=PhysicsData.Clamp(v,0,1e7);}d.ClampGasPumpSettings();if(key=="target")d.TargetTemperature=PhysicsData.Clamp(v+273.15,1,10000);if(key=="voltage")d.BatteryVoltage=PhysicsData.Clamp(v,0,2000);}
            if(m!=null){if(key=="open" && m.IsHatch && !m.Airlock){bool open=m.Integrity<=0 || v!=0;if(open!=m.HatchOpen){m.HatchOpen=open;Work.RecheckAccessibility();}}if(key=="head")m.PressureRisePa=PhysicsData.Clamp(v,-m.HeadLimit,m.HeadLimit);if(key=="flow_limit")m.VolumePerSecond=PhysicsData.Clamp(v,0,10);}
        }
        internal void UpgradePackedControls(int version)
        {
            Action<MaterialStack> upgrade=stack=>
            {
                if(stack==null)return;var d=stack.PackedDevice;
                if(d!=null){if(d.IsFabricator){UpgradeFabricator(d,version);stack.Equipment=d.Kind;}if(d.ConnectionSide<0 || d.ConnectionSide>5)throw new ArgumentException("Invalid packed electrical port");if(version<10)d.HumidityTarget=50;if(version<9)d.Integrity=1;if(d.Logic==null)d.Logic=new DeviceLogic();ValidateLogic(d.Logic);if(version<6){d.Enabled=true;d.DryingCOP=50;if(d.Kind==DeviceKind.Dehumidifier && d.MaximumPower==400)d.MaximumPower=1200;}}
                if(stack.PackedMover!=null){if(stack.PackedMover.ConnectionSide<0 || stack.PackedMover.ConnectionSide>5)throw new ArgumentException("Invalid packed edge port");if(version<9)stack.PackedMover.Integrity=1;if(stack.PackedMover.Logic==null)stack.PackedMover.Logic=new DeviceLogic();ValidateLogic(stack.PackedMover.Logic);}
            };
            foreach(var stack in Work.Piles)upgrade(stack);foreach(var stack in Work.Structures)upgrade(stack);foreach(var job in Work.Jobs)upgrade(job.Delivered);foreach(var colonist in Colonists)upgrade(colonist.Cargo);
        }
        internal bool ClosedHatchFace(int f){var m=EdgeMover(f);return m!=null && m.IsHatch && !m.HatchOpen;}
        private static GridEdge Between(int x,int y,int nx,int ny)
            =>new GridEdge(Math.Min(x,nx),Math.Min(y,ny),x==nx);
        public bool AirlockSite(GridEdge edge)
        {
            var upper=new GridEdge(edge.X,edge.Y+1,false);
            return !edge.Vertical && edge.Valid(this) && upper.Valid(this) &&
                EdgeBuildingAt(edge)==null && EdgeBuildingAt(upper)==null &&
                !At(edge.X,edge.Y).IsSolid && !At(edge.OtherX,edge.Y).IsSolid &&
                !At(upper.X,upper.Y).IsSolid && !At(upper.OtherX,upper.Y).IsSolid;
        }
        public bool HatchBetween(int x,int y,int nx,int ny)
        {
            if(Math.Abs(x-nx)+Math.Abs(y-ny)!=1)return false;
            var m=EdgeBuildingAt(Between(x,y,nx,ny));
            return m!=null && m.IsHatch && !m.HatchOpen;
        }
        internal bool HatchBlocksBody(int x,int y)
        {
            var hatch=EdgeBuildingAt(new GridEdge(x,y,true));
            return hatch!=null && hatch.IsHatch && !hatch.HatchOpen && !hatch.AutomaticHatch;
        }
        private bool ColonistCanCross(GridEdge edge,int feet,int verticalStep)
        {
            var m=EdgeBuildingAt(edge);
            if(m==null || !m.IsHatch || m.HatchOpen)return true;
            if(m.Airlock)return m.Enabled && m.Y==feet && verticalStep==0;
            return m.AutomaticHatch;
        }
        public bool ColonistPassage(int x,int y,int nx,int ny)
        {
            if(AirMovers.Count==0)return true;
            int dx=nx-x,dy=ny-y;
            for(int h=0;h<2;h++)
            {
                if(dx!=0 && (!ColonistCanCross(Between(x,y+h,nx,y+h),y,dy) ||
                    !ColonistCanCross(Between(x,ny+h,nx,ny+h),y,dy)))return false;
                if(dy!=0 && (!ColonistCanCross(Between(x,y+h,x,ny+h),y,dy) ||
                    !ColonistCanCross(Between(nx,y+h,nx,ny+h),y,dy)))return false;
            }
            return true;
        }

        internal void CompleteColonistPassage(int x,int y,int nx,int ny)
        {
            if(AirMovers.Count==0 || x==nx && y==ny)return;
            // A completed crossing exchanges a finite parcel on each door face.
            // The airlock represents a sealed, close-fitting transfer chamber.
            var crossed=new HashSet<GridEdge>();
            void Exchange(GridEdge edge)
            {
                var hatch=EdgeBuildingAt(edge);
                if(hatch==null || !hatch.IsHatch || hatch.HatchOpen ||
                    !(hatch.Airlock || hatch.AutomaticHatch) || !crossed.Add(edge))return;
                int first=Index(edge.X,edge.Y),second=Index(edge.OtherX,edge.OtherY);
                var a=Cells[first];var b=Cells[second];
                if(a.IsSolid || b.IsSolid)return;
                double fraction=hatch.Airlock?.01:.20;
                double aFraction=Math.Min(.25,fraction*CellVolume/a.GasVolume(CellVolume));
                double bFraction=Math.Min(.25,fraction*CellVolume/b.GasVolume(CellVolume));
                double transferEnergy=0,transferMass=0;
                for(int g=0;g<PhysicsData.GasCount;g++)
                {
                    double fromA=a.Moles[g]*aFraction,fromB=b.Moles[g]*bFraction;
                    a.Moles[g]+=fromB-fromA;b.Moles[g]+=fromA-fromB;
                    transferEnergy+=fromA*GasThermalMole(a,g)-fromB*GasThermalMole(b,g);
                    transferMass+=(fromA-fromB)*PhysicsData.MolarMass[g];
                }
                a.Energy-=transferEnergy;b.Energy+=transferEnergy-transferMass*Gravity*CellSize*(edge.OtherY-edge.Y);
                RefreshFluid(a,first);RefreshFluid(b,second);
            }
            for(int h=0;h<2;h++)
            {
                if(x!=nx){Exchange(Between(x,y+h,nx,y+h));Exchange(Between(x,ny+h,nx,ny+h));}
                if(y!=ny){Exchange(Between(x,y+h,x,ny+h));Exchange(Between(nx,y+h,nx,ny+h));}
            }
        }
    }
}
