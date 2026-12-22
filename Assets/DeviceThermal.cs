using System;
namespace EntropyIncluded
{
    public sealed partial class EntropySimulation
    {
        public AirMover EdgeBuildingAt(GridEdge edge){return AirMovers.Find(m=>m.Covers(edge));}
        public bool AddTestingEdge(AirMover mover)
        {
            if(!mover.Edge.Valid(this) || EdgeBuildingAt(mover.Edge)!=null || mover.Airlock && !AirlockSite(mover.Edge) || !mover.IsHatch && (At(mover.X,mover.Y).IsSolid || At(mover.Edge.OtherX,mover.Edge.OtherY).IsSolid))return false;
            mover.Body=new MaterialStack{Kind=SolidKind.Aluminium,Equipment=DeviceKind.AirMoverKit,X=mover.X,Y=mover.Y,Mass=mover.Airlock?32:mover.IsHatch?20:10};mover.Body.Energy=mover.Body.Mass*900*(At(mover.X,mover.Y).Temperature-PhysicsData.ReferenceTemperature);
            AirMovers.Add(mover);EditedMass+=mover.Body.Mass;EditedEnergy+=mover.Body.Energy+mover.Body.Mass*Gravity*CellSize*mover.Y;return true;
        }
        internal void RecoverEdge(AirMover mover,int workerX,int workerY,bool recycle=false,bool thermal=false)
        {
            if(mover.Body==null){mover.Body=new MaterialStack{Kind=SolidKind.Aluminium,Equipment=DeviceKind.AirMoverKit,X=mover.X,Y=mover.Y,Mass=mover.Airlock?32:mover.IsHatch?20:10};mover.Body.Energy=mover.Body.Mass*900*(At(mover.X,mover.Y).Temperature-PhysicsData.ReferenceTemperature);EditedMass+=mover.Body.Mass;EditedEnergy+=mover.Body.Energy+mover.Body.Mass*Gravity*CellSize*mover.Y;}
            var kit=mover.Body;kit.Equipment=DeviceKind.AirMoverKit;kit.PackedMover=mover.Copy();kit.PackedMover.Body=null;kit.PackedDevice=null;kit.BodyKind=SolidKind.None;AirMovers.Remove(mover);kit.MoveTo(this,workerX,workerY);
            if(recycle){kit.Equipment=DeviceKind.None;kit.PackedMover=null;Work.RecoverParts(kit,thermal:thermal);}
            else Work.Drop(kit);
        }
        public CellState DeviceBody(SimulationDevice d){return d.CartridgeBody??At(d.X,d.Y);}
        public double DeviceTemperature(SimulationDevice d){return DeviceBody(d).Temperature;}
        public static double StackTemperature(MaterialStack body){return body==null?double.NaN:PhysicsData.ReferenceTemperature+body.Energy/(body.Mass*PhysicsData.Solids[(int)body.Kind].HeatCapacity);}
        void ExchangeBodies(double dt)
        {
            foreach(var d in Devices)if(d.CartridgeBody!=null)ExchangeBodyHeat(d.CartridgeBody,At(d.X,d.Y),d.Kind==DeviceKind.AlgaePlanter?400:d.Kind==DeviceKind.Scrubber?200*Math.Sqrt(1+4*(velocityX[Index(d.X,d.Y)]*velocityX[Index(d.X,d.Y)]+velocityY[Index(d.X,d.Y)]*velocityY[Index(d.X,d.Y)])):20,dt);
            foreach(var p in Work.Structures)if(p!=null)ExchangePipeHeat(At(p.X,p.Y),p,p.Mass*PhysicsData.Solids[(int)p.Kind].HeatCapacity,5,dt);
            foreach(var m in AirMovers)if(m.Body!=null)
            {
                double capacity=m.Body.Mass*PhysicsData.Solids[(int)m.Body.Kind].HeatCapacity;
                ExchangePipeHeat(At(m.X,m.Y),m.Body,capacity,10,dt);
                ExchangePipeHeat(At(m.Edge.OtherX,m.Edge.OtherY),m.Body,capacity,10,dt);
            }
        }
        static void ExchangeBodyHeat(CellState body,CellState room,double conductance,double dt)
        {
            if(body.HeatCapacity<=1e-12 || room.HeatCapacity<=1e-12)return;
            double reduced=1/(1/body.HeatCapacity+1/room.HeatCapacity);
            double q=(body.Temperature-room.Temperature)*reduced*(1-Math.Exp(-conductance*dt/reduced));
            body.Energy-=q;room.Energy+=q;body.ResolveTemperature();room.ResolveTemperature();
        }
        internal static bool FullyMelted(SolidKind kind,double mass,double energy)
        {
            var material=PhysicsData.Solids[(int)kind];
            return mass>0 && material.FusionHeat>0 && energy>=mass*
                (material.HeatCapacity*(material.MeltingPoint-PhysicsData.ReferenceTemperature)+material.FusionHeat);
        }

