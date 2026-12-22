using System;
using System.Collections.Generic;
namespace EntropyIncluded
{
 public enum InputPowerState { Off, Idle, Running, Overvoltage, Starved }
 [Serializable]
 public sealed class WireSpan
 {
  public MaterialStack Metal;
  public int Gauge;
  public double Heat;
  public bool Faulted;
  public bool Insulated=>Metal.PlasticParts>0;
  public double RatedVoltage=>EntropySimulation.WireVoltageRating(Insulated,Metal.HighVoltageWire);
  public double ResistancePerMeter=>.01*(Metal.Kind==SolidKind.Copper?1:Metal.Kind==SolidKind.Aluminium?1.65:5.7)/
   EntropySimulation.WireStockUnits(Gauge);
  internal double HeatCapacity=> (Metal.Mass-Metal.PlasticParts)*PhysicsData.Solids[(int)Metal.Kind].HeatCapacity+
   Metal.PlasticParts*PhysicsData.Solids[(int)SolidKind.Plastic].HeatCapacity;
  public double Temperature=>PhysicsData.ReferenceTemperature+(Metal.Energy+Heat)/HeatCapacity;
  internal WireSpan Copy()=>new WireSpan{Metal=Metal.Copy(),Gauge=Gauge,Heat=Heat,Faulted=Faulted};
 }
 public sealed partial class EntropySimulation
 {
  public bool[] WireNegative;public bool WiringEnabled;public int WireStock=20;public bool[] Wires;public double[] WireEnergy;
  public int[] WireGauge,WireClosedEdges;
  public bool[] WireFaulted;
  public double[] WireHeat;
  public MaterialStack[] WireMetal;
  public WireSpan[] WireSpans {get;private set;}
  internal bool[] WireAutoNodes;
  double[] wireSpanLoss;
  double WireResistanceFactor(int i)
  {
   var metal=WireMetal[i];
   return metal==null?1:metal.Kind==SolidKind.Copper?1:metal.Kind==SolidKind.Aluminium?1.65:5.7;
  }
  double WireBaseTemperature(int i)=>WireMetal[i]==null?293.15:PhysicsData.ReferenceTemperature+WireMetal[i].Energy/WireHeatCapacity(i);
  // Step averages at the right/up tile borders. Positive is right/up.
  public double[] WirePowerRight,WirePowerUp,WireCurrentRight,WireCurrentUp,WireLoss;
  public double[] WireChargingPower;
  // Deliberately larger than a real wire's capacitance. Each tile is a
  // local capacitor and each open border is a resistor for the pair.
  public const double WireCapacitance=.25;
  const double PreviousWireCapacitance=4;
  const double PoweredStepLimit=.005;
  struct WireLink
  {
   public int A,B,Slot;
   public bool Span;
   public double Equivalent,TimeConstant,WeightA,WeightB,ChargeFactor,DropA,RiseB;
   public double Charge,Work,Heat;
  }
  WireLink[] wireLinks=Array.Empty<WireLink>();
  int wireLinkCount,wireNodeCount,wireSweepCount;
  int[] wireNodes;
  double wireFastestTime,wirePreparedInterval;
  double[] wireSolution,wireLossJoules,wireStartEnergy;

  public static int WireStockUnits(int gauge)=>1<<(2*gauge);
  public static double WireCost(int gauge,double meters=1)=>.1*WireStockUnits(gauge)*meters;
  double LocalCapacitance(int node)=>WireCapacitance/WireResistanceFactor(node);
  public static double WireJacketMass(int gauge,double meters,bool highVoltage)
   =>.02*(1<<gauge)*meters*(highVoltage?2:1);
  public static double WireVoltageRating(bool insulated,bool highVoltage)
   =>insulated?(highVoltage?2000:500):48;
  public double WireRatedVoltage(int node)=>WireVoltageRating(WireInsulated(node),WireMetal[node]?.HighVoltageWire==true);
  internal double WireBreakdownVoltage(int node)
   =>WireRatedVoltage(node)*Conduit.ComponentSafetyMargin(node%Width,node/Width,(int)(WireMetal[node]?.Kind??SolidKind.Copper));
  public bool WireInsulated(int i)=>WireMetal[i]?.PlasticParts>0;
  double WireHeatCapacity(int i)
  {
   var wire=WireMetal[i];
   return wire==null?PhysicsData.Solids[(int)SolidKind.Copper].HeatCapacity*WireCost(WireGauge[i],CellSize):
    (wire.Mass-wire.PlasticParts)*PhysicsData.Solids[(int)wire.Kind].HeatCapacity+
    wire.PlasticParts*PhysicsData.Solids[(int)SolidKind.Plastic].HeatCapacity;
  }
  public double WireTemperature(int i){return WireBaseTemperature(i)+WireHeat[i]/WireHeatCapacity(i);}
  void InitializeWireThermals(int n)
  {
   WireMetal=new MaterialStack[n];WireFaulted=new bool[n];WireGauge=new int[n];WireClosedEdges=new int[n];WireHeat=new double[n];WirePowerRight=new double[n];WirePowerUp=new double[n];WireCurrentRight=new double[n];WireCurrentUp=new double[n];WireLoss=new double[n];
   wireSolution=new double[n];wireLossJoules=new double[n];wireNodes=new int[n];
   wireStartEnergy=new double[n];WireChargingPower=new double[n];
   WireSpans=new WireSpan[n*2];WireAutoNodes=new bool[n];wireSpanLoss=new double[n*2];
  }

  public double WireResistancePerMeter(int i)=>.01*WireResistanceFactor(i)/WireStockUnits(WireGauge[i]);
  double HalfWireResistance(int i)=>.5*CellSize*WireResistancePerMeter(i);

