using System;
using System.Collections.Generic;

namespace EntropyIncluded
{
    public enum ColonyJobKind { Mine, Wall, Ladder, Platform, StairsRight, StairsLeft, RTG, Scrubber, Peltier, AirMover, Wire, Battery, Heater, Dehumidifier, EnvironmentMonitor, Hatch, GasPipe, LiquidPipe, RemoveGasPipe, RemoveLiquidPipe, Refinery, Electrolyser, FuelCell, GasPump, LiquidPump, GasVent, LiquidVent, RemoveEdge, Toilet, AlgaePlanter, Storage, HaberBosch, AmmoniaCatalyst, VoltageRegulator, Repair, GasCanister, RemoveWire, CollectWater, DumpWater, SupplyRefinery, Fabricator, ChipFabricator, SpaceSuit, GearWorkstation, CylinderMask, RescueRocket, FillingStation, AddCarbonate }
    // Loose material, carried material and construction supplies all retain their
    // mass, internal energy and height. They have no collision volume for now.
    [Serializable]
    public sealed class MaterialStack
    {
        public SolidKind Kind;
        public DeviceKind Equipment;public SimulationDevice PackedDevice;public AirMover PackedMover;public SolidKind BodyKind;public bool Vertical;
        public int X,Y;
        public bool HighVoltageWire;
        public double Mass,Energy,CopperParts,SilicaParts,ChipParts,PlasticParts;public double OreGrade=.6;public RockComposition Minerals,InsulationMinerals;
        public double WaterNitrogen,WaterAmmonia,WaterCarbonate,WaterCO2;
        // Legacy cylinders store O2 separately. Other slots follow GasKind.
        public double SuitOxygen,SuitOxygenEnergy;
        public double[] CylinderExtras;
        public double CylinderMoles(int g)=>g==0?SuitOxygen:CylinderExtras?[g]??0;
        public double CylinderTotal {
            get {double n=SuitOxygen;if(CylinderExtras!=null)foreach(double x in CylinderExtras)n+=x;return n;}
        }
        double ExtraMass {
            get {double m=0;if(CylinderExtras!=null)for(int g=1;g<PhysicsData.GasCount;g++)m+=CylinderExtras[g]*PhysicsData.MolarMass[g];return m;}
        }
        public bool ValidCylinder()
        {
            if(CylinderExtras!=null && (CylinderExtras.Length!=PhysicsData.GasCount || CylinderExtras[0]!=0 ||
                Array.Exists(CylinderExtras,n=>!PhysicsData.Finite(n)||n<0)))return false;
            double cv=0;
            for(int g=0;g<PhysicsData.GasCount;g++)cv+=CylinderMoles(g)*PhysicsData.MolarCv[g];
            return CylinderTotal<=Colonist.SuitOxygenCapacity+1e-9 && (CylinderTotal>0 || SuitOxygenEnergy==0)
                && SuitOxygenEnergy>=cv*(1-PhysicsData.ReferenceTemperature);
        }
        public double TotalMass=>Mass+(PackedDevice?.Rocket?.Mass??0)+ExtraMass+SuitOxygen*PhysicsData.MolarMass[0]+StoredGasMass+EntropySimulation.NutrientMass(WaterNitrogen)+WaterAmmonia+WaterCarbonate+WaterCO2;
        public double StoredPlasticParts=>PackedDevice?.PlasticParts??PlasticParts;
        public double StoredChipParts=>PackedDevice?.ChipParts??ChipParts;
        public double PolymerEnergy=>EntropySimulation.PolymerEnergy(Kind,Mass,StoredPlasticParts,StoredChipParts);
        public double StoredGasMass=>PackedDevice?.CanisterGas?.TotalMass ?? 0;
        public MaterialStack Copy(){var p=(MaterialStack)MemberwiseClone();p.CylinderExtras=(double[])CylinderExtras?.Clone();p.PackedDevice=PackedDevice==null?null:PackedDevice.Copy();p.PackedMover=PackedMover==null?null:PackedMover.Copy();return p;}
        public void MoveTo(EntropySimulation w,int x,int y)
        {
            Energy+=TotalMass*w.Gravity*w.CellSize*(Y-y);X=x;Y=y;
            // Very cold cargo must not fall below absolute zero when lifted.
            // The small deficit is colonist mechanical work, recorded in the
            // same external biological-energy ledger as body/environment heat.
            double minimum=Mass*PhysicsData.Solids[(int)Kind].HeatCapacity*(1-PhysicsData.ReferenceTemperature);
            if(Energy<minimum){w.SupplyMaterialWork(minimum-Energy);Energy=minimum;}
        }
    }
    [Serializable]
    public sealed class ColonyJob
    {
        public int Id,X,Y,AfterJobId;
        public bool CollectOnce;
        public bool Horizontal,NeedsMining,ExcavatedSite,OnEdge,EdgeVertical,Recycle,UseRecipe;
        public bool PipeInsulated, ExplicitPipeMaterial, ManualControls, WireInsulated, HighVoltageWire, ModernRecipe;
        public PipeValve PipeValve;
        public GasPumpModel PumpModel;
        public bool SmallLiquidPump,ReverseLiquidPump;
        public bool InlineValve,BuildEmptyCanister,ReplaceUtility,Airlock,Background;
        public int WireGauge, PipeClosedEdges, Priority, RepairPipeLayer;
        public GridEdge Edge {get{return new GridEdge(X,Y,EdgeVertical);}set{X=value.X;Y=value.Y;EdgeVertical=value.Vertical;}}
        public bool IsPipeEdgeOrder=>OnEdge && (ColonyWork.UtilityLayer(Kind)==1 || ColonyWork.UtilityLayer(Kind)==2);
        public bool IsWireEdgeOrder=>OnEdge && (Kind==ColonyJobKind.Wire || Kind==ColonyJobKind.RemoveWire);
        public ColonyJobKind Kind;
        public SolidKind Material=SolidKind.Rock;
        public double WorkDone,EquipmentMass;
        // Field initializer keeps the original dose on orders loaded from r137.
        public int CarbonateGrams=100,WaterMillilitres=200000;
        public bool IsDelivery=>ColonyWork.IsDelivery(Kind);
        public int DeliveryUnits=>Kind==ColonyJobKind.DumpWater?WaterMillilitres:CarbonateGrams;
        public string DeliveryLabel=>(DeliveryUnits*.001).ToString("0.###")+
            (Kind==ColonyJobKind.DumpWater?" L water":" kg carbonate");
        public string Status="Queued";
        public MaterialStack Delivered;
        [NonSerialized] public Colonist Worker;
        public ColonyJob Copy(){var j=(ColonyJob)MemberwiseClone();j.Worker=null;j.Delivered=Delivered==null?null:Delivered.Copy();return j;}
    }
    [Serializable]
    public struct RepairDelay
    {
        public int Site;
        public double RetryAt;
    }

    [Serializable]
    public sealed class ColonyWorkSnapshot
    {
        public int NextId=1;
        public ColonyJob[] Jobs;
        public MaterialStack[] Piles,Structures;
        public ColonyJob[] DamagedWiring;
        public RepairDelay[] RepairDelays;
    }
    public sealed class ColonyWork
    {
        public static bool IsBreathingGear(DeviceKind kind)=>kind==DeviceKind.SpaceSuit || kind==DeviceKind.CylinderMask;
        public static bool IsGearOrder(ColonyJobKind kind)=>kind==ColonyJobKind.SpaceSuit || kind==ColonyJobKind.CylinderMask;
        public List<MaterialStack> GearWithinReach(Colonist person)
        {
            return Piles.FindAll(p=>IsBreathingGear(p.Equipment) &&
                world.DeviceAt(p.X,p.Y) is SimulationDevice station &&
                (station.Kind==DeviceKind.FillingStation || station.Kind==DeviceKind.GearWorkstation || station.Kind==DeviceKind.StarterStore) &&
                InReach(world,person.X,person.Y,p.X,p.Y));
        }
        public bool ToggleSuit(Colonist person,MaterialStack gear=null)
        {
            if(!world.Colonists.Contains(person) || person.Condition==ColonistCondition.Dead)return false;
            if(person.Suit!=null)
            {
                var store=world.Devices.Find(d=>(d.Kind==DeviceKind.FillingStation || d.Kind==DeviceKind.GearWorkstation) &&
                    InReach(world,person.X,person.Y,d.X,d.Y)) ??
                    world.Devices.Find(d=>d.Kind==DeviceKind.StarterStore && InReach(world,person.X,person.Y,d.X,d.Y));
                if(store==null)return false;
                person.Suit.MoveTo(world,store.X,store.Y);Drop(person.Suit);person.Suit=null;
            }
            else
            {
                if(gear==null || gear.CylinderTotal<=1e-8 || !GearWithinReach(person).Contains(gear))return false;
                Piles.Remove(gear);gear.MoveTo(world,person.X,person.Y);person.Suit=gear;
            }
            RecheckAccessibility();
            return true;
        }