        internal void ReleaseHotMaterial(MaterialStack material)
        {
            if(material.Mass<=1e-9)return;
            var definition=PhysicsData.Solids[(int)material.Kind];
            if(definition.FusionHeat>0 && material.Energy>material.Mass*definition.HeatCapacity*
                (definition.MeltingPoint-PhysicsData.ReferenceTemperature))
            {
                int i=Index(material.X,material.Y);
                var cell=Cells[i];
                double volume=material.Mass/definition.Density;
                if(!cell.IsSolid && (cell.Solid==SolidKind.None || cell.Solid==material.Kind) &&
                    volume<=MeltRoom(cell))
                {
                    cell.Minerals=RockComposition.Mix(cell.Minerals,cell.SolidMass,material.Minerals,material.Mass);
                    cell.OreGrade=(cell.OreGrade*cell.SolidMass+material.OreGrade*material.Mass)/
                        (cell.SolidMass+material.Mass);
                    cell.Solid=material.Kind;
                    cell.SolidMass+=material.Mass;
                    cell.LooseMaterial=true;
                    cell.Energy+=material.Energy;
                    RefreshFluid(cell,i);
                    return;
                }
            }
            // A wall or incompatible deposit can leave no room for the melt.
            // Keep the hot scrap and its energy instead of overwriting the tile.
            Work.Drop(material);
        }

        internal void StepEquipmentMelting()
        {
            for(int i=Devices.Count-1;i>=0;i--)
            {
                var device=Devices[i];
                if(device.ThermallyDestroyed || device.Kind==DeviceKind.Thermostat)continue;
                var body=DeviceBody(device);
                if(device.Kind==DeviceKind.HeatSource)
                {
                    if(!FullyMelted(SolidKind.Aluminium,body.SolidMass,body.Energy))continue;
                    MeltRtgHousing(device,body);
                }
                else
                {
                    if((device.CartridgeBody==null && !body.IsSolid) || !FullyMelted(body.Solid,body.SolidMass,body.Energy))continue;
                    if(!MineForJob(new ColonyJob{X=device.X,Y=device.Y,Kind=ColonyJobKind.Mine,Recycle=true},device.X,device.Y,true))
                    {
                        device.ThermallyDestroyed=true;
                        device.Integrity=0;device.Enabled=false;
                    }
                }
                if(device.IsVent && !device.InlineValve && !Devices.Contains(device))
                    Devices.Add(new SimulationDevice{Kind=device.Kind,X=device.X,Y=device.Y,ManualControls=true,
                        CartridgeBody=new CellState{Solid=SolidKind.Aluminium}});
                QueueWarning("equipment_melted",$"{device.Kind} melted at ({device.X}, {device.Y}).",(device.X,device.Y));
            }
            for(int i=AirMovers.Count-1;i>=0;i--)
            {
                var equipment=AirMovers[i];
                var body=equipment.Body;
                if(body!=null && FullyMelted(body.Kind,body.Mass,body.Energy))
                    RecoverEdge(equipment,equipment.X,equipment.Y,true,true);
            }
        }

        private void MeltRtgHousing(SimulationDevice device,CellState body)
        {
            int index=Index(device.X,device.Y);
            if(device.CartridgeBody==null)Cells[index]=new CellState();
            // The failed assembly leaves an inert housing and an active
            // radioactive core. Heat production follows the surviving core.
            var shell=new MaterialStack{Kind=SolidKind.Aluminium,X=device.X,Y=device.Y,
                Mass=body.SolidMass*.8,Energy=body.Energy*.8};
            device.CartridgeBody=new CellState{Solid=SolidKind.Machine,SolidMass=body.SolidMass-shell.Mass,
                Energy=body.Energy-shell.Energy};
            device.CartridgeBody.ResolveTemperature();
            device.ThermallyDestroyed=true;device.Integrity=0;device.Enabled=false;
            ReleaseHotMaterial(shell);
        }
        void HeatDevice(SimulationDevice d,double joules){var body=DeviceBody(d);body.Energy+=joules;body.ResolveTemperature();}
    }
}
