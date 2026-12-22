using System;
using System.Collections.Generic;
using System.Reflection;
namespace EntropyIncluded
{
    public sealed partial class EntropySimulation
    {
        // One nutrient pool stores kg N with an implicit 3H per N (bound ammonia).
        // It is nonvolatile until biologically released; dissolved NH3 stores kg NH3.
        public const double NutrientMassFactor=.01703142/.014007;
        public const double NutrientChemicalPerKg=PhysicsData.AmmoniaChemicalPerMole/.014007;
        public static double NutrientMass(double nitrogen){return nitrogen*NutrientMassFactor;}
        static void UpgradeGasArrays(object root)
        {
            var seen=new HashSet<object>();Action<object> visit=null;visit=o=>{
                if(o==null || o is string || o.GetType().IsValueType || !seen.Add(o))return;
                var c=o as CellState;if(c!=null){if(c.Moles!=null && c.Moles.Length==5){c.Moles=(double[])c.Moles.Clone();Array.Resize(ref c.Moles,PhysicsData.GasCount);}return;}
                var array=o as System.Collections.IEnumerable;if(array!=null){foreach(var x in array)visit(x);return;}
                foreach(var f in o.GetType().GetFields(BindingFlags.Public|BindingFlags.Instance))visit(f.GetValue(o));
            };visit(root);
        }
        void MigrateBiochemistry()
        {
            double extra=(FoodBaseMassPerCarbon-1)*FoodCarbon+(NutrientMassFactor-1)*(FoodNitrogen+StoredWasteNitrogen),energy=(FoodNitrogen+StoredWasteNitrogen)*NutrientChemicalPerKg;
            for(int i=0;i<Cells.Length;i++){var c=Cells[i];extra+=(NutrientMassFactor-1)*c.DissolvedNitrogen;energy+=c.DissolvedNitrogen*NutrientChemicalPerKg+(NutrientMassFactor-1)*c.DissolvedNitrogen*Gravity*CellSize*(i/Width);}
            foreach(var d in NeedsInventories()){extra+=(NutrientMassFactor-1)*d.WasteNitrogen;energy+=d.WasteNitrogen*NutrientChemicalPerKg;}
            foreach(var nodes in new[]{GasPipes,LiquidPipes})for(int i=0;i<nodes.Length;i++)if(nodes[i]!=null){double n=nodes[i].Contents.DissolvedNitrogen;extra+=(NutrientMassFactor-1)*n;energy+=n*NutrientChemicalPerKg+(NutrientMassFactor-1)*n*Gravity*CellSize*(i/Width);}
            InitialMass+=extra;InitialEnergy+=energy;
        }
        public void StepAmmonia(double dt)
        {
            foreach(int slice in StepAmmoniaSlices(dt)) { }
        }

        internal const double ChemistryPeriod = 1.0;
        private const int ChemistryGroups = 4;
        private const double ChemistryGroupInterval = ChemistryPeriod / ChemistryGroups;
        private double chemistryPending;
        private int chemistryGroup, chemistryGroupsStarted;

        private IEnumerable<int> StepScheduledChemistry(double dt)
        {
            // Stagger cells and conduits across the second. Each still reacts with
            // its current contents, with at most one period of elapsed time.
            chemistryPending += dt;
            while (chemistryPending + 1e-10 >= ChemistryGroupInterval)
            {
                chemistryPending = Math.Max(0, chemistryPending - ChemistryGroupInterval);
                if (chemistryGroupsStarted < ChemistryGroups) chemistryGroupsStarted++;
                double elapsed = chemistryGroupsStarted * ChemistryGroupInterval;
                WorkPhase = "Ammonia and carbonate chemistry";
                foreach (int slice in StepAmmoniaSlices(elapsed, chemistryGroup, ChemistryGroups))
                    yield return slice;
                chemistryGroup = (chemistryGroup + 1) % ChemistryGroups;
            }
        }