        private readonly EntropySimulation world;
        public readonly List<ColonyJob> Jobs=new List<ColonyJob>();
        public readonly List<MaterialStack> Piles=new List<MaterialStack>();
        public readonly MaterialStack[] Structures;
        private int nextId=1;
        public ColonyWork(EntropySimulation w){world=w;Structures=new MaterialStack[w.Cells.Length];}
        public double RequiredMass(ColonyJob j)
        {
            if(j.Delivered!=null && j.Delivered.Equipment!=DeviceKind.None)return j.Delivered.Mass;
            return PrimaryMass(j)+CopperCost(j)+RockInsulationCost(j)+ChipCost(j)+PlasticCost(j,world.CellSize);
        }
        public static bool KitOnly(ColonyJobKind kind)=>kind==ColonyJobKind.RTG || kind==ColonyJobKind.Scrubber || kind==ColonyJobKind.Peltier;
        private static bool RequiresKit(ColonyJob j)=>KitOnly(j.Kind) || j.Kind==ColonyJobKind.GasCanister && !j.BuildEmptyCanister;
        public static double CopperCost(ColonyJob j)
        {
            if(!j.UseRecipe)return 0;
            if(IsNetwork(j.Kind) && j.Material==SolidKind.HeatResistantAlloy)return 1;
            switch(j.Kind)
            {
                case ColonyJobKind.Battery:return 3;
                case ColonyJobKind.Fabricator:case ColonyJobKind.ChipFabricator:return 2;
                case ColonyJobKind.RescueRocket:return 10;
                case ColonyJobKind.GasPump:return GasPumpSpec.For(j.PumpModel).Copper;
                case ColonyJobKind.LiquidPump:return j.SmallLiquidPump?1:2;
                case ColonyJobKind.AirMover:case ColonyJobKind.Electrolyser:case ColonyJobKind.FuelCell:
                case ColonyJobKind.Refinery:case ColonyJobKind.HaberBosch:return 2;
                default:return 0;
            }
        }
        public static double RockInsulationCost(ColonyJob j)=>j.UseRecipe && IsNetwork(j.Kind) && j.PipeInsulated?1:0;
        public static bool HasManualVariant(ColonyJobKind kind)
            =>kind==ColonyJobKind.Hatch || kind==ColonyJobKind.AirMover ||
                kind==ColonyJobKind.GasVent || kind==ColonyJobKind.LiquidVent;
        public static double PlasticCost(ColonyJob j,double cellSize=1)
        {
            if(!j.UseRecipe)return 0;
            if(j.Kind==ColonyJobKind.Wire && j.WireInsulated)return EntropySimulation.WireJacketMass(j.WireGauge,cellSize,j.HighVoltageWire);
            if(IsGearOrder(j.Kind))return j.Kind==ColonyJobKind.SpaceSuit?Colonist.SuitPlasticKg:2;
            if(j.Kind==ColonyJobKind.RescueRocket)return 12;
            if(!j.ModernRecipe)return 0;
            return j.Kind==ColonyJobKind.Battery || j.Kind==ColonyJobKind.VoltageRegulator ||
                j.Kind==ColonyJobKind.FuelCell?1:0;
        }
        public static double ChipCost(ColonyJob j)
        {
            if(!j.UseRecipe || j.ManualControls && HasManualVariant(j.Kind))return 0;
            switch(j.Kind)
            {
                case ColonyJobKind.Refinery:case ColonyJobKind.HaberBosch:return 2;
                case ColonyJobKind.Fabricator:case ColonyJobKind.ChipFabricator:return 1;
                case ColonyJobKind.RescueRocket:return 4;
                case ColonyJobKind.Hatch:return j.Airlock?2:1;
                case ColonyJobKind.Battery:case ColonyJobKind.AirMover:
                case ColonyJobKind.Heater:case ColonyJobKind.Dehumidifier:
                case ColonyJobKind.EnvironmentMonitor:case ColonyJobKind.VoltageRegulator:
                case ColonyJobKind.Electrolyser:case ColonyJobKind.FuelCell:case ColonyJobKind.AlgaePlanter:return 1;
                case ColonyJobKind.GasPump:return GasPumpSpec.For(j.PumpModel).Chips;
                case ColonyJobKind.LiquidPump:case ColonyJobKind.GasVent:case ColonyJobKind.LiquidVent:return 1;
                default:return 0;
            }
        }
        private double PrimaryMass(ColonyJob j)
        {
            if(j.EquipmentMass>0)return j.EquipmentMass;
            switch(j.Kind)
            {
                case ColonyJobKind.Mine:case ColonyJobKind.Repair:case ColonyJobKind.RemoveEdge:
                case ColonyJobKind.RemoveGasPipe:case ColonyJobKind.RemoveLiquidPipe:case ColonyJobKind.RemoveWire:
                case ColonyJobKind.CollectWater:case ColonyJobKind.DumpWater:case ColonyJobKind.SupplyRefinery:return 0;
                case ColonyJobKind.Wire:
                    return j.Material==SolidKind.Rock?0:EntropySimulation.WireCost(j.WireGauge,world.CellSize);
                case ColonyJobKind.GasPipe:case ColonyJobKind.LiquidPipe:return 2;
                case ColonyJobKind.GasVent:return (j.ManualControls && !j.InlineValve?0:2)+PipeMaterialNeeded(j,false);
                case ColonyJobKind.LiquidVent:return (j.ManualControls && !j.InlineValve?0:2)+PipeMaterialNeeded(j,true);
                case ColonyJobKind.GasPump:return GasPumpSpec.For(j.PumpModel).Iron+PipeMaterialNeeded(j,false);
                case ColonyJobKind.LiquidPump:return (j.SmallLiquidPump?4:10)+PipeMaterialNeeded(j,true);
                case ColonyJobKind.AlgaePlanter:return 12+PipeMaterialNeeded(j,true);
                case ColonyJobKind.RTG:return 10;
                case ColonyJobKind.Peltier:case ColonyJobKind.Battery:return 12;
                case ColonyJobKind.Scrubber:case ColonyJobKind.AmmoniaCatalyst:return 5;
                case ColonyJobKind.AirMover:case ColonyJobKind.Heater:case ColonyJobKind.Toilet:
                case ColonyJobKind.Dehumidifier:return 8;
                case ColonyJobKind.GasCanister:return 14;
                case ColonyJobKind.EnvironmentMonitor:return 3;
                case ColonyJobKind.VoltageRegulator:return 6;
                case ColonyJobKind.Hatch:return j.Airlock?30:10;
                case ColonyJobKind.Storage:case ColonyJobKind.HaberBosch:return 20;
                case ColonyJobKind.Refinery:return 30;
                case ColonyJobKind.Fabricator:return 16;
                case ColonyJobKind.ChipFabricator:return 12;
                case ColonyJobKind.SpaceSuit:case ColonyJobKind.CylinderMask:return Colonist.CylinderIronKg;
                case ColonyJobKind.GearWorkstation:return 12;
                case ColonyJobKind.FillingStation:return 6;
                case ColonyJobKind.AddCarbonate:return j.CarbonateGrams*.001;
                case ColonyJobKind.RescueRocket:return 120;
                case ColonyJobKind.Electrolyser:case ColonyJobKind.FuelCell:return 16;
                case ColonyJobKind.Ladder:return 8;
                case ColonyJobKind.Platform:return 12;
                case ColonyJobKind.StairsLeft:case ColonyJobKind.StairsRight:return 20;
                default:return j.Material==SolidKind.Insulation?80:PhysicsData.Solids[(int)j.Material].Density*world.CellVolume;
            }
        }
        private double PipeMaterialNeeded(ColonyJob job,bool liquid)
        {
            if(!world.Contains(job.X,job.Y))return 0;
            var pipes=liquid?world.LiquidPipes:world.GasPipes;
            return pipes[world.Index(job.X,job.Y)]==null?2:0;
        }
        public double WorkSeconds(ColonyJob j){return j.NeedsMining || j.Kind==ColonyJobKind.Mine?6:j.Kind==ColonyJobKind.Wall?8:3;}
        public ColonyJob At(int x,int y){return Jobs.Find(j=>!j.OnEdge && j.X==x && j.Y==y);}
        public ColonyJob LatestAt(int x,int y)=>Jobs.FindLast(j=>!j.OnEdge && j.X==x && j.Y==y);
        private static bool CanSharePlatform(ColonyJobKind kind)
        {
            return kind==ColonyJobKind.Wall || kind>=ColonyJobKind.RTG && kind!=ColonyJobKind.Repair && !IsRemoval(kind);
        }
        private static bool CanFollow(ColonyJobKind kind,ColonyJob previous)
        {
            if(previous==null || previous.Background)return true;
            int layer=UtilityLayer(kind),previousLayer=UtilityLayer(previous.Kind);
            if(layer!=previousLayer)return true;
            if(IsDelivery(kind) && previous.IsDelivery)return true;
            if(IsGearOrder(kind) && IsGearOrder(previous.Kind))return true;
            if(previous.Kind==ColonyJobKind.RemoveWire)return kind==ColonyJobKind.Wire;
            if(previous.Kind==ColonyJobKind.Platform)return CanSharePlatform(kind);
            if(previous.Kind==ColonyJobKind.RemoveEdge)return kind==ColonyJobKind.Hatch || kind==ColonyJobKind.AirMover;
            if(previous.Kind==ColonyJobKind.RemoveGasPipe)return kind==ColonyJobKind.GasPipe;
            if(previous.Kind==ColonyJobKind.RemoveLiquidPipe)return kind==ColonyJobKind.LiquidPipe;
            return previous.Kind==ColonyJobKind.Mine && kind!=ColonyJobKind.Mine && kind!=ColonyJobKind.Repair && !IsRemoval(kind);
        }
        public bool DesignateRepair(int x,int y,AirMover mover,int pipeLayer=0)
        {
            if(!world.Contains(x,y))return false;
            var job=new ColonyJob{Id=nextId,Kind=ColonyJobKind.Repair,X=x,Y=y,OnEdge=mover!=null,EdgeVertical=mover!=null && mover.Vertical,RepairPipeLayer=pipeLayer};
            var previous=job.OnEdge?EdgeAt(job.Edge):LatestAt(x,y);
            if(!TargetValid(job))return false;
            if(previous?.Background==true && previous.Kind==ColonyJobKind.Repair && previous.RepairPipeLayer==pipeLayer)
            {
                previous.Background=false;
                previous.Priority=0;
                RecheckAccessibility();
                return true;
            }
            if(previous!=null && !previous.Background)return false;
            if(previous?.Background==true)Cancel(previous);
            nextId++;Jobs.Add(job);return true;
        }
        private static bool Covers(ColonyJob j,GridEdge edge)=>j.OnEdge && !j.IsWireEdgeOrder && !j.IsPipeEdgeOrder &&
            (j.Edge.Equals(edge) || j.Airlock && new GridEdge(j.X,j.Y+1,false).Equals(edge));
        private ColonyJob LatestEdgeAt(GridEdge edge)=>Jobs.FindLast(j=>Covers(j,edge));
        public ColonyJob EdgeAt(GridEdge edge)=>Jobs.Find(j=>Covers(j,edge));
        public ColonyJob WireOrder(GridEdge edge)=>Jobs.Find(j=>j.IsWireEdgeOrder && j.Edge.Equals(edge));
        public void CancelWireOrder(GridEdge edge)=>Cancel(WireOrder(edge));
        public ColonyJob PipeOrder(GridEdge edge,bool liquid)=>Jobs.Find(j=>j.IsPipeEdgeOrder &&
            UtilityLayer(j.Kind)==(liquid?2:1) && j.Edge.Equals(edge));
        public void CancelPipeOrder(GridEdge edge,bool liquid)=>Cancel(PipeOrder(edge,liquid));
        public ColonyJob DesignatePipeSpan(GridEdge edge,bool liquid,SolidKind material,bool insulated,bool remove)
        {
            if(!edge.Valid(world) || !EntropySimulation.PipeMaterial(material))return null;
            var existing=PipeOrder(edge,liquid);
            var kind=liquid?(remove?ColonyJobKind.RemoveLiquidPipe:ColonyJobKind.LiquidPipe):
                (remove?ColonyJobKind.RemoveGasPipe:ColonyJobKind.GasPipe);
            if(existing?.Kind==kind)
            {
                if(!remove)ReviseUtilityOrder(existing,material,0,insulated);
                return existing;
            }
            Cancel(existing);
            if(remove ? !world.HasPipeSpan(edge,liquid) : world.PipeSpanMatches(edge,liquid,material,insulated))return null;
            var job=new ColonyJob{Id=nextId++,OnEdge=true,Edge=edge,Kind=kind,Material=material,
                UseRecipe=true,ExplicitPipeMaterial=!remove,PipeInsulated=insulated};
            Jobs.Add(job);
            return job;
        }
        public ColonyJob DesignateWireSpan(GridEdge edge,int gauge,SolidKind material,bool insulated,bool remove,bool highVoltage=false)
        {
            if(!edge.Valid(world) || gauge<0 || gauge>2 ||
                material!=SolidKind.Copper && material!=SolidKind.Aluminium && material!=SolidKind.Iron)return null;
            var existing=WireOrder(edge);
            var kind=remove?ColonyJobKind.RemoveWire:ColonyJobKind.Wire;
            if(existing?.Kind==kind)
            {
                if(!remove){existing.Background=false;ReviseUtilityOrder(existing,material,gauge,insulated,highVoltage);}
                return existing;
            }
            Cancel(existing);
            if(remove && !world.HasWireSpan(edge))
            {
                ForgetWireDamage(edge.X,edge.Y,true,edge.Vertical);
                return null;
            }
            var span=world.WireSpanAt(edge);
            if(!remove && span!=null && !span.Faulted && span.Gauge==gauge &&
                span.Metal.Kind==material && span.Insulated==insulated && span.Metal.HighVoltageWire==highVoltage)return null;
            var job=new ColonyJob{Id=nextId++,OnEdge=true,Edge=edge,Kind=kind,Material=material,UseRecipe=true,
                WireGauge=gauge,WireInsulated=insulated,HighVoltageWire=highVoltage};
            Jobs.Add(job);
            return job;
        }
        public string PlacementBlocker(ColonyJobKind kind,int x,int y)
        {
            if(!world.Contains(x,y))return "Outside the map";
            var job=At(x,y);
            if(job!=null)return "Existing order: "+job.Kind;
            int i=world.Index(x,y);
            if(IsGearOrder(kind))return "Choose a gear workstation.";
            if(kind==ColonyJobKind.RescueRocket)return "The rocket needs a clear 3 × 5 launch site near the top, support beneath all three tiles, and an open path to the sky.";
            if(IsNetwork(kind))return "A pipe of this type already occupies the tile";
            if(IsRemoval(kind))return "No matching "+(kind==ColonyJobKind.RemoveWire?"wire":"pipe")+" to remove";
            if(kind==ColonyJobKind.Wire && world.Wires[i])return "A wire already occupies the tile";
            var device=world.DeviceAt(x,y);
            if(device!=null)return "Occupied by "+device.Kind;
            var cell=world.Cells[i];
            if(cell.IceMass>0)return "Ice occupies the tile";
            if(cell.IsSolid || cell.LooseMaterial)return "Occupied by "+cell.Solid;
            if(world.Ladders[i] || world.Platforms[i] || world.Stairs[i]!=0)return "Occupied by a ladder, platform or stairs";
            return kind==ColonyJobKind.Mine?"Nothing here to dismantle":"Invalid placement";
        }
        public string EdgeBlocker(GridEdge edge)
        {
            if(!edge.Valid(world))return "Outside the map";
            if(EdgeAt(edge)!=null)return "An order already occupies this edge";
            if(world.EdgeBuildingAt(edge)!=null)return "A hatch or fan already occupies this edge";
            if(world.At(edge.X,edge.Y).IsSolid || world.At(edge.OtherX,edge.OtherY).IsSolid)
                return "Both sides of the edge need open space";
            return "No edge equipment to dismantle";
        }
        public bool CanDesignateEdge(ColonyJobKind kind,GridEdge edge,bool airlock=false)
        {
            var previous=LatestEdgeAt(edge);
            return (kind==ColonyJobKind.Hatch || kind==ColonyJobKind.AirMover || kind==ColonyJobKind.RemoveEdge)
                && edge.Valid(world) && CanFollow(kind,previous) &&
                (!airlock || world.AirlockSite(edge) && EdgeAt(new GridEdge(edge.X,edge.Y+1,false))==null)
                && (previous!=null && !previous.Background ||
                    TargetValid(new ColonyJob{Kind=kind,Edge=edge,OnEdge=true,Material=SolidKind.Aluminium}));
        }
        public bool CanDesignate(ColonyJobKind kind,int x,int y,SolidKind material=SolidKind.Rock,bool horizontal=false)
        {
            if(kind==ColonyJobKind.AirMover || kind==ColonyJobKind.Hatch)return CanDesignateEdge(kind,new GridEdge(x,y,!horizontal));
            if(!world.Contains(x,y) || (int)kind<0 || (int)kind>(int)ColonyJobKind.AddCarbonate || kind==ColonyJobKind.SupplyRefinery || kind==ColonyJobKind.RemoveEdge || kind==ColonyJobKind.Repair || !CanFollow(kind,LatestAt(x,y)))return false;
            if(!ValidBuildMaterial(kind,material))return false;
            if(kind==ColonyJobKind.Wire)material=SolidKind.Copper;
            else if(kind>=ColonyJobKind.RTG && !IsNetwork(kind))material=ConstructionMetal(kind);
            var job=new ColonyJob{X=x,Y=y,Kind=kind,Material=material,Horizontal=horizontal};job.NeedsMining=ConstructionNeedsExcavation(job);
            var previous=LatestAt(x,y);
            return previous!=null && !previous.Background && (UtilityLayer(previous.Kind)==0 || UtilityLayer(kind)!=0) || TargetValid(job);
        }
        public bool DesignateEdge(ColonyJobKind kind,GridEdge edge,bool airlock=false,bool manual=false)
        {
            if(!CanDesignateEdge(kind,edge,airlock))return false;
            var job=new ColonyJob{Id=nextId++,Kind=kind,UseRecipe=true,Material=ConstructionMetal(kind),OnEdge=true,Edge=edge,Horizontal=!edge.Vertical,Airlock=airlock,ManualControls=manual};
            var previous=LatestEdgeAt(edge);
            if(previous?.Background==true){Cancel(previous);previous=null;}
            job.AfterJobId=previous?.Id ?? 0;Jobs.Add(job);return true;
        }
        public const int MaxDeliveryUnits=200000; // One carry, in grams or mL.
        public static bool IsDelivery(ColonyJobKind k)=>k==ColonyJobKind.DumpWater || k==ColonyJobKind.AddCarbonate;
        public void EditDelivery(ColonyJob job,int units)
        {
            if(job==null || !job.IsDelivery || !Jobs.Contains(job) || units<1 || units>MaxDeliveryUnits)return;
            if(job.Kind==ColonyJobKind.DumpWater)job.WaterMillilitres=units;
            else job.CarbonateGrams=units;
            // A worker can already be en route, or have staged salt under the old rules.
            // Keep the part still needed. Surplus is ordinary haulable stock.
            double remaining=units*.001;
            if(job.Delivered!=null)
            {
                if(job.Delivered.Mass>remaining)Drop(Withdraw(job.Delivered,job.Delivered.Mass-remaining,job.X,job.Y));
                remaining-=job.Delivered.Mass;
            }
            var c=job.Worker;
            if(c?.Cargo!=null && c.Cargo.Mass>remaining)
            {
                if(remaining<=1e-8){Drop(c.Cargo);c.Cargo=null;}
                else Drop(Withdraw(c.Cargo,c.Cargo.Mass-remaining,c.X,c.Y));
            }
            job.Status="Amount updated";
            RecheckAccessibility();
        }
        public bool Designate(ColonyJobKind kind,int x,int y,SolidKind material=SolidKind.Rock,bool replaceUtility=false,bool buildEmptyCanister=false,int carbonateGrams=100,int waterMillilitres=200000)
        {
            if(kind==ColonyJobKind.DumpWater && (waterMillilitres<1 || waterMillilitres>MaxDeliveryUnits))return false;
            if(kind==ColonyJobKind.AddCarbonate && (carbonateGrams<1 || carbonateGrams>MaxDeliveryUnits))return false;
            if(kind==ColonyJobKind.AirMover || kind==ColonyJobKind.Hatch)return DesignateEdge(kind,new GridEdge(x,y,kind==ColonyJobKind.Hatch));
            if(!world.Contains(x,y) || (int)kind<0 || (int)kind>(int)ColonyJobKind.AddCarbonate || kind==ColonyJobKind.SupplyRefinery || kind==ColonyJobKind.RemoveEdge || kind==ColonyJobKind.Repair || !CanFollow(kind,LatestAt(x,y)))return false;
            if(!ValidBuildMaterial(kind,material))return false;
            if(kind==ColonyJobKind.Wire)material=SolidKind.Copper;
            else if(kind>=ColonyJobKind.RTG && !IsNetwork(kind))material=ConstructionMetal(kind);
            var job=new ColonyJob{Id=nextId++,X=x,Y=y,Kind=kind,Material=material,UseRecipe=true,ReplaceUtility=replaceUtility,BuildEmptyCanister=buildEmptyCanister};
            if(kind==ColonyJobKind.AddCarbonate)job.CarbonateGrams=carbonateGrams;
            if(kind==ColonyJobKind.DumpWater)job.WaterMillilitres=waterMillilitres;
            job.NeedsMining=ConstructionNeedsExcavation(job);
            var previous=LatestAt(x,y);
            if(previous?.Background==true)
            {
                if(!TargetValid(job))return false;
                Cancel(previous);
                previous=null;
            }
            if(previous!=null && UtilityLayer(previous.Kind)!=0 && UtilityLayer(kind)==0 && !TargetValid(job))return false;
            // Sibling deliveries share any prerequisite. An empty salt bin must not block water.
            if(job.IsDelivery && previous?.IsDelivery==true)
                job.AfterJobId=previous.AfterJobId;
            else if(previous!=null){job.AfterJobId=previous.Id;if(previous.Kind==ColonyJobKind.Mine)job.NeedsMining=false;job.Status="Waiting for "+previous.Kind;}
            else if(!TargetValid(job))return false;
            Jobs.Add(job);return true;
        }
        private static bool ValidBuildMaterial(ColonyJobKind kind,SolidKind material)
            =>kind==ColonyJobKind.Mine && material==SolidKind.Plastic || (IsNetwork(kind)?EntropySimulation.PipeMaterial(material):
                material==SolidKind.Rock || material==SolidKind.Aluminium ||
                material==SolidKind.Insulation || material==SolidKind.Iron);
        internal List<ColonyJob> OrdersInRectangle(int left,int bottom,int right,int top)
        {
            bool Inside(int x,int y)=>x>=left && x<=right && y>=bottom && y<=top;
            return Jobs.FindAll(job=>!job.Background && Inside(job.X,job.Y) &&
                (!job.OnEdge || Inside(job.Edge.OtherX,job.Edge.OtherY) &&
                    (!job.Airlock || Inside(job.Edge.OtherX,job.Y+1))));
        }
        internal void CancelOrders(List<ColonyJob> jobs)
        {
            for(int i=jobs.Count-1;i>=0;i--)Cancel(jobs[i]);
        }
        public void Cancel(int x,int y)
        {
            Cancel(LatestAt(x,y));
        }
        internal ColonyJob UtilityOrder(int x,int y,int layer)
            =>Jobs.FindLast(j=>!j.OnEdge && j.X==x && j.Y==y && UtilityLayer(j.Kind)==layer);

        internal bool ReviseUtilityOrder(ColonyJob job,SolidKind material,int gauge,bool insulated,bool highVoltage=false)
        {
            bool wire=job.Kind==ColonyJobKind.Wire;
            if(job.Material==material && (wire?job.WireGauge==gauge && job.WireInsulated==insulated && job.HighVoltageWire==highVoltage:job.PipeInsulated==insulated))return false;
            if(job.Worker!=null)Release(job.Worker);
            if(job.Delivered!=null)RecoverParts(job.Delivered);
            job.Delivered=null;
            job.WorkDone=0;
            job.Status="Queued";
            job.Material=material;
            if(wire){job.WireGauge=gauge;job.WireInsulated=insulated;job.HighVoltageWire=highVoltage;}
            else {job.PipeInsulated=insulated;job.ExplicitPipeMaterial=true;}
            return true;
        }

        internal void CancelUtilityOrder(int x,int y,int layer)
        {
            ColonyJob job;
            while((job=UtilityOrder(x,y,layer))!=null)Cancel(job);
        }

        public void CancelEdge(GridEdge edge){Cancel(LatestEdgeAt(edge));}
        private void Cancel(ColonyJob j)
        {
            if(j==null)return;
            if(j.Worker!=null)Release(j.Worker);
            if(j.Delivered!=null){if(j.Delivered.Equipment==DeviceKind.None)RecoverParts(j.Delivered);else Drop(j.Delivered);}
            Jobs.Remove(j);
            foreach(var successor in Jobs)if(successor.AfterJobId==j.Id)successor.AfterJobId=j.AfterJobId;
        }
        public static bool IsNetwork(ColonyJobKind k){return k==ColonyJobKind.GasPipe || k==ColonyJobKind.LiquidPipe;}
        public static bool IsRemoval(ColonyJobKind k){return k==ColonyJobKind.RemoveGasPipe || k==ColonyJobKind.RemoveLiquidPipe || k==ColonyJobKind.RemoveWire;}
        internal static int UtilityLayer(ColonyJobKind kind)
        {
            switch(kind)
            {
                case ColonyJobKind.GasPipe:case ColonyJobKind.RemoveGasPipe:return 1;
                case ColonyJobKind.LiquidPipe:case ColonyJobKind.RemoveLiquidPipe:return 2;
                case ColonyJobKind.Wire:case ColonyJobKind.RemoveWire:return 3;
                default:return 0;
            }
        }
        public static bool IsLifeSupport(ColonyJobKind kind){return kind==ColonyJobKind.FillingStation || kind==ColonyJobKind.GearWorkstation || kind==ColonyJobKind.RescueRocket || kind==ColonyJobKind.Storage || kind==ColonyJobKind.Toilet || kind==ColonyJobKind.AlgaePlanter;}
        public static bool IsIndustry(ColonyJobKind k){return k>=ColonyJobKind.Refinery && k<=ColonyJobKind.LiquidVent || k==ColonyJobKind.HaberBosch || k==ColonyJobKind.AmmoniaCatalyst || k==ColonyJobKind.VoltageRegulator || k==ColonyJobKind.GasCanister || k==ColonyJobKind.Fabricator || k==ColonyJobKind.ChipFabricator;}
        public static bool IsWaterOrder(ColonyJobKind kind)=>kind==ColonyJobKind.CollectWater || kind==ColonyJobKind.DumpWater;
        private bool AvoidTarget(ColonyJob j){return j.Kind!=ColonyJobKind.SupplyRefinery && j.Kind!=ColonyJobKind.Repair && !IsWaterOrder(j.Kind) && !j.IsDelivery && !j.OnEdge && !IsGearOrder(j.Kind) && UtilityLayer(j.Kind)==0 && (j.Kind==ColonyJobKind.Wall || j.Kind>=ColonyJobKind.RTG);}
        private bool ConstructionNeedsExcavation(ColonyJob job)
        {
            if(job.OnEdge || job.Background || IsGearOrder(job.Kind) || IsWaterOrder(job.Kind) ||
                UtilityLayer(job.Kind)!=0 || job.Kind==ColonyJobKind.Mine || job.Kind==ColonyJobKind.Repair ||
                job.Kind==ColonyJobKind.AddCarbonate || job.Kind==ColonyJobKind.RescueRocket || job.Kind==ColonyJobKind.SupplyRefinery ||
                world.DeviceAt(job.X,job.Y)!=null)return false;
            var cell=world.At(job.X,job.Y);
            if(cell.IsSolid)return EntropySimulation.ExcavatableMaterial(cell);
            // Passable buildings can stand over loose rock. A wall or thermal
            // block replaces the cell, so recover any mineral material first.
            bool replacesCell=job.Kind==ColonyJobKind.Wall || job.Kind==ColonyJobKind.RTG ||
                job.Kind==ColonyJobKind.Peltier;
            // Clear deposits that occupy the footprint. A cleared site
            // tolerates small amounts that re-form while supplies are in transit.
            double obstructingVolume=(job.ExcavatedSite?.01:.001)*world.CellVolume;
            bool looseRock=cell.Solid==SolidKind.Rock || PhysicsData.IsOre(cell.Solid);
            if(cell.LooseMaterial && cell.SolidMass>0 &&
                (replacesCell || cell.MineralVolume>=obstructingVolume &&
                    (!looseRock || cell.MeltFraction>0)))return true;
            double settledIce=(cell.IceMass-cell.SnowMass)/PhysicsData.IceDensity;
            return settledIce>=obstructingVolume ||
                cell.CarbonateVolume>=obstructingVolume &&
                world.CarbonateSpaceBelow(world.Index(job.X,job.Y),out _)<=1e-8*world.CellVolume;
        }
        internal bool AirTrapped(ColonyJob j)
        {
            if(j.AfterJobId!=0 || j.NeedsMining || j.OnEdge ||
                (j.Kind!=ColonyJobKind.Wall && j.Kind!=ColonyJobKind.RTG && j.Kind!=ColonyJobKind.Peltier))return false;
            var cell=world.At(j.X,j.Y);
            return !cell.IsSolid && cell.GasMass>0 && cell.GasVolume(world.CellVolume)>world.CellVolume*.05 &&
                !SiteReady(j);
        }

