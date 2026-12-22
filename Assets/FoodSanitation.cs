using System;
using System.Collections.Generic;
namespace EntropyIncluded
{
    // A deliberately small first life-support loop. Food is tracked as dry
    // nutritional carbon, not a full carbohydrate/protein/electrolyte chemistry.
    public sealed partial class EntropySimulation
    {
        public bool NeedsEnabled;
        public double FoodCarbon,FoodEnergy,StoredWasteWater,StoredWasteEnergy,FoodNitrogen,StoredWasteNitrogen;
        public const double FoodNitrogenRatio=.1;
        // Carbon reservoir is CH1.7O; nitrogen is a separate bound-NH3 pool.
        public const double FoodBaseMassPerCarbon=(.012012+1.7*.00100814+.015999)/.012012;
        public const double FoodWaterPerCarbon=.85*.01801528/.012012;
        public const double FoodCarbonMolarMass=.012012; // CO2 - O2 in this model
        public const double FoodChemicalPerKg=393500/FoodCarbonMolarMass;
        public const double FoodDietaryPerKg=20000000;
        public const double FoodReserveJoules=600000;
        IEnumerable<SimulationDevice> NeedsInventories()
        {
            foreach(var d in Devices)yield return d;
            foreach(var p in Work.Piles)if(p.PackedDevice!=null)yield return p.PackedDevice;
            foreach(var p in Work.Structures)if(p!=null && p.PackedDevice!=null)yield return p.PackedDevice;
            foreach(var j in Work.Jobs)if(j.Delivered!=null && j.Delivered.PackedDevice!=null)yield return j.Delivered.PackedDevice;
            foreach(var c in Colonists)if(c.Cargo!=null && c.Cargo.PackedDevice!=null)yield return c.Cargo.PackedDevice;
        }
        public double NeedsMass {get{double sum=FoodCarbon*FoodBaseMassPerCarbon+NutrientMass(FoodNitrogen)+StoredWasteWater+NutrientMass(StoredWasteNitrogen);foreach(var d in NeedsInventories())sum+=d.WasteWater+NutrientMass(d.WasteNitrogen);return sum;}}
        // Inventory energy includes original gravitational energy, so sealed
        // global stores retain the exact energy of whatever was put into them.
        public double NeedsEnergy {get{double sum=FoodEnergy+StoredWasteEnergy+(FoodNitrogen+StoredWasteNitrogen)*NutrientChemicalPerKg;foreach(var d in NeedsInventories())sum+=d.WasteEnergy+d.WasteNitrogen*NutrientChemicalPerKg;return sum;}}
        public double EatFood(Colonist person,double kilograms)
        {
            double mass=Math.Min(Math.Max(0,kilograms),FoodCarbon);if(mass<=0)return 0;
            double nitrogen=FoodNitrogen*mass/FoodCarbon;FoodNitrogen-=nitrogen;person.BodyNitrogen+=nitrogen;double energy=FoodEnergy*mass/FoodCarbon;FoodCarbon-=mass;FoodEnergy-=energy;
            // Chemical energy enters the tracked body reserve. Food sensible heat and
            // nutrient energy still use the existing external biology ledger.
            EditedMass-=mass*FoodBaseMassPerCarbon+NutrientMass(nitrogen);ExternalHeat-=energy-mass*FoodChemicalPerKg+nitrogen*NutrientChemicalPerKg;person.BodyCarbon+=mass;return mass;
        }
        public void CollectToiletWater(SimulationDevice toilet,double mass,double nitrogen=0)
        {
            mass=Math.Max(0,Math.Min(mass,toilet.WasteCapacity-toilet.WasteWater));
            double specific=PhysicsData.WaterCp*(310.15-PhysicsData.ReferenceTemperature)+PhysicsData.FusionHeat+Gravity*CellSize*toilet.Y;
            double energy=mass*specific+nitrogen*PhysicsData.NitrogenCp*(310.15-PhysicsData.ReferenceTemperature)+NutrientMass(nitrogen)*Gravity*CellSize*toilet.Y;toilet.WasteWater+=mass;toilet.WasteNitrogen+=nitrogen;toilet.WasteEnergy+=energy;EditedMass+=mass+NutrientMass(nitrogen);ExternalHeat+=energy+nitrogen*NutrientChemicalPerKg;
        }
        public void ApplyBiologicalWaste(int index,double water,double nitrogen)
        {
            ApplyBiology(index,0,0,0,water);var c=Cells[index];double q=nitrogen*PhysicsData.NitrogenCp*(310.15-PhysicsData.ReferenceTemperature);c.DissolvedNitrogen+=nitrogen*.5;c.DissolvedAmmonia+=NutrientMass(nitrogen*.5);c.Energy+=q;c.ResolveTemperature();EditedMass+=NutrientMass(nitrogen);ExternalHeat+=q+nitrogen*NutrientChemicalPerKg+NutrientMass(nitrogen)*Gravity*CellSize*(index/Width);
        }
        public double ServiceToilet(SimulationDevice toilet,double kilograms){return DrainToilet(toilet,kilograms);}
        public double DrainToilet(SimulationDevice toilet,double kilograms)
        {return ReleaseWaste(ref toilet.WasteWater,ref toilet.WasteNitrogen,ref toilet.WasteEnergy,toilet.X,toilet.Y,kilograms);}
        public double ReleaseStoredWaste(int x,int y,double kilograms)
        {return ReleaseWaste(ref StoredWasteWater,ref StoredWasteNitrogen,ref StoredWasteEnergy,x,y,kilograms);}
        double ReleaseWaste(ref double storedWater,ref double storedNitrogen,ref double storedEnergy,int x,int y,double kilograms)
        {
            if(!Contains(x,y) || At(x,y).Solid!=SolidKind.None)return 0;
            var c=At(x,y);double mass=Math.Min(Math.Max(0,kilograms),Math.Min(storedWater,Math.Max(0,c.WaterCapacity(CellVolume)-c.LiquidMass)));
            if(mass<=0)return 0;double fraction=mass/storedWater,nitrogen=storedNitrogen*fraction,energy=storedEnergy*fraction;
            var trial=c.Copy();trial.LiquidMass+=mass;trial.CollectedWater+=mass;trial.DissolvedNitrogen+=nitrogen*.5;trial.DissolvedAmmonia+=NutrientMass(nitrogen*.5);trial.Energy+=energy-(mass+NutrientMass(nitrogen))*Gravity*CellSize*y;trial.ResolveTemperature();
            if(!ValidCell(trial))return 0;
            storedWater-=mass;storedNitrogen-=nitrogen;storedEnergy-=energy;c.LiquidMass=trial.LiquidMass;c.IceMass=trial.IceMass;c.DissolvedNitrogen=trial.DissolvedNitrogen;c.DissolvedAmmonia=trial.DissolvedAmmonia;c.CollectedWater=trial.CollectedWater;c.Energy=trial.Energy;RefreshFluid(c,Index(x,y));return mass;
        }
        public void MigrateNutrients(int version)
        {
            if(version>=13)return;double before=NeedsMass,beforeEnergy=NeedsEnergy;
            FoodNitrogen=FoodCarbon*FoodNitrogenRatio;StoredWasteNitrogen=StoredWasteWater*.01;
            foreach(var d in NeedsInventories())d.WasteNitrogen=d.WasteWater*.01;
            InitialMass+=NeedsMass-before;InitialEnergy+=NeedsEnergy-beforeEnergy;
        }
        public double ElementalNitrogen
        {
            get{double sum=FoodNitrogen+StoredWasteNitrogen+Work.WaterCargoNitrogen;foreach(var c in Cells)sum+=c.AmmoniumCarbonate*PhysicsData.CarbonateNitrogenShare+c.DissolvedNitrogen+(c.DissolvedAmmonia+c.Moles[5]*PhysicsData.MolarMass[5])/NutrientMassFactor+c.Moles[2]*PhysicsData.MolarMass[2];foreach(var d in NeedsInventories())sum+=d.WasteNitrogen;foreach(var c in Colonists)sum+=c.BodyNitrogen+c.BladderNitrogen;foreach(var pipes in new[]{GasPipes,LiquidPipes})foreach(var p in pipes)if(p!=null)sum+=p.Contents.AmmoniumCarbonate*PhysicsData.CarbonateNitrogenShare+p.Contents.DissolvedNitrogen+(p.Contents.DissolvedAmmonia+p.Contents.Moles[5]*PhysicsData.MolarMass[5])/NutrientMassFactor+p.Contents.Moles[2]*PhysicsData.MolarMass[2];return sum;}
        }
        public void StepLifeSupport(double dt)
        {
            StepSanitation(dt);
            StepAlgae(dt);
        }

