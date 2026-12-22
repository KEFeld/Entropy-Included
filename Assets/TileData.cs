using System;

namespace EntropyIncluded
{
    [Serializable]
    public sealed class CellState
    {
        public SolidKind Solid;
        public bool LooseMaterial;
        public double SolidMass;public double OreGrade=.6;
        public RockComposition Minerals;
        public bool FrozenTile, SolidifiedDeposit;
        public double[] Moles = new double[PhysicsData.GasCount];
        // Dry gas condensates share one ideal liquid solution. Water stays separate.
        public double[] CryogenicMoles;
        public double CryogenicMass
        {
            get
            {
                if(CryogenicMoles==null)return 0;
                double mass=0;
                for(int g=0;g<PhysicsData.GasCount;g++)mass+=CryogenicMoles[g]*PhysicsData.MolarMass[g];
                return mass;
            }
        }
        private const double CryogenicDensity=800;
        public double CryogenicVolume=>CryogenicMass/CryogenicDensity;
        private static readonly double[] CryoReferenceT={90.19,20.28,77.36,216.59,0,239.82};
        private static readonly double[] CryoCriticalT={154.58,33.15,126.19,304.13,0,405.4};
        private static readonly double[] VaporEnthalpy={6820,900,5560,16000,0,23350};
        internal static double CryoLatent(int g)=>Math.Max(0,VaporEnthalpy[g]-PhysicsData.R*CryoReferenceT[g]);
        private static double CryoSaturation(int g,double temperature)
        {
            if(temperature>=CryoCriticalT[g])return 1e30;
            double referenceP=g==(int)GasKind.CarbonDioxide?517950:101325;
            return referenceP*Math.Exp(PhysicsData.Clamp(VaporEnthalpy[g]/PhysicsData.R*
                (1/CryoReferenceT[g]-1/Math.Max(1,temperature)),-80,20));
        }
        public double CryogenicEnergyPerMole(int g)=>PhysicsData.MolarCv[g]*(Temperature-PhysicsData.ReferenceTemperature)-CryoLatent(g);

        public void EquilibrateCryogenics(double dt,double volume)
        {
            if(IsSolid || dt<=0 || CryogenicMoles==null && Temperature>=405.4)return;
            double liquidTotal=0;
            if(CryogenicMoles!=null)foreach(double n in CryogenicMoles)liquidTotal+=n;
            if(liquidTotal<=0)
            {
                liquidTotal=SeedCryogenicLiquid(volume,dt);
                if(liquidTotal<=0)return;
            }
            for(int g=0;g<PhysicsData.GasCount;g++)
            {
                if(g==(int)GasKind.WaterVapour)continue;
                double gas=Moles[g],liquid=CryogenicMoles?[g]??0;
                if(gas+liquid<1e-14 || liquid<=0 && Temperature>=CryoCriticalT[g])continue;
                double specificVolume=PhysicsData.MolarMass[g]/CryogenicDensity;
                double existingVolume=CryogenicVolume;
                double maxCondense=Math.Min(gas,Math.Max(0,(volume*.99-existingVolume-MineralVolume-CarbonateVolume-LiquidMass/PhysicsData.WaterDensity-IceMass/PhysicsData.IceDensity)/specificVolume));
                double Residual(double change)
                {
                    // Both phases use the same molar heat capacity. Internal energy
                    // remains fixed while latent heat changes the common temperature.
                    double t=EvaluateWaterState(Energy+change*CryoLatent(g),Moles[4],TotalWater,out double water,out double ice);
                    if(t<1)return 1e32;
                    double space=Math.Max(volume*.0001,volume-MineralVolume-CarbonateVolume-existingVolume-change*specificVolume-water/PhysicsData.WaterDensity-ice/PhysicsData.IceDensity);
                    double fraction=liquidTotal+change>1e-14?(liquid+change)/(liquidTotal+change):1;
                    double saturation=CryoSaturation(g,t);
                    return (gas-change)*PhysicsData.R*t/space-fraction*saturation;
                }
                double error=Residual(0);
                if(Math.Abs(error)<.01 || error>0 && maxCondense<=0 || error<0 && liquid<=0)continue;
                double lo=error<0?-liquid:0,hi=error>0?maxCondense:0;
                for(int iter=0;iter<16;iter++)
                {
                    double mid=(lo+hi)*.5;
                    if(Residual(mid)>0)lo=mid;else hi=mid;
                }
                double transfer=(lo+hi)*.5*(1-Math.Exp(-dt*3));
                if(Math.Abs(transfer)<1e-14)continue;
                if(CryogenicMoles==null)CryogenicMoles=new double[PhysicsData.GasCount];
                CryogenicMoles[g]+=transfer;liquidTotal+=transfer;Moles[g]-=transfer;
                ResolveTemperature();
            }
            if(liquidTotal<=0)CryogenicMoles=null;
        }
        private double SeedCryogenicLiquid(double volume,double dt)
        {
            double available=Math.Max(0,volume*.99-MineralVolume-CarbonateVolume-LiquidMass/PhysicsData.WaterDensity-IceMass/PhysicsData.IceDensity);
            if(available<=0)return 0;
            double rtOverVolume=PhysicsData.R*Temperature/GasVolume(volume);
            double gasTotal=GasMoles;
            // Ignore nucleation in numerical traces at the vacuum front.
            if(gasTotal*rtOverVolume<1)return 0;
            double dew=0;
            for(int g=0;g<PhysicsData.GasCount;g++)
                if(g!=(int)GasKind.WaterVapour && Moles[g]>0 && Temperature<CryoCriticalT[g])
                    dew+=Moles[g]*rtOverVolume/CryoSaturation(g,Temperature);
            if(dew<=1.000001)return 0;

            // An incipient drop forms at the dew point even when each gas is
            // individually undersaturated. Its composition follows p_i / p_sat,i.
            CryogenicMoles=new double[PhysicsData.GasCount];
            double seed=Math.Min(gasTotal*1e-4,available*CryogenicDensity/.05)*(1-Math.Exp(-dt*3));
            double total=0;
            for(int g=0;g<PhysicsData.GasCount;g++)
            {
                if(g==(int)GasKind.WaterVapour || Moles[g]<=0 || Temperature>=CryoCriticalT[g])continue;
                double amount=Math.Min(Moles[g],seed*(Moles[g]*rtOverVolume/CryoSaturation(g,Temperature))/dew);
                Moles[g]-=amount;CryogenicMoles[g]=amount;total+=amount;
            }
            ResolveTemperature();
            return total;
        }

