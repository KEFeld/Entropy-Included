using System;
namespace EntropyIncluded
{
    public sealed partial class EntropySimulation
    {
        public static double DissolvedCO2Specific(CellState c)=>PhysicsData.DissolvedCO2Cp*(c.Temperature-PhysicsData.ReferenceTemperature);
        double[] deltaDissolvedCO2,co2Out;
        public static double CarbonateSpecific(CellState c)=>PhysicsData.CarbonateCp*(c.Temperature-PhysicsData.ReferenceTemperature);
        double[] deltaDissolvedNitrogen,nitrogenOut,deltaDissolvedAmmonia,ammoniaOut;
        public static double DissolvedAmmoniaSpecific(CellState c){return PhysicsData.AmmoniaCp*(c.Temperature-PhysicsData.ReferenceTemperature);}
        public static double DissolvedNitrogenSpecific(CellState c)
        {return PhysicsData.MolarCv[2]/PhysicsData.MolarMass[2]*(c.Temperature-PhysicsData.ReferenceTemperature);}
        // Nitrogen is a nonvolatile nutrient/dirt tracer. It travels with liquid,
        // retains its own small heat capacity, and remains after evaporation.
        public double MoveDissolvedNitrogen(CellState from,CellState to,double waterMoved,double originalLiquidMass,int fromY,int toY)
        {
            if(waterMoved>0 && originalLiquidMass>0 && from.DissolvedCO2>0)
                MoveDissolvedCO2(from,to,from.DissolvedCO2*Math.Min(1,waterMoved/originalLiquidMass),fromY,toY);
            MoveDissolvedAmmonia(from,to,waterMoved,originalLiquidMass,fromY,toY);if(waterMoved<=0 || originalLiquidMass<=1e-20 || from.DissolvedNitrogen<=0)return 0;
            double mass=Math.Min(from.DissolvedNitrogen,from.DissolvedNitrogen*Math.Min(1,waterMoved/originalLiquidMass));
            double energy=mass*DissolvedNitrogenSpecific(from);
            from.DissolvedNitrogen-=mass;to.DissolvedNitrogen+=mass;
            from.Energy-=energy;to.Energy+=energy+NutrientMass(mass)*Gravity*CellSize*(fromY-toY);return mass;
        }
        private void MoveDissolvedCO2(CellState from,CellState to,double mass,int fromY,int toY)
        {
            double energy=mass*DissolvedCO2Specific(from);
            from.DissolvedCO2-=mass;to.DissolvedCO2+=mass;
            from.Energy-=energy;to.Energy+=energy+mass*Gravity*CellSize*(fromY-toY);
        }
        void BeginNitrogenTransfers()
        {
            if(deltaDissolvedNitrogen==null){deltaDissolvedNitrogen=new double[Cells.Length];nitrogenOut=new double[Cells.Length];}
            if(deltaDissolvedCO2==null){deltaDissolvedCO2=new double[Cells.Length];co2Out=new double[Cells.Length];}
            Array.Clear(deltaDissolvedCO2,0,deltaDissolvedCO2.Length);Array.Clear(co2Out,0,co2Out.Length);
            BeginAmmoniaTransfers();Array.Clear(deltaDissolvedNitrogen,0,deltaDissolvedNitrogen.Length);Array.Clear(nitrogenOut,0,nitrogenOut.Length);
        }
        void QueueNitrogenTransfer(int source,int target,double water)
        {
            QueueAmmoniaTransfer(source,target,water);var from=Cells[source];
            if(water>0 && from.LiquidMass>0 && from.DissolvedCO2>0)
            {
                double soluble=from.DissolvedCO2;
                double moved=Math.Min(Math.Max(0,soluble-co2Out[source]),soluble*Math.Min(1,water/from.LiquidMass));
                co2Out[source]+=moved;deltaDissolvedCO2[source]-=moved;deltaDissolvedCO2[target]+=moved;
                double heat=moved*DissolvedCO2Specific(from);
                deltaEnergy[source]-=heat;deltaEnergy[target]+=heat+moved*Gravity*CellSize*(source/Width-target/Width);
            }
            if(water<=0 || from.LiquidMass<=1e-20 || from.DissolvedNitrogen<=0)return;
            double mass=Math.Min(Math.Max(0,from.DissolvedNitrogen-nitrogenOut[source]),from.DissolvedNitrogen*Math.Min(1,water/from.LiquidMass));
            nitrogenOut[source]+=mass;deltaDissolvedNitrogen[source]-=mass;deltaDissolvedNitrogen[target]+=mass;
            double energy=mass*DissolvedNitrogenSpecific(from);deltaEnergy[source]-=energy;deltaEnergy[target]+=energy+NutrientMass(mass)*Gravity*CellSize*(source/Width-target/Width);
        }
        public void DiffuseDissolvedNitrogen(double dt)
        {
            DiffuseDissolvedAmmonia(dt);if(dt<=0)return;double relax=1-Math.Exp(-2*dt);
            for(int y=0;y<Height;y++)for(int x=0;x<Width;x++)
            {
                int i=Index(x,y);if(Cells[i].IsSolid || Cells[i].BulkWater<1e-8)continue;
                for(int axis=0;axis<2;axis++)
                {
                    int nx=x+(axis==0?1:0),ny=y+(axis==1?1:0);if(!Contains(nx,ny) || HatchBetween(x,y,nx,ny))continue;
                    int j=Index(nx,ny);var a=Cells[i];var b=Cells[j];if(b.IsSolid || b.BulkWater<1e-8)continue;
                    if(a.DissolvedCO2>0 || b.DissolvedCO2>0)
                    {
                        double co2Gradient=(a.DissolvedCO2*b.LiquidMass-b.DissolvedCO2*a.LiquidMass)/(a.LiquidMass+b.LiquidMass)*relax;
                        if(Math.Abs(co2Gradient)>1e-18)
                        {
                            var donor=co2Gradient>0?a:b;var receiver=co2Gradient>0?b:a;
                            MoveDissolvedCO2(donor,receiver,Math.Min(Math.Abs(co2Gradient),donor.DissolvedCO2*.25),
                                co2Gradient>0?y:ny,co2Gradient>0?ny:y);
                            a.ResolveTemperature();b.ResolveTemperature();
                        }
                    }
                    double difference=(a.DissolvedNitrogen*b.LiquidMass-b.DissolvedNitrogen*a.LiquidMass)/Math.Max(1e-20,a.LiquidMass+b.LiquidMass)*relax;
                    if(Math.Abs(difference)<1e-18)continue;
                    var from=difference>0?a:b;var to=difference>0?b:a;int sy=difference>0?y:ny,ty=difference>0?ny:y;
                    double mass=Math.Min(Math.Abs(difference),from.DissolvedNitrogen*.25),energy=mass*DissolvedNitrogenSpecific(from);
                    // Retain positivity even for a cold, elevated receiver.
                    double rise=NutrientMass(mass)*Gravity*CellSize*(ty-sy);
                    if(rise>0){double available=Math.Max(0,to.HeatCapacity*(to.Temperature-1));if(rise>available && rise>0){double scale=available/rise;mass*=scale;energy*=scale;rise*=scale;}}
                    from.DissolvedNitrogen-=mass;to.DissolvedNitrogen+=mass;from.Energy-=energy;to.Energy+=energy-rise;a.ResolveTemperature();b.ResolveTemperature();
                }
            }
        }
        public double MoveDissolvedAmmonia(CellState from,CellState to,double waterMoved,double originalLiquidMass,int fromY,int toY)
        {
            if(waterMoved<=0 || originalLiquidMass<=1e-20 || from.DissolvedAmmonia<=0)return 0;
            double mass=Math.Min(from.DissolvedAmmonia,from.DissolvedAmmonia*Math.Min(1,waterMoved/originalLiquidMass));
            double energy=mass*DissolvedAmmoniaSpecific(from);
            from.DissolvedAmmonia-=mass;to.DissolvedAmmonia+=mass;
            from.Energy-=energy;to.Energy+=energy+mass*Gravity*CellSize*(fromY-toY);return mass;
        }
        void BeginAmmoniaTransfers()
        {
            if(deltaDissolvedAmmonia==null){deltaDissolvedAmmonia=new double[Cells.Length];ammoniaOut=new double[Cells.Length];}
            Array.Clear(deltaDissolvedAmmonia,0,deltaDissolvedAmmonia.Length);Array.Clear(ammoniaOut,0,ammoniaOut.Length);
        }
        void QueueAmmoniaTransfer(int source,int target,double water)
        {
            var from=Cells[source];if(water<=0 || from.LiquidMass<=1e-20 || from.DissolvedAmmonia<=0)return;
            double mass=Math.Min(Math.Max(0,from.DissolvedAmmonia-ammoniaOut[source]),from.DissolvedAmmonia*Math.Min(1,water/from.LiquidMass));
            ammoniaOut[source]+=mass;deltaDissolvedAmmonia[source]-=mass;deltaDissolvedAmmonia[target]+=mass;
            double energy=mass*DissolvedAmmoniaSpecific(from);deltaEnergy[source]-=energy;deltaEnergy[target]+=energy+mass*Gravity*CellSize*(source/Width-target/Width);
        }
        public void DiffuseDissolvedAmmonia(double dt)
        {
            if(dt<=0)return;double relax=1-Math.Exp(-2*dt);
            for(int y=0;y<Height;y++)for(int x=0;x<Width;x++)
            {
                int i=Index(x,y);if(Cells[i].IsSolid || Cells[i].BulkWater<1e-8)continue;
                for(int axis=0;axis<2;axis++)
                {
                    int nx=x+(axis==0?1:0),ny=y+(axis==1?1:0);if(!Contains(nx,ny) || HatchBetween(x,y,nx,ny))continue;
                    int j=Index(nx,ny);var a=Cells[i];var b=Cells[j];if(b.IsSolid || b.BulkWater<1e-8)continue;
                    double difference=(a.DissolvedAmmonia*b.LiquidMass-b.DissolvedAmmonia*a.LiquidMass)/Math.Max(1e-20,a.LiquidMass+b.LiquidMass)*relax;
                    if(Math.Abs(difference)<1e-18)continue;
                    var from=difference>0?a:b;var to=difference>0?b:a;int sy=difference>0?y:ny,ty=difference>0?ny:y;
                    double mass=Math.Min(Math.Abs(difference),from.DissolvedAmmonia*.25),energy=mass*DissolvedAmmoniaSpecific(from);
                    // Retain positivity even for a cold, elevated receiver.
                    double rise=mass*Gravity*CellSize*(ty-sy);
                    if(rise>0){double available=Math.Max(0,to.HeatCapacity*(to.Temperature-1));if(rise>available && rise>0){double scale=available/rise;mass*=scale;energy*=scale;rise*=scale;}}
                    from.DissolvedAmmonia-=mass;to.DissolvedAmmonia+=mass;from.Energy-=energy;to.Energy+=energy-rise;a.ResolveTemperature();b.ResolveTemperature();
                }
            }
        }
    }
}
