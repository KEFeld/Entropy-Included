using System;
namespace EntropyIncluded
{
 public sealed partial class EntropySimulation
 {
  void DetachPassableDevices()
  {
   foreach(var d in Devices)if((d.Kind==DeviceKind.Battery || d.Kind==DeviceKind.StarterStore) && d.CartridgeBody==null && At(d.X,d.Y).IsSolid){d.CartridgeBody=At(d.X,d.Y);Cells[Index(d.X,d.Y)]=new CellState();}
  }
  // Volumes per simulated second. Water has a much larger per-step budget;
  // molten material keeps the same gravity/level/ledge behaviour at a slow rate.
  public double LavaFlowRate=.2;
  double[] lavaBudget;
  bool[] lavaObstacles;
  const double LavaFill=.9999;
  bool MobileMelt(CellState c){return c.LooseMaterial && c.SolidMass>0 && c.MeltFraction>0;}
  bool MeltSpace(int i,SolidKind kind)
  {
   var c=Cells[i];return lavaObstacles?[i]!=true && !c.IsSolid && (c.Solid==SolidKind.None || c.Solid==kind);
  }
  bool MeltRowSpace(int i)
  {
   var c=Cells[i];return !lavaObstacles[i] && !c.IsSolid && (MobileMelt(c) || MeltRoom(c)>CellVolume*1e-8);
  }
  bool MeltCanDrain(int i,SolidKind kind)
  {
   int j=i-Width;if(j<0 || !MeltSpace(j,kind) || HatchBetween(i%Width,i/Width,j%Width,j/Width))return false;
   return MeltRoom(Cells[j])+DisplaceableWaterVolume(Cells[j],kind)>CellVolume*1e-8;
  }
  double DisplaceableWaterVolume(CellState c,SolidKind kind)
  {
   return Gravity>0 && PhysicsData.Solids[(int)kind].Density>PhysicsData.WaterDensity?
       c.BulkWater/PhysicsData.WaterDensity:0;
  }
  private double MeltRoom(CellState c)=>Math.Max(0,CellVolume*LavaFill-c.MineralVolume-c.CarbonateVolume-
      c.LiquidMass/PhysicsData.WaterDensity-c.IceMass/PhysicsData.IceDensity-c.CryogenicVolume);
  private System.Collections.Generic.IEnumerable<int> SettleBasinGas(double dt)
  {
   if(Gravity<=0)yield break;
   // One row per pass. A bubble may rise through another liquid tile, or
   // escape into headspace, but cannot cross an impermeable roof or hatch.
   for(int i=Cells.Length-Width-1;i>=0;i--)
   {
    if((i&127)==0)yield return 0;
    var lower=Cells[i];int upperIndex=i+Width;var upper=Cells[upperIndex];
    if(lower.IsSolid || upper.IsSolid)continue;
    var edge=EdgeMover(topFaceIndex[i]);
    if(edge!=null && (edge.IsHatch?!edge.HatchOpen:edge.SealedMachine))continue;
    double voidBelow=lower.GasVolume(CellVolume),voidAbove=upper.GasVolume(CellVolume);
    if(lower.GasMoles>0 && voidAbove<.5*CellVolume && voidBelow>CellVolume*(.0001+1e-6))
    {
     // Exchange actual volumes so the rising gas gets headspace instead
     // of being squeezed into the tiny residual void of a full liquid tile.
     double volume=voidBelow*(1-Math.Exp(-6*dt));
     if(upper.BulkWater>0 && CanReceiveFreeWater(i) && lower.WaterCapacity(CellVolume)>lower.LiquidMass)
     {
      MoveWater(upperIndex,i,volume*PhysicsData.WaterDensity,true);
      continue;
     }
     if(upper.CryogenicVolume>0 && CryogenicRoom(i)>0)
     {
      TransferCryogenics(upperIndex,i,volume);
      continue;
     }
     if(lavaBudget!=null && MobileMelt(upper) && MeltSpace(i,upper.Solid) && MeltRoom(lower)>0)
     {
      TransferMelt(upperIndex,i,volume*PhysicsData.Solids[(int)upper.Solid].Density);
      continue;
     }
    }
    double occupied=1-voidBelow/CellVolume;
    // A surface cell with open headspace is already ventilated by
    // the gas solver. Pumping that air out each step creates a circulation.
    if(lower.AllowsRoomAirflow(CellVolume) || lower.GasMoles<=0)continue;
    if(i>=Width && Cells[i-Width].GasVolume(CellVolume)>.45*CellVolume &&
        !ClosedHatchFace(topFaceIndex[i-Width]))continue;
    bool upperLiquid=upper.LiquidMass>0 || upper.CryogenicMass>0 || upper.LooseMaterial && upper.MeltFraction>0;
    if(!upper.AllowsRoomAirflow(CellVolume) && !upperLiquid)continue;
    double rise=(occupied-.55)/.45*Math.Sqrt(Gravity/9.81)/Math.Sqrt(CellSize);
    double fraction=1-Math.Exp(-4*rise*dt);
    if(occupied>=1-CellState.MinimumFlowVoid && lower.GasMoles<=1e-9*CellVolume)fraction=1;
    double lift=lower.GasMass*Gravity*CellSize;
    if(lift>0)fraction=Math.Min(fraction,lower.HeatCapacity*Math.Max(0,lower.Temperature-1)/lift);
    double energy=0,mass=0;
    for(int g=0;g<PhysicsData.GasCount;g++)
    {
     double moved=lower.Moles[g]*fraction;
     lower.Moles[g]-=moved;upper.Moles[g]+=moved;
     mass+=moved*PhysicsData.MolarMass[g];
     energy+=moved*GasThermalMole(lower,g);
    }
    // The liquid supplies the work to lift bubbles, including into vacuum.
    lower.Energy-=energy+mass*Gravity*CellSize;upper.Energy+=energy;
    RefreshFluid(lower,i);RefreshFluid(upper,upperIndex);
   }
  }
  internal System.Collections.Generic.IEnumerable<int> SettleSnow(double dt)
  {
   if(dt<=0 || Gravity<=0)yield break;
   double fraction=1-Math.Exp(-dt*.7*Math.Sqrt(Gravity/9.81)/CellSize);
   // Bottom-up so flakes cross at most one tile per simulation step.
   for(int index=0;index<Cells.Length;index++)
   {
    if((index&127)==0)yield return 0;
    var source=Cells[index];
    if(source.IceMass<=0)continue;
    int below=index-Width;
    double space=SnowSpaceBelow(index);
    if(space<=CellVolume*1e-8 || source.IsSolid)
    {
     source.SnowMass=0;
     continue;
    }
    // Thin ice from condensation or an older save may have already lost
    // its snow tag. A shallow layer without a floor still falls.
    double layerVolume=source.IceMass/PhysicsData.IceDensity;
    if(layerVolume<.20*CellVolume)source.SnowMass=source.IceMass;
    if(source.SnowMass<=0)continue;
    var target=Cells[below];
    double mass=Math.Min(space,source.SnowMass*fraction);
    if(source.SnowMass<1e-9)mass=Math.Min(space,source.SnowMass);
    double sensible=mass*PhysicsData.IceCp*(source.Temperature-PhysicsData.ReferenceTemperature);
    source.SnowMass-=mass;source.IceMass-=mass;source.Energy-=sensible;
    if(SnowSpaceBelow(below)>CellVolume*1e-8)target.SnowMass+=mass;
    target.IceMass+=mass;
    target.Energy+=sensible+mass*Gravity*CellSize;
    RefreshFluid(source,index);RefreshFluid(target,below);
   }
  }
  private System.Collections.Generic.IEnumerable<int> SettleCarbonate(double dt)
  {
   if(dt<=0 || Gravity<=0)yield break;
   double fraction=1-Math.Exp(-dt*2*Math.Sqrt(Gravity/9.81)/CellSize);
   for(int index=Width;index<Cells.Length;index++)
   {
    if((index&127)==0)yield return 0;
    var source=Cells[index];
    if(source.IsSolid || source.AmmoniumCarbonate<=0)continue;
    int below=index-Width;
    var target=Cells[below];
    double capacity=CarbonateSpaceBelow(index,out double free);
    double density=CellState.CarbonateDensity;
    double mass=Math.Min(capacity*density,source.AmmoniumCarbonate*(source.AmmoniumCarbonate<1e-9?1:fraction));
    if(mass<=0)continue;
    double heat=mass*CarbonateSpecific(source);
    source.AmmoniumCarbonate-=mass;source.Energy-=heat;
    if(mass/density>free)
     MoveWater(below,index,(mass/density-free)*PhysicsData.WaterDensity,true);
    target.AmmoniumCarbonate+=mass;target.Energy+=heat+mass*Gravity*CellSize;
    RefreshFluid(source,index);RefreshFluid(target,below);
   }
  }