        private void StepSanitation(double dt)
        {
            if(!NeedsEnabled)return;
            foreach(var d in Devices)
            {
                if(d.Kind!=DeviceKind.Toilet)continue;
                DrainToilet(d,Math.Max(0,dt)*2);
                d.ProcessStatus=d.WasteWater>=d.WasteCapacity-.001?"Outlet blocked — drain the cell":
                    d.Enabled?"Ready — wastewater drains into this tile":"Closed";
            }
        }

        private void StepAlgae(double dt)
        {
            if(!NeedsEnabled)return;
            foreach(var d in Devices)
            {
                if(d.Kind!=DeviceKind.AlgaePlanter)continue;d.LastPower=d.LastProduction=0;
                if(!d.Enabled || d.Integrity<=0){d.ProcessStatus="Stopped";continue;}
                if(InputOvervoltage(d)){d.ProcessStatus="Overvoltage — protection active";continue;}
                var c=At(d.X,d.Y);
                if(c.IsSolid){d.ProcessStatus="Blocked by solid material";continue;}
                bool suitableTemperature=c.Temperature>=278.15 && c.Temperature<=313.15;
                var pipe=ActivePipe(Index(d.X,d.Y),true);
                var water=pipe?.Contents;
                double waterAvailable=pipe!=null && ValveAllowsFlow(pipe,true) && water.IceMass<=1e-6
                    ?water.LiquidMass:0;
                double nutrients=waterAvailable>0?water.DissolvedNitrogen+
                    water.DissolvedAmmonia/NutrientMassFactor:0;
                double nominal=Math.Max(0,d.ProcessingRate)*dt/FoodCarbonMolarMass;
                double carbonLimit=c.Moles[3]*.25;
                double nitrogenLimit=nutrients/(FoodNitrogenRatio*FoodCarbonMolarMass);
                double waterLimit=waterAvailable/(.85*PhysicsData.WaterMolarMass);
                // CO2 + .85H2O -> fixed CH1.7O substrate + .925O2.
                double t=c.Temperature,delta=(.925*PhysicsData.MolarCv[0]-PhysicsData.MolarCv[3]+FoodCarbonMolarMass*700)*(t-PhysicsData.ReferenceTemperature)+393500;
                double cost=Math.Max(393500,delta)/.5;
                double ratedPowerLimit=Math.Max(0,d.MaximumPower)*dt/cost;
                double circuitLimit=WiringEnabled?DeviceJoules(d)/cost:double.PositiveInfinity;
                var limits=new List<string>();
                if(!suitableTemperature)limits.Add("air temperature ("+(t-273.15).ToString("0.0")+" °C, needs 5–40 °C)");
                if(carbonLimit<nominal)limits.Add("local CO2 supply");
                if(waterLimit<nominal || waterAvailable<=0)limits.Add(pipe==null?"water pipe connection":"liquid water in pipe");
                if(nitrogenLimit<nominal)limits.Add("dissolved nitrogen fertilizer");
                if(ratedPowerLimit<nominal)limits.Add("configured power limit");
                if(circuitLimit<Math.Min(nominal,ratedPowerLimit))limits.Add("available circuit power");
                double available=Math.Min(Math.Min(nominal,carbonLimit),Math.Min(Math.Min(waterLimit,nitrogenLimit),Math.Min(ratedPowerLimit,circuitLimit)));
                d.ProcessStatus=PlanterStatus(nominal,limits);
                if(!suitableTemperature || available<1e-14)continue;
                double work=DrawElectricity(d,available*cost);if(!WiringEnabled)ExportedElectricity-=work;
                if(work<available*cost*(1-1e-8) && !limits.Contains("available circuit power"))
                {
                    limits.Add("available circuit power");
                    d.ProcessStatus=PlanterStatus(nominal,limits);
                }
                double n=Math.Min(available,work/cost);if(n<=0)continue;
                double mass=n*FoodCarbonMolarMass,thermal=n*(.925*PhysicsData.MolarCv[0]-PhysicsData.MolarCv[3])*(t-PhysicsData.ReferenceTemperature);
                c.Moles[3]-=n;c.Moles[0]+=.925*n;c.Energy+=thermal;
                double waterMass=Math.Min(water.LiquidMass,n*.85*PhysicsData.WaterMolarMass);
                double waterHeat=waterMass*WaterSpecific(water);
                water.LiquidMass-=waterMass;
                water.CollectedWater=Math.Min(water.CollectedWater,water.LiquidMass);
                water.Energy-=waterHeat;
                double requiredN=mass*FoodNitrogenRatio;
                double ammonia=Math.Min(requiredN,water.DissolvedAmmonia/NutrientMassFactor);
                water.DissolvedAmmonia=Math.Max(0,water.DissolvedAmmonia-NutrientMass(ammonia));
                water.DissolvedNitrogen+=ammonia;
                double nitrogen=Math.Min(requiredN,water.DissolvedNitrogen);
                double nutrientHeat=nitrogen*PhysicsData.NitrogenCp*(water.Temperature-PhysicsData.ReferenceTemperature);
                water.DissolvedNitrogen-=nitrogen;
                water.Energy-=nutrientHeat;
                water.ResolveTemperature();
                FoodNitrogen+=nitrogen;
                FoodEnergy+=nutrientHeat+NutrientMass(nitrogen)*Gravity*CellSize*d.Y;
                FoodCarbon+=mass;FoodEnergy+=mass*(FoodChemicalPerKg+700*(t-PhysicsData.ReferenceTemperature)+FoodBaseMassPerCarbon*Gravity*CellSize*d.Y);
                HeatDevice(d,work-n*delta+waterHeat);RefreshFluid(c,Index(d.X,d.Y));
                d.LastPower=-work/Math.Max(dt,1e-12);d.LastProduction=mass/Math.Max(dt,1e-12);LastElectricalPower+=d.LastPower;
            }
        }
        private static string PlanterStatus(double nominal,List<string> limits)
        {
            return nominal<=0?"Processing rate set to zero":
                limits.Count==0?"Operating at full capacity":"Limited by "+string.Join(", ",limits);
        }
        public void ValidateNeeds()
        {
            if(!PhysicsData.Finite(FoodNitrogen) || FoodNitrogen<0 || !PhysicsData.Finite(StoredWasteNitrogen) || StoredWasteNitrogen<0 || !PhysicsData.Finite(FoodCarbon) || FoodCarbon<0 || !PhysicsData.Finite(FoodEnergy) || !PhysicsData.Finite(StoredWasteWater) || StoredWasteWater<0 || !PhysicsData.Finite(StoredWasteEnergy))throw new ArgumentException("Invalid life support inventory");
            foreach(var d in NeedsInventories())if(!PhysicsData.Finite(d.WasteNitrogen) || d.WasteNitrogen<0 || !PhysicsData.Finite(d.WasteWater) || d.WasteWater<0 || !PhysicsData.Finite(d.WasteEnergy) || !PhysicsData.Finite(d.WasteCapacity) || d.WasteCapacity<0 || d.Kind==DeviceKind.Toilet && d.WasteCapacity<=0 || d.WasteWater>d.WasteCapacity+1e-8)throw new ArgumentException("Invalid sanitation tank");
        }
    }
}
