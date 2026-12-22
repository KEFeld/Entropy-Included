using System;
using System.Collections.Generic;
namespace EntropyIncluded
{
    public sealed partial class EntropySimulation
    {
        // Momentum/pressure is implicit on a shared macro interval. Only material
        // transport is subcycled locally; no cells have different world clocks.
        public bool LocalGasTimesteps=true;
        public int LastGasFaceUpdates {get;private set;}
        public int LastGasActiveFaces {get;private set;}
        public int LastGasSubsteps {get;private set;}
        public int LastGasComponents {get;private set;}
        public double LastGasShortestInterval {get;private set;}
        public string LastGasIntervalLimit {get;private set;} = "";
        bool UseLocalGas {get{return GameplayMode && LocalGasTimesteps;}}
        int[] gasFaceLevel,gasCellLevel,gasNextFace;
        readonly int[] gasLevelHead=new int[9];
        readonly double[] localMoles=new double[PhysicsData.GasCount];
        // Positive exponential two-cell exchange, integrated on dyadic face
        // clocks. A face always changes BOTH live neighbours, equally/oppositely.
        // This removes stale boundary fluxes and trace-species CFL singularities.
        IEnumerable<int> LocalGasTransportSlices(double dt)
        {
            if(gasFaceLevel==null){gasFaceLevel=new int[faceA.Length];gasNextFace=new int[faceA.Length];gasCellLevel=new int[Cells.Length];}
            Array.Clear(gasCellLevel,0,gasCellLevel.Length);
            for(int k=0;k<gasLevelHead.Length;k++)gasLevelHead[k]=-1;
            LastGasFaceUpdates=LastGasActiveFaces=0;LastGasSubsteps=1;LastGasComponents=flow.ComponentCount;
            double fraction=PhysicsData.Clamp(TransportFraction,.05,.5);int maximumLevel=0, fastestFace=-1;double fastestRate=0;
            for(int f=0;f<faceA.Length;f++)
            {
                if((f&127)==0)yield return 0;
                gasFaceLevel[f]=-1;double area=flow.OpenArea(f);if(area<=0)continue;
                int a=faceA[f],b=faceB[f];var ca=Cells[a];var cb=Cells[b];
                bool empty=ca.GasMoles+cb.GasMoles<1e-24;
                double q=Math.Abs(flow.Velocity[f])*area,d=GasDiffusivity*area/CellSize;
                double rate=(q+2*d)/Math.Min(ca.GasVolume(CellVolume),cb.GasVolume(CellVolume));
                if(!empty && rate>fastestRate){fastestRate=rate;fastestFace=f;}
                int level=0;while(!empty && level<8 && dt*rate/(1<<level)>fraction)level++;
                gasFaceLevel[f]=level;gasCellLevel[a]=Math.Max(gasCellLevel[a],level);gasCellLevel[b]=Math.Max(gasCellLevel[b],level);
            }
            // One-cell fine/coarse halo; it does not propagate refinement to the
            // far end of a connected chamber. Every interface reads current state.
            for(int f=faceA.Length-1;f>=0;f--)
            {
                if((f&127)==0)yield return 0;
                if(gasFaceLevel[f]<0)continue;
                int level=Math.Max(gasFaceLevel[f],Math.Max(gasCellLevel[faceA[f]],gasCellLevel[faceB[f]])-1);
                gasNextFace[f]=gasLevelHead[level];gasLevelHead[level]=f;gasFaceLevel[f]=level;
                maximumLevel=Math.Max(maximumLevel,level);LastGasActiveFaces++;
            }
            int ticks=1<<maximumLevel;LastGasSubsteps=ticks;LastGasShortestInterval=dt/ticks;
            LastGasIntervalLimit=fastestFace<0 || maximumLevel==0?"World step":
                $"Advection / diffusion at ({faceA[fastestFace]%Width}, {faceA[fastestFace]/Width}) → ({faceB[fastestFace]%Width}, {faceB[fastestFace]/Width})"+
                (maximumLevel==8 && dt*fastestRate/ticks>fraction?" (subdivision limit)":"");
            for(int tick=1;tick<=ticks;tick++)for(int level=maximumLevel;level>=0;level--)
            {
                int stride=1<<(maximumLevel-level);if(tick%stride!=0)continue;
                for(int f=gasLevelHead[level];f>=0;f=gasNextFace[f])
                {
                    // Bound cooperative work even for one extreme local jet.
                    if((LastGasFaceUpdates&31)==0)yield return 0;
                    LocalGasFace(f,dt/(1<<level));LastGasFaceUpdates++;
                }
            }
        }
        void LocalGasFace(int f,double dt)
        {
            int a=faceA[f],b=faceB[f];var ca=Cells[a];var cb=Cells[b];
            if(ca.GasMoles+cb.GasMoles<1e-30)return;
            double va=ca.GasVolume(CellVolume),vb=cb.GasVolume(CellVolume),area=flow.OpenArea(f),q=flow.Velocity[f]*area,d=GasDiffusivity*area/CellSize;
            double ka=(Math.Max(0,q)+d)/va,kb=(Math.Max(0,-q)+d)/vb,k=ka+kb;
            if(k<=0)return;
            int donor=q>=0?a:b,receiver=donor==a?b:a;var source=Cells[donor];var target=Cells[receiver];
            double carriedFog=source.FogMass,carriedFogTemperature=source.Temperature;
            double z=k*dt,phi=z<1e-6?1-z*.5+z*z/6:(1-Math.Exp(-z))/z;
            double energy=0,mass=0,minChangeA=0;
            // Incoming gas takes on the local face velocity even in an empty cell.
            double kineticA=.5*(flow.U[a]*flow.U[a]+flow.V[a]*flow.V[a]);
            double kineticB=.5*(flow.U[b]*flow.U[b]+flow.V[b]*flow.V[b]);
            for(int s=0;s<PhysicsData.GasCount;s++)
            {
                double n=(ka*ca.Moles[s]-kb*cb.Moles[s])*dt*phi;
                n=PhysicsData.Clamp(n,-cb.Moles[s],ca.Moles[s]);localMoles[s]=n;
                double latent=s==4?PhysicsData.WaterMolarMass*(PhysicsData.FusionHeat+PhysicsData.VaporizationHeat):0;
                energy+=n*(PhysicsData.MolarCv[s]*((n>=0?ca:cb).Temperature-PhysicsData.ReferenceTemperature)+latent+PhysicsData.MolarMass[s]*(n>=0?kineticA:kineticB));
                mass+=n*PhysicsData.MolarMass[s];minChangeA-=n*(PhysicsData.MolarCv[s]*(1-PhysicsData.ReferenceTemperature)+latent);
            }
            // The frozen velocity can carry gas through many faces before the
            // next pressure solve. Limit work to the pressure supported on both
            // sides so a trace parcel cannot collect full donor enthalpy at
            // each successive vacuum face.
            double sharedPressure=Math.Min(ca.Pressure(CellVolume),cb.Pressure(CellVolume));
            energy+=sharedPressure*q*dt*phi;
            double gravity=mass*Gravity*CellSize*faceDY[f];
            double changeA=-energy+mass*kineticA-(mass<0?gravity:0),changeB=energy-mass*kineticB-(mass>=0?gravity:0);
            // Exact lower-energy bound for fixed condensed matter and gas species.
            // A shared scale preserves all elemental, thermal and gravity budgets.
            double availableA=LocalThermalReserve(ca),availableB=LocalThermalReserve(cb),scale=1;
            double netA=changeA-minChangeA,netB=changeB+minChangeA;
            if(netA<0)scale=Math.Min(scale,.9*availableA/-netA);
            if(netB<0)scale=Math.Min(scale,.9*availableB/-netB);
            scale=PhysicsData.Clamp(scale,0,1);
            for(int s=0;s<PhysicsData.GasCount;s++){double n=localMoles[s]*scale;ca.Moles[s]-=n;cb.Moles[s]+=n;}
            ca.Energy+=scale*(-energy-(mass<0?gravity:0));cb.Energy+=scale*(energy-(mass>=0?gravity:0));
            ca.Energy-=flow.RefreshCell(a);cb.Energy-=flow.RefreshCell(b);
            // Fog uses the same local face clock and never carries dry residue.
            double fog=Math.Min(carriedFog*.2,Math.Abs(q)*dt*phi*scale*carriedFog/Math.Max(1e-20,source.GasVolume(CellVolume)));
            if(fog>0)
            {
                double e=fog*(PhysicsData.WaterCp*(carriedFogTemperature-PhysicsData.ReferenceTemperature)+PhysicsData.FusionHeat);
                MoveDissolvedNitrogen(source,target,fog,source.LiquidMass,donor/Width,receiver/Width);
                source.LiquidMass-=fog;target.LiquidMass+=fog;source.Energy-=e;target.Energy+=e-fog*Gravity*CellSize*(receiver/Width-donor/Width);
                }
            ca.ResolveTemperature();cb.ResolveTemperature();
        }
        static double LocalThermalReserve(CellState c)
        {
            // Evaluating the 1 K reference directly avoids allocating CellState
            // copies for each refined face. Water is ice at this lower bound.
            double cp=c.DissolvedNitrogen*PhysicsData.NitrogenCp+c.DissolvedAmmonia*PhysicsData.AmmoniaCp+c.SaltHeatCapacity+c.DissolvedCO2HeatCapacity+(c.LiquidMass+c.IceMass)*PhysicsData.IceCp;
            double latent=c.Moles[4]*PhysicsData.WaterMolarMass*(PhysicsData.FusionHeat+PhysicsData.VaporizationHeat);
            if(c.Solid!=SolidKind.None)cp+=c.SolidMass*PhysicsData.Solids[(int)c.Solid].HeatCapacity;
            for(int s=0;s<PhysicsData.GasCount;s++)
            {
                double liquid=c.CryogenicMoles?[s]??0;
                cp+=(c.Moles[s]+liquid)*PhysicsData.MolarCv[s];
                latent-=liquid*CellState.CryoLatent(s);
            }
            return Math.Max(0,c.Energy-cp*(1-PhysicsData.ReferenceTemperature)-latent);
        }
    }
}