  void BeginWireStep()
  {
   wireLinkCount=wireNodeCount=0;
   if(!WiringEnabled)return;
   wireFastestTime=double.PositiveInfinity;wirePreparedInterval=-1;
   Array.Clear(wireLossJoules,0,wireLossJoules.Length);
   Array.Clear(wireSpanLoss,0,wireSpanLoss.Length);
   for(int i=0;i<Wires.Length;i++)
   {
    if(!Wires[i])continue;
    wireStartEnergy[i]=WireEnergy[i];
    if(WireLinkOpen(i,1))AddLink(i,i+1,2*i);
    if(WireLinkOpen(i,3))AddLink(i,i+Width,2*i+1);
    if(WireLinkOpen(i,0) || WireLinkOpen(i,1) || WireLinkOpen(i,2) || WireLinkOpen(i,3))
     wireNodes[wireNodeCount++]=i;
   }

   void AddLink(int a,int b,int slot)
   {
    if(wireLinkCount==wireLinks.Length)Array.Resize(ref wireLinks,Math.Max(16,2*wireLinkCount));
    var span=WireSpans[slot];
    double half=span==null?0:.5*CellSize*span.ResistancePerMeter;
    double ra=span==null?HalfWireResistance(a):half,rb=span==null?HalfWireResistance(b):half;
    double equivalent=EquivalentCapacitance(LocalCapacitance(a),LocalCapacitance(b));
    double timeConstant=(ra+rb)*equivalent;
    wireFastestTime=Math.Min(wireFastestTime,2*timeConstant);
    wireLinks[wireLinkCount++]=new WireLink
    {
     A=a,B=b,Slot=slot,Span=span!=null,Equivalent=equivalent,TimeConstant=timeConstant,
     WeightA=ra/(ra+rb),WeightB=rb/(ra+rb)
    };
   }
  }

  void PrepareWireRelaxation(double dt)
  {
   wirePreparedInterval=dt;
   wireSweepCount=(int)Math.Max(1,Math.Min(64,Math.Ceiling(dt/wireFastestTime)));
   double duration=dt/(2*wireSweepCount);
   for(int edge=0;edge<wireLinkCount;edge++)
   {
    ref var link=ref wireLinks[edge];
    link.ChargeFactor=-link.Equivalent*ExponentialIncrement(-duration/link.TimeConstant);
    link.DropA=link.ChargeFactor/LocalCapacitance(link.A);
    link.RiseB=link.ChargeFactor/LocalCapacitance(link.B);
   }
  }

  void RelaxWireLinks(double dt)
  {
   if(wireLinkCount==0)return;
   if(wirePreparedInterval!=dt)PrepareWireRelaxation(dt);
   // The topology and interval are fixed throughout the machine substeps.
   // Only nodes with conducting neighbours participate in link relaxation.
   for(int n=0;n<wireNodeCount;n++)
   {
    int node=wireNodes[n];wireSolution[node]=LocalWireVoltage(node);
   }
   for(int step=0;step<wireSweepCount;step++)
   {
    for(int edge=0;edge<wireLinkCount;edge++)RelaxWireLink(ref wireLinks[edge]);
    for(int edge=wireLinkCount-1;edge>=0;edge--)RelaxWireLink(ref wireLinks[edge]);
   }
   for(int n=0;n<wireNodeCount;n++)
   {
    int node=wireNodes[n];SetLocalWireVoltage(node,wireSolution[node]);
   }
  }

  void RelaxWireLink(ref WireLink link)
  {
   double a=wireSolution[link.A],b=wireSolution[link.B],delta=a-b;
   if(delta==0)return;
   double charge=delta*link.ChargeFactor;
   double fallA=delta*link.DropA,riseB=delta*link.RiseB;
   // Exact two-capacitor exchange. The border voltage uses the mean
   // endpoint voltages over the transferred charge.
   double border=(a-.5*fallA)*link.WeightB+(b+.5*riseB)*link.WeightA;
   link.Charge+=charge;
   link.Work+=charge*border;
   link.Heat+=charge*(delta-.5*(fallA+riseB));
   wireSolution[link.A]=a-fallA;
   wireSolution[link.B]=b+riseB;
  }

  static double EquivalentCapacitance(double a,double b)=>a*b/(a+b);

  int PoweredSubsteps(double dt)
  {
   if(!WiringEnabled || wireLinkCount==0)return 1;
   foreach(var device in Devices)
    if(device.Enabled && device.Integrity>0 &&
       (NeedsElectricity(device.Kind) || device.Kind==DeviceKind.VoltageRegulator) && PowerNode(device)>=0)
     return (int)Math.Max(1,Math.Ceiling(dt/PoweredStepLimit));
   return 1;
  }