        private IEnumerable<int> StepAmmoniaSlices(double dt, int start = 0, int stride = 1)
        {
            if(dt<=0)yield break;
            int scanned = 0, candidates = 0;
            for(int i=start;i<Cells.Length;i+=stride)
            {
                if ((++scanned & 127) == 0) yield return 0;
                var cell=Cells[i];
                if(!HasCarbonateChemistry(cell))continue;
                if ((++candidates & 7) == 0) yield return 0;
                if(cell.IsSolid && cell.Solid!=SolidKind.None)
                {
                    if(cell.AmmoniumCarbonate>0)ExchangeRockCarbonate(i,dt);
                }
                else if(EquilibrateAqueousChemistry(cell,CellVolume,dt))RefreshFluid(cell,i);
            }
            for(int layer=0;layer<2;layer++)
            {
                var pipes=layer==0?GasPipes:LiquidPipes;
                double volume=layer==0?GasPipeVolume:LiquidPipeVolume;
                for(int i=start;i<pipes.Length;i+=stride)
                {
                    if ((++scanned & 127) == 0) yield return 0;
                    var pipe=pipes[i];
                    if(pipe!=null && !pipe.Decommissioned && HasCarbonateChemistry(pipe.Contents))
                    {
                        if ((++candidates & 7) == 0) yield return 0;
                        EquilibrateAqueousChemistry(pipe.Contents,volume,dt);
                    }
                }
            }
        }

        private static bool HasCarbonateChemistry(CellState cell)
            =>cell.AmmoniumCarbonate>0 || cell.DissolvedAmmonia>0 || cell.DissolvedCO2>0 ||
              (cell.Moles[5]>0 || cell.Moles[3]>0) &&
              (cell.LiquidMass>0 || cell.FrozenTile && cell.IceMass>0 ||
               cell.Moles[5]>0 && cell.Moles[3]>0 && cell.Moles[4]>0);

        internal bool AddCarbonateDepositForTesting(int x,int y)
        {
            if(IsBusy || !Contains(x,y))return false;
            var cell=At(x,y);
            if(cell.IsSolid && cell.Solid!=SolidKind.Rock && cell.Solid!=SolidKind.MixedRock)return false;
            double mass=5*CellVolume;
            double sensible=mass*CarbonateSpecific(cell);
            cell.AmmoniumCarbonate+=mass;cell.Energy+=sensible;
            EditedMass+=mass;
            EditedEnergy+=sensible+mass*(PhysicsData.CarbonateChemicalPerKg+Gravity*CellSize*y);
            cell.ResolveTemperature();
            return true;
        }
        public static string CarbonateDescription(CellState c)=>
            $"Dissolved CO2: {c.DissolvedCO2:0.######} kg | Ammonium carbonate residue: {c.AmmoniumCarbonate:0.######} kg";

        private static bool EquilibrateAqueousChemistry(CellState c,double volume,double dt)
        {
            if(c.IsSolid)return c.FrozenTile && EquilibrateCarbonateSalt(c,dt,volume);
            bool changed=EquilibrateCarbonateSalt(c,dt,volume);
            changed=ExchangeWithSolution(c,volume,5,dt) || changed;
            changed=ExchangeWithSolution(c,volume,3,dt) || changed;
            return changed;
        }

        public static void EquilibrateAmmonia(CellState c,double volume,double dt)
        {
            if(!c.IsSolid && dt>0)ExchangeWithSolution(c,volume,5,dt);
        }

        // Standard states for the simplified carbonate system. All routes use
        // these same entropy offsets and the same chemical energy ledger.
        private const double SaltEntropy=190;
        // Convert Henry coefficients from mol/(kg bar) to mole fraction per bar.
        private static readonly double AmmoniaSolutionEntropy=PhysicsData.R*Math.Log(58*PhysicsData.WaterMolarMass);
        private static readonly double CarbonSolutionEntropy=PhysicsData.R*Math.Log(.034*PhysicsData.WaterMolarMass);
        private static readonly double VapourEntropy=PhysicsData.WaterMolarMass*(PhysicsData.FusionHeat+
            PhysicsData.VaporizationHeat)/PhysicsData.ReferenceTemperature+
            PhysicsData.R*Math.Log(PhysicsData.SaturationPressure(PhysicsData.ReferenceTemperature)/1e5);