        private bool SiteReady(ColonyJob j)
        {
            if(j.Kind==ColonyJobKind.DumpWater)
            {
                var room=world.At(j.X,j.Y);
                return room.WaterCapacity(world.CellVolume)-room.LiquidMass>1e-8;
            }
            if(j.Kind==ColonyJobKind.AddCarbonate)
            {
                double kg=(j.Delivered?.Mass??0)+(j.Worker?.Cargo?.Mass??0);
                return world.SpaceForCarbonate(world.Index(j.X,j.Y),Math.Max(1e-8,kg),false);
            }
            if(j.Kind==ColonyJobKind.Wire && world.WireAssemblyTooHot(j.Delivered))
                return false;
            if(IsGearOrder(j.Kind) || j.OnEdge || ColonyWork.IsNetwork(j.Kind) || ColonyWork.IsRemoval(j.Kind) || j.Kind==ColonyJobKind.Mine || j.Kind==ColonyJobKind.Wire)return true;
            var cell=world.At(j.X,j.Y);
            if(j.NeedsMining)return cell.MeltFraction<=0;
            if(j.Kind!=ColonyJobKind.Wall && j.Kind!=ColonyJobKind.RTG && j.Kind!=ColonyJobKind.Peltier)return true;
            return cell.TotalMass<=0 || world.BuildDisplacementTarget(j.X,j.Y)>=0;
        }
        private bool TargetValid(ColonyJob j)
        {
            if(j.Kind==ColonyJobKind.SupplyRefinery)return ActiveSupplyMachine(world.DeviceAt(j.X,j.Y));
            if(j.Kind==ColonyJobKind.AddCarbonate)return !world.At(j.X,j.Y).IsSolid;
            if(IsGearOrder(j.Kind))return world.DeviceAt(j.X,j.Y) is SimulationDevice bench &&
                bench.Kind==DeviceKind.GearWorkstation && bench.Integrity>0;
            if(j.Kind==ColonyJobKind.RescueRocket)return world.RocketSite(j.X,j.Y) &&
                !Jobs.Exists(other=>other.Kind==ColonyJobKind.RescueRocket && other!=j &&
                    Math.Abs(other.X-j.X)<EntropySimulation.RocketWidth && Math.Abs(other.Y-j.Y)<EntropySimulation.RocketHeight);
            if(j.Kind==ColonyJobKind.Repair)
            {
                if(j.OnEdge)return world.EdgeBuildingAt(j.Edge)?.Integrity<1;
                if(j.RepairPipeLayer!=0)return world.RupturedPipeAt(world.Index(j.X,j.Y),j.RepairPipeLayer==2);
                var device=world.DeviceAt(j.X,j.Y);
                return device!=null && !device.ThermallyDestroyed && device.Integrity<1;
            }
            if(j.IsPipeEdgeOrder)return j.Edge.Valid(world) &&
                (IsNetwork(j.Kind) || world.HasPipeSpan(j.Edge,UtilityLayer(j.Kind)==2));
            if(j.Background && j.Kind==ColonyJobKind.Wire && !damagedWiring.ContainsKey(RepairSite(j)))return false;
            if(j.IsWireEdgeOrder)return j.Edge.Valid(world) && (j.Kind==ColonyJobKind.Wire || world.HasWireSpan(j.Edge));
            if(j.OnEdge)return (!j.Airlock || world.AirlockSite(j.Edge)) && j.Edge.Valid(world) && (j.Kind==ColonyJobKind.RemoveEdge?world.EdgeBuildingAt(j.Edge)!=null:world.EdgeBuildingAt(j.Edge)==null && (j.Kind==ColonyJobKind.Hatch || !world.At(j.X,j.Y).IsSolid && !world.At(j.Edge.OtherX,j.Edge.OtherY).IsSolid));
            int pipeIndex=world.Index(j.X,j.Y);
            if(IsNetwork(j.Kind))
            {
                var pipe=(j.Kind==ColonyJobKind.GasPipe?world.GasPipes:world.LiquidPipes)[pipeIndex];
                return pipe==null || pipe.Decommissioned || j.ReplaceUtility;
            }
            if(IsWaterOrder(j.Kind))
                return !world.Cells[pipeIndex].IsSolid &&
                    (j.Kind!=ColonyJobKind.CollectWater || world.Cells[pipeIndex].BulkWater>1e-8);
            if(j.Kind==ColonyJobKind.RemoveWire)return world.Wires[pipeIndex];
            if(IsRemoval(j.Kind))return (j.Kind==ColonyJobKind.RemoveGasPipe?world.GasPipes:world.LiquidPipes)[pipeIndex]!=null;
            if(j.Kind==ColonyJobKind.Mine && j.Material==SolidKind.Plastic)
                return EntropySimulation.PlasticDeposit(world.Cells[pipeIndex]) && world.Cells[pipeIndex].MeltFraction==0;
            if(j.Kind==ColonyJobKind.Mine && (world.GasPipes[pipeIndex]!=null || world.LiquidPipes[pipeIndex]!=null))return true;
            var rocket=world.RocketAt(j.X,j.Y);
            if(rocket!=null && (rocket.X!=j.X || rocket.Y!=j.Y))return false;
            if(j.NeedsMining)return ConstructionNeedsExcavation(j);
            if(j.Kind==ColonyJobKind.Wire)return !world.Wires[world.Index(j.X,j.Y)] || j.ReplaceUtility;
            if(j.Kind==ColonyJobKind.Mine && world.Wires[world.Index(j.X,j.Y)])return true;
            if(j.Kind==ColonyJobKind.Mine && (world.DeviceAt(j.X,j.Y)!=null))return true;
            if(world.DeviceAt(j.X,j.Y)!=null)return false;
            CellState c=world.At(j.X,j.Y);int i=world.Index(j.X,j.Y);
            if(j.Kind==ColonyJobKind.Mine)return world.DeviceAt(j.X,j.Y)==null && (EntropySimulation.ExcavatableMaterial(c) && c.MeltFraction==0 || world.Ladders[i] || world.Platforms[i] || world.Stairs[i]!=0);
            return !c.IsSolid && !world.Ladders[i] && (!world.Platforms[i] || CanSharePlatform(j.Kind)) && world.Stairs[i]==0;
        }
        public static bool InReach(EntropySimulation w,int x,int y,int tx,int ty)
        {
            if(Math.Abs(tx-x)>3 || ty<y-3 || ty>y+4)return false;
            return true;
        }
        private static bool InBuildSpace(int x,int y,int tx,int ty,bool rocket)
            =>rocket?Math.Abs(x-tx)<=1 && y+1>=ty && y<ty+EntropySimulation.RocketHeight:
                x==tx && (y==ty || y+1==ty);
        private bool Stand(Colonist c,int tx,int ty,int[] distances,out int sx,out int sy,bool avoidTarget,
            int priority=0,double workSeconds=0,bool rocket=false,ColonyJob excavation=null)
        {
            sx=sy=-1;double best=double.PositiveInfinity;
            for(int y=Math.Max(0,ty-4);y<=Math.Min(world.Height-2,ty+3);y++)for(int x=Math.Max(0,tx-3);x<=Math.Min(world.Width-1,tx+3);x++)
            {
                if(UnsafeExcavationStance(excavation,x,y) || distances[world.Index(x,y)]<0 || !c.CanWork(world,priority) || !c.AcceptWorkPosition(world,x,y,priority) ||
                    c.RouteExceedsBudget(world,x,y,priority,workSeconds))continue;
                double d=c.RouteCost(world,x,y);
                if(world.Colonists.Exists(p=>p!=c && (p.X==x && Math.Abs(p.Y-y)<2 || p.HasOrder && p.TargetX==x && Math.Abs(p.TargetY-y)<2)))d+=1000;
                if(d>=best || !InReach(world,x,y,tx,ty) || avoidTarget && InBuildSpace(x,y,tx,ty,rocket))continue;
                best=d;sx=x;sy=y;
            }
            return sx>=0;
        }
        internal bool UnsafeExcavationStance(ColonyJob job,int x,int y)
        {
            if(job==null || job.Priority==2 || job.OnEdge || !(job.Kind==ColonyJobKind.Mine || job.NeedsMining) ||
                job.X!=x || job.Y!=y-1 || Colonist.SupportedIndependentlyOfFloor(world,x,y))return false;
            var floor=world.At(job.X,job.Y);
            // A platform on a solid block is retained when the block is
            // excavated. Mining a standalone platform removes that support.
            int index=world.Index(job.X,job.Y);
            if(world.Platforms[index] && (floor.IsSolid || floor.LooseMaterial || world.DeviceAt(job.X,job.Y)!=null))
                return false;
            return true;
        }
        private void Go(Colonist c,int x,int y,string goal)
        {
            if(c.X==x && c.Y==y)return;
            c.TargetX=x;c.TargetY=y;c.HasOrder=true;c.AutomaticOrder=false;c.Goal=goal;c.OrderStatus="Moving to job";
        }
        private MaterialStack Withdraw(MaterialStack source,double amount,int x,int y)
        {
            amount=Math.Min(source.Mass,amount);double fraction=amount/source.Mass;
            var stack=new MaterialStack{PackedDevice=source.PackedDevice==null?null:source.PackedDevice.Copy(),PackedMover=source.PackedMover==null?null:source.PackedMover.Copy(),BodyKind=source.BodyKind,Vertical=source.Vertical,Kind=source.Kind,X=source.X,Y=source.Y,Mass=amount,OreGrade=source.OreGrade,Minerals=source.Minerals,InsulationMinerals=source.InsulationMinerals,CopperParts=source.CopperParts*fraction,SilicaParts=source.SilicaParts*fraction,ChipParts=source.ChipParts*fraction,PlasticParts=source.PlasticParts*fraction,Equipment=source.Equipment,Energy=source.Energy*fraction,WaterNitrogen=source.WaterNitrogen*fraction,WaterAmmonia=source.WaterAmmonia*fraction,WaterCarbonate=source.WaterCarbonate*fraction,WaterCO2=source.WaterCO2*fraction,SuitOxygen=source.SuitOxygen*fraction,SuitOxygenEnergy=source.SuitOxygenEnergy*fraction};
            if(source.CylinderExtras!=null){
                stack.CylinderExtras=new double[PhysicsData.GasCount];
                for(int g=1;g<PhysicsData.GasCount;g++){
                    stack.CylinderExtras[g]=fraction*source.CylinderExtras[g];
                    source.CylinderExtras[g]-=stack.CylinderExtras[g];
                }
            }
            source.SuitOxygen-=stack.SuitOxygen;source.SuitOxygenEnergy-=stack.SuitOxygenEnergy;
            source.PlasticParts-=stack.PlasticParts;source.Mass-=amount;source.Energy-=stack.Energy;source.WaterNitrogen-=stack.WaterNitrogen;source.WaterAmmonia-=stack.WaterAmmonia;source.WaterCarbonate-=stack.WaterCarbonate;source.WaterCO2-=stack.WaterCO2;stack.MoveTo(world,x,y);return stack;
        }
        private static void Merge(MaterialStack into,MaterialStack from){into.Minerals=RockComposition.Mix(into.Minerals,into.Mass,from.Minerals,from.Mass);into.OreGrade=(into.OreGrade*into.Mass+from.OreGrade*from.Mass)/(into.Mass+from.Mass);into.Mass+=from.Mass;into.Energy+=from.Energy;into.WaterNitrogen+=from.WaterNitrogen;into.WaterAmmonia+=from.WaterAmmonia;into.WaterCarbonate+=from.WaterCarbonate;into.WaterCO2+=from.WaterCO2;}
        internal void RecoverParts(MaterialStack stack,bool wire=false,bool thermal=false)
        {
            double originalMass=stack.Mass,originalEnergy=stack.Energy;
            void Release(MaterialStack material)
            {
                if(thermal)world.ReleaseHotMaterial(material);
                else Drop(material);
            }
            void Separate(SolidKind material,double mass,RockComposition minerals=default)
            {
                if(mass<=0)return;
                double fraction=mass/originalMass;
                if(wire)
                {
                    double component=mass*PhysicsData.Solids[(int)material].HeatCapacity;
                    double conductor=(originalMass-stack.PlasticParts)*PhysicsData.Solids[(int)stack.Kind].HeatCapacity;
                    fraction=component/(conductor+component);
                }
                double energy=originalEnergy*fraction;
                stack.Mass-=mass;stack.Energy-=energy;
                Release(new MaterialStack{Kind=material,Mass=mass,Energy=energy,X=stack.X,Y=stack.Y,Minerals=minerals,OreGrade=minerals.Grade});
            }
            Separate(SolidKind.Copper,stack.CopperParts);
            Separate(SolidKind.Rock,stack.SilicaParts,stack.InsulationMinerals);
            Separate(SolidKind.Chip,stack.ChipParts);
            Separate(SolidKind.Plastic,stack.PlasticParts);
            stack.CopperParts=stack.SilicaParts=stack.ChipParts=stack.PlasticParts=0;stack.InsulationMinerals=default;
            if(stack.Kind==SolidKind.HeatResistantAlloy)stack.Kind=SolidKind.Iron;
            Release(stack);
        }
        private static readonly string[] OreNames={"Aluminium","Iron","Copper","Uranium"};
        private static double MetalShare(RockComposition rock,int metal)
            =>metal==0?rock.Alumina:metal==1?rock.IronOxide:metal==2?rock.CopperOxide:rock.UraniumOxide;

        internal static int OreBin(RockComposition rock)
        {
            if(rock.Grade<=0)return 0;
            int primary=0;
            for(int g=1;g<4;g++)if(MetalShare(rock,g)>MetalShare(rock,primary))primary=g;
            int grade=Math.Min(6,(int)(MetalShare(rock,primary)/.15));
            int key=(primary+1)*10+grade;
            for(int g=0;g<4;g++)
                if(g!=primary)key=key*10+Math.Min(9,(int)(MetalShare(rock,g)/.10));
            return key;
        }

        internal static string OreBinName(int key)
        {
            if(key==0)return "Rock (0% metal)";
            int header=key/1000,primary=header/10-1,grade=header%10;
            string name=$"{OreNames[primary]} ore ({grade*15}–{Math.Min(100,(grade+1)*15)}%)";
            int place=100;
            for(int g=0;g<4;g++)
            {
                if(g==primary)continue;
                int secondary=key/place%10;
                if(secondary>0)name+=$", {OreNames[g].ToLowerInvariant()} {secondary*10}–{(secondary+1)*10}%";
                place/=10;
            }
            return name;
        }

        private static int SupplyGrade(MaterialStack stack)=>stack.Kind==SolidKind.Rock || stack.Kind==SolidKind.MixedRock
            ?(int)Math.Ceiling(stack.Minerals.Grade*20):0;
        static bool FractionalControllers(double units)=>Math.Abs(units-Math.Round(units))>1e-9;
        public void Drop(MaterialStack stack)
        {
            if(stack==null || stack.Mass<=1e-9)return;
            if(stack.Kind==SolidKind.Chip && stack.Equipment==DeviceKind.None && FractionalControllers(stack.Mass))
            {
                // Old fabricators produced fractional bulk inventory. Recover
                // the original materials from the unfinished part of the pile.
                double fraction=(stack.Mass-Math.Floor(stack.Mass))/stack.Mass;
                double residue=stack.Mass*fraction;
                double heat=stack.Energy*fraction;
                stack.Mass-=residue;stack.Energy-=heat;
                double heatCapacity=0;
                foreach(var material in EntropySimulation.ChipFeedMaterials)
                    heatCapacity+=EntropySimulation.ChipFeedShare(material)*PhysicsData.Solids[(int)material].HeatCapacity;
                foreach(var material in EntropySimulation.ChipFeedMaterials)
                {
                    double share=EntropySimulation.ChipFeedShare(material);
                    double energy=heat*share*PhysicsData.Solids[(int)material].HeatCapacity/heatCapacity;
                    Drop(new MaterialStack{Kind=material,Mass=residue*share,Energy=energy,X=stack.X,Y=stack.Y});
                }
                if(stack.Mass==0)return;
            }
            if(stack.Kind==SolidKind.MixedRock)stack.Kind=SolidKind.Rock;
            MaterialStack old=Piles.Find(p=>p.X==stack.X && p.Y==stack.Y && p.Kind==stack.Kind && p.Equipment==stack.Equipment && (stack.Kind==SolidKind.Rock?OreBin(stack.Minerals)==OreBin(p.Minerals):
                !PhysicsData.IsOre(stack.Kind) || (int)(stack.OreGrade*5)==(int)(p.OreGrade*5)) && !IsBreathingGear(p.Equipment) && p.PackedDevice==null && stack.PackedDevice==null && p.PackedMover==null && stack.PackedMover==null);
            if(old==null)Piles.Add(stack);else Merge(old,stack);
        }
        public void Release(Colonist c)
        {
            ColonyJob j=Jobs.Find(a=>a.Id==c.WorkJobId);if(j!=null && j.Worker==c){j.Worker=null;j.Status="Queued";}
            if(c.WorkJobId!=0 && !c.AutomaticOrder && !c.InterruptWork){c.HasOrder=false;c.Goal="Idle";}
            c.WorkJobId=0;c.InterruptWork=false;
            if(c.Cargo!=null){Drop(c.Cargo);c.Cargo=null;}
        }
        private bool Ready(Colonist c,int priority)
        {return (priority==2 || !c.NeedsBusy) && Colonist.Fits(world,c.X,c.Y) && Colonist.Supported(world,c.X,c.Y) && c.CanWork(world,priority) && (priority==2 || c.BodyWater>=19.8 && !c.IsDrinking && !(c.HasOrder && c.AutomaticOrder));}
        public void RecheckAccessibility()
        {
            foreach(var colonist in world.Colonists)colonist.WorkThinkTimer=0;
        }
        public void Tick(double dt)
        {
            for(int i=Jobs.Count-1;i>=0;i--)
            {
                var job=Jobs[i];
                if(job.AfterJobId==0)
                {
                    bool excavate=ConstructionNeedsExcavation(job);
                    if(job.NeedsMining!=excavate){job.NeedsMining=excavate;job.WorkDone=0;RecheckAccessibility();}
                }
                if(job.Kind==ColonyJobKind.Wire && world.WireAssemblyTooHot(job.Delivered))
                {
                    world.CoolWireAssembly(job,dt);
                    if(world.WireAssemblyTooHot(job.Delivered))job.Status="Waiting for wire materials to cool";
                }
                if(job.Background && !TargetValid(job) || job.Kind==ColonyJobKind.CollectWater && job.Worker==null && world.At(job.X,job.Y).BulkWater<=1e-8)
                    Cancel(job);
            }
            QueueSafeWireRepairs();
            // Reuse the current reachability map while evaluating jobs with the same priority and gear.
            foreach(Colonist c in world.Colonists)
            {
                plannedDistances=null;
                if(c.InterruptWork)Release(c);
                ColonyJob job=Jobs.Find(j=>j.Id==c.WorkJobId);
                if(!Ready(c,job?.Priority??2) || c.WorkJobId!=0 && (job==null || job.Worker!=c)) {Release(c);continue;}
                bool storageHaul=job==null && (c.Goal=="Collecting mined material" || c.Goal=="Hauling to storage");
                if(job==null && c.HasOrder && !storageHaul && !c.AutomaticOrder)continue;

                c.WorkThinkTimer-=dt;
                if(c.WorkThinkTimer<=0)
                {
                    c.WorkThinkTimer=.35;
                    var cargo=c.Cargo;
                    if(job!=null)c.Cargo=null;
                    int current=job!=null?DispatchPriority(job):!c.HasOrder?0:storageHaul?15:40;
                    var next=FindWork(c,current,out bool haul);
                    c.Cargo=cargo;
                    if(next!=null)
                    {
                        if(job!=null || cargo!=null && next.Kind!=ColonyJobKind.SupplyRefinery && !Matches(cargo,next))Release(c);
                        c.HasOrder=c.AutomaticOrder=false;
                        job=next;job.Worker=c;c.WorkJobId=job.Id;
                    }
                    else if(haul)
                    {
                        if(job!=null)Release(c);
                        HaulToStorage(c,c.NavigationDistances(world),true);
                        continue;
                    }
                    else if(job==null && c.Cargo!=null && !storageHaul && !c.HasOrder)
                    {Drop(c.Cargo);c.Cargo=null;}
                }
                if(job!=null && (job.Kind==ColonyJobKind.Repair || job.Background && job.Kind==ColonyJobKind.Wire) && !RepairIsSafe(job))
                {
                    Release(c);job.WorkDone=0;job.Status="Waiting for safe repair conditions";
                    continue;
                }
                if(job==null || c.HasOrder)continue;
                if(!TargetValid(job))
                {
                    Release(c);job.Status="Target blocked";continue;
                }
                if(!SiteReady(job))
                {
                    Release(c);
                    job.Status=AirTrapped(job)?"Trapped air · open an adjacent tile":job.IsDelivery?"Waiting for space to pour":world.WireAssemblyTooHot(job.Delivered)?"Waiting for wire materials to cool":"Waiting for a clear work site";
                    continue;
                }
                if(job.Kind==ColonyJobKind.SupplyRefinery)
                {
                    SupplyRefinery(c,job);
                    continue;
                }
                if(job.IsDelivery)
                {
                    if(DeliveryStep(c,job,dt))CompleteJob(c,job);
                    continue;
                }
                if(job.Kind==ColonyJobKind.CollectWater)
                {
                    if(CollectWaterStep(c,job,dt))
                    {
                        if(!job.CollectOnce && world.At(job.X,job.Y).BulkWater>1e-8)
                        {
                            job.WorkDone=0;job.Worker=null;job.Status="Queued for another batch";
                            c.WorkJobId=0;c.WorkThinkTimer=0;
                        }
                        else CompleteJob(c,job);
                    }
                    continue;
                }
                if(job.NeedsMining)
                {
                    if(UnsafeExcavationStance(job,c.X,c.Y) || !InReach(world,c.X,c.Y,job.X,job.Y))
                    {RouteTo(c,job.X,job.Y,false,"Going to excavate");continue;}
                    c.Goal="Excavating build site";job.Status=c.Name+": mining before building";
                    job.WorkDone+=dt*2*c.Performance;
                    if(job.WorkDone>=6 && world.MineForJob(job,c.X,c.Y))
                    {
                        job.NeedsMining=ConstructionNeedsExcavation(job);
                        if(!job.NeedsMining)job.ExcavatedSite=true;
                        job.WorkDone=0;RecheckAccessibility();
                    }
                    continue;
                }
                bool avoid=AvoidTarget(job);
                if(job.Kind!=ColonyJobKind.Mine && RequiredMass(job)>0 && (job.Delivered==null || job.Delivered.Mass<RequiredMass(job)-1e-8))
                {
                    if(c.Cargo!=null && !Matches(c.Cargo,job)){Drop(c.Cargo);c.Cargo=null;}
                    var cargo=c.Cargo;
                    double toFill=cargo==null?double.PositiveInfinity:
                        cargo.Equipment!=DeviceKind.None?0:Math.Min(200,MissingAmount(job,cargo))-cargo.Mass;
                    if(toFill>1e-8 && (cargo==null || c.Goal.StartsWith("Collecting ",StringComparison.Ordinal)))
                    {
                        var distances=c.NavigationDistances(world,job.Priority);
                        var source=ConstructionSource(c,job,distances,out int bx,out int by);
                        if(source!=null)
                        {
                            if(c.X!=bx || c.Y!=by)
                            {
                                bool packed=source.Equipment!=DeviceKind.None;
                                Go(c,bx,by,packed?"Retrieving packed equipment":"Collecting "+source.Kind);
                                job.Status=c.Goal;
                                if(!packed)CollectAlongRoute(c,job);
                                continue;
                            }
                            PickUpConstruction(c,job,source);
                            c.Goal=c.Cargo.Equipment==DeviceKind.None &&
                                c.Cargo.Mass+1e-8<Math.Min(200,MissingAmount(job,c.Cargo))
                                ? "Collecting "+source.Kind : "Delivering "+SupplyLabel(job);
                            continue;
                        }
                    }
                    if(c.Cargo==null || toFill>1e-8 && c.Goal.StartsWith("Collecting ",StringComparison.Ordinal))
                    {Release(c);job.Status="Waiting for a full load: "+MissingSupplies(job);continue;}
                    if(!InReach(world,c.X,c.Y,job.X,job.Y) || !c.AcceptWorkPosition(world,c.X,c.Y,job.Priority))
                    {RouteTo(c,job.X,job.Y,avoid,"Delivering "+SupplyLabel(job));continue;}
                    DeliverFromLoad(c,job);
                    DeliverSurplusNearby(c,job);
                    job.Status="Supplies delivered";
                    if(job.Delivered.Mass<RequiredMass(job)-1e-8)continue;
                    if(world.WireAssemblyTooHot(job.Delivered))
                    {job.Status="Waiting for wire materials to cool";continue;}
                }
                if(UnsafeExcavationStance(job,c.X,c.Y) || !InReach(world,c.X,c.Y,job.X,job.Y) || !c.AcceptWorkPosition(world,c.X,c.Y,job.Priority) ||
                    avoid && InBuildSpace(c.X,c.Y,job.X,job.Y,job.Kind==ColonyJobKind.RescueRocket))
                {RouteTo(c,job.X,job.Y,avoid,"Going to "+job.Kind);continue;}
                if(avoid && !ClearOfPeople(job))
                {job.Status="Waiting for colonist to move";continue;}
                c.Goal=job.Kind==ColonyJobKind.Repair?"Repairing equipment":job.Recycle?"Recycling":job.Kind==ColonyJobKind.Mine || job.Kind==ColonyJobKind.RemoveEdge?"Mining / packing":"Building "+job.Kind;job.Status=c.Name+": "+c.Goal;
                job.WorkDone=Math.Min(WorkSeconds(job),job.WorkDone+dt*2*c.Performance);
                if(job.WorkDone<WorkSeconds(job))continue;
                bool complete=job.Kind==ColonyJobKind.Repair?world.RepairEquipment(job.X,job.Y,job.OnEdge?world.EdgeBuildingAt(job.Edge):null,job.RepairPipeLayer):job.Kind==ColonyJobKind.Mine || job.Kind==ColonyJobKind.RemoveEdge?world.MineForJob(job,c.X,c.Y):world.BuildForJob(job);
                if(job.Kind==ColonyJobKind.Repair || job.Background && job.Kind==ColonyJobKind.Wire)
                {
                    repairDelays[RepairSite(job)]=world.Time+60;
                    if(!complete){Release(c);job.WorkDone=0;job.Status="Repair failed. Retrying later";continue;}
                }
                if(!complete){job.Status="Needs adjacent gas space / clear target";continue;}
                CompleteJob(c,job);
            }
        }
        // Dispatch uses tenths of the displayed priority, leaving the integer
        // job priority available for navigation risk and emergency exemptions.
        private static readonly int[] WorkPriorities={50,40,35,30,25,20,17,15,10};
        internal int DispatchPriority(ColonyJob job)
        {
            if(job.Kind==ColonyJobKind.Repair && (job.Background || job.Priority==0) ||
                job.Background && job.Kind==ColonyJobKind.Wire)return 35;
            if(!job.Background)return 10*(job.Priority+3);
            return SupplyPriority(world.DeviceAt(job.X,job.Y),out _);
        }