  void StepWireThermals(double dt)
  {
   Array.Clear(WirePowerRight,0,WirePowerRight.Length);
   Array.Clear(WirePowerUp,0,WirePowerUp.Length);
   Array.Clear(WireCurrentRight,0,WireCurrentRight.Length);
   Array.Clear(WireCurrentUp,0,WireCurrentUp.Length);
   Array.Clear(WireLoss,0,WireLoss.Length);
   Array.Clear(WireChargingPower,0,WireChargingPower.Length);
   if(!WiringEnabled)return;
   for(int i=0;i<Wires.Length;i++)
   {
    if(!Wires[i] || WireAutoNodes[i])continue;
    if(WireFaulted[i]){RememberLegacyWireDamage(i);continue;}
    double volts=Math.Abs(LocalWireVoltage(i)),limit=WireBreakdownVoltage(i);
    if(volts<=limit)continue;
    WireFaulted[i]=true;
    RememberLegacyWireDamage(i);
    InitializeWireVoltage(i,0);
    QueueWarning("wire_breakdown",$"Wire at ({i%Width}, {i/Width}) failed at {volts:0.#} V. Rated {WireRatedVoltage(i):0} V, breakdown {limit:0.#} V. Replace the damaged segment.",(i%Width,i/Width));
   }
   for(int edge=0;edge<wireLinkCount;edge++)
   {
    ref var link=ref wireLinks[edge];
    double amps=link.Charge/dt,watts=link.Work/dt;
    if((link.Slot&1)==0){WireCurrentRight[link.A]=amps;WirePowerRight[link.A]=watts;}
    else {WireCurrentUp[link.A]=amps;WirePowerUp[link.A]=watts;}
    if(link.Span)wireSpanLoss[link.Slot]+=link.Heat;
    else
    {
     wireLossJoules[link.A]+=link.Heat*link.WeightA;
     wireLossJoules[link.B]+=link.Heat*link.WeightB;
    }
   }
   for(int i=0;i<Wires.Length;i++)
   {
    if(!Wires[i])continue;
    WireChargingPower[i]=(WireEnergy[i]-wireStartEnergy[i])/dt;
    if(WireAutoNodes[i])continue;
    double heat=wireLossJoules[i];WireHeat[i]+=heat;WireLoss[i]=heat/dt;
    var cell=Cells[i];double cellCapacity=cell.HeatCapacity;
    if(cellCapacity<=1e-12)continue;
    double capacity=WireHeatCapacity(i),reduced=1/(1/capacity+1/cellCapacity);
    double conductance=WireInsulated(i)?(WireMetal[i].HighVoltageWire?.2:.4):2;
    double exchange=(WireTemperature(i)-cell.Temperature)*reduced*(1-Math.Exp(-conductance*dt/reduced));
    WireHeat[i]-=exchange;cell.Energy+=exchange;cell.ResolveTemperature();
   }
   for(int i=0;i<Wires.Length;i++)
   {
    var metal=WireMetal[i];if(!Wires[i] || metal==null)continue;
    if(metal.PlasticParts>0 && WireTemperature(i)>=PhysicsData.Solids[(int)SolidKind.Plastic].MeltingPoint)
     RememberLegacyWireDamage(i);
    StripMeltedJacket(metal,WireTemperature(i),ref WireHeat[i]);
    if(FullyMelted(metal.Kind,metal.Mass-metal.PlasticParts,metal.Energy+WireHeat[i]))
    {
     QueueWarning("wire_melted",$"Wire conductor melted at ({i%Width}, {i/Width}). Replace that link.",(i%Width,i/Width));
     RememberLegacyWireDamage(i);
     RecoverLegacyWireNode(i,true);
     for(int side=0;side<4;side++)if(WireSpanAt(i,side)!=null){AddWireNode(i);break;}
    }
   }
   for(int slot=0;slot<WireSpans.Length;slot++)
   {
    var span=WireSpans[slot];
    if(span==null)continue;
    int a=slot/2,b=a+((slot&1)==0?1:Width);
    double volts=Math.Max(Math.Abs(LocalWireVoltage(a)),Math.Abs(LocalWireVoltage(b)));
    double limit=SpanBreakdownVoltage(slot,span);
    if(!span.Faulted && volts>limit)
    {
     span.Faulted=true;
     QueueWarning("wire_breakdown",$"Wire from ({a%Width}, {a/Width}) to ({b%Width}, {b/Width}) failed at {volts:0.#} V. Rated {span.RatedVoltage:0} V, breakdown {limit:0.#} V. Replace that link.",(a%Width,a/Width));
    }
    double heat=wireSpanLoss[slot];
    WireLoss[a]+=.5*heat/dt;WireLoss[b]+=.5*heat/dt;span.Heat+=heat;
    ExchangeSpanHeat(span,a,dt);
    ExchangeSpanHeat(span,b,dt);
    if(span.Faulted || span.Insulated && span.Temperature>=PhysicsData.Solids[(int)SolidKind.Plastic].MeltingPoint)
     RememberSpanDamage(slot,span);
    StripMeltedJacket(span.Metal,span.Temperature,ref span.Heat);
    if(FullyMelted(span.Metal.Kind,span.Metal.Mass-span.Metal.PlasticParts,span.Metal.Energy+span.Heat))
    {
     QueueWarning("wire_melted",$"Wire conductor melted between ({a%Width}, {a/Width}) and ({b%Width}, {b/Width}). Replace that link.",(a%Width,a/Width));
     RememberSpanDamage(slot,span);
     RemoveWireSpan(new GridEdge(a%Width,a/Width,(slot&1)!=0),true);
    }
   }
  }

  private void RememberLegacyWireDamage(int node)
   =>Work.RememberWireDamage(node,WireGauge[node],WireMetal[node]?.Kind??SolidKind.Copper,
    WireInsulated(node),WireClosedEdges[node],highVoltage:WireMetal[node]?.HighVoltageWire==true);

  private void RememberSpanDamage(int slot,WireSpan span)
   =>Work.RememberWireDamage(slot/2,span.Gauge,span.Metal.Kind,span.Insulated,0,true,(slot&1)!=0,span.Metal.HighVoltageWire);

