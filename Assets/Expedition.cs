using System;
using System.Collections.Generic;

namespace EntropyIncluded
{
    [Serializable]
    public sealed class RocketCargo
    {
        public double OxygenKg,HydrogenKg,PropellantHeat,FoodCarbon,FoodNitrogen,FoodEnergy;
        public CellState Water=new CellState();
        public bool Launched,LargeHull;
        public double Mass=>OxygenKg+HydrogenKg+Water.TotalMass+
            FoodCarbon*EntropySimulation.FoodBaseMassPerCarbon+EntropySimulation.NutrientMass(FoodNitrogen);
        public double Energy=>PropellantHeat+HydrogenKg/PhysicsData.MolarMass[1]*PhysicsData.HydrogenChemicalPerMole+
            Water.Energy+EntropySimulation.CellChemical(Water)+FoodEnergy+FoodNitrogen*EntropySimulation.NutrientChemicalPerKg;
        public RocketCargo Copy()
        {
            var copy=(RocketCargo)MemberwiseClone();
            copy.Water=Water?.Copy();
            return copy;
        }
        public void AddElements(ref ElementInventory inventory)
        {
            inventory.Oxygen+=OxygenKg;
            inventory.Hydrogen+=HydrogenKg;
            inventory.AddCell(Water);
            inventory.AddFood(FoodCarbon,FoodNitrogen);
        }
    }

    public sealed partial class EntropySimulation
    {
        public const double RocketOxygenKg=120,RocketHydrogenKg=15,RocketWaterKg=30,RocketFoodCarbon=3;
        public bool ExpeditionWon=>Devices.Exists(d=>d.Rocket?.Launched==true);

        public const int RocketWidth=3,RocketHeight=5;
        public SimulationDevice RocketAt(int x,int y)
        {
            if(y<Height-8)return null;
            foreach(var device in Devices)
                if(device.Rocket?.LargeHull==true && Math.Abs(x-device.X)<=1 &&
                    y>=device.Y && y<device.Y+RocketHeight)return device;
            return null;
        }

        public bool RocketSite(int x,int y)=>RocketSite(x,y,true,null);

        private bool RocketSite(int x,int y,bool large,SimulationDevice existing)
        {
            int firstX=large?x-1:x,lastX=large?x+1:x;
            int lowest=Math.Max(1,Height-(large?8:5));
            if(!OpenTop || y<lowest || !Contains(x-1,y) || !Contains(x+1,y) ||
                large && !Contains(x,y+RocketHeight-1))return false;
            for(int column=firstX;column<=lastX;column++)
            {
                var ground=At(column,y-1);
                if(!ground.IsSolid && !Platforms[Index(column,y-1)])return false;
                for(int above=y;above<Height;above++)
                {
                    int index=Index(column,above);
                    bool hull=large && above<y+RocketHeight;
                    var device=DeviceAt(column,above);
                    var rocket=RocketAt(column,above);
                    if(At(column,above).IsSolid || device!=null && device!=existing ||
                        rocket!=null && rocket!=existing || above>y && HatchBetween(column,above-1,column,above) ||
                        hull && (Ladders[index] || Stairs[index]!=0 || Platforms[index]))return false;
                }
            }
            return true;
        }

        internal bool RocketSite(SimulationDevice rocket)=>RocketSite(rocket.X,rocket.Y,rocket.Rocket.LargeHull,rocket);

        internal static void ValidateRocket(SimulationDevice device)
        {
            if(device?.Rocket==null)
            {
                if(device?.Kind==DeviceKind.RescueRocket)throw new ArgumentException("Missing rocket cargo.");
                return;
            }
            var cargo=device.Rocket;
            if(device.Kind!=DeviceKind.RescueRocket || !ValidCargoAmount(cargo.OxygenKg,RocketOxygenKg) ||
                !ValidCargoAmount(cargo.HydrogenKg,RocketHydrogenKg) ||
                !ValidCargoAmount(cargo.FoodCarbon,RocketFoodCarbon) ||
                !ValidCargoAmount(cargo.FoodNitrogen,double.MaxValue) ||
                !PhysicsData.Finite(cargo.PropellantHeat) || !PhysicsData.Finite(cargo.FoodEnergy) ||
                cargo.Water==null || !ValidCell(cargo.Water) || cargo.Water.Solid!=SolidKind.None ||
                cargo.Water.GasMoles!=0 || cargo.Water.CryogenicMass!=0 || cargo.Water.IceMass!=0 ||
                !ValidCargoAmount(cargo.Water.LiquidMass,RocketWaterKg))
                throw new ArgumentException("Invalid rocket cargo.");
        }
        private static bool ValidCargoAmount(double value,double limit)=>PhysicsData.Finite(value) && value>=0 && value<=limit+1e-7;