        private ColonyJob FindWork(Colonist c,int above,out bool haul)
        {
            haul=false;
            foreach(int rank in WorkPriorities)
            {
                if(rank<=above)break;
                ColonyJob next;
                switch(rank)
                {
                    case 35:next=FindForeground(c,0,rank)??(Ready(c,0)?FindBackgroundRepair(c):null);break;
                    case 25:case 17:next=Ready(c,0)?FindMachineSupply(c,rank):null;break;
                    case 15:
                        haul=(c.Cargo!=null || Piles.Count>0) && Ready(c,0) &&
                            world.Devices.Exists(device=>device.Kind==DeviceKind.StarterStore) &&
                            HaulToStorage(c,c.NavigationDistances(world),false);
                        if(haul)return null;
                        continue;
                    default:next=FindForeground(c,rank/10-3,rank);break;
                }
                if(next!=null)return next;
            }
            return null;
        }

        private ColonyJob FindForeground(Colonist c,int priority,int rank)
        {
            if(!Ready(c,priority))return null;
            foreach(var candidate in Jobs)
            {
                if(candidate.Background || candidate.Worker!=null || candidate.Priority!=priority || DispatchPriority(candidate)!=rank)continue;
                if(candidate.AfterJobId!=0){candidate.Status="Waiting for removal";continue;}
                if(candidate.Kind==ColonyJobKind.Repair && !RepairIsSafe(candidate))
                {candidate.Status="Waiting to retry repair";continue;}
                if(!TargetValid(candidate)){candidate.Status="Target changed / cancel job";continue;}
                if(!SiteReady(candidate))
                {
                    candidate.Status=AirTrapped(candidate)?"Trapped air · open an adjacent tile":candidate.IsDelivery?"Waiting for space to pour":world.WireAssemblyTooHot(candidate.Delivered)?
                        "Waiting for wire materials to cool":"Waiting for a clear work site";
                    continue;
                }
                if(candidate.IsDelivery && candidate.Delivered==null && !Piles.Exists(p=>DeliverySource(candidate,p)))
                {candidate.Status=WaitingForStock(candidate);continue;}
                if(PlanJobProtection(c,candidate))return candidate;
            }
            return null;
        }

        private const double LowOreStockKg=20, OreDeliveryKg=100;
        private static bool ActiveRefinery(SimulationDevice d)
            =>d?.Kind==DeviceKind.Refinery && d.Enabled && d.Integrity>0 && d.ProcessingRate>0;
        private static bool InFeedRange(SimulationDevice d,MaterialStack pile)
            =>Math.Abs(d.X-pile.X)<=3 && Math.Abs(d.Y-pile.Y)<=3;
        private static bool UsableOre(SimulationDevice d,MaterialStack pile)
            =>EntropySimulation.IsRefineryFeed(d,pile) && EntropySimulation.StackTemperature(pile)<=1000;

        public double RefineryStock(SimulationDevice refinery)
        {
            double mass=0;
            foreach(var pile in Piles)
                if(InFeedRange(refinery,pile) && UsableOre(refinery,pile))mass+=pile.Mass;
            return mass;
        }

        private MaterialStack FindOreSource(Colonist c,SimulationDevice refinery,int[] distances,out int sx,out int sy,out double amount)
        {
            MaterialStack source=null;
            sx=sy=-1;
            amount=0;
            int best=int.MaxValue;
            foreach(var pile in Piles)
            {
                if(InFeedRange(refinery,pile) || !UsableOre(refinery,pile) ||
                    !Stand(c,pile.X,pile.Y,distances,out int x,out int y,false,0))continue;
                int distance=distances[world.Index(x,y)];
                if(distance>=best)continue;
                double available=Math.Min(pile.Mass,OreDeliveryKg);
                foreach(var other in world.Devices)
                    if(other!=refinery && ActiveRefinery(other) && InFeedRange(other,pile) && UsableOre(other,pile))
                        available=Math.Min(available,RefineryStock(other)-LowOreStockKg);
                if(available<=1e-8)continue;
                best=distance;source=pile;sx=x;sy=y;amount=available;
            }
            return source;
        }

        private readonly Dictionary<int,double> repairDelays=new Dictionary<int,double>();
        private readonly Dictionary<int,ColonyJob> damagedWiring=new Dictionary<int,ColonyJob>();
        private int RepairSite(ColonyJob job)
        {
            if(job.Kind==ColonyJobKind.Wire)return WireRepairSite(world.Index(job.X,job.Y),job.OnEdge,job.EdgeVertical);
            int layer=job.OnEdge?3:job.RepairPipeLayer;
            if(job.OnEdge && job.EdgeVertical)layer++;
            return layer*world.Cells.Length+world.Index(job.X,job.Y);
        }

        internal void RememberWireDamage(int index,int gauge,SolidKind material,bool insulated,int closedEdges, bool onEdge=false,bool vertical=false,bool highVoltage=false)
        {
            int site=WireRepairSite(index,onEdge,vertical);
            if(damagedWiring.ContainsKey(site))return;
            var recipe=new ColonyJob{X=index%world.Width,Y=index/world.Width,Kind=ColonyJobKind.Wire,
                OnEdge=onEdge,EdgeVertical=vertical,Background=true,ReplaceUtility=true,UseRecipe=true,
                WireGauge=gauge,Material=material,WireInsulated=insulated,HighVoltageWire=highVoltage,PipeClosedEdges=closedEdges};
            damagedWiring.Add(site,recipe);
        }

        private int WireRepairSite(int index,bool onEdge,bool vertical)
            =>(onEdge?(vertical?7:6):5)*world.Cells.Length+index;

        internal bool ForgetWireDamage(int x,int y,bool onEdge=false,bool vertical=false)
            =>damagedWiring.Remove(WireRepairSite(world.Index(x,y),onEdge,vertical));

        private void QueueSafeWireRepairs()
        {
            foreach(var recipe in damagedWiring.Values)
            {
                if((recipe.OnEdge?WireOrder(recipe.Edge):LatestAt(recipe.X,recipe.Y))==null &&
                    RepairIsSafe(recipe))QueueBackground(recipe.Copy());
            }
        }

        private ColonyJob FindBackgroundRepair(Colonist c)
        {
            foreach(var candidate in Jobs)
                if(candidate.Background && (candidate.Kind==ColonyJobKind.Repair || candidate.Kind==ColonyJobKind.Wire) &&
                    candidate.Worker==null && RepairIsSafe(candidate) && SiteReady(candidate) &&
                    PlanJobProtection(c,candidate))return candidate;

            ColonyJob RequestRepair(int x,int y,AirMover mover=null,int layer=0)
            {
                var candidate=new ColonyJob{X=x,Y=y,Kind=ColonyJobKind.Repair,Priority=0,Background=true,
                    OnEdge=mover!=null,EdgeVertical=mover!=null && mover.Vertical,RepairPipeLayer=layer};
                return (candidate.OnEdge?EdgeAt(candidate.Edge):LatestAt(x,y))==null && RepairIsSafe(candidate) && PlanJobProtection(c,candidate)
                    ?QueueBackground(candidate):null;
            }
            foreach(var device in world.Devices)
                if(device.Integrity<=0 && !device.ThermallyDestroyed && RequestRepair(device.X,device.Y) is ColonyJob repair)return repair;
            foreach(var mover in world.AirMovers)
                if(mover.Integrity<=0 && RequestRepair(mover.X,mover.Y,mover) is ColonyJob repair)return repair;
            for(int i=0;i<world.Cells.Length;i++)
            {
                if(world.CanSafelyRepairPipe(i,false) &&
                    RequestRepair(i%world.Width,i/world.Width,null,1) is ColonyJob gas)return gas;
                if(world.CanSafelyRepairPipe(i,true) &&
                    RequestRepair(i%world.Width,i/world.Width,null,2) is ColonyJob liquid)return liquid;
            }
            return null;
        }

        private bool RepairIsSafe(ColonyJob job)
        {
            if(repairDelays.TryGetValue(RepairSite(job),out double until) && world.Time<until)return false;
            if(job.Kind==ColonyJobKind.Wire)return world.CanSafelyRebuildWire(job);
            if(!job.Background)return true;
            if(job.RepairPipeLayer!=0)
                return world.CanSafelyRepairPipe(world.Index(job.X,job.Y),job.RepairPipeLayer==2);
            return world.CanSafelyRepairEquipment(job.X,job.Y,job.OnEdge?world.EdgeBuildingAt(job.Edge):null);
        }

        private static bool ActiveSupplyMachine(SimulationDevice device)
            =>ActiveRefinery(device) || device?.Kind==DeviceKind.ChipFabricator &&
                device.Enabled && device.Integrity>0 && device.ProcessingRate>0;

        private static double ChipBatch(SolidKind kind)=>10*EntropySimulation.ChipFeedShare(kind);

        private int SupplyPriority(SimulationDevice device,out SolidKind input)
        {
            input=SolidKind.None;
            if(!ActiveSupplyMachine(device))return 0;
            if(device.Kind==DeviceKind.Refinery)
            {
                double ore=RefineryStock(device);
                return ore<=1e-8?25:ore<LowOreStockKg?17:0;
            }
            double lowest=double.PositiveInfinity;
            foreach(var kind in EntropySimulation.ChipFeedMaterials)
            {
                double stock=0;
                foreach(var pile in Piles)
                    if(pile.Kind==kind && EntropySimulation.IsChipFeed(device,pile))stock+=pile.Mass;
                double fraction=stock/ChipBatch(kind);
                if(fraction<lowest){lowest=fraction;input=kind;}
            }
            return lowest<=1e-8?25:lowest<.2?17:0;
        }

        private static bool CanFeed(SimulationDevice device,MaterialStack pile)
            =>pile!=null && (device.Kind==DeviceKind.Refinery?UsableOre(device,pile):
                pile.Equipment==DeviceKind.None && pile.Minerals.Grade==0 && EntropySimulation.ChipFeedShare(pile.Kind)>0);

        private ColonyJob FindMachineSupply(Colonist c,int rank)
        {
            foreach(var candidate in Jobs)
                if(candidate.Background && candidate.Kind==ColonyJobKind.SupplyRefinery &&
                    candidate.Worker==null && DispatchPriority(candidate)==rank && UsableSupplyCargo(c,candidate) &&
                    PlanJobProtection(c,candidate))return candidate;

            foreach(var device in world.Devices)
            {
                if(SupplyPriority(device,out _)!=rank || LatestAt(device.X,device.Y)!=null)continue;
                var candidate=new ColonyJob{X=device.X,Y=device.Y,Kind=ColonyJobKind.SupplyRefinery,Priority=0,Background=true};
                if(UsableSupplyCargo(c,candidate) && PlanJobProtection(c,candidate))return QueueBackground(candidate);
            }
            return null;
        }

        private bool UsableSupplyCargo(Colonist c,ColonyJob job)
        {
            if(c.Cargo==null)return true;
            var device=world.DeviceAt(job.X,job.Y);
            SupplyPriority(device,out SolidKind requested);
            return CanFeed(device,c.Cargo) && (requested==SolidKind.None || c.Cargo.Kind==requested);
        }

        private MaterialStack FindSupplySource(Colonist c,SimulationDevice machine,int[] distances,out int sx,out int sy,out double amount)
        {
            if(machine.Kind==DeviceKind.Refinery)return FindOreSource(c,machine,distances,out sx,out sy,out amount);
            sx=sy=-1;amount=0;
            if(SupplyPriority(machine,out SolidKind requested)==0)return null;
            MaterialStack source=null;
            int best=int.MaxValue;
            foreach(var pile in Piles)
            {
                if(pile.Kind!=requested || !CanFeed(machine,pile) || InFeedRange(machine,pile) ||
                    world.Devices.Exists(d=>d!=machine && ActiveSupplyMachine(d) &&
                        d.Kind==DeviceKind.ChipFabricator && EntropySimulation.IsChipFeed(d,pile)) ||
                    !Stand(c,pile.X,pile.Y,distances,out int x,out int y,false,0))continue;
                int distance=distances[world.Index(x,y)];
                if(distance>=best)continue;
                best=distance;source=pile;sx=x;sy=y;amount=Math.Min(pile.Mass,ChipBatch(requested));
            }
            return source;
        }

        private ColonyJob QueueBackground(ColonyJob job)
        {
            job.Id=nextId++;
            Jobs.Add(job);
            return job;
        }

        private void SupplyRefinery(Colonist c,ColonyJob job)
        {
            var refinery=world.DeviceAt(job.X,job.Y);
            if(c.Cargo!=null && !CanFeed(refinery,c.Cargo)){Cancel(job);return;}
            if(c.Cargo==null)
            {
                if(SupplyPriority(refinery,out _)==0){CompleteJob(c,job);return;}
                var source=FindSupplySource(c,refinery,c.NavigationDistances(world,job.Priority),out int sx,out int sy,out double amount);
                if(source==null){Cancel(job);return;}
                if(c.X!=sx || c.Y!=sy)
                {
                    job.Status="Collecting machine feed";
                    Go(c,sx,sy,job.Status);
                    return;
                }
                c.Cargo=Withdraw(source,amount,c.X,c.Y);
                if(source.Mass<1e-8)Piles.Remove(source);
            }
            if(!InReach(world,c.X,c.Y,job.X,job.Y))
            {
                job.Status="Delivering machine feed";
                RouteTo(c,job.X,job.Y,false,job.Status);
                return;
            }
            c.Cargo.MoveTo(world,job.X,job.Y);
            Drop(c.Cargo);c.Cargo=null;
            CompleteJob(c,job);
        }
        int wornForPlanning;
        int plannedPriority=int.MinValue;
        Colonist plannedColonist;
        int[] plannedDistances;

        private int[] GearRoute(Colonist c,int priority,int gear)
        {
            if(plannedDistances!=null && plannedColonist==c && plannedPriority==priority && wornForPlanning==gear)
                return plannedDistances;
            bool mask=c.BreathingMask,coat=c.WinterClothing;
            c.BreathingMask=(gear&Colonist.MaskGear)!=0;
            c.WinterClothing=(gear&Colonist.CoatGear)!=0;
            try{plannedDistances=c.NavigationDistances(world,priority);}
            finally{c.BreathingMask=mask;c.WinterClothing=coat;}
            plannedColonist=c;plannedPriority=priority;wornForPlanning=gear;
            return plannedDistances;
        }
        private static int WornGear(Colonist c)=>
            (c.BreathingMask?Colonist.MaskGear:0)|(c.WinterClothing?Colonist.CoatGear:0);
        internal int AvailableGear(Colonist c)
        {
            int gear=0;
            if(!c.ManualMask && !world.Colonists.Exists(other=>other!=c && other.BreathingMask && other.Health>0))
                gear|=Colonist.MaskGear;
            if(!c.ManualWinterGear && !world.Colonists.Exists(other=>other!=c && other.WinterClothing && other.Health>0))
                gear|=Colonist.CoatGear;
            return gear;
        }
        private void EquipGear(Colonist c,int gear)
        {
            foreach(var other in world.Colonists)
            {
                if(other==c || other.Health>0)continue;
                if((gear&Colonist.MaskGear)!=0)other.BreathingMask=false;
                if((gear&Colonist.CoatGear)!=0)other.WinterClothing=false;
            }
            if((gear&Colonist.MaskGear)!=0 && !c.BreathingMask){c.BreathingMask=true;c.SafeMaskTime=0;}
            if((gear&Colonist.CoatGear)!=0 && !c.WinterClothing){c.WinterClothing=true;c.SafeClothingTime=0;}
        }
        private static string WaitingForGear(int gear)=>gear==3?"Waiting for mask and winter gear":
            gear==Colonist.MaskGear?"Waiting for breathing mask":"Waiting for winter gear";