  internal bool CanSafelyRebuildWire(ColonyJob job)
  {
   if(!WiringEnabled)return false;
   int a=Index(job.X,job.Y);
   double melting=PhysicsData.Solids[(int)(job.WireInsulated?SolidKind.Plastic:job.Material)].MeltingPoint;
   double rating=WireVoltageRating(job.WireInsulated,job.HighVoltageWire)*Conduit.ComponentSafetyMargin(job.X,job.Y,
    job.OnEdge?2*(int)job.Material+(job.EdgeVertical?1:0):(int)job.Material);
   if(!SafeEndpoint(a))return false;
   if(job.OnEdge)
   {
    int b=Index(job.Edge.OtherX,job.Edge.OtherY);
    var span=WireSpanAt(job.Edge);
    return SafeEndpoint(b) && (span==null || span.Temperature<melting-10);
   }
   return !Wires[a] || WireAutoNodes[a] || WireTemperature(a)<melting-10;

   bool SafeEndpoint(int node)
   {
    if(Cells[node].HeatCapacity>0 && Cells[node].Temperature>=melting-10 ||
     Math.Abs(LocalWireVoltage(node))>rating)return false;
    // An isolated battery can have a dead wire terminal and still
    // re-energize the replacement at its set voltage.
    var device=DeviceAt(node%Width,node/Width);
    if(device?.Kind==DeviceKind.Battery && device.Enabled && device.Integrity>0 &&
      device.BatteryEnergy>0 && device.BatteryVoltage>rating)return false;
    if(job.OnEdge)return true;
    for(int side=0;side<4;side++)
    {
     int peer=PipeNeighbour(node,side);
     if(peer>=0 && ((job.PipeClosedEdges&(1<<side))==0 || WireSpanAt(node,side)!=null) &&
      Math.Abs(LocalWireVoltage(peer))>rating)return false;
    }
    return true;
   }
  }

  private void StripMeltedJacket(MaterialStack wire,double temperature,ref double heat)
  {
   var plastic=PhysicsData.Solids[(int)SolidKind.Plastic];
   if(wire.PlasticParts<=0 || temperature<plastic.MeltingPoint)return;
   double mass=wire.PlasticParts;
   double energy=mass*plastic.HeatCapacity*(temperature-PhysicsData.ReferenceTemperature);
   QueueWarning("wire_insulation_melted",$"Wire insulation melted at ({wire.X}, {wire.Y}). The conductor is now bare. Cooled plastic can be recovered from the tile.",(wire.X,wire.Y));
   wire.Mass-=mass;wire.PlasticParts=0;wire.HighVoltageWire=false;wire.Energy+=heat-energy;heat=0;
   ReleaseHotMaterial(new MaterialStack{Kind=SolidKind.Plastic,Mass=mass,Energy=energy,X=wire.X,Y=wire.Y});
  }

  void ExchangeSpanHeat(WireSpan span,int node,double dt)
  {
   var cell=Cells[node];
   if(cell.HeatCapacity<=1e-12)return;
   double reduced=1/(1/span.HeatCapacity+1/cell.HeatCapacity);
   double conductance=span.Insulated?(span.Metal.HighVoltageWire?.1:.2):1;
   double exchange=(span.Temperature-cell.Temperature)*reduced*-ExponentialIncrement(-conductance*dt/reduced);
   span.Heat-=exchange;cell.Energy+=exchange;cell.ResolveTemperature();
  }

  internal void RestoreWireThermals(int[] gauges,double[] heat)
  {
   if(gauges==null && heat==null)return;
   if(gauges==null || heat==null || gauges.Length!=Cells.Length || heat.Length!=Cells.Length)
    throw new ArgumentException("Invalid wire thermal data");
   for(int i=0;i<gauges.Length;i++)
    if(gauges[i]<0 || gauges[i]>2 || !PhysicsData.Finite(heat[i]) ||
        !Wires[i] && (gauges[i]!=0 || heat[i]!=0))
     throw new ArgumentException("Invalid wire gauge or temperature");
   WireGauge=(int[])gauges.Clone();WireHeat=(double[])heat.Clone();
  }
  public static bool NeedsElectricity(DeviceKind k){return k==DeviceKind.Fabricator || k==DeviceKind.ChipFabricator || k==DeviceKind.HaberBosch || k==DeviceKind.AlgaePlanter || k==DeviceKind.Generator || k==DeviceKind.Battery || k==DeviceKind.Heater || k==DeviceKind.Dehumidifier || k==DeviceKind.Refinery || k==DeviceKind.Electrolyser || k==DeviceKind.FuelCell || k==DeviceKind.GasPump || k==DeviceKind.LiquidPump;}
  int SocketNode(int x,int y)
  {
   int node=Index(x,y);
   return Wires[node] && !WireFaulted[node]?node:-1;
  }
  internal int RegulatorPort(SimulationDevice d,bool output)
  {
   int direction=(d.Horizontal?0:2)+((output!=(d.PortMode==1))?1:0);
   int node=PipeNeighbour(Index(d.X,d.Y),direction);
   return node>=0 && Wires[node] && !WireFaulted[node]?node:-1;
  }
  public int PowerNode(SimulationDevice d)=>d.Kind==DeviceKind.VoltageRegulator?RegulatorPort(d,false):SocketNode(d.X,d.Y);
  public int PowerNode(AirMover m)=>SocketNode(m.X,m.Y);
  List<int> NodeCircuit(int node){return node<0?new List<int>():Circuit(node%Width,node/Width);}
  List<int> Circuit(AirMover m){return NodeCircuit(PowerNode(m));}
  double NodeJoules(int node)=>node<0?0:WireEnergy[node];
  double NodeVoltage(int node)=>node<0?0:LocalWireVoltage(node);
  public double DeviceVoltage(SimulationDevice d)=>NodeVoltage(PowerNode(d));
  public double DeviceVoltage(AirMover m)=>NodeVoltage(PowerNode(m));
  public double DeviceJoules(SimulationDevice d)=>NodeJoules(PowerNode(d));
  public double DeviceJoules(AirMover m)=>NodeJoules(PowerNode(m));

