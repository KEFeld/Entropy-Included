using System;
using EntropyIncluded;
namespace EntropyIncluded
{
 public sealed partial class EntropySimulation
 {
  public void BalanceTestingEdit(double massResidual,double energyResidual){EditedMass+=MassResidual-massResidual;EditedEnergy+=EnergyResidual-energyResidual;}
  public bool RemoveTestingEquipment(int x,int y)
  {
   var d=DeviceAt(x,y);if(d==null)return false;double mass=TotalMass,energy=TotalEnergy;
   if(d.CartridgeBody==null && At(x,y).IsSolid){Cells[Index(x,y)]=new CellState();flow.ClearAt(Index(x,y));}
   Devices.Remove(d);EditedMass+=TotalMass-mass;EditedEnergy+=TotalEnergy-energy;return true;
  }
  public void ClearTestingBuildObstacles(int x,int y)
  {
   int i=Index(x,y);
   RemoveTestingEquipment(x,y);
   if(Cells[i].Solid!=SolidKind.None || Cells[i].IceMass>0)ReplaceCell(x,y,new CellState());
   Work.Structures[i]=null;Ladders[i]=Platforms[i]=false;Stairs[i]=0;
  }
  public bool OverrideTestingEdge(AirMover mover)
  {
   var edge=mover.Edge;
   if(!edge.Valid(this) || mover.Airlock && !AirlockSite(edge))return false;
   double mass=MassResidual,energy=EnergyResidual;
   Work.CancelEdge(edge);
   RemoveTestingEdge(edge);
   if(!mover.IsHatch && At(edge.X,edge.Y).IsSolid)ClearTestingBuildObstacles(edge.X,edge.Y);
   if(!mover.IsHatch && At(edge.OtherX,edge.OtherY).IsSolid)ClearTestingBuildObstacles(edge.OtherX,edge.OtherY);
   bool built=AddTestingEdge(mover);
   BalanceTestingEdit(mass,energy);
   return built;
  }
  public bool RemoveTestingEdge(GridEdge edge)
  {var m=EdgeBuildingAt(edge);if(m==null)return false;double mass=TotalMass,energy=TotalEnergy;AirMovers.Remove(m);EditedMass+=TotalMass-mass;EditedEnergy+=TotalEnergy-energy;return true;}
 }
}
public partial class GridManager
{
 private void PlaceTestingOrder(ColonyJobKind kind,int x,int y,SolidKind material)
 {
  double mr=World.MassResidual,er=World.EnergyResidual;
  try
  {
   bool utility=ColonyWork.IsNetwork(kind);
   if(utility)
   {
    int layer=ColonyWork.UtilityLayer(kind);
    if(BuiltUtility(World.Index(x,y),layer) && !UtilityDiffers(World.Index(x,y),layer,CapturePlacement(x,y)))return;
    World.Work.CancelUtilityOrder(x,y,layer);
   }
   else World.Work.Cancel(x,y);
   if(kind==ColonyJobKind.Mine){if(World.RemoveTestingEquipment(x,y))return;var mine=new ColonyJob{Kind=kind,X=x,Y=y};World.MineForJob(mine,x,y);return;}
   if(kind==ColonyJobKind.Wire){if(World.WireStock<=0)World.WireStock=1;World.ToggleWire(x,y);return;}
   if(!ColonyWork.IsNetwork(kind) && !ColonyWork.IsRemoval(kind))
    World.ClearTestingBuildObstacles(x,y);
   if(!utility && !World.Work.Designate(kind,x,y,material)){Notify(World.Work.PlacementBlocker(kind,x,y));return;}
   var j=utility?new ColonyJob{Kind=kind,X=x,Y=y,Material=material,UseRecipe=true,ReplaceUtility=BuiltUtility(World.Index(x,y),ColonyWork.UtilityLayer(kind))}:World.Work.At(x,y);
   ConfigurePipeJob(j);if(kind!=ColonyJobKind.LiquidPump)j.Horizontal=HorizontalGenerator;
   if(j.NeedsMining){World.MineForJob(j,x,y);j.NeedsMining=false;}
   if(!ColonyWork.IsRemoval(kind))
   {
    double mass=World.Work.RequiredMass(j);var solid=kind==ColonyJobKind.Peltier?SolidKind.Generator:j.Material;
    j.Delivered=new MaterialStack{Kind=j.Material,BodyKind=solid,X=x,Y=y,Mass=mass,Energy=mass*PhysicsData.Solids[(int)solid].HeatCapacity*(BrushTemperature-PhysicsData.ReferenceTemperature),CopperParts=ColonyWork.CopperCost(j),SilicaParts=ColonyWork.RockInsulationCost(j),ChipParts=ColonyWork.ChipCost(j),PlasticParts=ColonyWork.PlasticCost(j,World.CellSize)};
    if(kind==ColonyJobKind.RTG)j.Delivered.PackedDevice=new SimulationDevice{Kind=DeviceKind.HeatSource,HeatPower=rtgHeatPower};
    if(kind==ColonyJobKind.Peltier)j.Delivered.PackedDevice=SimulationDevice.NewPeltier();
    if(kind==ColonyJobKind.Battery)j.Delivered.PackedDevice=new SimulationDevice{Kind=DeviceKind.Battery,MaximumPower=5000};
   }
   bool built=World.BuildForJob(j);
   if(!built && (kind==ColonyJobKind.Wall || kind==ColonyJobKind.Peltier || kind==ColonyJobKind.RTG))
   {
    World.ReplaceCell(x,y,new CellState());
    built=World.BuildForJob(j);
   }
   if(built)World.Work.Jobs.Remove(j);else {if(!utility)World.Work.Cancel(x,y);Notify("Placement needs a clear neighboring tile for displaced contents.");}
  }
  finally{World.BalanceTestingEdit(mr,er);}
 }
}