        private bool PlanJobProtection(Colonist c,ColonyJob job)
        {
            int worn=WornGear(c),available=AvailableGear(c),waiting=0;
            string blocker=UnsafeExcavationStance(job,c.X,c.Y)?
                "Needs a different foothold to excavate":"No reachable work position";
            bool needsSupplies=!job.IsDelivery && !job.NeedsMining && job.Kind!=ColonyJobKind.Mine &&
                RequiredMass(job)>(job.Delivered?.Mass??0)+1e-8;
            for(int attempt=0;attempt<=3;attempt++)
            {
                if((attempt&worn)!=0)continue;
                int gear=worn|attempt;
                if((attempt&Colonist.MaskGear)!=0 && c.ManualMask ||
                   (attempt&Colonist.CoatGear)!=0 && c.ManualWinterGear)continue;
                var distances=GearRoute(c,job.Priority,gear);
                bool mask=c.BreathingMask,coat=c.WinterClothing;
                c.BreathingMask=(gear&Colonist.MaskGear)!=0;
                c.WinterClothing=(gear&Colonist.CoatGear)!=0;
                int needed;
                try
                {
                    double workSeconds=Math.Max(0,WorkSeconds(job)-job.WorkDone)/(2*Math.Max(.4,c.Performance));
                    if(!Stand(c,job.X,job.Y,distances,out int x,out int y,AvoidTarget(job),job.Priority,workSeconds,job.Kind==ColonyJobKind.RescueRocket,job))continue;
                    needed=c.RouteProtection(world,x,y,workSeconds);
                    if(job.Kind==ColonyJobKind.SupplyRefinery && c.Cargo==null)
                    {
                        var refinery=world.DeviceAt(job.X,job.Y);
                        if(FindSupplySource(c,refinery,distances,out int sourceX,out int sourceY,out _)==null ||
                            c.RouteExceedsBudget(world,sourceX,sourceY,job.Priority))
                        {blocker="Needs reachable machine feed";continue;}
                        needed|=c.RouteProtection(world,sourceX,sourceY);
                    }
                    if(job.IsDelivery && job.Delivered==null)
                    {
                        var pile=FindDeliverySource(c,job,distances,out int sourceX,out int sourceY);
                        if(pile==null){blocker=WaitingForStock(job);continue;}
                        if(job.Kind==ColonyJobKind.AddCarbonate &&
                            !world.SpaceForCarbonate(world.Index(job.X,job.Y),Math.Min(pile.Mass,job.DeliveryUnits*.001),false))
                        {blocker="Waiting for room for carbonate";continue;}
                        needed|=c.RouteProtection(world,sourceX,sourceY);
                    }
                    if(needsSupplies && (c.Cargo==null || !Matches(c.Cargo,job) ||
                        c.Cargo.Mass+1e-8<Math.Min(200,MissingAmount(job,c.Cargo))))
                    {
                        var cargo=c.Cargo;
                        if(cargo!=null && !Matches(cargo,job))c.Cargo=null;
                        MaterialStack source;
                        int px,py;
                        try {source=ConstructionSource(c,job,distances,out px,out py);}
                        finally {c.Cargo=cargo;}
                        if(source==null)
                        {blocker="Needs reachable supplies: "+MissingSupplies(job);continue;}
                        needed|=c.RouteProtection(world,px,py);
                    }
                }
                finally{c.BreathingMask=mask;c.WinterClothing=coat;}
                int preferred=needed&~gear&available;
                if(preferred!=0)continue;
                int missing=attempt&~available;
                if(missing!=0){if(waiting==0)waiting=missing;continue;}
                EquipGear(c,attempt);return true;
            }
            job.Status=waiting==0?blocker:WaitingForGear(waiting);
            return false;
        }

        internal int PrepareTravelStep(Colonist c,int x,int y)
        {
            if(!world.Contains(x,y)){c.HasOrder=false;return -1;}
            int priority=c.TravelPriority(world);
            int worn=WornGear(c),available=AvailableGear(c),waiting=0;
            int unprotectedStep=-1;
            plannedDistances=null;
            for(int attempt=0;attempt<=3;attempt++)
            {
                if((attempt&worn)!=0 || (attempt&Colonist.MaskGear)!=0 && c.ManualMask ||
                    (attempt&Colonist.CoatGear)!=0 && c.ManualWinterGear)continue;
                int gear=worn|attempt;
                var distances=GearRoute(c,priority,gear);
                if(distances[world.Index(x,y)]<0)continue;
                int step=c.FirstStep(world,x,y);
                if(attempt==0)unprotectedStep=step;
                if((c.RouteProtection(world,x,y)&~gear&available)!=0)continue;
                if((attempt&~available)!=0){if(waiting==0)waiting=attempt&~available;continue;}
                EquipGear(c,attempt);c.OrderStatus="Moving";return step;
            }
            if(unprotectedStep>=0)return unprotectedStep;
            c.OrderStatus=waiting!=0?WaitingForGear(waiting):"No route within exposure budget";
            if(waiting==0 || c.AutomaticOrder)
            {
                c.HasOrder=c.AutomaticOrder=false;
                c.NeedGoal=0;
            }
            return -1;
        }
        private bool HaulToStorage(Colonist c,int[] distances,bool execute)
        {
            SimulationDevice store=null;
            int sx=0,sy=0,best=int.MaxValue;
            foreach(var d in world.Devices)
            {
                if(d.Kind!=DeviceKind.StarterStore || !Stand(c,d.X,d.Y,distances,out int x,out int y,false))continue;
                int distance=distances[world.Index(x,y)];
                if(distance<best){best=distance;store=d;sx=x;sy=y;}
            }
            if(store==null)return false;
            if(c.Cargo==null)
            {
                MaterialStack source=null;best=int.MaxValue;
                foreach(var pile in Piles)
                {
                    var producer=world.DeviceAt(pile.X,pile.Y);
                    if(producer?.Kind==DeviceKind.StarterStore || (producer?.Kind==DeviceKind.FillingStation || producer?.Kind==DeviceKind.GearWorkstation) && IsBreathingGear(pile.Equipment) || producer?.Kind==DeviceKind.Refinery ||
                        producer?.IsFabricator==true && pile.Equipment==DeviceKind.None && pile.Mass<1 &&
                            (pile.Kind==SolidKind.Chip || pile.Kind==SolidKind.Plastic) ||
                        world.Devices.Exists(d=>d.Kind==DeviceKind.ChipFabricator && d.Enabled &&
                            d.Integrity>0 && EntropySimulation.IsChipFeed(d,pile)) ||
                        EntropySimulation.IsRefinableOre(pile) &&
                            world.Devices.Exists(d=>ActiveRefinery(d) && InFeedRange(d,pile) && UsableOre(d,pile)) ||
                        !Stand(c,pile.X,pile.Y,distances,out int x,out int y,false))continue;
                    int distance=distances[world.Index(x,y)];
                    if(distance<best){best=distance;source=pile;sx=x;sy=y;}
                }
                if(source==null)return false;
                if(!execute)return true;
                if(best>0){Go(c,sx,sy,"Collecting mined material");return true;}
                c.Cargo=Withdraw(source,source.Equipment==DeviceKind.None?Math.Min(200,source.Mass):source.Mass,c.X,c.Y);
                if(source.Mass<1e-8)Piles.Remove(source);
                c.Goal="Hauling to storage";
                return true;
            }
            if(!execute)return true;
            if(best>0){Go(c,sx,sy,"Hauling to storage");return true;}
            c.Cargo.MoveTo(world,store.X,store.Y);Drop(c.Cargo);c.Cargo=null;c.Goal="Idle";return true;
        }
        public static SolidKind ConstructionMetal(ColonyJobKind kind)
        {
            switch(kind)
            {
                case ColonyJobKind.Hatch:case ColonyJobKind.Storage:case ColonyJobKind.Refinery:case ColonyJobKind.GasCanister:
                case ColonyJobKind.GasPump:case ColonyJobKind.LiquidPump:case ColonyJobKind.HaberBosch:return SolidKind.Iron;
                case ColonyJobKind.AddCarbonate:return SolidKind.Carbonate;
                case ColonyJobKind.FillingStation:case ColonyJobKind.SpaceSuit:case ColonyJobKind.CylinderMask:case ColonyJobKind.GearWorkstation:case ColonyJobKind.RescueRocket:return SolidKind.Iron;
                case ColonyJobKind.Heater:case ColonyJobKind.VoltageRegulator:case ColonyJobKind.EnvironmentMonitor:return SolidKind.Copper;
                default:return SolidKind.Aluminium;
            }
        }
        private static SolidKind PrimarySupplyKind(ColonyJob j)=>j.Material==SolidKind.HeatResistantAlloy?SolidKind.Iron:
            j.Material==SolidKind.Insulation?SolidKind.Rock:j.Material;
        public static string SupplyLabel(ColonyJob j)=>RequiresKit(j)?"packed "+j.Kind:PrimarySupplyKind(j).ToString();
        public string RecipeLabel(ColonyJob j)
        {
            if(RequiresKit(j))return "Packed "+j.Kind;
            double mass=PrimaryMass(j);
            if(mass<=0)return "";
            return mass.ToString("0.###")+" kg "+SupplyLabel(j)
                +(CopperCost(j)>0?" + "+CopperCost(j)+" kg copper":"")
                +(RockInsulationCost(j)>0?" + "+RockInsulationCost(j)+" kg rock":"")
                +(PlasticCost(j,world.CellSize)>0?" + "+PlasticCost(j,world.CellSize).ToString("0.##")+" kg plastic":"")
                +(ChipCost(j)>0?" + "+ChipCost(j)+" microcontroller"+(ChipCost(j)>1?"s":""):"");
        }
        private static double DeliveredPrimary(ColonyJob j)
        {
            var d=j.Delivered;
            return d==null?0:d.Mass-d.CopperParts-d.SilicaParts-d.ChipParts-d.PlasticParts;
        }
        public string ConstructionShortage(ColonyJob target)
        {
            if(target==null || RequiredMass(target)<=0)return "";
            var stock=new double[PhysicsData.Solids.Length];
            var kits=new List<MaterialStack>();
            foreach(var pile in Piles)
            {
                if(pile.Equipment!=DeviceKind.None)kits.Add(pile);
                else stock[(int)(pile.Kind==SolidKind.MixedRock?SolidKind.Rock:pile.Kind)]+=pile.Mass;
            }
            foreach(var worker in world.Colonists)
            {
                var cargo=worker.Cargo;
                if(cargo==null || cargo.Equipment!=DeviceKind.None)continue;
                var assignment=Jobs.Find(job=>job.Id==worker.WorkJobId);
                if(assignment?.Kind==ColonyJobKind.SupplyRefinery)continue;
                double reserved=assignment!=null && Matches(cargo,assignment)?
                    Math.Max(0,MissingAmount(assignment,cargo)):0;
                stock[(int)(cargo.Kind==SolidKind.MixedRock?SolidKind.Rock:cargo.Kind)]+=Math.Max(0,cargo.Mass-reserved);
            }
            var shortage=new List<string>(4);
            foreach(var job in Jobs)
            {
                if(RequiredMass(job)<=0 || job.Delivered?.Equipment>DeviceKind.None)continue;
                var cargo=job.Worker?.Cargo;
                if(cargo?.Equipment>DeviceKind.None)continue;
                int kit=kits.FindIndex(p=>Matches(p,job));
                if(kit>=0)kits.RemoveAt(kit);
                else if(RequiresKit(job))
                {
                    if(job==target)shortage.Add(SupplyLabel(job));
                }
                else
                {
                    double primary=PrimaryMass(job)-DeliveredPrimary(job);
                    bool cargoIsPrimary=primary>1e-8;
                    double held=cargo?.Mass??0;
                    void Reserve(SolidKind material,double kg,string label)
                    {
                        if(kg<=1e-8)return;
                        int i=(int)material;
                        double missing=kg-stock[i];
                        stock[i]=Math.Max(0,-missing);
                        if(job==target && missing>1e-8)shortage.Add(missing.ToString("0.###")+" "+label);
                    }
                    Reserve(PrimarySupplyKind(job),primary-(cargoIsPrimary?held:0),"kg "+SupplyLabel(job));
                    Reserve(SolidKind.Copper,CopperCost(job)-(job.Delivered?.CopperParts??0)-
                        (!cargoIsPrimary && cargo?.Kind==SolidKind.Copper?held:0),"kg copper");
                    Reserve(SolidKind.Rock,RockInsulationCost(job)-(job.Delivered?.SilicaParts??0)-
                        (!cargoIsPrimary && (cargo?.Kind==SolidKind.Rock || cargo?.Kind==SolidKind.MixedRock)?held:0),"kg rock");
                    Reserve(SolidKind.Plastic,PlasticCost(job,world.CellSize)-(job.Delivered?.PlasticParts??0)-
                        (!cargoIsPrimary && cargo?.Kind==SolidKind.Plastic?held:0),"kg plastic");
                    Reserve(SolidKind.Chip,ChipCost(job)-(job.Delivered?.ChipParts??0)-
                        (!cargoIsPrimary && cargo?.Kind==SolidKind.Chip?held:0),"microcontrollers");
                }
                if(job==target)break;
            }
            return string.Join(", ",shortage);
        }
        private string MissingSupplies(ColonyJob j)
        {
            if(RequiresKit(j))return SupplyLabel(j);
            var missing=new List<string>(4);
            void Add(double amount,string name){if(amount>1e-8)missing.Add(amount.ToString("0.###")+" "+name);}
            Add(PrimaryMass(j)-DeliveredPrimary(j),"kg "+SupplyLabel(j));
            Add(CopperCost(j)-(j.Delivered?.CopperParts??0),"kg copper");
            Add(RockInsulationCost(j)-(j.Delivered?.SilicaParts??0),"kg rock");
            Add(ChipCost(j)-(j.Delivered?.ChipParts??0),"microcontrollers");
            Add(PlasticCost(j,world.CellSize)-(j.Delivered?.PlasticParts??0),"kg plastic");
            return string.Join(", ",missing);
        }
        public string SupplyProgress(ColonyJob j)
        {
            if(j.IsDelivery)
            {
                double held=(j.Worker?.Cargo?.Mass??0)+(j.Delivered?.Mass??0);
                return "Up to "+j.DeliveryLabel+" · partial loads accepted\n"+
                    (held>0?"Ready to pour "+held.ToString("0.###")+(j.Kind==ColonyJobKind.DumpWater?" L\n":" kg\n"):"");
            }
            if(RequiredMass(j)<=0)return "";
            if(RequiresKit(j) || j.Delivered?.Equipment>DeviceKind.None)
                return "Packed "+j.Kind+(j.Delivered==null?" required\n":" delivered\n");
            var d=j.Delivered;
            var progress=new List<string>(4);
            void Add(double delivered,double required,string unit)
            {
                if(required>0)progress.Add($"{delivered:0.###}/{required:0.###} {unit}");
            }
            Add(DeliveredPrimary(j),PrimaryMass(j),"kg "+SupplyLabel(j));
            Add(d?.CopperParts??0,CopperCost(j),"kg copper");
            Add(d?.SilicaParts??0,RockInsulationCost(j),"kg rock");
            Add(d?.ChipParts??0,ChipCost(j),"microcontrollers");
            Add(d?.PlasticParts??0,PlasticCost(j,world.CellSize),"kg plastic");
            return "Supplies: "+string.Join(" + ",progress)+"\n";
        }
        private double MissingAmount(ColonyJob j,MaterialStack source)
        {
            if(source.Equipment!=DeviceKind.None)return source.Mass;
            var d=j.Delivered;
            double primary=PrimaryMass(j)-DeliveredPrimary(j);
            if(primary>1e-8)return primary;
            switch(source.Kind)
            {
                case SolidKind.Copper:return CopperCost(j)-(d?.CopperParts??0);
                case SolidKind.Rock:case SolidKind.MixedRock:return RockInsulationCost(j)-(d?.SilicaParts??0);
                case SolidKind.Plastic:return PlasticCost(j,world.CellSize)-(d?.PlasticParts??0);
                case SolidKind.Chip:return ChipCost(j)-(d?.ChipParts??0);
                default:return 0;
            }
        }
        private void Deliver(ColonyJob j,MaterialStack cargo)
        {
            if(j.Delivered==null){j.Delivered=cargo;return;}
            var d=j.Delivered;
            bool secondary=DeliveredPrimary(j)>=PrimaryMass(j)-1e-8;
            if(secondary)
            {
                if(cargo.Kind==SolidKind.Copper)d.CopperParts+=cargo.Mass;
                else if(cargo.Kind==SolidKind.Rock || cargo.Kind==SolidKind.MixedRock)
                {
                    d.InsulationMinerals=RockComposition.Mix(d.InsulationMinerals,d.SilicaParts,cargo.Minerals,cargo.Mass);
                    d.SilicaParts+=cargo.Mass;
                }
                else if(cargo.Kind==SolidKind.Chip)d.ChipParts+=cargo.Mass;
                else if(cargo.Kind==SolidKind.Plastic)d.PlasticParts+=cargo.Mass;
            }
            if(secondary){d.Mass+=cargo.Mass;d.Energy+=cargo.Energy;}
            else Merge(d,cargo);
        }
        private static DeviceKind KitKind(ColonyJobKind kind)
        {
            if(kind==ColonyJobKind.FillingStation)return DeviceKind.FillingStation;
            if(kind==ColonyJobKind.GearWorkstation)return DeviceKind.GearWorkstation;
            if(kind==ColonyJobKind.RescueRocket)return DeviceKind.RescueRocket;
            if(IsIndustry(kind))return IndustryKind(kind);
            switch(kind)
            {
                case ColonyJobKind.RTG:return DeviceKind.HeatSource;
                case ColonyJobKind.Peltier:return DeviceKind.Generator;
                case ColonyJobKind.Scrubber:return DeviceKind.Scrubber;
                case ColonyJobKind.Battery:return DeviceKind.Battery;
                case ColonyJobKind.Heater:return DeviceKind.Heater;
                case ColonyJobKind.Dehumidifier:return DeviceKind.Dehumidifier;
                case ColonyJobKind.EnvironmentMonitor:return DeviceKind.EnvironmentMonitor;
                case ColonyJobKind.Storage:return DeviceKind.StarterStore;
                case ColonyJobKind.Toilet:return DeviceKind.Toilet;
                case ColonyJobKind.AlgaePlanter:return DeviceKind.AlgaePlanter;
                default:return DeviceKind.None;
            }
        }
        private static bool CompatibleLoad(MaterialStack cargo,MaterialStack pile)
            =>cargo==null || cargo.Equipment==DeviceKind.None && pile.Equipment==DeviceKind.None && cargo.Kind==pile.Kind;

        private bool CanBatchWith(ColonyJob seed,ColonyJob other,MaterialStack material)
        {
            return other!=seed && other.Worker==null && !other.Background && other.AfterJobId==0 &&
                other.Priority==seed.Priority && !other.NeedsMining &&
                Math.Abs(other.X-seed.X)+Math.Abs(other.Y-seed.Y)<=7 &&
                !IsWaterOrder(other.Kind) && !other.IsDelivery && other.Kind!=ColonyJobKind.Mine &&
                other.Kind!=ColonyJobKind.Repair && TargetValid(other) && RequiredMass(other)<=12 &&
                Matches(material,other) && MissingAmount(other,material)>1e-8;
        }

        private void DeliverFromLoad(Colonist c,ColonyJob job)
        {
            var cargo=c.Cargo;
            var parcel=Withdraw(cargo,MissingAmount(job,cargo),job.X,job.Y);
            if(cargo.Mass<=0)c.Cargo=null;
            Deliver(job,parcel);
        }