        internal static double CarbonateEntropy(CellState c,double volume)
        {
            double t0=PhysicsData.ReferenceTemperature;
            double logTemperature=Math.Log(c.Temperature/t0);
            double water=c.LiquidMass/PhysicsData.WaterMolarMass;
            double ammonia=c.DissolvedAmmonia/PhysicsData.MolarMass[5];
            double carbon=c.DissolvedCO2/PhysicsData.MolarMass[3];
            double solution=water+ammonia+carbon;
            double entropy=Mixing(water,solution)+Mixing(ammonia,solution)+Mixing(carbon,solution)+
                c.LiquidMass*PhysicsData.FusionHeat/t0+c.Moles[4]*VapourEntropy+
                ammonia*AmmoniaSolutionEntropy+carbon*CarbonSolutionEntropy+
                c.AmmoniumCarbonate/PhysicsData.CarbonateMolarMass*SaltEntropy;
            double referenceGas=Math.Max(1e-30,c.GasVolume(volume)*1e5/(PhysicsData.R*t0));
            for(int g=0;g<PhysicsData.GasCount;g++)
                entropy+=Mixing(c.Moles[g],referenceGas)+PhysicsData.R*c.Moles[g];
            if(c.Solid==SolidKind.None)return entropy+c.HeatCapacity*logTemperature;
            var material=PhysicsData.Solids[(int)c.Solid];
            return entropy+(c.HeatCapacity-c.SolidMass*(c.MeltFraction>=1?material.LiquidHeatCapacity:material.HeatCapacity))*logTemperature+
                c.SolidMass*(material.HeatCapacity*Math.Log(Math.Min(c.Temperature,material.MeltingPoint)/t0)+
                (material.FusionHeat>0?c.MeltFraction*material.FusionHeat/material.MeltingPoint+
                    material.LiquidHeatCapacity*Math.Log(Math.Max(1,c.Temperature/material.MeltingPoint)):0));

            double Mixing(double n,double reference)=>n>0?-PhysicsData.R*n*Math.Log(n/reference):0;
        }

        private static bool ExchangeWithSolution(CellState c,double volume,int gas,double dt)
        {
            bool ammonia=gas==5;
            double molarMass=PhysicsData.MolarMass[gas];
            double dissolved=(ammonia?c.DissolvedAmmonia:c.DissolvedCO2)/molarMass;
            double inGas=c.Moles[gas];
            if(inGas+dissolved<=0 || c.LiquidMass<=0 && dissolved<=0)return false;
            double t0=PhysicsData.ReferenceTemperature,t=c.Temperature;
            double solutionCv=molarMass*(ammonia?PhysicsData.AmmoniaCp:PhysicsData.DissolvedCO2Cp);
            double standardEntropy=ammonia?AmmoniaSolutionEntropy:CarbonSolutionEntropy;
            double logRatio=(standardEntropy+(solutionCv-PhysicsData.MolarCv[gas])*
                (Math.Log(t/t0)-(t-t0)/t))/PhysicsData.R;
            double solvent=c.LiquidMass/PhysicsData.WaterMolarMass+
                (ammonia?c.DissolvedCO2/PhysicsData.MolarMass[3]:c.DissolvedAmmonia/PhysicsData.MolarMass[5]);
            double target=0;
            if(c.LiquidMass>0)
            {
                double total=dissolved+inGas;
                double inversePartition=1e5*c.GasVolume(volume)/
                    (PhysicsData.R*t0*Math.Exp(Math.Min(60,logRatio)));
                // The solution activity is a mole fraction, so the species
                // itself contributes to its concentration denominator.
                double b=solvent-total+inversePartition;
                double product=total*solvent;
                double root=Math.Sqrt(b*b+4*product);
                target=Math.Min(total,b>=0?2*product/(b+root):(root-b)*.5);
            }
            double seconds=!ammonia && dissolved>4*Math.Max(1e-12,target)?.15:2;
            double extent=(target-dissolved)*(1-Math.Exp(-dt/seconds));
            if(Math.Abs(extent)<1e-14)return false;
            double initial=CarbonateEntropy(c,volume);
            var next=c.Copy();
            for(int retry=0;retry<14;retry++,extent*=.5)
            {
                double mass=Math.Max(0,dissolved+extent)*molarMass;
                next.Moles[gas]=Math.Max(0,inGas-extent);
                if(ammonia)next.DissolvedAmmonia=mass;
                else next.DissolvedCO2=mass;
                next.ResolveTemperature();
                if(next.Temperature<1 || CarbonateEntropy(next,volume)<=initial)continue;
                if(ammonia)c.DissolvedAmmonia=mass;
                else c.DissolvedCO2=mass;
                c.Moles[gas]=next.Moles[gas];c.ResolveTemperature();
                return true;
            }
            return false;
        }

