using System;

namespace EntropyIncluded
{
    // SI units throughout: kg, m, s, K, J, mol, Pa.
    public enum SolidKind { None, Rock, Aluminium, Insulation, Machine, Generator, Iron, AluminiumOre, IronOre, Copper, Uranium, MixedRock, Chip, WaterCargo, HeatResistantAlloy, Plastic, Carbonate }
    public enum GasKind { Oxygen, Hydrogen, Nitrogen, CarbonDioxide, WaterVapour, Ammonia }

    public sealed class MaterialDefinition
    {
        public readonly string Name;
        public readonly double Density, HeatCapacity, LiquidHeatCapacity, Conductivity;
        public readonly double MeltingPoint, FusionHeat;
        public readonly string SpriteName;
        public MaterialDefinition(string name, double density, double cp, double conductivity,
            string sprite, double melting = double.PositiveInfinity, double fusion = 0, double liquidCp = 0)
        {
            Name = name; Density = density; HeatCapacity = cp;
            LiquidHeatCapacity = liquidCp > 0 ? liquidCp : cp;
            Conductivity = conductivity; SpriteName = sprite;
            MeltingPoint = melting; FusionHeat = fusion;
        }
    }

    [Serializable]
    public struct RockComposition
    {
        public double Alumina, IronOxide, CopperOxide, UraniumOxide;
        public double Grade=>Alumina+IronOxide+CopperOxide+UraniumOxide;
        public bool Valid=>Alumina>=0 && IronOxide>=0 && CopperOxide>=0 && UraniumOxide>=0 && Grade<=1;
        public static RockComposition Mix(RockComposition a,double massA,RockComposition b,double massB)
        {
            double t=massB/(massA+massB);
            return new RockComposition{Alumina=a.Alumina+(b.Alumina-a.Alumina)*t,
                IronOxide=a.IronOxide+(b.IronOxide-a.IronOxide)*t,
                CopperOxide=a.CopperOxide+(b.CopperOxide-a.CopperOxide)*t,
                UraniumOxide=a.UraniumOxide+(b.UraniumOxide-a.UraniumOxide)*t};
        }
        public override string ToString()=>string.Format("{0:0.00}% aluminium, {1:0.00}% iron, {2:0.00}% copper, {3:0.00}% uranium",
            100*Alumina,100*IronOxide,100*CopperOxide,100*UraniumOxide);
    }