        private void DeliverSurplusNearby(Colonist c,ColonyJob seed)
        {
            var cargo=c.Cargo;
            if(cargo==null || cargo.Equipment!=DeviceKind.None)return;
            foreach(var other in Jobs)
            {
                if(c.Cargo==null)break;
                if(!CanBatchWith(seed,other,cargo) || !InReach(world,c.X,c.Y,other.X,other.Y) ||
                    !c.AcceptWorkPosition(world,c.X,c.Y,other.Priority) ||
                    c.Cargo.Mass+1e-8<MissingAmount(other,cargo))continue;
                DeliverFromLoad(c,other);
            }
        }

        private void PickUpConstruction(Colonist c,ColonyJob job,MaterialStack source)
        {
            var cargo=c.Cargo;
            double capacity=source.Equipment!=DeviceKind.None?source.Mass:200;
            double wanted=MissingAmount(job,source);
            if(source.Equipment==DeviceKind.None && RequiredMass(job)<=12)
                foreach(var next in Jobs)
                    if(CanBatchWith(job,next,source))wanted+=MissingAmount(next,source);
            double amount=Math.Min(capacity,wanted)-(cargo?.Mass??0);
            if(amount<=1e-8)return;
            var parcel=Withdraw(source,amount,c.X,c.Y);
            if(source.Mass<1e-8)Piles.Remove(source);
            if(cargo==null)c.Cargo=parcel;
            else Merge(cargo,parcel);
        }

        internal void CollectPassingSupplies(Colonist c)
        {
            if(c.WorkJobId==0 || c.AutomaticOrder || !c.Goal.StartsWith("Collecting ",StringComparison.Ordinal))return;
            var job=Jobs.Find(candidate=>candidate.Id==c.WorkJobId);
            if(job?.Worker==c)CollectAlongRoute(c,job);
        }

        private void CollectAlongRoute(Colonist c,ColonyJob job)
        {
            if(job.NeedsMining || !c.AcceptWorkPosition(world,c.X,c.Y,job.Priority))return;
            for(int i=Piles.Count-1;i>=0;i--)
            {
                var pile=Piles[i];
                if(pile.Equipment!=DeviceKind.None || pile.Mass<=1e-8 ||
                    Math.Abs(pile.X-c.X)+Math.Abs(pile.Y-c.Y)>1 ||
                    world.HatchBetween(c.X,c.Y,pile.X,pile.Y) ||
                    !Matches(pile,job) || !CompatibleLoad(c.Cargo,pile))continue;
                // Leave room for the planned stop and skip material that would
                // turn a passing pickup into a replacement for a packed kit.
                if(SupplyGrade(pile)>0 || pile.Mass>=Math.Min(200,MissingAmount(job,pile))*.25)continue;
                PickUpConstruction(c,job,pile);
            }
        }

        private MaterialStack ConstructionSource(Colonist c,ColonyJob job,int[] distances,out int x,out int y)
        {
            MaterialStack best=null;
            double bestCost=double.PositiveInfinity;
            int bestTier=int.MaxValue;
            x=y=-1;
            var reachable=new List<(MaterialStack pile,int x,int y,double wanted)>();
            var stock=new double[PhysicsData.Solids.Length];
            foreach(var pile in Piles)
            {
                if(!Matches(pile,job) || !CompatibleLoad(c.Cargo,pile) || pile.Mass<=1e-8 ||
                    !Stand(c,pile.X,pile.Y,distances,out int sx,out int sy,false,job.Priority))continue;
                double wanted=Math.Min(200,MissingAmount(job,pile))-(c.Cargo?.Mass??0);
                if(wanted<=1e-8)continue;
                reachable.Add((pile,sx,sy,wanted));
                if(pile.Equipment==DeviceKind.None)stock[(int)pile.Kind]+=pile.Mass;
            }
            if(job.Kind==ColonyJobKind.Wire && job.Worker==null && DeliveredPrimary(job)<PrimaryMass(job))
            {
                var conductor=PrimarySupplyKind(job);
                foreach(var active in Jobs)
                {
                    if(active.Kind!=ColonyJobKind.Wire || active.Worker==null || active==job ||
                        PrimarySupplyKind(active)!=conductor)continue;
                    var held=active.Worker.Cargo;
                    double inTransit=held?.Kind==conductor?held.Mass:0;
                    stock[(int)conductor]-=Math.Max(0,PrimaryMass(active)-DeliveredPrimary(active)-inTransit);
                }
            }
            foreach(var candidate in reachable)
            {
                var (pile,sx,sy,wanted)=candidate;
                if(pile.Equipment==DeviceKind.None && stock[(int)pile.Kind]+1e-8<wanted)continue;
                double fill=Math.Min(1,pile.Mass/wanted);
                // Prefer a packed machine, then lean rock in substantial batches.
                // When only scraps remain, choose the best yield per trip.
                int tier=pile.Equipment!=DeviceKind.None?-1:fill>=.25?SupplyGrade(pile):100;
                double trip=2+c.RouteCost(world,sx,sy)+Math.Abs(sx-job.X)+Math.Abs(sy-job.Y);
                double cost=trip/fill;
                if(tier>bestTier || tier==bestTier && cost>=bestCost || c.RouteExceedsBudget(world,sx,sy,job.Priority))continue;
                best=pile;bestTier=tier;bestCost=cost;x=sx;y=sy;
            }
            return best;
        }
        private bool Matches(MaterialStack p,ColonyJob j)
        {
            if(p.Equipment!=DeviceKind.None)
            {
                if(j.Delivered!=null || j.Kind==ColonyJobKind.GasCanister && j.BuildEmptyCanister)return false;
                if(p.PackedMover!=null)return p.PackedMover.Airlock==j.Airlock && p.PackedMover.ManualControls==j.ManualControls && j.Kind==(p.PackedMover.IsHatch?ColonyJobKind.Hatch:ColonyJobKind.AirMover);
                if(p.Equipment!=KitKind(j.Kind) || p.PackedDevice==null && !KitOnly(j.Kind))return false;
                if(j.Kind==ColonyJobKind.GasPump)
                {
                    var model=p.PackedDevice.PumpModel;
                    return PipeMaterialNeeded(j,false)==0 &&
                        (model==j.PumpModel || model==GasPumpModel.Legacy && j.PumpModel==GasPumpModel.Utility);
                }
                if(j.Kind==ColonyJobKind.LiquidPump && p.PackedDevice.SmallLiquidPump!=j.SmallLiquidPump)return false;
                if(j.Kind==ColonyJobKind.GasVent || j.Kind==ColonyJobKind.LiquidVent)
                    return p.PackedDevice.ManualControls==j.ManualControls && PipeMaterialNeeded(j,j.Kind==ColonyJobKind.LiquidVent)==0;
                if(j.Kind==ColonyJobKind.LiquidPump || j.Kind==ColonyJobKind.LiquidVent || j.Kind==ColonyJobKind.AlgaePlanter)
                    return PipeMaterialNeeded(j,true)==0;
                return true;
            }
            if(RequiresKit(j))return false;
            if(DeliveredPrimary(j)<PrimaryMass(j)-1e-8)
                return p.Kind==PrimarySupplyKind(j) ||
                    p.Kind==SolidKind.MixedRock && (j.Material==SolidKind.Rock || j.Material==SolidKind.Insulation);
            return MissingAmount(j,p)>1e-8;
        }
        internal static DeviceKind IndustryKind(ColonyJobKind kind){return kind==ColonyJobKind.ChipFabricator?DeviceKind.ChipFabricator:kind==ColonyJobKind.Fabricator?DeviceKind.Fabricator:kind==ColonyJobKind.GasCanister?DeviceKind.GasCanister:kind==ColonyJobKind.VoltageRegulator?DeviceKind.VoltageRegulator:kind==ColonyJobKind.HaberBosch?DeviceKind.HaberBosch:kind==ColonyJobKind.AmmoniaCatalyst?DeviceKind.AmmoniaCatalyst:kind==ColonyJobKind.GasVent?DeviceKind.GasVent:kind==ColonyJobKind.LiquidVent?DeviceKind.LiquidVent:kind==ColonyJobKind.Refinery?DeviceKind.Refinery:kind==ColonyJobKind.Electrolyser?DeviceKind.Electrolyser:kind==ColonyJobKind.FuelCell?DeviceKind.FuelCell:kind==ColonyJobKind.GasPump?DeviceKind.GasPump:DeviceKind.LiquidPump;}
        private bool ClearOfPeople(ColonyJob job)
        {
            bool clear=true,rocket=job.Kind==ColonyJobKind.RescueRocket;
            foreach(Colonist other in world.Colonists)
            {
                if(!InBuildSpace(other.X,other.Y,job.X,job.Y,rocket))continue;
                clear=false;
                if(other.Condition==ColonistCondition.Dead || other.HasOrder || other.WorkJobId!=0)continue;
                int[] distances=other.NavigationDistances(world);int best=int.MaxValue,bx=-1,by=-1;
                for(int y=Math.Max(0,other.Y-2);y<=Math.Min(world.Height-2,other.Y+2);y++)for(int x=Math.Max(0,other.X-2);x<=Math.Min(world.Width-1,other.X+2);x++)
                {
                    int d=distances[world.Index(x,y)];if(d<=0 || d>=best || InBuildSpace(x,y,job.X,job.Y,rocket))continue;
                    best=d;bx=x;by=y;
                }
                if(bx>=0){Go(other,bx,by,"Making room for construction");other.AutomaticOrder=true;}
            }
            return clear;
        }
        private void RouteTo(Colonist c,int x,int y,bool avoid,string goal)
        {
            var job=Jobs.Find(j=>j.Id==c.WorkJobId);
            int priority=job?.Priority??0;
            if(Stand(c,x,y,c.NavigationDistances(world,priority),out int sx,out int sy,avoid,priority,
                rocket:job?.Kind==ColonyJobKind.RescueRocket,excavation:job))Go(c,sx,sy,goal);
            else Release(c);
        }
        private const double WaterBatchKg=200;

        private static string WaitingForStock(ColonyJob j)=>j.Kind==ColonyJobKind.DumpWater?
            "Waiting for reachable stored water":"Waiting for reachable carbonate";

        private bool DeliverySource(ColonyJob j,MaterialStack p)
            =>p.Equipment==DeviceKind.None && p.Mass>1e-8 && (j.Kind==ColonyJobKind.DumpWater?
                p.Kind==SolidKind.WaterCargo && world.DeviceAt(p.X,p.Y)?.Kind==DeviceKind.StarterStore:
                p.Kind==SolidKind.Carbonate);

        private MaterialStack FindDeliverySource(Colonist c,ColonyJob job,int[] distances,out int sx,out int sy)
        {
            MaterialStack source=null;
            int best=int.MaxValue;
            sx=sy=0;
            foreach(var pile in Piles)
            {
                if(!DeliverySource(job,pile) ||
                    !Stand(c,pile.X,pile.Y,distances,out int x,out int y,false,job.Priority))continue;
                int distance=distances[world.Index(x,y)];
                if(distance>=best)continue;
                best=distance;source=pile;sx=x;sy=y;
            }
            return source;
        }

        // Fetch up to one load, combining reachable piles. Once the last supply
        // is taken, deliver it even when it falls short of the requested amount.
        private bool DeliveryStep(Colonist c,ColonyJob job,double dt)
        {
            bool water=job.Kind==ColonyJobKind.DumpWater;
            var room=world.At(job.X,job.Y);
            if(c.Cargo!=null && (c.Cargo.Kind!=(water?SolidKind.WaterCargo:SolidKind.Carbonate) ||
                c.Cargo.Equipment!=DeviceKind.None)){Drop(c.Cargo);c.Cargo=null;}
            double amount=job.DeliveryUnits*.001;
            if(water)amount=Math.Min(amount,room.WaterCapacity(world.CellVolume)-room.LiquidMass);
            double have=(job.Delivered?.Mass??0)+(c.Cargo?.Mass??0);
            if(amount-have>1e-8)
            {
                var source=FindDeliverySource(c,job,c.NavigationDistances(world,job.Priority),out int sx,out int sy);
                if(source!=null && (water || world.SpaceForCarbonate(world.Index(job.X,job.Y),
                    have+Math.Min(amount-have,source.Mass),false)))
                {
                    if(sx!=c.X || sy!=c.Y)
                    {
                        job.Status=water?"Fetching stored water":"Fetching carbonate";
                        Go(c,sx,sy,job.Status);return false;
                    }
                    var load=Withdraw(source,amount-have,c.X,c.Y);
                    if(source.Mass<=0)Piles.Remove(source);
                    if(c.Cargo==null)c.Cargo=load;else Merge(c.Cargo,load);
                    return false;
                }
                if(have<=1e-8)
                {
                    Release(c);c.WorkThinkTimer=1;
                    job.Status=source==null?WaitingForStock(job):"Waiting for room for carbonate";
                    return false;
                }
            }
            if(!InReach(world,c.X,c.Y,job.X,job.Y))
            {
                RouteTo(c,job.X,job.Y,false,water?"Delivering stored water":"Delivering carbonate");
                return false;
            }
            c.Goal=water?"Dumping stored water":"Adding carbonate";
            job.Status=c.Name+": "+c.Goal;
            job.WorkDone=Math.Min(WorkSeconds(job),job.WorkDone+dt*2*c.Performance);
            if(job.WorkDone<WorkSeconds(job))return false;
            if(!water)
            {
                if(c.Cargo!=null)
                {
                    var parcel=Withdraw(c.Cargo,amount-(job.Delivered?.Mass??0),job.X,job.Y);
                    if(c.Cargo.Mass<=0)c.Cargo=null;
                    if(job.Delivered==null)job.Delivered=parcel;else Merge(job.Delivered,parcel);
                }
                return world.BuildForJob(job);
            }
            var pour=Withdraw(c.Cargo,amount,job.X,job.Y);
            room.LiquidMass+=pour.Mass;room.CollectedWater+=pour.Mass;
            room.DissolvedNitrogen+=pour.WaterNitrogen;room.DissolvedAmmonia+=pour.WaterAmmonia;
            room.AmmoniumCarbonate+=pour.WaterCarbonate;room.DissolvedCO2+=pour.WaterCO2;
            room.Energy+=pour.Energy;
            if(c.Cargo.Mass<=0)c.Cargo=null;
            room.ResolveTemperature();
            return true;
        }

        private bool CollectWaterStep(Colonist c,ColonyJob job,double dt)
        {
            var room=world.At(job.X,job.Y);
            if(!InReach(world,c.X,c.Y,job.X,job.Y))
            {RouteTo(c,job.X,job.Y,false,"Going to collect water");return false;}
            var distances=c.NavigationDistances(world,job.Priority);
            if(!world.Devices.Exists(store=>store.Kind==DeviceKind.StarterStore &&
                Stand(c,store.X,store.Y,distances,out _,out _,false,job.Priority)))
            {
                Release(c);c.WorkThinkTimer=1;
                job.Status="Waiting for reachable storage";
                return false;
            }
            c.Goal="Collecting water";
            job.Status=c.Name+": "+c.Goal;
            job.WorkDone=Math.Min(WorkSeconds(job),job.WorkDone+dt*2*c.Performance);
            if(job.WorkDone<WorkSeconds(job))return false;
            double mass=Math.Min(WaterBatchKg,room.BulkWater);
            if(mass<=0)return true;
            double fraction=mass/room.LiquidMass;
            var parcel=new MaterialStack{Kind=SolidKind.WaterCargo,X=job.X,Y=job.Y,
                Mass=mass,WaterNitrogen=room.DissolvedNitrogen*fraction,
                WaterAmmonia=room.DissolvedAmmonia*fraction,WaterCO2=room.DissolvedCO2*fraction};
            parcel.Energy=mass*EntropySimulation.WaterSpecific(room)+
                parcel.WaterNitrogen*EntropySimulation.DissolvedNitrogenSpecific(room)+
                parcel.WaterAmmonia*EntropySimulation.DissolvedAmmoniaSpecific(room)+parcel.WaterCO2*EntropySimulation.DissolvedCO2Specific(room);
            room.LiquidMass-=mass;room.DissolvedNitrogen-=parcel.WaterNitrogen;
            room.DissolvedAmmonia-=parcel.WaterAmmonia;room.DissolvedCO2-=parcel.WaterCO2;room.Energy-=parcel.Energy;
            parcel.MoveTo(world,c.X,c.Y);
            c.Cargo=parcel;
            room.CollectedWater=Math.Min(room.CollectedWater,room.LiquidMass);
            room.ResolveTemperature();
            return true;
        }

        private void CompleteJob(Colonist c,ColonyJob job)
        {
            Jobs.Remove(job);
            foreach(var next in Jobs)if(next.AfterJobId==job.Id)next.AfterJobId=0;
            c.WorkJobId=0;c.Goal="Job completed";c.OrderStatus="Idle";
            RecheckAccessibility();
        }

        internal double WaterCargoNitrogen
        {
            get
            {
                double total=0;
                double Nitrogen(MaterialStack p)=>p==null?0:p.WaterNitrogen+p.WaterAmmonia/EntropySimulation.NutrientMassFactor+p.WaterCarbonate*PhysicsData.CarbonateNitrogenShare;
                foreach(var p in Piles)total+=Nitrogen(p);
                foreach(var c in world.Colonists)total+=Nitrogen(c.Cargo);
                return total;
            }
        }