        public bool FillGearCylinder(Colonist person,MaterialStack gear,out string message)
        {
            if(!Colonists.Contains(person) || person.Condition==ColonistCondition.Dead ||
                gear==null || !Work.GearWithinReach(person).Contains(gear))
            {message="Select nearby gear before filling it.";return false;}
            var station=DeviceAt(gear.X,gear.Y);
            bool CanFill(SimulationDevice bench)
            {
                if(bench?.Kind!=DeviceKind.FillingStation || !bench.Enabled || bench.Integrity<=0)return false;
                var pipe=ActivePipe(Index(bench.X,bench.Y),false);
                return pipe!=null && !pipe.Ruptured && pipe.Contents.GasMoles>1e-8 && ValveAllowsFlow(pipe,false);
            }
            // Nearby gear can stay on its bench or in storage.
            if(!CanFill(station))
                station=Devices.Find(bench=>CanFill(bench) &&
                    ColonyWork.InReach(this,person.X,person.Y,bench.X,bench.Y));
            if(station==null)
            {message="Stand by a filling station supplied by a gas pipe. Any mixture can be filled.";return false;}
            var inlet=GasPipes[Index(station.X,station.Y)];
            var gas=inlet.Contents;
            double amount=Math.Min(Colonist.SuitOxygenCapacity-gear.CylinderTotal,gas.GasMoles);
            if(amount<=1e-8){message="Cylinder is already full.";return false;}
            double share=amount/gas.GasMoles,energy=0,mass=0;
            if(gear.CylinderExtras==null)gear.CylinderExtras=new double[PhysicsData.GasCount];
            for(int g=0;g<PhysicsData.GasCount;g++)
            {
                double n=gas.Moles[g]*share;
                energy+=n*GasThermalMole(gas,g);
                mass+=n*PhysicsData.MolarMass[g];
                gas.Moles[g]-=n;
                if(g==0)gear.SuitOxygen+=n;
                else gear.CylinderExtras[g]+=n;
            }
            gas.Energy-=energy;
            gas.ResolveTemperature();
            gear.SuitOxygenEnergy+=energy+mass*Gravity*CellSize*(station.Y-gear.Y);
            message=$"Cylinder {gear.CylinderTotal/Colonist.SuitOxygenCapacity:P0} full | {gear.SuitOxygen/gear.CylinderTotal:P1} O2";
            if(gear.CylinderMoles(3)>.01*gear.CylinderTotal || gear.CylinderMoles(5)*101325>Colonist.AmmoniaWarningPa*gear.CylinderTotal || gear.SuitOxygen<.16*gear.CylinderTotal)
                message+=" | Check breathing mix before use!";
            return true;
        }

        private void StepExpedition(double dt)
        {
            foreach(var device in Devices)
                if(device.Rocket!=null && !device.Rocket.Launched && device.Enabled && device.Integrity>0 &&
                    RocketSite(device))LoadRocketLiquids(device,dt);
        }