        public double LiquidMass, IceMass,CollectedWater;
        public double AmmoniumCarbonate; // kg of solid salt, including deposits embedded in rock.
        public static double CarbonateDensity=>PhysicsData.Solids[(int)SolidKind.Carbonate].Density;
        public double CarbonateVolume=>AmmoniumCarbonate/CarbonateDensity;
        public double DissolvedCO2; // kg CO2 equivalent of dissolved inorganic carbon.
        public double DissolvedCO2HeatCapacity=>DissolvedCO2*PhysicsData.DissolvedCO2Cp;
        public double SaltHeatCapacity=>AmmoniumCarbonate*PhysicsData.CarbonateCp;
        public double DissolvedAmmonia; // kg NH3, separate from nonvolatile nutrient N
        public double DissolvedNitrogen; // kg nutrient/dirt; nonvolatile, may remain as dry residue
        public double Dirtiness {get{return (DissolvedNitrogen+DissolvedAmmonia*14.007/17.03142)/Math.Max(1e-12,LiquidMass);}}
        public double Energy; // Internal energy relative to ice / dry gas at 273.15 K.
        public double Temperature = 293.15;
        public double MeltFraction;
        public double GasMoles
        {
            get { double n = 0; for (int i = 0; i < Moles.Length; i++) n += Moles[i]; return n; }
        }
        public double GasMass
        {
            get { double m = 0; for (int i = 0; i < Moles.Length; i++) m += Moles[i] * PhysicsData.MolarMass[i]; return m; }
        }
        public double TotalMass { get { return SolidMass + GasMass + CryogenicMass + LiquidMass + IceMass + EntropySimulation.NutrientMass(DissolvedNitrogen) + DissolvedAmmonia + AmmoniumCarbonate + DissolvedCO2; } }
        public double FogMass { get { return IsSolid ? 0 : Math.Min(Math.Max(0,LiquidMass-CollectedWater), GasMass * 0.001); } }
        public double BulkWater { get { return Math.Max(0,LiquidMass-FogMass); } }
        public double TotalWater { get { return LiquidMass + IceMass + Moles[4] * PhysicsData.WaterMolarMass; } }
        public bool IsSolid { get { return FrozenTile || Solid != SolidKind.None && !LooseMaterial; } }
        public double MineralVolume=>Solid==SolidKind.None?0:SolidMass/PhysicsData.Solids[(int)Solid].Density;
        public void PhaseVolumeFractions(double cellVolume,out double solid,out double liquid,out double gas)
        {
            double mineral=Solid!=SolidKind.None && !LooseMaterial?cellVolume:MineralVolume;
            solid=PhysicsData.Clamp((mineral*(1-MeltFraction)+IceMass/PhysicsData.IceDensity+CarbonateVolume)/cellVolume,0,1);
            liquid=PhysicsData.Clamp((mineral*MeltFraction+LiquidMass/PhysicsData.WaterDensity+CryogenicVolume)/cellVolume,0,1-solid);
            gas=1-solid-liquid;
        }
        public const double MinimumFlowVoid=.005;
        public bool AllowsRoomAirflow(double cellVolume)
        {
            return !IsSolid && GasVolume(cellVolume)>cellVolume*MinimumFlowVoid;
        }
        public double GasVolume(double cellVolume)
        {
            if(FrozenTile)return cellVolume*.0001;
            if (IsSolid) return 0;
            return Math.Max(cellVolume * 0.0001, cellVolume -
                LiquidMass / PhysicsData.WaterDensity - IceMass / PhysicsData.IceDensity - CryogenicVolume - MineralVolume - CarbonateVolume);
        }
        public double Pressure(double cellVolume)
        {
            return IsSolid ? 0 : GasMoles * PhysicsData.R * Temperature / GasVolume(cellVolume);
        }
        public double WaterCapacity(double cellVolume)
        {
            return IsSolid ? 0 : Math.Max(0, (cellVolume * 0.9999 - MineralVolume - CarbonateVolume -
                IceMass / PhysicsData.IceDensity - CryogenicVolume) * PhysicsData.WaterDensity);
        }
        public double HeatCapacity
        {
            get
            {
                double c = LiquidMass * PhysicsData.WaterCp + IceMass * PhysicsData.IceCp +
                    DissolvedNitrogen * PhysicsData.NitrogenCp + DissolvedAmmonia * PhysicsData.AmmoniaCp + SaltHeatCapacity + DissolvedCO2HeatCapacity;
                if(Solid!=SolidKind.None)
                {
                    var mineral=PhysicsData.Solids[(int)Solid];
                    c+=SolidMass*(MeltFraction>=1?mineral.LiquidHeatCapacity:mineral.HeatCapacity);
                }
                for (int i = 0; i < Moles.Length; i++) c += (Moles[i]+(CryogenicMoles?[i]??0)) * PhysicsData.MolarCv[i];
                return c;
            }
        }
        public double Conductivity(double volume)
        {
            if (Solid!=SolidKind.None) return PhysicsData.Solids[(int)Solid].Conductivity;
            double water = Math.Min(1, LiquidMass / PhysicsData.WaterDensity / volume);
            double ice = Math.Min(1 - water, IceMass / PhysicsData.IceDensity / volume);
            // No radiative transfer: conductivity tends to zero in a vacuum.
            double air = Math.Min(1, GasMoles * PhysicsData.R * Math.Max(1, Temperature) /
                (101325 * Math.Max(1e-15, GasVolume(volume))));
            double cryo=CryogenicVolume/volume;
            return 0.6 * water + 2.2 * ice + .16*cryo + 0.026 * air * Math.Max(0, 1 - water - ice-cryo);
        }
        public CellState Copy()
        {
            CellState c = (CellState)MemberwiseClone();
            c.Moles = (double[])Moles.Clone();
            c.CryogenicMoles=(double[])CryogenicMoles?.Clone();
            return c;
        }
        public void SetTemperature(double temperature)
        {
            double t = Math.Max(1, temperature);
            double condensed=LiquidMass+IceMass;
            // At the melting point temperature alone does not specify phase.
            if(t<PhysicsData.ReferenceTemperature){IceMass=condensed;LiquidMass=0;}
            else if(t>PhysicsData.ReferenceTemperature){LiquidMass=condensed;IceMass=0;}
            Energy=(LiquidMass*PhysicsData.WaterCp+IceMass*PhysicsData.IceCp+
                DissolvedNitrogen*PhysicsData.NitrogenCp+DissolvedAmmonia*PhysicsData.AmmoniaCp+SaltHeatCapacity+DissolvedCO2HeatCapacity)*(t-PhysicsData.ReferenceTemperature)
                +LiquidMass*PhysicsData.FusionHeat+Moles[4]*PhysicsData.WaterMolarMass*(PhysicsData.FusionHeat+PhysicsData.VaporizationHeat);
            for(int g=0;g<PhysicsData.GasCount;g++)
                Energy+=(Moles[g]+(CryogenicMoles?[g]??0))*PhysicsData.MolarCv[g]*(t-PhysicsData.ReferenceTemperature);
            Energy+=MineralEnergyAt(t);
            if(CryogenicMoles!=null)
                for(int g=0;g<PhysicsData.GasCount;g++)Energy-=CryogenicMoles[g]*CryoLatent(g);
            Temperature = t;
            ResolveTemperature();
        }
        internal double MineralEnergyAt(double temperature)
        {
            if(Solid==SolidKind.None)return 0;
            var mineral=PhysicsData.Solids[(int)Solid];
            if(mineral.FusionHeat<=0 || temperature<mineral.MeltingPoint)
                return SolidMass*mineral.HeatCapacity*(temperature-PhysicsData.ReferenceTemperature);
            double melted=temperature==mineral.MeltingPoint?MeltFraction:1;
            return SolidMass*(mineral.HeatCapacity*(mineral.MeltingPoint-PhysicsData.ReferenceTemperature)+
                mineral.FusionHeat*melted+mineral.LiquidHeatCapacity*(temperature-mineral.MeltingPoint));
        }