  internal double CarbonateSpaceBelow(int index,out double free)
  {
   free=0;
   int below=index-Width;
   if(below<0 || Cells[below].IsSolid || ClosedHatchFace(topFaceIndex[below]))return 0;
   free=SnowSpaceBelow(index)/PhysicsData.IceDensity;
   return free+(CanReceiveFreeWater(index)?Cells[below].BulkWater/PhysicsData.WaterDensity:0);
  }

  private double SnowSpaceBelow(int index)
  {
   int below=index-Width;
   if(below<0 || Cells[below].IsSolid ||
      HatchBetween(index%Width,index/Width,below%Width,below/Width))return 0;
   var target=Cells[below];
   return Math.Max(0,(target.GasVolume(CellVolume)-CellVolume*.0001)*PhysicsData.IceDensity);
  }
  public void MoveMoltenMaterials(double dt)
  {
   if(!PhysicsData.Finite(dt) || dt<=0 || !PhysicsData.Finite(LavaFlowRate) || LavaFlowRate<=0)return;
   if(lavaBudget==null){lavaBudget=new double[Cells.Length];lavaObstacles=new bool[Cells.Length];}
   Array.Clear(lavaObstacles,0,lavaObstacles.Length);foreach(var d in Devices)lavaObstacles[Index(d.X,d.Y)]=true;
   double volumeBudget=CellVolume*(1-Math.Exp(-Math.Min(10,LavaFlowRate)*dt));
   for(int i=0;i<Cells.Length;i++)
   {
    var c=Cells[i];
    bool metal=PhysicsData.IsMetal(c.Solid) || c.Solid==SolidKind.HeatResistantAlloy;
    // Metal walls can slump as soon as some of their mass melts. The
    // existing cubic mobility keeps a mostly solid tile nearly stationary.
    if(!lavaObstacles[i] && PhysicsData.Mineable(c.Solid) &&
        (c.MeltFraction>.95 || c.MeltFraction>0 && (metal || c.SolidifiedDeposit)))
    {
     if(c.Solid==SolidKind.Insulation && !c.LooseMaterial && !c.SolidifiedDeposit)
      QueueWarning("rockwool_melted",$"Rockwool insulation melted at ({i%Width}, {i/Width}).",(i%Width,i/Width));
     c.LooseMaterial=true;c.SolidifiedDeposit=false;
    }
    lavaBudget[i]=volumeBudget;
   }
   // Fall before spreading. A small arriving parcel can continue downward in
   // this top-down pass, rather than painting a suspended horizontal sheet.
   for(int y=Height-1;y>0;y--)for(int x=0;x<Width;x++)
   {
    int i=Index(x,y);if(MobileMelt(Cells[i]) && MeltCanDrain(i,Cells[i].Solid))TransferMelt(i,i-Width,Cells[i].SolidMass);
   }
   // As with cellular water, supported row segments share a damped target
   // level. A donor/receiver sweep is linear in row length, including long pools.
   for(int y=0;y<Height;y++)
   {
    int x=0;
    while(x<Width)
    {
     int start=x;SolidKind kind=SolidKind.None;double mass=0;
     while(x<Width)
     {
      int i=Index(x,y);var c=Cells[i];
      if(!MeltRowSpace(i) || x>start && HatchBetween(x-1,y,x,y))break;
      if(c.Solid!=SolidKind.None){if(kind!=SolidKind.None && kind!=c.Solid)break;kind=c.Solid;}
      if(kind!=SolidKind.None && MeltCanDrain(i,kind))break;
      mass+=c.SolidMass;x++;
     }
     int end=x;
     if(kind!=SolidKind.None && end>start)
     {
      // Empty cells scanned before the first melt may themselves be above an
      // opening. Trim at the last such opening; it is a spill boundary, not pool.
      int trimmed=start;for(int k=start;k<end;k++)if(MeltCanDrain(Index(k,y),kind))trimmed=k+1;
      if(trimmed!=start){start=trimmed;mass=0;for(int n=start;n<end;n++)mass+=Cells[Index(n,y)].SolidMass;}
      if(end>start)
      {
       double average=mass/(end-start);
       int donor=start,receiver=start;
       while(donor<end && receiver<end)
       {
        int a=Index(donor,y),b=Index(receiver,y);double surplus=Cells[a].SolidMass-average,need=average-Cells[b].SolidMass;
        if(surplus<=1e-10 || lavaBudget[a]<=1e-15 || !MobileMelt(Cells[a])){donor++;continue;}
        if(need<=1e-10 || MeltRoom(Cells[b])<=CellVolume*1e-8){receiver++;continue;}
        TransferMelt(a,b,Math.Min(surplus,need));
        // Donor mobility and remaining capacity bound the parcel; the
        // receiver can be empty or contain stationary, cooled material.
        if(surplus<need)donor++;else receiver++;
       }
       // The supported pool must be able to feed an opening over either edge.
       SpillMelt(start-1,start,end,y,kind);SpillMelt(end,start,end,y,kind);
      }
     }
     x=Math.Max(x,start+1);
    }
   }
  }
  void SpillMelt(int edge,int start,int end,int y,SolidKind kind)
  {
   if(edge<0 || edge>=Width)return;int target=Index(edge,y),near=Index(edge<start?start:end-1,y);
   if(!MeltSpace(target,kind) || !MeltCanDrain(target,kind) || HatchBetween(near%Width,y,edge,y))return;
   for(int x=start;x<end;x++)
   {
    int donor=Index(x,y);if(!MobileMelt(Cells[donor]) || lavaBudget[donor]<=1e-15)continue;
    TransferMelt(donor,target,Cells[donor].SolidMass);
    int falling=target;while(MobileMelt(Cells[falling]) && MeltCanDrain(falling,kind)){TransferMelt(falling,falling-Width,Cells[falling].SolidMass);falling-=Width;}
   }
  }
  void TransferMelt(int a,int b,double amount)
  {
   if(a==b || !MobileMelt(Cells[a]))return;
   var source=Cells[a];var target=Cells[b];var kind=source.Solid;
   if(!MeltSpace(b,kind))return;
   var material=PhysicsData.Solids[(int)kind];
   // A growing load of solid crystals increases resistance continuously.
   double melt=source.MeltFraction,mobility=melt*melt*melt;
   bool falling=Gravity>0 && b==a-Width;
   double openVolume=MeltRoom(target);
   double exchangeVolume=falling?DisplaceableWaterVolume(target,kind):0;
   double movableMass=Math.Min(lavaBudget[a]*mobility,openVolume+exchangeVolume)*material.Density;
   amount=Math.Min(amount,Math.Min(source.SolidMass,movableMass));
   if(amount<=0)return;
   // Sweep a vanishing residue with its final parcel rather than leave a solid
   // identity behind forever. Its volume is far below the transport budget.
   if(source.SolidMass-amount<1e-10 && source.SolidMass<=movableMass)amount=source.SolidMass;
   double energy=source.MineralEnergyAt(source.Temperature)*amount/source.SolidMass;
   double volume=amount/material.Density;
   DisplaceGas(a,b,Math.Min(volume,openVolume));
   double water=Math.Min(target.BulkWater,Math.Max(0,volume-openVolume)*PhysicsData.WaterDensity);
   if(water>0)
   {
    // Equal volumes exchange places. Water uses the space vacated above,
    // including when the receiving cell is full and has no usable gas void.
    double heat=water*WaterSpecific(target);
    MoveDissolvedNitrogen(target,source,water,target.LiquidMass,b/Width,a/Width);
    target.LiquidMass-=water;
    target.CollectedWater=Math.Min(target.CollectedWater,target.LiquidMass);
    source.LiquidMass+=water;source.CollectedWater+=water;
    target.Energy-=heat;
    source.Energy+=heat-water*Gravity*CellSize;
   }
   source.SolidMass-=amount;source.Energy-=energy;lavaBudget[a]=Math.Max(0,lavaBudget[a]-amount/(material.Density*mobility));
   double oldMass=target.SolidMass;target.Solid=kind;target.LooseMaterial=true;target.Minerals=RockComposition.Mix(target.Minerals,oldMass,source.Minerals,amount);target.OreGrade=(target.OreGrade*oldMass+source.OreGrade*amount)/(oldMass+amount);target.SolidMass+=amount;target.Energy+=energy+amount*Gravity*CellSize*(a/Width-b/Width);
   if(source.SolidMass<=0){source.Solid=SolidKind.None;source.LooseMaterial=false;source.MeltFraction=0;source.Minerals=default;}
   RefreshFluid(source,a);RefreshFluid(target,b);
  }
 }
}