        internal static bool EquilibrateCarbonateSalt(CellState c,double dt,double volume=1)
        {
            bool wet=c.LiquidMass>0 || c.FrozenTile && c.IceMass>0;
            if(c.IsSolid && !c.FrozenTile || dt<=0)return false;
            if(c.AmmoniumCarbonate<=0 && (wet?c.DissolvedAmmonia<=0 || c.DissolvedCO2<=0:
                c.Moles[5]<=0 || c.Moles[3]<=0 || c.Moles[4]<=0))return false;
            double rate=CarbonateRate(c.Temperature);
            return TryReaction(1-Math.Exp(-dt*rate));

            bool TryReaction(double fraction)
            {
                double start=CarbonateEntropy(c,volume);
                double salt=c.AmmoniumCarbonate/PhysicsData.CarbonateMolarMass;
                double ammonia=wet?c.DissolvedAmmonia/PhysicsData.MolarMass[5]:c.Moles[5];
                double carbon=wet?c.DissolvedCO2/PhysicsData.MolarMass[3]:c.Moles[3];
                double water=wet?(c.LiquidMass+c.IceMass)/PhysicsData.WaterMolarMass:c.Moles[4];
                var next=c.Copy();
                double occupied=c.MineralVolume+c.CryogenicVolume+c.CarbonateVolume+
                    c.LiquidMass/PhysicsData.WaterDensity+c.IceMass/PhysicsData.IceDensity;
                double room=Math.Max(0,volume*.9999-occupied);
                double precipitationVolume=PhysicsData.CarbonateMolarMass/CellState.CarbonateDensity-
                    (wet?PhysicsData.WaterMolarMass/(c.FrozenTile?PhysicsData.IceDensity:PhysicsData.WaterDensity):0);
                for(int direction=0;direction<2;direction++)
                {
                    if(direction==0 && c.FrozenTile)continue;
                    double extent=fraction*(direction==0?salt:-Math.Min(ammonia/2,Math.Min(carbon,water)));
                    if(extent<0 && precipitationVolume>0)extent=Math.Max(extent,-room/precipitationVolume);
                    for(int retry=0;retry<20 && Math.Abs(extent)>1e-14;retry++,extent*=.5)
                    {
                        next.AmmoniumCarbonate=c.AmmoniumCarbonate;
                        next.DissolvedAmmonia=c.DissolvedAmmonia;next.DissolvedCO2=c.DissolvedCO2;
                        next.LiquidMass=c.LiquidMass;next.IceMass=c.IceMass;next.Energy=c.Energy;
                        for(int g=3;g<=5;g++)next.Moles[g]=c.Moles[g];
                        ApplyCarbonateReaction(next,extent,wet);
                        if(next.Temperature<1 || CarbonateEntropy(next,volume)<=start)continue;
                        ApplyCarbonateReaction(c,extent,wet);
                        return true;
                    }
                }
                return false;
            }
        }