        public void ResolveTemperature()
        {
            CollectedWater=Math.Min(Math.Max(0,CollectedWater),LiquidMass);
            Temperature=EvaluatePhases(Energy,Moles[4],TotalWater,out double liquid,out double ice,out double melt);
            double freezingFog=Math.Min(Math.Max(0,ice-IceMass),FogMass);
            SnowMass=Math.Min(ice,SnowMass+freezingFog);
            LiquidMass=liquid;IceMass=ice;MeltFraction=melt;
        }
        public double EvaluateWaterState(double energy, double vapourMoles, double totalWater,
            out double liquid, out double ice)
            => EvaluatePhases(energy,vapourMoles,totalWater,out liquid,out ice,out _);

        private double EvaluatePhases(double energy,double vapourMoles,double totalWater,
            out double liquid,out double ice,out double melt)
        {
            var mineral=PhysicsData.Solids[(int)Solid];
            double condensed = Math.Max(0, totalWater - vapourMoles * PhysicsData.WaterMolarMass);
            double c = vapourMoles * PhysicsData.MolarCv[4]+(DissolvedNitrogen*PhysicsData.NitrogenCp+DissolvedAmmonia*PhysicsData.AmmoniaCp+SaltHeatCapacity+DissolvedCO2HeatCapacity);
            for (int i = 0; i < PhysicsData.GasCount; i++) if(i!=4)c += Moles[i] * PhysicsData.MolarCv[i];
            double e = energy - vapourMoles * PhysicsData.WaterMolarMass * (PhysicsData.FusionHeat + PhysicsData.VaporizationHeat);
            if(CryogenicMoles!=null)for(int g=0;g<PhysicsData.GasCount;g++)
            {
                c+=CryogenicMoles[g]*PhysicsData.MolarCv[g];
                e+=CryogenicMoles[g]*CryoLatent(g);
            }
            c+=SolidMass*mineral.HeatCapacity;
            liquid=ice=melt=0;
            if (e < 0)
            {
                ice = condensed; c += ice * PhysicsData.IceCp;
                return c > 1e-20 ? PhysicsData.ReferenceTemperature + e / c : Temperature;
            }
            if (condensed > 0 && e <= condensed * PhysicsData.FusionHeat)
            {
                liquid = e / PhysicsData.FusionHeat; ice = condensed - liquid;
                return PhysicsData.ReferenceTemperature;
            }
            liquid = condensed; c += liquid * PhysicsData.WaterCp;
            e-=liquid*PhysicsData.FusionHeat;
            if(c<=1e-20)return Temperature;
            if(mineral.FusionHeat>0 && SolidMass>0)
            {
                double start=c*(mineral.MeltingPoint-PhysicsData.ReferenceTemperature);
                double latent=SolidMass*mineral.FusionHeat;
                if(e>=start)
                {
                    melt=Math.Min(1,(e-start)/latent);
                    if(melt<1)return mineral.MeltingPoint;
                    if(e==start+latent)return mineral.MeltingPoint;
                    double moltenCapacity=c+SolidMass*(mineral.LiquidHeatCapacity-mineral.HeatCapacity);
                    return mineral.MeltingPoint+(e-start-latent)/moltenCapacity;
                }
            }
            return PhysicsData.ReferenceTemperature+e/c;
        }
        public double SnowMass; // Airborne subset of IceMass, in kg.
        public double FallingWaterMass; // Display trail for the last cellular drainage pass.
        public double CondensationRate; // Visual diagnostic, kg/s; not authoritative state.
        private static double WaterPhaseResidual(double vapour,double temperature,double volume)
        {
            if(temperature<=1)return double.PositiveInfinity;
            // The saturation curve ends at the critical point. Use the
            // compressible phase above it, with no artificial pressure limit.
            if(temperature>=PhysicsData.WaterCriticalTemperature)return double.NegativeInfinity;
            return vapour*PhysicsData.R*temperature/volume-PhysicsData.SaturationPressure(temperature);
        }
        public void EquilibrateWater(double dt, double cellVolume, double relaxationTime = 2)
        {
            CondensationRate = 0;
            if(IsSolid || TotalWater<1e-14) return;
            bool aboveCritical=Temperature>=PhysicsData.WaterCriticalTemperature;
            if(!aboveCritical && GasVolume(cellVolume)<=cellVolume*.00011)return;
            double total = TotalWater;
            double current = Moles[4];
            double errorNow=WaterPhaseResidual(current,Temperature,GasVolume(cellVolume));
            if (Math.Abs(errorNow) < 0.001 || (errorNow < 0 && LiquidMass + IceMass < 1e-14)) return;
            double lo = errorNow > 0 ? 0 : current;
            double hi = errorNow > 0 ? current : total / PhysicsData.WaterMolarMass;
            // Solve equilibrium at fixed energy: latent heat changes temperature too.
            for (int iteration = 0; iteration < 28; iteration++)
            {
                double n = (lo + hi) * 0.5;
                double liquid, ice;
                double t = EvaluateWaterState(Energy, n, total, out liquid, out ice);
                double v = Math.Max(cellVolume * 0.0001, cellVolume - MineralVolume - CarbonateVolume - liquid / PhysicsData.WaterDensity - ice / PhysicsData.IceDensity - CryogenicVolume);
                double error=WaterPhaseResidual(n,t,v);
                if (error > 0) hi = n; else lo = n;
            }
            double target = (lo + hi) * 0.5;
            // Collected discharge is macroscopic liquid, not suspended fog; give
            // it time to drain instead of instantly evaporating into the same air.
            if(!aboveCritical && target>current && CollectedWater>0){double protectedMass=Math.Min(CollectedWater,LiquidMass);double evaporatable=Math.Max(0,total-current*PhysicsData.WaterMolarMass-protectedMass)+protectedMass*(1-Math.Exp(-dt/30));target=Math.Min(target,current+evaporatable/PhysicsData.WaterMolarMass);}
            double next = current + (target - current) * (1 - Math.Exp(-dt / Math.Max(0.001,relaxationTime)));
            if(AmmoniumCarbonate>0 || DissolvedCO2>0 || DissolvedAmmonia>0)
            {
                // The water leg of a carbonate cycle must use the same
                // entropy test as the reactions and gas exchange.
                double initial=EntropySimulation.CarbonateEntropy(this,cellVolume);
                var trial=Copy();
                bool accepted=false;
                for(int retry=0;retry<14 && Math.Abs(next-current)>1e-14;retry++,next=(next+current)*.5)
                {
                    trial.Moles[4]=next;trial.LiquidMass=Math.Max(0,total-next*PhysicsData.WaterMolarMass);
                    trial.IceMass=0;trial.ResolveTemperature();
                    if(trial.Temperature<1 || EntropySimulation.CarbonateEntropy(trial,cellVolume)<initial)continue;
                    accepted=true;
                    break;
                }
                if(!accepted)return;
            }
            Moles[4] = next;
            CondensationRate = Math.Max(0, current-Moles[4])*PhysicsData.WaterMolarMass/Math.Max(dt,1e-12);
            double previousIce=IceMass,previousSnow=SnowMass;
            LiquidMass = Math.Max(0, total - Moles[4] * PhysicsData.WaterMolarMass);
            IceMass = 0;
            ResolveTemperature();
            double deposited=Math.Min(CondensationRate*dt,Math.Max(0,IceMass-previousIce));
            SnowMass=Math.Min(IceMass,previousSnow+deposited);
        }
    }
}