  double DrawNode(int node,int x,int y,double requested,double ratedVolts=0)
  {
   if(!WiringEnabled){ElectricalIgnitionRisk(x,y,requested);return requested;}
   if(node<0 || requested<=0)return 0;
   double stored=WireEnergy[node];
   double nominal=LocalCapacitorEnergy(node,ratedVolts>0?ratedVolts:24);
   double fullPower=Math.Min(requested,Math.Max(0,stored-nominal));
   double limited=(stored-fullPower)*-ExponentialIncrement(-(requested-fullPower)/nominal);
   double drawn=fullPower+limited;
   WireEnergy[node]-=drawn;
   ElectricalIgnitionRisk(x,y,drawn);
   return drawn;
  }

  public static bool HasRatedInput(DeviceKind kind)=>kind==DeviceKind.Refinery || kind==DeviceKind.Electrolyser ||
   kind==DeviceKind.AlgaePlanter || kind==DeviceKind.Dehumidifier || kind==DeviceKind.Fabricator || kind==DeviceKind.ChipFabricator || kind==DeviceKind.HaberBosch;
  bool InputOvervoltage(SimulationDevice device)=>WiringEnabled && device.RatedInputVoltage>0 &&
   Math.Abs(DeviceVoltage(device))>1.2*device.RatedInputVoltage;
  public InputPowerState InputState(SimulationDevice device)
  {
   if(!device.Enabled || device.Integrity<=0)return InputPowerState.Off;
   if(InputOvervoltage(device))return InputPowerState.Overvoltage;
   double voltage=Math.Abs(DeviceVoltage(device));
   double minimum=.9*(device.RatedInputVoltage>0?device.RatedInputVoltage:24);
   if(WiringEnabled && voltage<minimum)return InputPowerState.Starved;
   return device.LastPower<0?InputPowerState.Running:InputPowerState.Idle;
  }

  public double DrawElectricity(SimulationDevice d,double requested)
   =>InputOvervoltage(d)?0:DrawNode(PowerNode(d),d.X,d.Y,requested,d.RatedInputVoltage);
  public double DrawElectricity(AirMover m,double requested)=>DrawNode(PowerNode(m),m.X,m.Y,requested);

  double DrawWireHeater(SimulationDevice device,double dt)
  {
   int node=PowerNode(device);
   if(node<0)return 0;
   double exponent=-2*Math.Max(0,device.MaximumPower)*dt/(24*24*LocalCapacitance(node));
   double work=WireEnergy[node]*-ExponentialIncrement(exponent);
   WireEnergy[node]-=work;
   ElectricalIgnitionRisk(device.X,device.Y,work);
   return work;
  }

  void StoreNode(int node,int x,int y,double q)
  {
   ElectricalIgnitionRisk(x,y,q);
   if(node>=0)WireEnergy[node]+=q;
   else {Cells[Index(x,y)].Energy+=q;Cells[Index(x,y)].ResolveTemperature();}
  }
  void StoreElectricity(SimulationDevice d,double q){StoreNode(PowerNode(d),d.X,d.Y,q);}
  void StoreElectricity(AirMover m,double q){StoreNode(PowerNode(m),m.X,m.Y,q);}
  double CoupleVoltage(SimulationDevice d,double emf,double conductance,double dt,double maxOut,double maxIn)
  {
   int node=PowerNode(d);
   if(node<0)return 0;
   double work=CoupleVoltage(node%Width,node/Width,emf,conductance,dt,maxOut,maxIn);
   if(node!=Index(d.X,d.Y))ElectricalIgnitionRisk(d.X,d.Y,Math.Abs(work));
   return work;
  }
  private List<int> Circuit(int x,int y)
  {
   var result=new List<int>();if(Wires==null || !Contains(x,y) || !Wires[Index(x,y)] || WireFaulted[Index(x,y)])return result;
   var seen=new HashSet<int>();result.Add(Index(x,y));seen.Add(Index(x,y));
   for(int k=0;k<result.Count;k++){int i=result[k];for(int direction=0;direction<4;direction++){int j=PipeNeighbour(i,direction);if(j>=0 && WireLinkOpen(i,direction) && seen.Add(j))result.Add(j);}}
   return result;
  }
  public double CircuitJoules(int x,int y){double sum=0;foreach(int i in Circuit(x,y))sum+=WireEnergy[i];return sum;}
  public double DrawElectricity(int x,int y,double requested)
   =>DrawNode(Contains(x,y)?SocketNode(x,y):-1,x,y,requested);
  private void StoreElectricity(int x,int y,double q){StoreNode(SocketNode(x,y),x,y,q);}
  public double CircuitVoltage(int x,int y)=>Contains(x,y)?LocalWireVoltage(Index(x,y)):0;
  public double LocalWireVoltage(int node)=>Wires[node]?
   Math.Sqrt(2*WireEnergy[node]/LocalCapacitance(node))*(WireNegative[node]?-1:1):0;
  public static double CapacitorEnergy(double voltage)=>.5*WireCapacitance*voltage*voltage;
  double LocalCapacitorEnergy(int node,double voltage)=>.5*LocalCapacitance(node)*voltage*voltage;
  private void SetLocalWireVoltage(int node,double voltage)
  {
   WireEnergy[node]=LocalCapacitorEnergy(node,voltage);
   WireNegative[node]=voltage<0;
  }
  public double CoupleVoltage(int x,int y,double emf,double conductance,double dt,double maxOut,double maxIn)
  {
   if(!Contains(x,y))return 0;
   int node=Index(x,y);
   if(!Wires[node] || WireFaulted[node])return 0;
   double capacitance=LocalCapacitance(node);
   double previous=LocalWireVoltage(node),energy=WireEnergy[node];
   double goal=previous+(emf-previous)*-ExponentialIncrement(-Math.Max(0,conductance)*dt/capacitance);
   // When reversing, discharge to zero before using the source to charge
   // the other polarity. Account for both transfers even if they cancel.
   double incoming=Math.Max(0,maxOut),outgoing=Math.Max(0,maxIn);
   bool reverse=previous*goal<0;
   double next;
   if(reverse && outgoing<energy)next=(previous<0?-1:1)*Math.Sqrt(2*(energy-outgoing)/capacitance);
   else if(reverse)next=(goal<0?-1:1)*Math.Sqrt(2*Math.Min(incoming,LocalCapacitorEnergy(node,goal))/capacitance);
   else
   {
    double after=PhysicsData.Clamp(LocalCapacitorEnergy(node,goal),Math.Max(0,energy-outgoing),energy+incoming);
    next=(goal<0 || goal==0 && previous<0?-1:1)*Math.Sqrt(2*after/capacitance);
   }
   SetLocalWireVoltage(node,next);
   double work=WireEnergy[node]-energy;
   ElectricalIgnitionRisk(x,y,Math.Abs(work));
   return work;
  }