        private static double CarbonateRate(double t)=>
            2*Math.Exp(Math.Min(2,5500*(1/298.15-1/Math.Max(1,t))));

        private static void ApplyCarbonateReaction(CellState c,double extent,bool wet)
        {
            c.AmmoniumCarbonate=Math.Max(0,c.AmmoniumCarbonate-extent*PhysicsData.CarbonateMolarMass);
            if(wet)
            {
                c.DissolvedAmmonia=Math.Max(0,c.DissolvedAmmonia+2*extent*PhysicsData.MolarMass[5]);
                c.DissolvedCO2=Math.Max(0,c.DissolvedCO2+extent*PhysicsData.MolarMass[3]);
                double liquid=c.LiquidMass+extent*PhysicsData.WaterMolarMass;
                c.LiquidMass=Math.Max(0,liquid);
                if(liquid<0)c.IceMass=Math.Max(0,c.IceMass+liquid);
            }
            else
            {
                c.Moles[5]=Math.Max(0,c.Moles[5]+2*extent);
                c.Moles[3]=Math.Max(0,c.Moles[3]+extent);
                c.Moles[4]=Math.Max(0,c.Moles[4]+extent);
            }
            c.Energy-=extent*PhysicsData.CarbonateDecompositionHeat;
            c.ResolveTemperature();
        }