        internal void LoadRocketLiquids(SimulationDevice device,double dt)
        {
            var cargo=device.Rocket;
            int y=device.Y;
            ReceivePropellant(device.X-1,0,RocketOxygenKg,ref cargo.OxygenKg);
            ReceivePropellant(device.X+1,1,RocketHydrogenKg,ref cargo.HydrogenKg);

            var waterInlet=ActivePipe(Index(device.X,y),true);
            if(waterInlet!=null && !waterInlet.Ruptured)
            {
                var water=waterInlet.Contents;
                if(water.CryogenicMass==0 && water.Dirtiness<=.00002)
                {
                    double amount=Math.Min(Math.Min(water.BulkWater,RocketWaterKg-cargo.Water.LiquidMass),dt*2);
                    if(amount>0)
                    {
                        double energy=MovePipeLiquid(water,cargo.Water,amount,y,y);
                        cargo.Water.Energy+=energy;water.Energy-=energy;
                        water.ResolveTemperature();cargo.Water.ResolveTemperature();
                    }
                }
            }

            void ReceivePropellant(int x,int species,double requirement,ref double stored)
            {
                var inlet=ActivePipe(Index(x,y),true);
                if(inlet==null || inlet.Ruptured)return;
                var liquid=inlet.Contents;
                if(liquid.CryogenicMoles==null || liquid.BulkWater>1e-8 || liquid.IceMass>1e-8)return;
                double molarMass=PhysicsData.MolarMass[species];
                double available=liquid.CryogenicMoles[species]*molarMass;
                // Each intake takes a pure liquid feed and leaves its headspace in the pipe.
                if(available<=1e-10 || liquid.CryogenicMass-available>1e-8)return;
                double mass=Math.Min(Math.Min(requirement-stored,available),dt*.5);
                if(mass<=0)return;
                double moles=Math.Min(liquid.CryogenicMoles[species],mass/molarMass);
                double heat=moles*liquid.CryogenicEnergyPerMole(species);
                liquid.CryogenicMoles[species]-=moles;liquid.Energy-=heat;liquid.ResolveTemperature();
                stored+=moles*molarMass;cargo.PropellantHeat+=heat;
            }
        }

        public bool LoadRocketFood(SimulationDevice device)
        {
            if(device?.Rocket==null || !Devices.Contains(device) || device.Rocket.Launched || device.Integrity<=0)return false;
            var cargo=device.Rocket;
            double amount=Math.Min(FoodCarbon,RocketFoodCarbon-cargo.FoodCarbon);
            if(amount<=0)return false;
            double fraction=amount/FoodCarbon,nitrogen=fraction*FoodNitrogen,energy=fraction*FoodEnergy;
            FoodCarbon-=amount;FoodNitrogen-=nitrogen;FoodEnergy-=energy;
            cargo.FoodCarbon+=amount;cargo.FoodNitrogen+=nitrogen;
            cargo.FoodEnergy+=energy-(amount*FoodBaseMassPerCarbon+NutrientMass(nitrogen))*Gravity*CellSize*device.Y;
            return true;
        }

        public string LaunchBlocker(SimulationDevice device)
        {
            if(device?.Rocket==null || !Devices.Contains(device))return "No rocket at the launch site.";
            if(device.Rocket.Launched)return "Already launched.";
            if(device.Integrity<=0)return "Repair the rocket.";
            if(!RocketSite(device))return "Clear and support the launch site.";
            var cargo=device.Rocket;
            if(cargo.OxygenKg<RocketOxygenKg-1e-7 || cargo.HydrogenKg<RocketHydrogenKg-1e-7 ||
                cargo.Water.LiquidMass<RocketWaterKg-1e-7 || cargo.FoodCarbon<RocketFoodCarbon-1e-7)
                return "Complete the cargo manifest.";
            bool crew=false;
            foreach(var person in Colonists)
            {
                if(person.Condition==ColonistCondition.Dead)continue;
                crew=true;
                if(!ColonyWork.InReach(this,person.X,person.Y,device.X,device.Y))
                    return "Bring all surviving colonists within reach of the rocket.";
            }
            return crew?"":"No surviving crew.";
        }

        public bool LaunchRocket(SimulationDevice device)
        {
            if(IsBusy || ExpeditionWon || !string.IsNullOrEmpty(LaunchBlocker(device)))return false;
            device.Rocket.Launched=true;
            PendingAlert="Rocket launched. The crew is on its way home.";
            AddAlertLocation((device.X,device.Y));
            return true;
        }
    }
}