  private void RegulateBatteries(double dt,double reportingInterval)
  {
   if(!WiringEnabled)return;
   foreach(var d in Devices)
   {
    if(!d.Enabled || d.Integrity<=0 || d.Kind!=DeviceKind.Battery || d.BatteryVoltage<=0)continue;
    int node=PowerNode(d);
    if(node<0)continue;
    double emf=d.BatteryVoltage;
    double voltage=d.TerminalPolarity*LocalWireVoltage(node);
    double capacitance=LocalCapacitance(node);
    double charge=capacitance*(emf-voltage)*-ExponentialIncrement(-dt/(d.BatteryResistance*capacitance));
    double chemical=PhysicsData.Clamp(emf*charge,d.BatteryEnergy-d.BatteryCapacity,d.BatteryEnergy);
    if(chemical==0)continue;
    charge=chemical/emf;
    double next=voltage+charge/capacitance;
    double terminalWork=charge*(voltage+next)*.5;
    double heat=chemical-terminalWork;
    d.BatteryEnergy-=chemical;
    HeatDevice(d,heat);
    d.BatteryHeatingWatts+=heat/reportingInterval;
    d.LastPower+=terminalWork/reportingInterval;
    SetLocalWireVoltage(node,d.TerminalPolarity*next);
    ElectricalIgnitionRisk(d.X,d.Y,Math.Abs(terminalWork));
   }
  }

  public double[] WireVoltages()
  {
   var values=new double[Cells.Length];
   for(int i=0;i<values.Length;i++)values[i]=LocalWireVoltage(i);
   return values;
  }

  double MigrateWireCapacitance(bool sharedVoltage)
  {
   double extra=0;
   if(!sharedVoltage)
   {
    for(int i=0;i<Wires.Length;i++)if(Wires[i])
    {
     double before=WireEnergy[i];
     WireEnergy[i]*=LocalCapacitance(i)/PreviousWireCapacitance;
     extra+=WireEnergy[i]-before;
    }
    return extra;
   }
   var visited=new bool[Wires.Length];
   for(int i=0;i<Wires.Length;i++)
   {
    if(!Wires[i] || visited[i])continue;
    var nodes=NodeCircuit(i);
    double oldEnergy=0;bool negative=false;
    foreach(int node in nodes)
    {
     visited[node]=true;oldEnergy+=WireEnergy[node];
     if(WireEnergy[node]>0)negative=WireNegative[node];
    }
    double volts=(negative?-1:1)*Math.Sqrt(2*oldEnergy);
    extra-=oldEnergy;
    foreach(int node in nodes){SetLocalWireVoltage(node,volts);extra+=WireEnergy[node];}
   }
   return extra;
  }
  bool WireLinkOpen(int i,int side)
  {
   int j=PipeNeighbour(i,side);
   if(j<0 || !Wires[i] || !Wires[j] || WireFaulted[i] || WireFaulted[j])return false;
   var span=WireSpanAt(i,side);
   return span==null?LegacyWireLink(i,j,side):!span.Faulted;
  }
  bool LegacyWireLink(int i,int j,int side)
   =>!WireAutoNodes[i] && !WireAutoNodes[j] && Wires[i] && Wires[j] &&
    (WireClosedEdges[i]&(1<<side))==0 && (WireClosedEdges[j]&(1<<(side^1)))==0;
  int SpanSlot(GridEdge edge)=>2*Index(edge.X,edge.Y)+(edge.Vertical?1:0);
  public WireSpan WireSpanAt(int node,int side)
  {
   int other=PipeNeighbour(node,side);
   return other<0?null:WireSpans[2*Math.Min(node,other)+side/2];
  }
  public WireSpan WireSpanAt(GridEdge edge)=>edge.Valid(this)?WireSpans[SpanSlot(edge)]:null;
  internal bool HasWireSpan(GridEdge edge)
  {
   if(!edge.Valid(this))return false;
   return WireSpanAt(edge)!=null || LegacyWireLink(Index(edge.X,edge.Y),Index(edge.OtherX,edge.OtherY),edge.Vertical?3:1);
  }
  double SpanBreakdownVoltage(int slot,WireSpan span)
  {
   int node=slot/2;
   return span.RatedVoltage*Conduit.ComponentSafetyMargin(node%Width,node/Width,2*(int)span.Metal.Kind+(slot&1));
  }
  public double WireSpanBreakdownVoltage(GridEdge edge,WireSpan span)=>SpanBreakdownVoltage(SpanSlot(edge),span);
  private static double WireMaterialHeatCapacity(MaterialStack wire)
   =>(wire.Mass-wire.PlasticParts)*PhysicsData.Solids[(int)wire.Kind].HeatCapacity+
     wire.PlasticParts*PhysicsData.Solids[(int)SolidKind.Plastic].HeatCapacity;