        public double Mass
        {get{double sum=0;foreach(var p in Piles)sum+=p.TotalMass;foreach(var p in Structures)if(p!=null)sum+=p.TotalMass;foreach(var j in Jobs)if(j.Delivered!=null)sum+=j.Delivered.TotalMass;foreach(var c in world.Colonists){if(c.Cargo!=null)sum+=c.Cargo.TotalMass;if(c.Suit!=null)sum+=c.Suit.TotalMass;}return sum;}}
        internal static double StackOreEnergy(MaterialStack stack)=>
            PhysicsData.OreChemical(stack.Kind,stack.Mass-stack.SilicaParts,stack.OreGrade,stack.Minerals)+
            PhysicsData.OreChemical(SolidKind.Rock,stack.SilicaParts,0,stack.InsulationMinerals);
        private double StackEnergy(MaterialStack p){return p.Energy+(p.Kind==SolidKind.Carbonate?p.Mass*PhysicsData.CarbonateChemicalPerKg:0)+(p.PackedDevice?.Rocket?.Energy??0)+p.SuitOxygenEnergy+p.CylinderMoles(1)*PhysicsData.HydrogenChemicalPerMole+p.CylinderMoles(5)*PhysicsData.AmmoniaChemicalPerMole+StackOreEnergy(p)+p.PolymerEnergy+p.WaterNitrogen*EntropySimulation.NutrientChemicalPerKg+p.WaterCarbonate*PhysicsData.CarbonateChemicalPerKg+p.WaterAmmonia/PhysicsData.MolarMass[5]*PhysicsData.AmmoniaChemicalPerMole+p.TotalMass*world.Gravity*world.CellSize*p.Y+(p.PackedDevice?.CanisterGas==null?0:p.PackedDevice.CanisterGas.Energy+EntropySimulation.CellChemical(p.PackedDevice.CanisterGas))+(p.PackedDevice!=null && p.PackedDevice.Kind==DeviceKind.Battery?p.PackedDevice.BatteryEnergy:0)-(p.PackedDevice==null?0:p.PackedDevice.StoredCO2*p.PackedDevice.BindingEnergyPerKg);}
        public double Energy
        {get{double sum=0;foreach(var p in Piles)sum+=StackEnergy(p);foreach(var p in Structures)if(p!=null)sum+=StackEnergy(p);foreach(var j in Jobs)if(j.Delivered!=null)sum+=StackEnergy(j.Delivered);foreach(var c in world.Colonists){if(c.Cargo!=null)sum+=StackEnergy(c.Cargo);if(c.Suit!=null)sum+=StackEnergy(c.Suit);}return sum;}}
        public ColonyWorkSnapshot Capture()
        {
            var delays=new List<RepairDelay>();
            foreach(var delay in repairDelays)if(delay.Value>world.Time)
                delays.Add(new RepairDelay{Site=delay.Key,RetryAt=delay.Value});
            var damage=new List<ColonyJob>();
            foreach(var recipe in damagedWiring.Values)damage.Add(recipe.Copy());
            var s=new ColonyWorkSnapshot{NextId=nextId,Jobs=Jobs.ConvertAll(j=>j.Copy()).ToArray(),
                Piles=Piles.ConvertAll(p=>p.Copy()).ToArray(),Structures=new MaterialStack[Structures.Length],
                DamagedWiring=damage.ToArray(),RepairDelays=delays.ToArray()};
            for(int i=0;i<Structures.Length;i++)if(Structures[i]!=null)s.Structures[i]=Structures[i].Copy();return s;
        }
        public void Restore(ColonyWorkSnapshot s,int version=11,bool migrateWireOrders=false)
        {
            if(s==null)return;
            if(s.NextId<1 || s.Structures==null || s.Structures.Length!=Structures.Length || s.Jobs==null || s.Jobs.Length>world.Cells.Length*8 || s.Piles==null)throw new ArgumentException("Invalid colony work save");
            if(s.RepairDelays!=null)foreach(var delay in s.RepairDelays)
            {
                if(delay.Site<0 || delay.Site>=8*world.Cells.Length || !PhysicsData.Finite(delay.RetryAt) ||
                    delay.RetryAt<0 || repairDelays.ContainsKey(delay.Site))throw new ArgumentException("Invalid repair delay");
                repairDelays.Add(delay.Site,delay.RetryAt);
            }
            if(s.DamagedWiring!=null)foreach(var recipe in s.DamagedWiring)
            {
                if(recipe==null || !world.Contains(recipe.X,recipe.Y) || recipe.OnEdge && !recipe.Edge.Valid(world) ||
                    recipe.Kind!=ColonyJobKind.Wire || !recipe.Background || recipe.Delivered!=null ||
                    recipe.WireGauge<0 || recipe.WireGauge>2 || recipe.Material!=SolidKind.Copper &&
                    recipe.Material!=SolidKind.Aluminium && recipe.Material!=SolidKind.Iron)
                    throw new ArgumentException("Invalid damaged wiring");
                int site=RepairSite(recipe);
                if(damagedWiring.ContainsKey(site))throw new ArgumentException("Duplicate damaged wiring");
                damagedWiring.Add(site,recipe.Copy());
            }
            nextId=s.NextId;var ids=new HashSet<int>();var cells=new HashSet<int>();
            var retired=new Dictionary<int,int>();
            foreach(var p in s.Piles)
            {
                ValidateStack(p);
                if(p.Kind==SolidKind.Chip && p.Equipment==DeviceKind.None && FractionalControllers(p.Mass))Drop(p.Copy());
                else Piles.Add(p.Copy());
            }
            for(int i=0;i<Structures.Length;i++)if(s.Structures[i]!=null){ValidateStack(s.Structures[i]);if(s.Structures[i].X!=i%world.Width || s.Structures[i].Y!=i/world.Width)throw new ArgumentException("Misplaced structure material");if(!world.Platforms[i] && (world.Cells[i].IsSolid || !world.Ladders[i] && world.Stairs[i]==0))throw new ArgumentException("Missing scaffold for stored material");Structures[i]=s.Structures[i].Copy();}
            foreach(var saved in s.Jobs)
            {
                var j=saved==null?null:saved.Copy();if(j!=null && version<11 && (j.Kind==ColonyJobKind.Hatch || j.Kind==ColonyJobKind.AirMover)){j.OnEdge=true;j.EdgeVertical=j.Kind==ColonyJobKind.Hatch?!j.Horizontal:j.Delivered!=null && j.Delivered.PackedMover!=null?j.Delivered.PackedMover.Vertical:j.Delivered!=null && j.Delivered.Vertical;}
                if(j==null || !world.Contains(j.X,j.Y) || j.Id<1 || j.Id>=nextId || !ids.Add(j.Id) || (int)j.Kind<0 || (int)j.Kind>(int)ColonyJobKind.AddCarbonate || j.Material<SolidKind.Rock || !PhysicsData.Mineable(j.Material) || !PhysicsData.Finite(j.WorkDone) || j.WorkDone<0 || j.WorkDone>WorkSeconds(j))throw new ArgumentException("Invalid job in save");
                if(j.Kind==ColonyJobKind.DumpWater && (j.WaterMillilitres<1 || j.WaterMillilitres>MaxDeliveryUnits || j.Delivered!=null))
                    throw new ArgumentException("Invalid stored water delivery");
                if(j.Kind==ColonyJobKind.AddCarbonate && (j.Material!=SolidKind.Carbonate || j.CarbonateGrams<1 || j.CarbonateGrams>MaxDeliveryUnits))
                    throw new ArgumentException("Invalid carbonate delivery");
                if(retired.TryGetValue(j.AfterJobId,out int predecessor))j.AfterJobId=predecessor;
                if(version<19 && j.Kind==ColonyJobKind.SpaceSuit)
                {
                    if(j.Delivered!=null){ValidateStack(j.Delivered);RecoverParts(j.Delivered);}
                    retired.Add(j.Id,j.AfterJobId);
                    continue;
                }
                int slot=j.OnEdge?(j.IsPipeEdgeOrder?(UtilityLayer(j.Kind)==1?5:7):j.IsWireEdgeOrder?3:1)*world.Cells.Length+2*world.Index(j.X,j.Y)+(j.EdgeVertical?1:0):world.Index(j.X,j.Y);
                var previous=j.IsPipeEdgeOrder?PipeOrder(j.Edge,UtilityLayer(j.Kind)==2):j.IsWireEdgeOrder?WireOrder(j.Edge):j.OnEdge?LatestEdgeAt(j.Edge):LatestAt(j.X,j.Y);
                bool sibling=j.IsDelivery && previous?.IsDelivery==true && j.AfterJobId==previous.AfterJobId;
                if(!sibling && (!cells.Add(slot) && (previous==null || j.AfterJobId!=previous.Id || !CanFollow(j.Kind,previous)) ||
                    j.AfterJobId!=0 && (previous==null || previous.Id!=j.AfterJobId)))
                    throw new ArgumentException("Invalid job dependency");
                if(j.Background && j.Kind!=ColonyJobKind.Repair && j.Kind!=ColonyJobKind.SupplyRefinery &&
                    (j.Kind!=ColonyJobKind.Wire || !damagedWiring.ContainsKey(RepairSite(j))) ||
                    j.Kind==ColonyJobKind.SupplyRefinery && (!j.Background || j.Delivered!=null) || j.Airlock && (!j.OnEdge || j.Kind!=ColonyJobKind.Hatch || j.EdgeVertical || !world.Contains(j.X+1,j.Y+1)) ||
                    j.ReplaceUtility && j.Kind!=ColonyJobKind.Wire && !IsNetwork(j.Kind) || j.RepairPipeLayer<0 || j.RepairPipeLayer>2 || j.RepairPipeLayer!=0 && (j.OnEdge || j.Kind!=ColonyJobKind.Repair) || !Enum.IsDefined(typeof(GasPumpModel),j.PumpModel) || j.Priority < -2 || j.Priority > 2 || j.PipeClosedEdges<0 || j.PipeClosedEdges>15 || j.WireGauge<0 || j.WireGauge>2 || !Enum.IsDefined(typeof(PipeValve),j.PipeValve) || j.ExplicitPipeMaterial && (!IsNetwork(j.Kind) || !EntropySimulation.PipeMaterial(j.Material)))throw new ArgumentException("Invalid pipe order");
                if(j.Delivered!=null && (
                    (j.Kind==ColonyJobKind.Wire || j.Kind==ColonyJobKind.RescueRocket || IsGearOrder(j.Kind)) &&
                    j.Delivered.Equipment==DeviceKind.None && j.Delivered.PlasticParts>PlasticCost(j,world.CellSize)+1e-7 ||
                    migrateWireOrders && j.Kind==ColonyJobKind.Wire || FractionalControllers(j.Delivered.ChipParts) ||
                    j.ManualControls && !j.InlineValve && (j.Kind==ColonyJobKind.GasVent || j.Kind==ColonyJobKind.LiquidVent) &&
                    j.Delivered.Mass>RequiredMass(j)+1e-7))
                {
                    ValidateStack(j.Delivered);
                    RecoverParts(j.Delivered);
                    j.Delivered=null;j.WorkDone=0;j.Status="Queued with updated supplies";
                }
                if(j.Delivered!=null){if(j.ExplicitPipeMaterial && j.Material!=j.Delivered.Kind && j.Delivered.Kind!=PrimarySupplyKind(j) && !(j.Material==SolidKind.Rock && j.Delivered.Kind==SolidKind.MixedRock))throw new ArgumentException("Wrong pipe material");ValidateStack(j.Delivered);if((j.Delivered.Equipment==DeviceKind.None && j.Delivered.Kind!=j.Material && !((IsNetwork(j.Kind) || IsIndustry(j.Kind) || IsLifeSupport(j.Kind)) && PhysicsData.IsMetal(j.Delivered.Kind)) && !((j.Material==SolidKind.Insulation || j.Material==SolidKind.Rock) && (j.Delivered.Kind==SolidKind.Rock || j.Delivered.Kind==SolidKind.MixedRock))) || j.Delivered.X!=j.X || j.Delivered.Y!=j.Y || j.Delivered.Mass>RequiredMass(j)+1e-7)throw new ArgumentException("Invalid job supplies");}
                if(j.OnEdge && (!j.Edge.Valid(world) || !j.IsWireEdgeOrder && !j.IsPipeEdgeOrder && j.Kind!=ColonyJobKind.Hatch && j.Kind!=ColonyJobKind.AirMover && j.Kind!=ColonyJobKind.RemoveEdge && j.Kind!=ColonyJobKind.Repair))throw new ArgumentException("Invalid edge job");
                if(j.Background)j.Priority=0;
                Jobs.Add(j);
            }
        }
        internal static bool ValidParts(MaterialStack p)
        {
            return p.CopperParts>=0 && p.SilicaParts>=0 && p.ChipParts>=0 && p.PlasticParts>=0 &&
                p.CopperParts+p.SilicaParts+p.ChipParts+p.PlasticParts<=p.Mass+1e-8;
        }
        private static bool ValidBreathingGear(MaterialStack p)
        {
            if(p.PackedDevice!=null)return false;
            if(p.Equipment==DeviceKind.SpaceSuit && p.Kind==SolidKind.Plastic)
                return Math.Abs(p.Mass-8)<1e-7; // Legacy suit without a metal cylinder.
            double plastic=p.Equipment==DeviceKind.SpaceSuit?Colonist.SuitPlasticKg:2;
            bool validPlastic=Math.Abs(p.PlasticParts-plastic)<1e-7 ||
                p.Equipment==DeviceKind.SpaceSuit && Math.Abs(p.PlasticParts-8)<1e-7;
            return p.Kind==SolidKind.Iron && validPlastic &&
                Math.Abs(p.Mass-p.PlasticParts-Colonist.CylinderIronKg)<1e-7;
        }
        public void ValidateStack(MaterialStack p)
        {EntropySimulation.ValidateCanister(p?.PackedDevice);EntropySimulation.ValidateRocket(p?.PackedDevice);if(p!=null && (!PhysicsData.Finite(p.SuitOxygen) || !PhysicsData.Finite(p.SuitOxygenEnergy) || p.SuitOxygen<0 || !p.ValidCylinder() || (IsBreathingGear(p.Equipment)?!ValidBreathingGear(p):p.CylinderTotal!=0)))throw new ArgumentException("Invalid space suit");if(p==null || !ValidParts(p) || !p.Minerals.Valid || !p.InsulationMinerals.Valid || !world.Contains(p.X,p.Y) || p.Kind<SolidKind.Rock || !PhysicsData.Mineable(p.Kind) && p.Kind!=SolidKind.WaterCargo || !PhysicsData.Finite(p.WaterNitrogen) || !PhysicsData.Finite(p.WaterCO2) || p.WaterCO2<0 || !PhysicsData.Finite(p.WaterCarbonate) || p.WaterCarbonate<0 || !PhysicsData.Finite(p.WaterAmmonia) || p.WaterNitrogen<0 || p.WaterAmmonia<0 || p.Kind!=SolidKind.WaterCargo && (p.WaterNitrogen!=0 || p.WaterAmmonia!=0 || p.WaterCarbonate!=0 || p.WaterCO2!=0) || p.Kind==SolidKind.WaterCargo && p.Equipment!=DeviceKind.None || !PhysicsData.Finite(p.OreGrade) || p.OreGrade<0 || p.OreGrade>1 || !PhysicsData.Finite(p.Mass) || p.Mass<=0 || !PhysicsData.Finite(p.Energy) || p.Energy<((p.Mass-p.PlasticParts)*PhysicsData.Solids[(int)p.Kind].HeatCapacity+
            p.PlasticParts*PhysicsData.Solids[(int)SolidKind.Plastic].HeatCapacity)*(1-PhysicsData.ReferenceTemperature))throw new ArgumentException("Invalid recovered material");}
    }
    public sealed partial class EntropySimulation
    {
        internal void SupplyMaterialWork(double joules){ExternalHeat+=joules;}
        internal static bool ExcavatableMaterial(CellState c)
            => PhysicsData.Mineable(c.Solid) && (c.IsSolid || c.LooseMaterial && c.SolidMass>0) ||
                c.IceMass>1e-8 || c.AmmoniumCarbonate>1e-9;

        internal static bool PlasticDeposit(CellState cell)
            =>cell.Solid==SolidKind.Plastic && cell.SolidMass>1e-9 && (cell.LooseMaterial || cell.SolidifiedDeposit);

        internal bool MineForJob(ColonyJob j,int workerX,int workerY,bool thermal=false)
        {
            int i=Index(j.X,j.Y);CellState c=Cells[i];
            if(j.OnEdge){var edgeMover=EdgeBuildingAt(j.Edge);if(edgeMover==null)return false;RecoverEdge(edgeMover,workerX,workerY,j.Recycle);return true;}
            if(j.Kind==ColonyJobKind.Mine && j.Material==SolidKind.Plastic)
            {
                if(!PlasticDeposit(c) || c.MeltFraction>0)return false;
                RecoverMineralDeposit(c,i,j.X,j.Y,workerX,workerY);
                return true;
            }
            var device=DeviceAt(j.X,j.Y);
            if(device!=null)
            {
                var body=device.CartridgeBody??c;
                var bodyMaterial=PhysicsData.IsMetal(body.Solid)?body.Solid:
                    device.Kind==DeviceKind.StarterStore?SolidKind.Iron:SolidKind.Aluminium;
                if(device.IsVent && device.CartridgeBody?.SolidMass==0)
                {
                    Devices.Remove(device);
                    return true;
                }
                if(!j.Recycle)
                {
                    var packed=device.Copy();packed.CartridgeBody=null;
                    var kit=new MaterialStack{Kind=bodyMaterial,BodyKind=body.Solid,Equipment=device.Kind,
                        Mass=body.SolidMass,Energy=body.Energy,X=j.X,Y=j.Y,PackedDevice=packed};
                    if(device.CartridgeBody==null)Cells[i]=new CellState();
                    DisconnectProcessPorts(device);
                    Devices.Remove(device);
                    kit.MoveTo(this,workerX,workerY);Work.Drop(kit);
                    return true;
                }
                if(device.Kind==DeviceKind.HeatSource || device.Kind==DeviceKind.Scrubber && !thermal || device.Rocket?.Mass>0)return false;
                double captured=device.StoredCO2;
                if(device.CartridgeBody!=null && c.IsSolid && (captured>0 || device.CanisterGas?.GasMass>0))return false;
                if(device.CartridgeBody==null)Cells[i]=new CellState();
                var room=Cells[i];
                if(device.CanisterGas!=null)
                {
                    for(int g=0;g<PhysicsData.GasCount;g++)room.Moles[g]+=device.CanisterGas.Moles[g];
                    room.Energy+=device.CanisterGas.Energy;
                }
                room.Moles[(int)GasKind.CarbonDioxide]+=captured/PhysicsData.MolarMass[(int)GasKind.CarbonDioxide];
                StoredWasteWater+=device.WasteWater;StoredWasteNitrogen+=device.WasteNitrogen;StoredWasteEnergy+=device.WasteEnergy;
                var raw=new MaterialStack{Kind=PhysicsData.IsMetal(body.Solid) || thermal && PhysicsData.Mineable(body.Solid)?body.Solid:ColonyWork.ConstructionMetal(
                    device.Kind==DeviceKind.StarterStore?ColonyJobKind.Storage:ColonyJobKind.RTG),
                    Mass=body.SolidMass-captured,Energy=body.Energy-captured*device.BindingEnergyPerKg+device.BatteryEnergy*(device.Kind==DeviceKind.Battery?1:0),
                    X=j.X,Y=j.Y,CopperParts=device.CopperParts,SilicaParts=device.SilicaParts,ChipParts=device.ChipParts,PlasticParts=device.PlasticParts,
                    OreGrade=body.OreGrade,Minerals=body.Minerals};
                DisconnectProcessPorts(device);
                Devices.Remove(device);
                RefreshFluid(room,i);
                if(raw.Mass>0){raw.MoveTo(this,workerX,workerY);Work.RecoverParts(raw,thermal:thermal);}
                return true;
            }
            if(c.IceMass>1e-8 && (c.Solid==SolidKind.None || j.NeedsMining && c.LooseMaterial))
            {
                double energy=c.IceMass*PhysicsData.IceCp*(c.Temperature-PhysicsData.ReferenceTemperature);
                var ice=new MaterialStack{Kind=SolidKind.WaterCargo,X=j.X,Y=j.Y,Mass=c.IceMass,Energy=energy};
                c.IceMass=c.SnowMass=0;c.FrozenTile=false;c.Energy-=energy;
                RecoverMinedCarbonate(c,j.X,j.Y,workerX,workerY);
                RefreshFluid(c,i);ice.MoveTo(this,workerX,workerY);Work.Drop(ice);
                return true;
            }
            if(!c.IsSolid && (!c.LooseMaterial || j.NeedsMining) && c.AmmoniumCarbonate>1e-9)
            {
                RecoverMinedCarbonate(c,j.X,j.Y,workerX,workerY);
                RefreshFluid(c,i);
                return true;
            }
            if(!j.NeedsMining && !c.IsSolid && !c.LooseMaterial && !Ladders[i] && !Platforms[i] && Stairs[i]==0)
            {
                if(GasPipes[i]!=null)return RemoveConduit(i,false,workerX,workerY);
                if(LiquidPipes[i]!=null)return RemoveConduit(i,true,workerX,workerY);
                if(Wires[i])return ToggleWire(j.X,j.Y);
            }
            if(c.LooseMaterial && c.SolidMass>0)
            {
                if(c.MeltFraction>0)return false;
                RecoverMineralDeposit(c,i,j.X,j.Y,workerX,workerY);
                return true;
            }
            if(c.IsSolid)
            {
                if(!PhysicsData.Mineable(c.Solid) || c.MeltFraction>0 || DeviceAt(j.X,j.Y)!=null)return false;
                var stack=new MaterialStack{X=j.X,Y=j.Y,Kind=c.Solid==SolidKind.Insulation?SolidKind.Rock:c.Solid,OreGrade=c.OreGrade,Minerals=c.Minerals,Mass=c.SolidMass,Energy=c.MineralEnergyAt(c.Temperature)};
                RecoverMinedCarbonate(c,j.X,j.Y,workerX,workerY);
                c.Energy-=stack.Energy;c.Solid=SolidKind.None;c.SolidMass=0;c.Minerals=default;c.OreGrade=0;
                c.Energy-=flow.ClearAt(i);c.ResolveTemperature();stack.MoveTo(this,workerX,workerY);Work.Drop(stack);
            }
            else
            {
                if(Work.Structures[i]!=null){var p=Work.Structures[i];p.MoveTo(this,workerX,workerY);Work.Drop(p);Work.Structures[i]=null;}
                Ladders[i]=Platforms[i]=false;Stairs[i]=0;
            }
            return true;
        }
        private void RecoverMineralDeposit(CellState cell,int index,int x,int y,int workerX,int workerY)
        {
            var recovered=new MaterialStack{Kind=cell.Solid,OreGrade=cell.OreGrade,Minerals=cell.Minerals,
                Mass=cell.SolidMass,Energy=cell.MineralEnergyAt(cell.Temperature),X=x,Y=y};
            RecoverMinedCarbonate(cell,x,y,workerX,workerY);
            cell.Energy-=recovered.Energy;
            cell.Solid=SolidKind.None;cell.SolidMass=0;cell.LooseMaterial=false;cell.SolidifiedDeposit=false;
            cell.Minerals=default;cell.OreGrade=0;
            RefreshFluid(cell,index);
            recovered.MoveTo(this,workerX,workerY);
            Work.Drop(recovered);
        }

