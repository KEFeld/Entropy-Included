using System;
namespace EntropyIncluded
{
 public sealed partial class EntropySimulation
 {
  public bool OpenTop;public double EscapedMass,EscapedEnergy,RadiatedEnergy;
  private void ApplySpaceBoundary(double dt)
  {
   if(!OpenTop)return;
   for(int x=0;x<Width;x++)
   {
    int i=Index(x,Height-1);var c=Cells[i];
    if(!c.IsSolid && c.GasMoles>0)
    {
     double fraction=1-Math.Exp(-.25*Math.Sqrt(PhysicsData.R*Math.Max(1,c.Temperature)/.029)*dt/CellSize);
     bool homogeneous=c.SolidMass==0 && c.CryogenicMass==0 && c.IceMass==0 && c.BulkWater==0 && c.DissolvedNitrogen==0 && c.DissolvedAmmonia==0 && c.AmmoniumCarbonate==0 && c.DissolvedCO2==0;double beforeEnergy=c.Energy;double fog=c.FogMass*fraction,mass=c.GasMass*fraction+fog,energy=fog*(PhysicsData.WaterCp*(c.Temperature-PhysicsData.ReferenceTemperature)+PhysicsData.FusionHeat);
     double dissolved=c.LiquidMass>0?c.DissolvedNitrogen*Math.Min(1,fog/c.LiquidMass):0;mass+=NutrientMass(dissolved);energy+=dissolved*DissolvedNitrogenSpecific(c);c.DissolvedNitrogen-=dissolved;
     double ammonia=c.LiquidMass>0?c.DissolvedAmmonia*Math.Min(1,fog/c.LiquidMass):0;mass+=ammonia;energy+=ammonia*DissolvedAmmoniaSpecific(c);c.DissolvedAmmonia-=ammonia;
     double co2=c.LiquidMass>0?c.DissolvedCO2*Math.Min(1,fog/c.LiquidMass):0;
     mass+=co2;energy+=co2*DissolvedCO2Specific(c);c.DissolvedCO2-=co2;
     double chemical=c.Moles[1]*fraction*PhysicsData.HydrogenChemicalPerMole+(c.Moles[5]*fraction+ammonia/PhysicsData.MolarMass[5])*PhysicsData.AmmoniaChemicalPerMole+dissolved*NutrientChemicalPerKg;
     for(int s=0;s<PhysicsData.GasCount;s++){double n=c.Moles[s]*fraction;energy+=n*(PhysicsData.MolarCv[s]*(c.Temperature-PhysicsData.ReferenceTemperature)+(s==4?PhysicsData.WaterMolarMass*(PhysicsData.FusionHeat+PhysicsData.VaporizationHeat):0));c.Moles[s]*=1-fraction;}
     
     if(homogeneous){energy=beforeEnergy*fraction;c.LiquidMass*=1-fraction;c.Energy=beforeEnergy*(1-fraction);}else {c.LiquidMass-=fog;c.Energy-=energy;}c.ResolveTemperature();double kinetic=-flow.RefreshCell(i);EscapedMass+=mass;EscapedEnergy+=energy+chemical+kinetic+mass*Gravity*CellSize*(Height-1);
    }
    // Gas is transparent to this simple vertical sky-visibility model.
    for(int y=Height-1;y>=0;y--)
    {
     var exposed=At(x,y);if(!exposed.IsSolid && exposed.LiquidMass+exposed.IceMass+exposed.CryogenicMass+exposed.SolidMass<=1)continue;
     double q=.8*5.670374419e-8*(Math.Pow(Math.Max(3,exposed.Temperature),4)-81)*CellSize*CellSize*dt;
     q=Math.Min(q,.02*exposed.HeatCapacity*Math.Max(0,exposed.Temperature-3));exposed.Energy-=q;exposed.ResolveTemperature();RadiatedEnergy+=q;break;
    }
   }
  }
 }
}