  private static double WireAssemblyTemperatureLimit=>PhysicsData.Solids[(int)SolidKind.Plastic].MeltingPoint-10;

  internal bool WireAssemblyTooHot(MaterialStack material)=>material!=null && material.PlasticParts>0 &&
   material.Energy>WireMaterialHeatCapacity(material)*(WireAssemblyTemperatureLimit-PhysicsData.ReferenceTemperature);

  internal void CoolWireAssembly(ColonyJob job,double dt)
  {
   var material=job.Delivered;
   double capacity=WireMaterialHeatCapacity(material);
   int index=Index(job.X,job.Y);
   for(int port=-1;port<4 && WireAssemblyTooHot(material);port++)
   {
    int sink=port<0?index:PipeNeighbour(index,port);
    if(sink<0 || port>=0 && ClosedHatchFace(RoomFace(index,sink,port)))continue;
    var cell=Cells[sink];
    if(cell.HeatCapacity<=0 || cell.Temperature>=WireAssemblyTemperatureLimit)continue;
    double temperature=PhysicsData.ReferenceTemperature+material.Energy/capacity;
    double reduced=1/(1/capacity+1/cell.HeatCapacity);
    double heat=(temperature-cell.Temperature)*reduced*-ExponentialIncrement(-25*dt/reduced);
    material.Energy-=heat;cell.Energy+=heat;cell.ResolveTemperature();
   }
  }

