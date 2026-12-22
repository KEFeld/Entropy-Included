using System;
namespace EntropyIncluded
{
    // kg of atoms, evaluated on demand; no additional per-cell transport arrays.
    [Serializable] public sealed class ElementInventory
    {
        public double Carbon,Hydrogen,Oxygen,Nitrogen;
        public void AddWater(double kg){Hydrogen+=kg*.00201628/.01801528;Oxygen+=kg*.015999/.01801528;}
        public void AddNutrient(double kgN){Nitrogen+=kgN;Hydrogen+=kgN*(EntropySimulation.NutrientMassFactor-1);}
        public void AddFood(double kgC,double kgN){Carbon+=kgC;Hydrogen+=kgC*1.7*.00100814/.012012;Oxygen+=kgC*.015999/.012012;AddNutrient(kgN);}
        public void AddCO2(double kg){Carbon+=kg*.012012/.04401;Oxygen+=kg*.031998/.04401;}
        public void AddCarbonate(double kg)
        {
            double moles=kg/PhysicsData.CarbonateMolarMass;
            AddCO2(moles*PhysicsData.MolarMass[3]);
            AddWater(moles*PhysicsData.WaterMolarMass);
            AddNutrient(moles*PhysicsData.MolarMass[2]);
        }
        public void AddSolid(SolidKind kind,double mass,double grade,RockComposition minerals=default)
        {
            const double rockOxygen=.031998/(.0280855+.031998);
            if(kind==SolidKind.Carbonate)AddCarbonate(mass);
            else if(kind==SolidKind.Plastic)
            {
                Carbon+=mass*.012012/EntropySimulation.PolymerMolarMass;
                Hydrogen+=mass*PhysicsData.MolarMass[1]/EntropySimulation.PolymerMolarMass;
            }
            else if(kind==SolidKind.Chip)
            {
                AddSolid(SolidKind.Plastic,mass*EntropySimulation.ChipPolymerShare,0);
                Oxygen+=mass*EntropySimulation.ChipRockShare*rockOxygen;
            }
            else if(minerals.Grade>0)
            {
                double liberated=Math.Min(1-minerals.Grade,EntropySimulation.OreOxygenPerKgMetal*minerals.Grade);
                Oxygen+=mass*(liberated+(1-minerals.Grade-liberated)*rockOxygen);
            }
            else if(kind==SolidKind.Rock || kind==SolidKind.Insulation || kind==SolidKind.MixedRock)Oxygen+=mass*rockOxygen;
            else if(PhysicsData.IsOre(kind)){double atom=kind==SolidKind.AluminiumOre?.0269815385:.055845;Oxygen+=mass*(grade*1.5*.031998/(2*atom+1.5*.031998)+(1-grade)*.031998/(.0280855+.031998));}
        }
        public void AddCell(CellState c)
        {
            if(c==null)return;
            double Moles(int g)=>c.Moles[g]+(c.CryogenicMoles?[g]??0);
            AddSolid(c.Solid,c.SolidMass,c.OreGrade,c.Minerals);
            AddCarbonate(c.AmmoniumCarbonate);
            AddCO2(Moles(3)*PhysicsData.MolarMass[3]+c.DissolvedCO2);
            AddWater(c.TotalWater);
            Oxygen+=Moles(0)*PhysicsData.MolarMass[0];
            Hydrogen+=Moles(1)*PhysicsData.MolarMass[1];
            Nitrogen+=Moles(2)*PhysicsData.MolarMass[2];
            AddNutrient(c.DissolvedNitrogen+(Moles(5)*PhysicsData.MolarMass[5]+c.DissolvedAmmonia)/EntropySimulation.NutrientMassFactor);
        }
    }
    public sealed partial class EntropySimulation
    {
        public ElementInventory Elements
        {
            get
            {
                var a=new ElementInventory();foreach(var c in Cells)a.AddCell(c);
                a.AddFood(FoodCarbon,FoodNitrogen);a.AddWater(StoredWasteWater);a.AddNutrient(StoredWasteNitrogen);
                foreach(var d in NeedsInventories()){a.AddWater(d.WasteWater);a.AddNutrient(d.WasteNitrogen);a.AddCO2(d.StoredCO2);}
                foreach(var d in Devices){d.Rocket?.AddElements(ref a);a.AddCell(d.CartridgeBody);a.AddCell(d.CanisterGas);a.AddSolid(SolidKind.Plastic,d.PlasticParts,0);a.AddSolid(SolidKind.Chip,d.ChipParts,0);}
                foreach(var c in Colonists){a.AddFood(c.BodyCarbon,c.BodyNitrogen+c.BladderNitrogen);a.AddWater(c.BodyWater+c.BladderWater);}
                Action<MaterialStack> stack=p=>
                {
                    if(p==null)return;
                    a.Oxygen+=p.SuitOxygen*PhysicsData.MolarMass[0];
                    if(p.CylinderExtras!=null)a.AddCell(new CellState{Moles=p.CylinderExtras});
                    a.AddCell(p.PackedDevice?.CanisterGas);p.PackedDevice?.Rocket?.AddElements(ref a);
                    if(p.Kind==SolidKind.WaterCargo)
                    {
                        a.AddWater(p.Mass);a.AddCarbonate(p.WaterCarbonate);a.AddCO2(p.WaterCO2);
                        a.AddNutrient(p.WaterNitrogen+p.WaterAmmonia/EntropySimulation.NutrientMassFactor);
                    }
                    a.AddSolid(p.Kind,p.Mass-p.SilicaParts-p.StoredPlasticParts-p.StoredChipParts-(p.PackedDevice?.StoredCO2??0),p.OreGrade,p.Minerals);
                    a.AddSolid(SolidKind.Rock,p.SilicaParts,0,p.InsulationMinerals);
                    a.AddSolid(SolidKind.Plastic,p.StoredPlasticParts,0);
                    a.AddSolid(SolidKind.Chip,p.StoredChipParts,0);
                };
                foreach(var nodes in new[]{GasPipes,LiquidPipes})foreach(var pipe in nodes)if(pipe!=null){a.AddCell(pipe.Contents);stack(pipe.Wall);if(pipe.EdgeWalls!=null)foreach(var wall in pipe.EdgeWalls)stack(wall);}
                foreach(var p in Work.Piles)stack(p);foreach(var p in Work.Structures)stack(p);foreach(var j in Work.Jobs)stack(j.Delivered);foreach(var c in Colonists){stack(c.Cargo);stack(c.Suit);}foreach(var m in AirMovers)stack(m.Body);foreach(var wire in WireMetal)stack(wire);foreach(var span in WireSpans)if(span!=null)stack(span.Metal);
                return a;
            }
        }
    }
}