    public static class PhysicsData
    {
        public const int GasCount = 6;
        public const double R = 8.314462618;
        public const double ReferenceTemperature = 273.15;
        public const double WaterMolarMass = 0.01801528;
        public const double WaterDensity = 1000;
        public const double IceDensity = 917;
        public const double AmmoniaCp=27/.01703142;
        public const double AmmoniaChemicalPerMole=1.5*HydrogenChemicalPerMole-46000;
        public const double NitrogenCp=AmmoniaCp*EntropySimulation.NutrientMassFactor;
        public const double WaterCp = 4184;
        public const double IceCp = 2100;
        public const double FusionHeat = 333550;
        // Reference INTERNAL-energy difference, not the tabulated enthalpy difference.
        // Subtract ideal-gas pV work at the reference temperature from 2.5009 MJ/kg.
        public const double VaporizationHeat = 2500900 - R * ReferenceTemperature / WaterMolarMass;
        public const double Gravity = 9.81;
        public static readonly double[] MolarMass = { 0.031998, 0.00201628, 0.028014, 0.04401, WaterMolarMass, .01703142 };
        public static readonly double[] MolarCv = { 20.8, 20.4, 20.8, 28.8, 25.2, 27.0 };
        public static readonly string[] GasNames = { "Oxygen", "Hydrogen", "Nitrogen", "Carbon dioxide", "Water vapour", "Ammonia" };
        private const double InsulationConductivity=.04;
        public static readonly MaterialDefinition[] Solids =
        {
            new MaterialDefinition("Fluid / vacuum", 0, 0, 0, "white"),
            new MaterialDefinition("Rock", 2600, 800, 3, "rock", 1983, 1787000, 1200),
            new MaterialDefinition("Aluminium", 2700, 900, 205, "metal", 933.47, 397000, 1170),
            new MaterialDefinition("Rockwool", 80, 800, InsulationConductivity, "rockwool", 1983, 1787000, 1200),
            new MaterialDefinition("Heat source housing", 3000, 500, 10, "RTG100"),
            new MaterialDefinition("Thermoelectric generator", 2500, 700, InsulationConductivity, "peltier"),
            new MaterialDefinition("Iron", 7870, 450, 80, "metal",1811,247000,820),
            new MaterialDefinition("Alumina-bearing rock", 3000, 800, 3, "rock",1900,900000,1200),
            new MaterialDefinition("Iron oxide-bearing rock", 3600, 800, 4, "rock",1800,700000,1100),
            new MaterialDefinition("Copper", 8960, 385, 390, "metal",1358,205000,500),
            new MaterialDefinition("Uranium", 19050, 116, 27, "metal",1405,59000,200),
            new MaterialDefinition("Mixed rock", 2800, 800, 3, "rock",1950,1350000,1200),
            new MaterialDefinition("Microcontroller", 2000, 750, 1, "metal"),
            new MaterialDefinition("Water", WaterDensity, WaterCp, .6, "white"),
            new MaterialDefinition("Heat-resistant alloy", 7870, 450, 30, "metal",1811,247000,820),
            new MaterialDefinition("Plastic", 950, 1900, .2, "white", 430, 150000, 2200),
            new MaterialDefinition("Ammonium carbonate", 1500, CarbonateCp, .3, "white")
        };
        public static bool IsOre(SolidKind k){return k==SolidKind.AluminiumOre || k==SolidKind.IronOre || k==SolidKind.MixedRock;}
        public static bool IsMetal(SolidKind k){return k==SolidKind.Aluminium || k==SolidKind.Iron || k==SolidKind.Copper || k==SolidKind.Uranium;}
        public static bool Mineable(SolidKind k){return k==SolidKind.Carbonate || k==SolidKind.Plastic || k==SolidKind.HeatResistantAlloy || k==SolidKind.Chip || k==SolidKind.Rock || k==SolidKind.Aluminium || k==SolidKind.Insulation || IsMetal(k) || IsOre(k);}
        // Prototype oxide binding costs are deliberately gameplay-tuned. Hydrogen's
        // stored reaction energy is tracked separately from thermal internal energy.
        public const double HydrogenChemicalPerMole=290000;
        public static double OreChemical(SolidKind k,double mass,double grade,RockComposition minerals=default){if(minerals.Grade>0)return -mass*(30000*minerals.Alumina+10000*minerals.IronOxide+8000*minerals.CopperOxide+14000*minerals.UraniumOxide);return IsOre(k) && k!=SolidKind.MixedRock?-mass*grade*(k==SolidKind.AluminiumOre?30000:10000):0;}
        public static bool Finite(double value) { return !double.IsNaN(value) && !double.IsInfinity(value); }
        public static double Clamp(double value, double min, double max) { return Math.Max(min, Math.Min(max, value)); }
        // Gameplay approximations for one ammonium carbonate salt pool.
        public const double CarbonateCp=1500, CarbonateSolubility=.25, DissolvedCO2Cp=1400;
        public const double CarbonateDecompositionHeat=35000;
        public static readonly double CarbonateMolarMass=MolarMass[3]+2*MolarMass[5]+WaterMolarMass;
        public static readonly double CarbonateNitrogenShare=MolarMass[2]/CarbonateMolarMass;
        public static readonly double CarbonateChemicalPerKg=(2*AmmoniaChemicalPerMole-CarbonateDecompositionHeat)/CarbonateMolarMass;

        public const double WaterCriticalTemperature=647.096;
        public static double SaturationPressure(double temperature)
        {
            // IAPWS SR1-86(1992), equation 1, and R14-08(2011), equation 6.
            // Attribution: International Association for the Properties of Water and Steam.
            // https://iapws.org/technical-guidance/release/Supp-sat
            // https://iapws.org/technical-guidance/release/MeltSub
            if (temperature < 50) return 0; // Below the supported ice correlation range.
            if (temperature < 273.16)
            {
                double theta = temperature / 273.16;
                return 611.657 * Math.Exp((-21.2144006 * Math.Pow(theta, 0.00333333333) +
                    27.3203819 * Math.Pow(theta, 1.20666667) - 6.10598130 * Math.Pow(theta, 1.70333333)) / theta);
            }
            if (temperature >= WaterCriticalTemperature) return 22064000; // Endpoint for humidity displays only.
            double tau = 1 - temperature / 647.096;
            double exponent = 647.096 / temperature * (-7.85951783 * tau + 1.84408259 * Math.Pow(tau, 1.5) -
                11.7866497 * Math.Pow(tau, 3) + 22.6807411 * Math.Pow(tau, 3.5) -
                15.9618719 * Math.Pow(tau, 4) + 1.80122502 * Math.Pow(tau, 7.5));
            return 22064000 * Math.Exp(exponent);
        }
    }
}