  internal bool InstallWireSpan(GridEdge edge,int gauge,MaterialStack metal)
  {
   if(!edge.Valid(this) || gauge<0 || gauge>2 || !ValidWireMaterials(metal,gauge) ||
    metal.X!=edge.X || metal.Y!=edge.Y)return false;
   int slot=SpanSlot(edge);
   if(WireSpans[slot]!=null)RecoverWireSpan(slot);
   int a=Index(edge.X,edge.Y),b=Index(edge.OtherX,edge.OtherY);
   // A fresh numerical node starts at the potential of the live endpoint.
   // Charging the artificial capacitance from zero would heat the new span.
   double voltageA=WireFaulted[a]?0:LocalWireVoltage(a);
   double voltageB=WireFaulted[b]?0:LocalWireVoltage(b);
   AddWireNode(a,voltageB);AddWireNode(b,voltageA);
   if(voltageA!=0 && voltageB==0)InitializeUnchargedBranch(b,voltageA);
   else if(voltageB!=0 && voltageA==0)InitializeUnchargedBranch(a,voltageB);
   CloseLegacySpan(a,b,edge.Vertical);
   WireSpans[slot]=new WireSpan{Gauge=gauge,Metal=metal};
   Work.ForgetWireDamage(edge.X,edge.Y,true,edge.Vertical);
   return true;
  }
  void InitializeUnchargedBranch(int node,double voltage)
  {
   if(WireEnergy[node]!=0 || WireFaulted[node])return;
   var branch=Circuit(node%Width,node/Width);
   // A branch with its own voltage still exchanges current through the new link.
   foreach(int junction in branch)if(WireEnergy[junction]!=0)return;
   foreach(int junction in branch)InitializeWireVoltage(junction,voltage);
  }
  void AddWireNode(int node,double voltage=0)
  {
   if(Wires[node])return;
   Wires[node]=WireAutoNodes[node]=true;
   WireClosedEdges[node]=15;
   InitializeWireVoltage(node,voltage);
  }
  void CloseLegacySpan(int a,int b,bool vertical)
  {
   WireClosedEdges[a]|=vertical?8:2;
   WireClosedEdges[b]|=vertical?4:1;
  }
  void RecoverWireSpan(int slot,bool thermal=false)
  {
   var span=WireSpans[slot];
   span.Metal.Energy+=span.Heat;
   Work.RecoverParts(span.Metal,true,thermal);
   WireSpans[slot]=null;
  }
  internal bool RemoveWireSpan(GridEdge edge,bool thermal=false)
  {
   if(!edge.Valid(this))return false;
   bool forgotten=!thermal && Work.ForgetWireDamage(edge.X,edge.Y,true,edge.Vertical);
   if(!HasWireSpan(edge))return forgotten;
   int slot=SpanSlot(edge),a=slot/2,b=Index(edge.OtherX,edge.OtherY);
   if(WireSpans[slot]!=null)RecoverWireSpan(slot,thermal);
   CloseLegacySpan(a,b,edge.Vertical);
   PruneWireNode(a);PruneWireNode(b);
   return true;
  }
  void PruneWireNode(int node)
  {
   if(!WireAutoNodes[node])return;
   for(int side=0;side<4;side++)if(WireSpanAt(node,side)!=null)return;
   InitializeWireVoltage(node,0);
   Wires[node]=WireAutoNodes[node]=WireNegative[node]=false;
   WireEnergy[node]=0;WireClosedEdges[node]=0;
  }
  void InitializeWireVoltage(int node,double voltage)
  {
   double before=WireEnergy[node];
   SetLocalWireVoltage(node,voltage);
   // Numerical capacitance added or retired by a topology edit belongs in
   // the edit ledger, not the conductor, room or battery.
   EditedEnergy+=WireEnergy[node]-before;
  }
  internal void RestoreWireSpans(WireSpan[] spans,bool[] autoNodes)
  {
   if(spans==null && autoNodes==null)return;
   if(spans==null || spans.Length!=WireSpans.Length || autoNodes==null || autoNodes.Length!=Wires.Length)
    throw new ArgumentException("Invalid wire links");
   for(int slot=0;slot<spans.Length;slot++)
   {
    var span=spans[slot];
    if(span==null)continue;
    int a=slot/2,b=PipeNeighbour(a,(slot&1)==0?1:3);
    if(b<0 || !Wires[a] || !Wires[b] || span.Gauge<0 || span.Gauge>2 ||
     !ValidWireMaterials(span.Metal,span.Gauge) || span.Metal.X!=a%Width || span.Metal.Y!=a/Width ||
     !PhysicsData.Finite(span.Heat) || !PhysicsData.Finite(span.Temperature) || span.Temperature<1-1e-7)
     throw new ArgumentException("Invalid wire link data");
    Work.ValidateStack(span.Metal);
    WireSpans[slot]=span.Copy();
   }
   for(int i=0;i<autoNodes.Length;i++)
   {
    if(!autoNodes[i])continue;
    if(!Wires[i] || WireMetal[i]!=null || WireHeat[i]!=0 || WireFaulted[i] || WireGauge[i]!=0 ||
     WireSpanAt(i,0)==null && WireSpanAt(i,1)==null && WireSpanAt(i,2)==null && WireSpanAt(i,3)==null)
     throw new ArgumentException("Invalid wire junction");
    WireAutoNodes[i]=true;
   }
  }
  public int WireConnections(int x,int y)
  {
   int i=Index(x,y),mask=0;
   for(int side=0;side<4;side++)if(WireLinkOpen(i,side))mask|=1<<side;
   return mask;
  }
  public int CircuitSize(int x,int y){return Circuit(x,y).Count;}
  internal bool ValidWireMaterials(MaterialStack wire,int gauge,bool allowLegacy=false)
  {
   if(wire==null || wire.Kind!=SolidKind.Aluminium && wire.Kind!=SolidKind.Iron && wire.Kind!=SolidKind.Copper ||
      wire.CopperParts!=0 || wire.ChipParts!=0 || wire.SilicaParts!=0)return false;
   bool ConductorFits(double mass)=>Math.Abs(wire.Mass-wire.PlasticParts-mass)<=1e-7;
   bool JacketFits(double mass)=>Math.Abs(wire.PlasticParts-mass)<=1e-7;
   double conductor=WireCost(gauge,CellSize);
   if(wire.HighVoltageWire)return ConductorFits(conductor) && JacketFits(WireJacketMass(gauge,CellSize,true));
   return ConductorFits(conductor) && (JacketFits(0) ||
     JacketFits(WireJacketMass(gauge,CellSize,false)) || JacketFits(.2*conductor)) ||
     allowLegacy && ConductorFits(1<<gauge) && (JacketFits(0) || JacketFits(.2*(1<<gauge)));
  }
  internal bool InstallWire(int x,int y,int gauge,MaterialStack metal)
  {
   if(!Contains(x,y) || gauge<0 || gauge>2)return false;
   int index=Index(x,y),edges=WireClosedEdges[index];
   double oldVoltage=LocalWireVoltage(index);
   bool replacing=Wires[index];
   if(WireAutoNodes[index])
   {
    if(!ValidWireMaterials(metal,gauge))return false;
    WireAutoNodes[index]=false;WireMetal[index]=metal;WireGauge[index]=gauge;
    InitializeWireVoltage(index,oldVoltage);
    Work.ForgetWireDamage(x,y);
    return true;
   }
   if(Wires[index])
   {
    if(!ValidWireMaterials(metal,gauge))return false;
    RecoverLegacyWireNode(index);
   }
   if(!ToggleWire(x,y,gauge,metal))return false;
   WireClosedEdges[index]=edges;
   if(replacing)InitializeWireVoltage(index,oldVoltage);
   Work.ForgetWireDamage(x,y);
   return true;
  }
  public bool ToggleWire(int x,int y,int gauge=0,MaterialStack metal=null)
  {
   if(!Contains(x,y) || gauge<0 || gauge>2)return false;
   int i=Index(x,y);
   if(Wires[i])
   {
    Work.ForgetWireDamage(x,y);
    for(int side=0;side<4;side++)
    {
     if(WireSpanAt(i,side)==null)continue;
     var edge=new GridEdge(x-(side==0?1:0),y-(side==2?1:0),side>=2);
     RemoveWireSpan(edge);
    }
    if(!Wires[i])return true;
    RecoverLegacyWireNode(i);
    return true;
   }
   int cost=WireStockUnits(gauge);
   if(metal==null)
   {
    if(WireStock<cost)return false;
    WireStock-=cost;
   }
   else
   {
    if(!ValidWireMaterials(metal,gauge))return false;
    WireMetal[i]=metal;
   }
   Wires[i]=true;WireGauge[i]=gauge;
   double sum=0;int neighbours=0;
   for(int side=0;side<4;side++)
   {
    int other=PipeNeighbour(i,side);
    if(other<0 || !WireLinkOpen(i,side))continue;
    sum+=LocalWireVoltage(other);neighbours++;
   }
   if(neighbours>0)InitializeWireVoltage(i,sum/neighbours);
   Work.ForgetWireDamage(x,y);
   return true;
  }

  void RecoverLegacyWireNode(int node,bool thermal=false)
  {
   InitializeWireVoltage(node,0);
   Wires[node]=false;
   double heat=WireHeat[node];
   var metal=WireMetal[node];
   if(metal!=null)
   {
    WireMetal[node]=null;
    metal.Energy+=heat;Work.RecoverParts(metal,true,thermal);
   }
   else
   {
    WireStock+=WireStockUnits(WireGauge[node]);
    if(Cells[node].HeatCapacity>1e-12 && heat>=0)
    {Cells[node].Energy+=heat;Cells[node].ResolveTemperature();}
    else EditedEnergy-=heat;
   }
   WireEnergy[node]=WireHeat[node]=0;WireGauge[node]=WireClosedEdges[node]=0;
   WireFaulted[node]=WireNegative[node]=false;
  }
 }
}