        private void RecoverMinedCarbonate(CellState c,int x,int y,int workerX,int workerY)
        {
            if(c.AmmoniumCarbonate<=1e-9)return;
            var crystals=new MaterialStack{Kind=SolidKind.Carbonate,X=x,Y=y,
                Mass=c.AmmoniumCarbonate,Energy=c.AmmoniumCarbonate*CarbonateSpecific(c)};
            c.AmmoniumCarbonate=0;c.Energy-=crystals.Energy;
            crystals.MoveTo(this,workerX,workerY);Work.Drop(crystals);
        }
        internal int BuildDisplacementTarget(int x,int y)
        {
            int i=Index(x,y);var source=Cells[i];
            double displaced=source.LiquidMass/PhysicsData.WaterDensity+source.IceMass/PhysicsData.IceDensity+source.CryogenicVolume+source.CarbonateVolume+source.MineralVolume;
            for(int d=0;d<4;d++)
            {
                int n=PipeNeighbour(i,d);
                if(n<0 || Cells[n].IsSolid || HatchBetween(x,y,n%Width,n/Width))continue;
                var dest=Cells[n];
                if(displaced+dest.MineralVolume+dest.CarbonateVolume+dest.CryogenicVolume+dest.IceMass/PhysicsData.IceDensity+dest.LiquidMass/PhysicsData.WaterDensity<CellVolume*.95)
                    return n;
            }
            return -1;
        }
        // For a submerged order, raise an equal volume of water through the
        // connected column. Preflight all transfers before moving any water.
        internal bool SpaceForCarbonate(int index,double kg,bool apply)
        {
            var cell=Cells[index];
            if(cell.IsSolid)return false;
            double needed=(cell.MineralVolume+cell.CarbonateVolume+kg/CellState.CarbonateDensity+
                cell.CryogenicVolume+cell.IceMass/PhysicsData.IceDensity-.9999*CellVolume)*PhysicsData.WaterDensity+cell.LiquidMass;
            if(needed<=1e-9)return true;
            int top=index;
            double remaining=needed;
            var transfers=apply?new List<double>():null;
            while(remaining>1e-9)
            {
                int next=top+Width;
                if(Cells[top].BulkWater+1e-9<remaining || next>=Cells.Length || !CanReceiveFreeWater(next) ||
                    HatchBetween(top%Width,top/Width,next%Width,next/Width))return false;
                transfers?.Add(remaining);
                top=next;
                remaining-=Math.Max(0,Cells[top].WaterCapacity(CellVolume)-Cells[top].LiquidMass);
            }
            if(apply)
            {
                for(int dest=top;dest>index;dest-=Width)
                {
                    MoveWater(dest-Width,dest,transfers[(dest-index)/Width-1],true);
                }
            }
            return true;
        }

        internal bool BuildForJob(ColonyJob j)
        {
            if(j.IsPipeEdgeOrder)
            {
                bool liquid=ColonyWork.UtilityLayer(j.Kind)==2;
                if(ColonyWork.IsRemoval(j.Kind))
                    return RemovePipeSpan(j.Edge,liquid,j.Worker?.X??j.X,j.Worker?.Y??j.Y);
                if(j.Delivered==null)return false;
                if(j.Material==SolidKind.HeatResistantAlloy)j.Delivered.Kind=j.Material;
                if(!InstallPipeSpan(j.Edge,liquid,j.Delivered,j.PipeInsulated))return false;
                j.Delivered=null;
                return true;
            }
            if(j.IsWireEdgeOrder)
            {
                if(j.Kind==ColonyJobKind.RemoveWire)return RemoveWireSpan(j.Edge);
                if(j.Delivered==null)return false;
                j.Delivered.HighVoltageWire=j.HighVoltageWire;
                if(!InstallWireSpan(j.Edge,j.WireGauge,j.Delivered))return false;
                j.Delivered=null;
                return true;
            }
            if(j.Kind==ColonyJobKind.Wire)
            {
                int node=Index(j.X,j.Y);bool replacing=Wires[node];
                if(j.Delivered!=null)j.Delivered.HighVoltageWire=j.HighVoltageWire;
                if(replacing && !j.ReplaceUtility || !InstallWire(j.X,j.Y,j.WireGauge,j.Delivered))return false;
                j.Delivered=null;
                if(!replacing)WireClosedEdges[node]=j.PipeClosedEdges;return true;
            }
            if(j.Kind==ColonyJobKind.RemoveWire)return Wires[Index(j.X,j.Y)] && ToggleWire(j.X,j.Y);
            if(ColonyWork.IsRemoval(j.Kind))return RemoveConduit(Index(j.X,j.Y),j.Kind==ColonyJobKind.RemoveLiquidPipe,j.Worker==null?j.X:j.Worker.X,j.Worker==null?j.Y:j.Worker.Y);
            if(ColonyWork.IsNetwork(j.Kind))
            {
                var nodes=j.Kind==ColonyJobKind.GasPipe?GasPipes:LiquidPipes;
                int n=Index(j.X,j.Y);
                var old=nodes[n];
                if(old!=null && !old.Decommissioned && !j.ReplaceUtility || j.Delivered==null)return false;
                if(j.Delivered.Kind==SolidKind.MixedRock)j.Delivered.Kind=SolidKind.Rock;
                if(j.Material==SolidKind.HeatResistantAlloy)j.Delivered.Kind=SolidKind.HeatResistantAlloy;
                nodes[n]=new Conduit{Wall=j.Delivered,Insulated=j.PipeInsulated,Valve=old?.Valve??j.PipeValve,
                    ClosedEdges=old?.ClosedEdges??j.PipeClosedEdges,Contents=old?.Contents??new CellState(),
                    EdgeWalls=old?.EdgeWalls,InsulatedEdges=old?.InsulatedEdges??0};
                if(old?.Wall!=null)Work.RecoverParts(old.Wall);
                j.Delivered=null;
                return true;
            }
            int i=Index(j.X,j.Y);var supply=j.Delivered;
            if(supply==null && j.ManualControls && !j.InlineValve &&
                (j.Kind==ColonyJobKind.GasVent && GasPipes[i]!=null || j.Kind==ColonyJobKind.LiquidVent && LiquidPipes[i]!=null))
                supply=new MaterialStack{Kind=SolidKind.Aluminium,X=j.X,Y=j.Y};
            if(supply==null)return false;
            if(j.Kind==ColonyJobKind.AddCarbonate)
            {
                if(supply.Kind!=SolidKind.Carbonate || !SpaceForCarbonate(i,supply.Mass,true))return false;
                supply.MoveTo(this,j.X,j.Y);
                Cells[i].AmmoniumCarbonate+=supply.Mass;
                Cells[i].Energy+=supply.Energy;
                j.Delivered=null;
                RefreshFluid(Cells[i],i);
                return true;
            }
            if(ColonyWork.IsGearOrder(j.Kind))
            {
                double plastic=j.Kind==ColonyJobKind.SpaceSuit?Colonist.SuitPlasticKg:2;
                if(DeviceAt(j.X,j.Y)?.Kind!=DeviceKind.GearWorkstation || supply.Kind!=SolidKind.Iron ||
                    supply.Equipment!=DeviceKind.None || Math.Abs(supply.Mass-(plastic+Colonist.CylinderIronKg))>1e-7 ||
                    Math.Abs(supply.PlasticParts-plastic)>1e-7)return false;
                supply.Equipment=j.Kind==ColonyJobKind.SpaceSuit?DeviceKind.SpaceSuit:DeviceKind.CylinderMask;
                Work.Drop(supply);j.Delivered=null;return true;
            }
            if(j.Kind==ColonyJobKind.AirMover || j.Kind==ColonyJobKind.Hatch){bool v=j.OnEdge?j.EdgeVertical:j.Kind==ColonyJobKind.Hatch? !j.Horizontal:supply.PackedMover==null?supply.Vertical:supply.PackedMover.Vertical;if(EdgeBuildingAt(new GridEdge(j.X,j.Y,v))!=null || j.Airlock && !AirlockSite(j.Edge))return false;if(!Contains(j.X+(v?0:1),j.Y+(v?1:0)) || j.Kind!=ColonyJobKind.Hatch && (At(j.X,j.Y).IsSolid || At(j.X+(v?0:1),j.Y+(v?1:0)).IsSolid))return false;var mover=supply.PackedMover??new AirMover{Vertical=v,IsHatch=j.Kind==ColonyJobKind.Hatch};mover.Airlock=j.Airlock;mover.ManualControls=j.ManualControls;mover.Vertical=v;mover.X=j.X;mover.Y=j.Y;supply.PackedMover=null;mover.Body=supply;AirMovers.Add(mover);j.Delivered=null;return true;}
            if(j.Kind==ColonyJobKind.Scrubber || j.Kind==ColonyJobKind.Heater || j.Kind==ColonyJobKind.Dehumidifier || j.Kind==ColonyJobKind.EnvironmentMonitor || j.Kind==ColonyJobKind.Battery || ColonyWork.IsLifeSupport(j.Kind) || ColonyWork.IsIndustry(j.Kind))
            {
                if(DeviceAt(j.X,j.Y)!=null || Cells[i].IsSolid || j.Kind==ColonyJobKind.RescueRocket && !RocketSite(j.X,j.Y))return false;
                var device=supply.PackedDevice??new SimulationDevice{Kind=DeviceKind.Scrubber,SpareCartridges=new double[0]};if(j.Kind==ColonyJobKind.Dehumidifier && (supply.PackedDevice==null || supply.PackedDevice.Kind!=DeviceKind.Dehumidifier))device.MaximumPower=1200;if(ColonyWork.IsIndustry(j.Kind) && supply.PackedDevice==null)device.MaximumPower=j.Kind==ColonyJobKind.Refinery?2000:j.Kind==ColonyJobKind.Electrolyser?5000:j.Kind==ColonyJobKind.FuelCell || j.Kind==ColonyJobKind.VoltageRegulator?5000:200;if(j.Kind==ColonyJobKind.AlgaePlanter && supply.PackedDevice==null){device.MaximumPower=8000;device.ProcessingRate=.0002;}if(supply.PackedDevice==null && (j.Kind==ColonyJobKind.HaberBosch || j.Kind==ColonyJobKind.AmmoniaCatalyst)){device.MaximumPower=j.Kind==ColonyJobKind.HaberBosch?2000:0;device.ProcessingRate=.001;}device.Kind=j.Kind==ColonyJobKind.FillingStation?DeviceKind.FillingStation:j.Kind==ColonyJobKind.GearWorkstation?DeviceKind.GearWorkstation:j.Kind==ColonyJobKind.RescueRocket?DeviceKind.RescueRocket:j.Kind==ColonyJobKind.Storage?DeviceKind.StarterStore:j.Kind==ColonyJobKind.Toilet?DeviceKind.Toilet:j.Kind==ColonyJobKind.AlgaePlanter?DeviceKind.AlgaePlanter:j.Kind==ColonyJobKind.Battery?DeviceKind.Battery:ColonyWork.IsIndustry(j.Kind)?ColonyWork.IndustryKind(j.Kind):j.Kind==ColonyJobKind.EnvironmentMonitor?DeviceKind.EnvironmentMonitor:j.Kind==ColonyJobKind.Heater?DeviceKind.Heater:j.Kind==ColonyJobKind.Dehumidifier?DeviceKind.Dehumidifier:DeviceKind.Scrubber;if(device.IsVent){device.ManualControls=j.ManualControls;device.InlineValve=j.InlineValve;device.Horizontal=j.Horizontal;}
                if(device.Kind==DeviceKind.RescueRocket)
                {
                    if(device.Rocket==null)device.Rocket=new RocketCargo();
                    device.Rocket.LargeHull=true;
                }
                if(device.Kind==DeviceKind.FillingStation || device.Kind==DeviceKind.RescueRocket || device.Kind==DeviceKind.GearWorkstation)device.ManualControls=true;
                if(supply.PackedDevice==null && HasRatedInput(device.Kind))device.RatedInputVoltage=24;
                if(device.IsPump)device.InlineValve=true;
                if(device.Kind==DeviceKind.LiquidPump && device.PortMode!=2)
                    device.PortMode=j.ReverseLiquidPump?1:0;
                if(device.IsFabricator && supply.PackedDevice==null)
                {device.MaximumPower=device.Kind==DeviceKind.Fabricator?3000:1500;device.ProcessingRate=device.Kind==DeviceKind.Fabricator?.015:.005;}
                if(device.Kind==DeviceKind.GasPump && supply.PackedDevice==null)
                {
                    device.PumpModel=j.PumpModel==GasPumpModel.Legacy?GasPumpModel.Utility:j.PumpModel;
                    var spec=GasPumpSpec.For(device.PumpModel);
                    device.ProcessingRate=spec.RatedFlow;
                    device.MaximumPower=spec.Power;
                    device.VoltsPerKilopascal=spec.Gearing;
                }
                if(device.Kind==DeviceKind.LiquidPump && supply.PackedDevice==null)
                {
                    device.SmallLiquidPump=j.SmallLiquidPump;
                    device.ProcessingRate=device.LiquidRatedFlow;
                }
                if(device.Kind==DeviceKind.Battery && supply.PackedDevice==null){device.BatteryEnergy=0;device.MaximumPower=5000;}
                if(device.Kind==DeviceKind.GasCanister)device.Enabled=false;
                if(device.IsInlinePump || device.Kind==DeviceKind.VoltageRegulator || j.Kind==ColonyJobKind.Electrolyser || j.Kind==ColonyJobKind.FuelCell)
                    device.Horizontal=j.Horizontal;
                var builtInPipe=device.Kind==DeviceKind.AlgaePlanter || device.Kind==DeviceKind.LiquidVent || device.Kind==DeviceKind.LiquidPump && device.IsInlinePump
                    ?LiquidPipes:device.Kind==DeviceKind.GasVent || device.Kind==DeviceKind.GasPump && device.IsInlinePump?GasPipes:null;
                if(builtInPipe!=null && builtInPipe[i]==null)
                {
                    if(supply.PackedDevice!=null)return false;
                    // Reuse the existing line or make a segment from the device's metal.
                    var wall=supply.Copy();
                    wall.Equipment=DeviceKind.None;
                    wall.PackedDevice=null;
                    wall.CopperParts=wall.ChipParts=wall.SilicaParts=wall.PlasticParts=0;
                    wall.X=j.X;wall.Y=j.Y;
                    wall.Mass=2;
                    if(device.IsSteamTurbine)
                    {
                        wall.Kind=SolidKind.HeatResistantAlloy;
                        wall.Mass+=1;
                        wall.CopperParts=1;
                        supply.CopperParts-=1;
                    }
                    wall.Energy=supply.Energy*(wall.Mass/supply.Mass);
                    supply.Mass-=wall.Mass;supply.Energy-=wall.Energy;
                    builtInPipe[i]=new Conduit{Wall=wall,ClosedEdges=j.PipeClosedEdges};
                }
                if(device.IsVent && !device.InlineValve && device.ManualControls &&
                    supply.PackedDevice==null && supply.Mass>0)
                {
                    Work.RecoverParts(supply);
                    supply=new MaterialStack{Kind=SolidKind.Aluminium,X=j.X,Y=j.Y};
                }
                if(supply.PackedDevice==null){device.CopperParts=supply.CopperParts;device.SilicaParts=supply.SilicaParts;device.ChipParts=supply.ChipParts;device.PlasticParts=supply.PlasticParts;}
                device.X=j.X;device.Y=j.Y;device.CartridgeBody=new CellState{Solid=j.Kind==ColonyJobKind.Peltier?SolidKind.Generator:supply.BodyKind==SolidKind.None?(ColonyWork.IsIndustry(j.Kind) || ColonyWork.IsLifeSupport(j.Kind)?supply.Kind:j.Material):supply.BodyKind,OreGrade=supply.OreGrade,Minerals=supply.Minerals,SolidMass=supply.Mass,Energy=supply.Energy};Devices.Add(device);
                Devices[Devices.Count-1].CartridgeBody.ResolveTemperature();j.Delivered=null;return true;
            }
            if(j.Kind==ColonyJobKind.Wall || j.Kind>=ColonyJobKind.RTG)
            {
                CellState old=Cells[i];if(old.IsSolid || old.LooseMaterial && old.SolidMass>0)return false;
                int target=BuildDisplacementTarget(j.X,j.Y);
                if(old.TotalMass>0 && target<0)return false;
                // Stop local flow, recover kinetic energy as heat, then displace
                // the entire fluid parcel instead of deleting it to make a wall.
                double recovered=-flow.ClearAt(i);
                if(target>=0)
                {
                    CellState dest=Cells[target];double kinetic=flow.TotalKinetic;
                    for(int s=0;s<PhysicsData.GasCount;s++)dest.Moles[s]+=old.Moles[s];
                    if(old.CryogenicMoles!=null)
                    {
                        if(dest.CryogenicMoles==null)dest.CryogenicMoles=new double[PhysicsData.GasCount];
                        for(int s=0;s<PhysicsData.GasCount;s++)dest.CryogenicMoles[s]+=old.CryogenicMoles[s];
                    }
                    dest.DissolvedNitrogen+=old.DissolvedNitrogen;dest.DissolvedAmmonia+=old.DissolvedAmmonia;dest.AmmoniumCarbonate+=old.AmmoniumCarbonate;dest.DissolvedCO2+=old.DissolvedCO2;dest.LiquidMass+=old.LiquidMass;dest.CollectedWater+=old.CollectedWater;dest.IceMass+=old.IceMass;dest.SnowMass+=old.SnowMass;
                    dest.Energy+=old.Energy+recovered+old.TotalMass*Gravity*CellSize*(j.Y-target/Width);
                    Cells[i]=new CellState{Solid=j.Kind==ColonyJobKind.Peltier?SolidKind.Generator:supply.BodyKind==SolidKind.None?(ColonyWork.IsIndustry(j.Kind) || ColonyWork.IsLifeSupport(j.Kind)?supply.Kind:j.Material):supply.BodyKind,OreGrade=supply.OreGrade,Minerals=supply.Minerals,SolidMass=supply.Mass,Energy=supply.Energy};
                    flow.RefreshCell(target);dest.Energy-=flow.TotalKinetic-kinetic;dest.ResolveTemperature();
                }
                else Cells[i]=new CellState{Solid=j.Kind==ColonyJobKind.Peltier?SolidKind.Generator:supply.BodyKind==SolidKind.None?(ColonyWork.IsIndustry(j.Kind) || ColonyWork.IsLifeSupport(j.Kind)?supply.Kind:j.Material):supply.BodyKind,OreGrade=supply.OreGrade,Minerals=supply.Minerals,SolidMass=supply.Mass,Energy=supply.Energy+recovered+old.Energy};
                Cells[i].ResolveTemperature();
                // Clear loose supplies from the new wall's footprint.
                if(j.Worker!=null)foreach(var p in Work.Piles)if(p.X==j.X && p.Y==j.Y)p.MoveTo(this,j.Worker.X,j.Worker.Y);
            }
            else
            {
                Work.Structures[i]=supply;
                if(j.Kind==ColonyJobKind.Ladder)Ladders[i]=true;
                else if(j.Kind==ColonyJobKind.Platform)Platforms[i]=true;
                else Stairs[i]=j.Kind==ColonyJobKind.StairsLeft?-1:1;
            }
            if(j.Kind>=ColonyJobKind.RTG){var device=supply.PackedDevice??new SimulationDevice{Kind=j.Kind==ColonyJobKind.RTG?DeviceKind.HeatSource:j.Kind==ColonyJobKind.Battery?DeviceKind.Battery:DeviceKind.Generator,Horizontal=j.Horizontal,HeatPower=DefaultRtgHeatPower,SpareCartridges=new double[0]};if(j.Kind==ColonyJobKind.Peltier){device.Horizontal=j.Horizontal;if(supply.PackedDevice==null || device.MaximumPower==400 && device.HeatConductance==20 && device.VoltagePerKelvin==.2)device.SetRtgDefaults();}if(supply.PackedDevice==null){device.CopperParts=supply.CopperParts;device.SilicaParts=supply.SilicaParts;device.ChipParts=supply.ChipParts;device.PlasticParts=supply.PlasticParts;}device.X=j.X;device.Y=j.Y;Devices.Add(device);}
            j.Delivered=null;return true;
        }
    }
}