        internal bool ExchangeRockCarbonate(int index,double dt)
        {
            var rock=Cells[index];
            if(rock.AmmoniumCarbonate<=0 || !rock.IsSolid || rock.Solid==SolidKind.None)return false;
            for(int side=0;side<4;side++)
            {
                int j=PipeNeighbour(index,side);
                if(j<0 || HatchBetween(index%Width,index/Width,j%Width,j/Width))continue;
                var room=Cells[j];
                if(!room.AllowsRoomAirflow(CellVolume) && (room.IsSolid || room.LiquidMass<=0))continue;
                bool wet=room.LiquidMass>0;
                double initial=CarbonateEntropy(rock,CellVolume)+CarbonateEntropy(room,CellVolume);
                var nextRoom=room.Copy();var nextRock=rock.Copy();
                double extent=rock.AmmoniumCarbonate/PhysicsData.CarbonateMolarMass*
                    (1-Math.Exp(-dt*CarbonateRate(rock.Temperature)))*.25;
                for(int retry=0;retry<20 && extent>1e-14;retry++,extent*=.5)
                {
                    double mass=extent*PhysicsData.CarbonateMolarMass;
                    double offset=rock.Temperature-PhysicsData.ReferenceTemperature;
                    double productsPerMole=wet?
                        (2*PhysicsData.MolarMass[5]*PhysicsData.AmmoniaCp+
                         PhysicsData.MolarMass[3]*PhysicsData.DissolvedCO2Cp+
                         PhysicsData.WaterMolarMass*PhysicsData.WaterCp)*offset+
                         PhysicsData.WaterMolarMass*PhysicsData.FusionHeat:
                        (2*PhysicsData.MolarCv[5]+PhysicsData.MolarCv[3]+PhysicsData.MolarCv[4])*offset+
                         PhysicsData.WaterMolarMass*(PhysicsData.FusionHeat+PhysicsData.VaporizationHeat);
                    double reactionEnergy=extent*(PhysicsData.CarbonateDecompositionHeat+productsPerMole);
                    nextRock.AmmoniumCarbonate=rock.AmmoniumCarbonate-mass;
                    nextRoom.AmmoniumCarbonate=room.AmmoniumCarbonate+mass;
                    nextRock.Energy=rock.Energy-reactionEnergy;
                    nextRoom.Energy=room.Energy+reactionEnergy+mass*Gravity*CellSize*(index/Width-j/Width);
                    nextRoom.DissolvedAmmonia=room.DissolvedAmmonia;nextRoom.DissolvedCO2=room.DissolvedCO2;
                    nextRoom.LiquidMass=room.LiquidMass;nextRoom.IceMass=room.IceMass;nextRoom.CollectedWater=room.CollectedWater;
                    for(int g=3;g<=5;g++)nextRoom.Moles[g]=room.Moles[g];
                    ApplyCarbonateReaction(nextRoom,extent,wet);
                    nextRock.ResolveTemperature();
                    if(nextRoom.Temperature<1 ||
                        CarbonateEntropy(nextRock,CellVolume)+CarbonateEntropy(nextRoom,CellVolume)<=initial)continue;
                    rock.AmmoniumCarbonate-=mass;rock.Energy-=reactionEnergy;rock.ResolveTemperature();
                    room.Energy+=reactionEnergy+mass*Gravity*CellSize*(index/Width-j/Width);
                    room.AmmoniumCarbonate+=mass;
                    ApplyCarbonateReaction(room,extent,wet);
                    RefreshFluid(room,j);
                    return true;
                }
            }
            return false;
        }
        public static double AmmoniaLogK(double temperature){return 11065/Math.Max(1,temperature)-23.8;}
        public void CatalyseAmmonia(SimulationDevice d,double dt)
        {
            if(d.Kind==DeviceKind.HaberBosch)
            {RunGasReactor(d,dt,false);return;}
            int index=Index(d.X,d.Y);
            var pipe=ActivePipe(index,false);
            if(pipe!=null && (!ValveAllowsFlow(pipe,false) || pipe.Ruptured))
            {d.ProcessStatus="Gas pipe unavailable";return;}
            var c=pipe?.Contents??Cells[index];
            if(c.IsSolid){d.ProcessStatus="Gas inlet blocked";return;}
            double t=c.Temperature;
            double conversion=c.Pressure(pipe==null?CellVolume:GasPipeVolume)/Math.Max(1e-30,c.GasMoles)/1e5;
            double logK=AmmoniaLogK(t);
            Func<double,double> affinity=e=>{
                double n2=Math.Max(1e-100,c.Moles[2]-e),h2=Math.Max(1e-100,c.Moles[1]-3*e),nh3=Math.Max(1e-100,c.Moles[5]+2*e);
                double k=conversion;
                return 2*Math.Log(nh3*k)-Math.Log(n2*k)-3*Math.Log(h2*k)-logK;
            };
            double lo=-c.Moles[5]/2,hi=Math.Min(c.Moles[2],c.Moles[1]/3);if(hi-lo<1e-14){d.ProcessStatus="Needs N2 + H2, or NH3";return;}
            for(int j=0;j<36;j++){double mid=(lo+hi)*.5;if(affinity(mid)>0)hi=mid;else lo=mid;}
            double target=(lo+hi)*.5;
            double activation=PhysicsData.Clamp(Math.Exp(PhysicsData.Clamp(4000*(1/500.0-1/Math.Max(1,t)),-40,10)),.001,4);
            double cap=Math.Max(0,d.ProcessingRate)*dt/(2*PhysicsData.MolarMass[5])*activation;
            double extent=PhysicsData.Clamp(target*(1-Math.Exp(-dt*activation)), -cap,cap);
            // Never remove the last thermal energy when dissociating ammonia.
            if(extent<0)extent=Math.Max(extent,-Math.Max(0,c.HeatCapacity*(c.Temperature-5))/100000);
            double oldChemical=CellChemical(c);
            c.Moles[2]-=extent;c.Moles[1]-=3*extent;c.Moles[5]+=2*extent;
            c.Moles[2]=Math.Max(0,c.Moles[2]);c.Moles[1]=Math.Max(0,c.Moles[1]);c.Moles[5]=Math.Max(0,c.Moles[5]);
            c.Energy+=oldChemical-CellChemical(c);RefreshFluid(c,pipe==null?index:-1);
            d.LastProduction=extent*2*PhysicsData.MolarMass[5];d.ProcessStatus=Math.Abs(extent)<1e-14?"Near equilibrium / no power":extent>0?"N2 + 3H2 -> 2NH3":"2NH3 -> N2 + 3H2";
        }
    }
}
