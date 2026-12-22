using System;
using System.Collections.Generic;
namespace EntropyIncluded
{
    public enum ColonistCondition { Healthy, Unwell, Critical, Dead }
    [Serializable]
    public sealed class Colonist
    {
        public double BodyNitrogen=.1,BladderNitrogen;
        public double FoodReserve=1,BladderWater,Hygiene=1,NeedsThinkTimer,LastMealTime;
        public int NeedGoal;
        [NonSerialized] public bool NeedsBusy;
        public double FoodPercent {get{return 100*PhysicsData.Clamp(FoodReserve,0,1);}}
        public double SanitationPercent {get{return 100*PhysicsData.Clamp(BladderWater/.25,0,1);}}
        public string Name="Ada";
        public int PhysiologyVersion=7;
        public int X,Y,TargetX,TargetY;
        public bool HasOrder,AutomaticOrder,IsDrinking;
        public bool AutonomyEnabled=true;
        public double MetabolismScale=10,BaselineWaterLoss=.0004,ThinkTimer;
        public string Goal="Idle";
        public double RetreatCooldown;
        public int WorkJobId;
        public bool InterruptWork;
        public double WorkThinkTimer;
        public MaterialStack Cargo,Suit;
        public const double SuitPlasticKg=6,CylinderIronKg=4,SuitOxygenCapacity=2.4;
        public bool UsesPassiveMask=>BreathingMask && Suit==null;
        public bool SuitHasOxygen=>Suit!=null && Suit.SuitOxygen>1e-8;
        internal bool UsingCylinder(CellState air,double volume)
        {
            if(Suit==null || Suit.CylinderTotal<=0)return false;
            double pressure=air.Pressure(volume);
            return pressure<=250000 && (Suit.Equipment==DeviceKind.SpaceSuit ||
                pressure>=20000 && air.BulkWater<.6*PhysicsData.WaterDensity*volume);
        }
        // Demand regulator limits inspired O2, but does not filter contaminants.
        internal double Inspired(CellState air,double volume,int g)
        {
            if(!UsingCylinder(air,volume))
                return UsesPassiveMask && g!=0?0:air.Moles[g]*PhysicsData.R*air.Temperature/air.GasVolume(volume);
            double pressure=Suit.Equipment==DeviceKind.SpaceSuit?101325:air.Pressure(volume);
            double partial=pressure*Suit.CylinderMoles(g)/Suit.CylinderTotal;
            return g==0?Math.Min(21000,partial):partial;
        }
        internal bool UsingSuit(CellState air,double volume)=>Suit?.Equipment==DeviceKind.SpaceSuit && UsingCylinder(air,volume);

        public double Health=100,CoreTemperature=310.15,BodyWater=20,BodyCarbon=4,MoveProgress;
        public const double DefaultThermalTimeScale=55;
        public double EffectiveHeatCapacity => 245000*Math.Max(1,MetabolismScale)/Math.Max(1,ThermalTimeScale);
        public double StoredEnergy => EffectiveHeatCapacity*(CoreTemperature-PhysicsData.ReferenceTemperature)
            +BodyCarbon*EntropySimulation.FoodChemicalPerKg;

        public bool WinterClothing,BreathingMask,ManualWinterGear,ManualMask;
        public double HotExposure,SafeClothingTime,SafeMaskTime;
        public double ContactInsulation=>Math.Max(0,ClothingInsulation)+(WinterClothing?9:0)+(Suit?.Equipment==DeviceKind.SpaceSuit?5:0);
        private int ActiveWorkPriority(EntropySimulation w)=>WorkJobId==0?0:
            w.Work.Jobs.Find(j=>j.Id==WorkJobId)?.Priority??0;
        public double ThermalTimeScale=DefaultThermalTimeScale,ClothingInsulation=0,EvaporationEfficiency=1,ActiveCoolingWatts=0;
        public double Acclimatization,AltitudeStress,AcclimatizationSeconds=1800;
        public double LastSweatRate,LastEvaporationRate;
        public double OxygenPerSecond=.0004,MetabolicWatts=100,WalkTilesPerSecond=2.5;
        [NonSerialized] private int[] routePrevious,routeFirstStep;
        [NonSerialized] private double[] routeCold,routeRisk,routeCost,routeExposure;
        [NonSerialized] private int[] routeGear;
        public const double AmmoniaWarningPa=2,AmmoniaInjuryPa=15,AmmoniaAvoidPa=50;
        public double Discomfort,ThermalSeeking;
        public bool CoolingAfterOverheat;
        private const double HeatRetreatTemperature=311.15,HeatRecoveryTemperature=310.35;
        private bool NeedsHeatRecovery=>CoolingAfterOverheat || CoreTemperature>=HeatRetreatTemperature;
        private void UpdateHeatRecovery()
        {
            CoolingAfterOverheat=CoreTemperature>=HeatRetreatTemperature ||
                CoolingAfterOverheat && CoreTemperature>HeatRecoveryTemperature;
        }
        public double Performance=>1-.6*PhysicsData.Clamp(Discomfort,0,1);
        public string Hazard="Comfortable",OrderStatus="Idle";
        public ColonistCondition Condition { get { return Health<=0?ColonistCondition.Dead:Health<25 || CoreTemperature>=313.15 || CoreTemperature<=305.15 || AltitudeStress>=.9?ColonistCondition.Critical:Health<70 || FoodReserve<.15 || CoreTemperature>=311.15 || CoreTemperature<=308.15 || AltitudeStress>.3?ColonistCondition.Unwell:ColonistCondition.Healthy; } }
        public Colonist Copy(){var c=(Colonist)MemberwiseClone();c.routePrevious=c.routeGear=c.routeFirstStep=null;c.routeCold=c.routeRisk=c.routeCost=c.routeExposure=null;c.Cargo=Cargo==null?null:Cargo.Copy();c.Suit=Suit?.Copy();return c;}
        private static bool CooledDeposit(EntropySimulation w,int x,int y){var c=w.At(x,y);return c.LooseMaterial && c.MeltFraction<.01 && c.SolidMass/PhysicsData.Solids[(int)c.Solid].Density>w.CellVolume*.5;}
        public static bool Fits(EntropySimulation w,int x,int y)
        {return w.Contains(x,y) && w.Contains(x,y+1) && !w.HatchBlocksBody(x,y) && w.RocketAt(x,y)==null && w.RocketAt(x,y+1)==null && !CooledDeposit(w,x,y) && !CooledDeposit(w,x,y+1) && !w.At(x,y).IsSolid && !w.At(x,y+1).IsSolid && w.At(x,y).IceMass/PhysicsData.IceDensity<w.CellVolume*.8 && w.At(x,y+1).IceMass/PhysicsData.IceDensity<w.CellVolume*.8;}
        internal static bool SupportedIndependentlyOfFloor(EntropySimulation w,int x,int y)
            =>w.Stairs[w.Index(x,y)]!=0 || w.Ladders[w.Index(x,y)] || y==0 || w.HatchBetween(x,y-1,x,y);
        public static bool Supported(EntropySimulation w,int x,int y)
            =>SupportedIndependentlyOfFloor(w,x,y) || w.Platforms[w.Index(x,y-1)] ||
                CooledDeposit(w,x,y-1) || w.At(x,y-1).IsSolid ||
                w.At(x,y-1).IceMass/PhysicsData.IceDensity>w.CellVolume*.8;
        public void OrderMove(int x,int y){InterruptWork=WorkJobId!=0;TargetX=x;TargetY=y;HasOrder=true;AutomaticOrder=false;OrderStatus="Moving";Goal="Player order";}
        private bool CanStep(EntropySimulation w,int x,int y,int nx,int ny)
        {
            int dx=nx-x,dy=ny-y;
            if(dx==0 && !(w.Ladders[w.Index(x,y)] || w.Contains(nx,ny) && w.Ladders[w.Index(nx,ny)]))return false;
            if(!Fits(w,nx,ny) || !Supported(w,nx,ny) || !w.ColonistPassage(x,y,nx,ny))return false;
            if(w.At(nx,ny).LooseMaterial && w.At(nx,ny).MeltFraction>.01)return false;
            if(dy==1 && w.Stairs[w.Index(nx,ny)]!=0 && dx!=w.Stairs[w.Index(nx,ny)])return false;
            if(dy==-1 && w.Stairs[w.Index(x,y)]!=0 && -dx!=w.Stairs[w.Index(x,y)])return false;
            if(dy==1 && !Fits(w,x,y+1) || dy==-1 && !Fits(w,nx,y))return false;
            return true;
        }
        // Also used by job dispatch, once per worker thinking cycle.
        public int[] NavigationDistances(EntropySimulation w,int priority=0)
        {
            int count=w.Cells.Length;
            if(routePrevious==null || routePrevious.Length!=count)
            {
                routePrevious=new int[count];routeFirstStep=new int[count];routeCold=new double[count];
                routeRisk=new double[count];routeCost=new double[count];routeExposure=new double[count];routeGear=new int[count];
            }
            for(int i=0;i<count;i++){routePrevious[i]=-1;routeCost[i]=double.PositiveInfinity;routeExposure[i]=-1;}
            int start=w.Index(X,Y);
            routePrevious[start]=0;routeFirstStep[start]=start;routeCost[start]=routeRisk[start]=routeCold[start]=0;
            routeGear[start]=ImmediateGear(w,X,Y);
            var open=new SortedSet<(double cost,int index)>{(0,start)};
            double secondsPerStep=1/Math.Max(.5,WalkTilesPerSecond*Performance);
            double budget=RiskBudget(priority);
            while(open.Count>0)
            {
                var current=open.Min;open.Remove(current);
                int i=current.index,x=i%w.Width,y=i/w.Width;
                for(int dx=-1;dx<=1;dx++)for(int dy=-1;dy<=1;dy++)
                {
                    int nx=x+dx,ny=y+dy;
                    if(dx==0 && dy==0 || !CanStep(w,x,y,nx,ny))continue;
                    int j=w.Index(nx,ny);
                    if(routeExposure[j]<0)routeExposure[j]=ExposureCost(w,nx,ny)*secondsPerStep;
                    double exposure=routeExposure[j];
                    double risk=routeRisk[i]+exposure;
                    double cost=current.cost+1+exposure*(priority==2?1:4);
                    if(cost>=routeCost[j] || risk>budget)continue;
                    open.Remove((routeCost[j],j));
                    routeCost[j]=cost;routeRisk[j]=risk;
                    routePrevious[j]=routePrevious[i]+1;
                    routeFirstStep[j]=i==start?j:routeFirstStep[i];
                    routeCold[j]=routeCold[i]+ColdExposure(w,nx,ny)*secondsPerStep;
                    routeGear[j]=routeGear[i]|ImmediateGear(w,nx,ny);
                    open.Add((cost,j));
                }
            }
            return routePrevious;
        }

        internal const int MaskGear=1, CoatGear=2;
        internal int ImmediateGear(EntropySimulation w,int x,int y)
        {
            var air=w.At(x,y+1);
            double scale=PhysicsData.R*air.Temperature/air.GasVolume(w.CellVolume);
            return (Suit==null && (air.Moles[5]*scale>=AmmoniaWarningPa || air.Moles[3]*scale>=1000)?MaskGear:0)
                | (air.Temperature>Math.Max(318.15,CoreTemperature+5)?CoatGear:0);
        }
        private static double ColdExposure(EntropySimulation w,int x,int y)=>
            Math.Max(0,288.15-w.At(x,y+1).Temperature);
        private static double HotExposureRate(double temperature)=>Math.Max(0,temperature-353.15)/400;
        private static double AcuteOxygenRisk(double partialPressure)
        {
            double shortage=Math.Max(0,1-partialPressure/9000);
            return 10*shortage*shortage;
        }
        private double RiskBudget(int priority)
        {
            double limit=priority==2?18:7;
            return Math.Min(limit, Health*(priority==2?.55:.35));
        }
        private double ExposureCost(EntropySimulation w,int x,int y)
        {
            var air=w.At(x,y+1);
            double pressure=air.Pressure(w.CellVolume);
            bool suited=UsingSuit(air,w.CellVolume);
            if(!suited && (pressure<15000 || pressure>250000 || air.BulkWater>.6*PhysicsData.WaterDensity*w.CellVolume))
                return double.PositiveInfinity;
            double oxygen=Inspired(air,w.CellVolume,0),ammonia=Inspired(air,w.CellVolume,5),co2=Inspired(air,w.CellVolume,3);
            double irritation=Math.Max(0,ammonia-AmmoniaInjuryPa)/35;
            double warm=Math.Max(0,air.Temperature-Math.Max(318.15,CoreTemperature+5));
            double cold=Math.Max(0,Math.Min(268.15,CoreTemperature-25)-air.Temperature);
            double scaledHeat=warm/105;
            double heatRisk=(warm/65+scaledHeat*scaledHeat*.8)*(1+Math.Max(0,CoreTemperature-311.15));
            double coldRisk=cold/40*(1+Math.Max(0,308.15-CoreTemperature));
            return AcuteOxygenRisk(oxygen)*2+Math.Max(0,co2-3000)/5000+
                .15*irritation*irritation+(heatRisk+coldRisk)/(1+ContactInsulation*.5);
        }
        internal double RouteCost(EntropySimulation w,int x,int y)=>routeCost[w.Index(x,y)];
        internal bool RouteExceedsBudget(EntropySimulation w,int x,int y,int priority,double workSeconds=0)
        {
            double stay=workSeconds>0?ExposureCost(w,x,y)*workSeconds:0;
            return routeRisk[w.Index(x,y)]+stay>RiskBudget(priority);
        }
        internal int RouteProtection(EntropySimulation w,int x,int y,double workSeconds=0)
        {
            int index=w.Index(x,y);
            double cold=routeCold[index]+ColdExposure(w,x,y)*workSeconds;
            int gear=routeGear[index];
            if(w.At(x,y+1).Temperature<288.15 && cold>=35 && CoreTemperature<=310.65)
                gear|=CoatGear;
            return gear;
        }
        internal void ReturnIdleGear(EntropySimulation w,double dt)
        {
            if(WorkJobId!=0 || HasOrder && !AutomaticOrder || !Fits(w,X,Y))return;
            int risk=ImmediateGear(w,X,Y);
            SafeMaskTime=(risk&MaskGear)==0?SafeMaskTime+dt:0;
            bool routeNeedsCoat=HasOrder;
            SafeClothingTime=(risk&CoatGear)==0 && !routeNeedsCoat && ColdExposure(w,X,Y)<5?SafeClothingTime+dt:0;
            if(BreathingMask && !ManualMask && SafeMaskTime>=2)BreathingMask=false;
            if(WinterClothing && !ManualWinterGear && SafeClothingTime>=2)WinterClothing=false;
        }
        internal int TravelPriority(EntropySimulation w)
        {
            if(!AutomaticOrder)return ActiveWorkPriority(w);
            return (NeedGoal==1 && FoodReserve<.15 || Goal=="Escaping dangerous air" ||
                Goal=="Seeking water" && BodyWater<17.5)?2:0;
        }

        internal int FirstStep(EntropySimulation w,int x,int y)=>routeFirstStep[w.Index(x,y)];
        private int DrinkingSource(EntropySimulation w,int x,int y)
        {
            for(int dy=-1;dy<=0;dy++)for(int dx=-1;dx<=1;dx++)
            {int nx=x+dx,ny=y+dy;if(!w.Contains(nx,ny))continue;if(dx!=0 && dy!=0 && w.At(nx,y).IsSolid && w.At(x,ny).IsSolid)continue;CellState c=w.At(nx,ny);if(!c.IsSolid && c.BulkWater>.005 && c.Temperature>=273.15 && c.Temperature<=318.15)return w.Index(nx,ny);}
            return -1;
        }
        private double Comfort(EntropySimulation w,int x,int y,bool includeTemperature=true)
        {
            CellState air=w.At(x,y+1);double p=UsingSuit(air,w.CellVolume)?101325:air.Pressure(w.CellVolume);
            double oxygen=Inspired(air,w.CellVolume,0),co2=Inspired(air,w.CellVolume,3);
            double thermal=includeTemperature?ThermalComfort(w,x,y):0;
            return (Math.Max(0,Inspired(air,w.CellVolume,5)-2)/10)+thermal+Math.Max(0,16000-oxygen)/1000+Math.Max(0,co2-1000)/500+Math.Abs(p-101325)/30000+air.BulkWater/w.CellVolume/PhysicsData.WaterDensity*100+w.At(x,y).BulkWater/w.CellVolume/PhysicsData.WaterDensity*40;
        }
        private static double CoolingSiteCost(EntropySimulation w,int x,int y)
        {
            double ambient=w.At(x,y+1).Temperature;
            return Math.Max(0,ambient-296.15)*.45+Math.Max(0,281.15-ambient)*.3;
        }
        private double ThermalPreference=>PhysicsData.Clamp((310.15-CoreTemperature)*20,-32,25);
        private double ThermalComfort(EntropySimulation w,int x,int y)
        {
            double temperature=w.At(x,y+1).Temperature,sum=temperature*2,weight=2;
            for(int offset=-1;offset<=1;offset+=2)
            {
                if(!Fits(w,x+offset,y) || !w.ColonistPassage(x,y,x+offset,y))continue;
                sum+=w.At(x+offset,y+1).Temperature;weight++;
            }
            double neutral=295+ThermalPreference;
            return Math.Max(0,Math.Abs(sum/weight-neutral)-4)*.15/(1+ContactInsulation);
        }
        public bool RapidDanger(EntropySimulation w,int x,int y)
        {
            if(!Fits(w,x,y) || w.At(x,y).LooseMaterial && w.At(x,y).MeltFraction>.01)return true;var c=w.At(x,y+1);double p=c.Pressure(w.CellVolume);
            bool suited=UsingSuit(c,w.CellVolume);
            bool unbreathable=Inspired(c,w.CellVolume,5)>AmmoniaAvoidPa || Inspired(c,w.CellVolume,3)>5000 ||
                Inspired(c,w.CellVolume,0)<8000 || !suited && (p<15000 || p>250000 || c.BulkWater/(PhysicsData.WaterDensity*w.CellVolume)>.6);
            return unbreathable || c.Temperature<233.15 ||
                c.Temperature>((WinterClothing || Suit?.Equipment==DeviceKind.SpaceSuit) && HotExposure<1?433.15:353.15);
        }
        public bool CanWork(EntropySimulation w,int priority=0)
        {
            if(Health<=0 || NeedsHeatRecovery)return false;
            if(priority==2)return CoreTemperature>302.15 && CoreTemperature<314.65;
            return Health>35-5*priority && CoreTemperature>306.15-.3*priority &&
                CoreTemperature<312.15+.3*priority && RetreatCooldown<=0;
        }
        public bool AcceptWorkPosition(EntropySimulation w,int x,int y,int priority=0)
        {
            if(priority==2)return ExposureCost(w,x,y)<RiskBudget(priority);
            if(RapidDanger(w,x,y) || ExposureCost(w,x,y)>1)return false;
            double strain=Math.Max(PhysicsData.Clamp((70-Health)/35,0,1),CoreTemperature>311.15 || CoreTemperature<308.15?1:0);
            return priority>=0 && strain<=0 || Comfort(w,x,y)<=Math.Max(.5,3*(1-strain)+2*priority);
        }
        private bool Occupied(EntropySimulation w,int x,int y){return w.Colonists.Exists(c=>c!=this && c.Condition!=ColonistCondition.Dead && (c.X==x && Math.Abs(c.Y-y)<2 || c.HasOrder && c.TargetX==x && Math.Abs(c.TargetY-y)<2));}
        private void Think(EntropySimulation w,double dt)
        {
            int drink=DrinkingSource(w,X,Y);
            if(drink>=0 && (BodyWater<19.8 || IsDrinking && BodyWater<19.99))
            {
                double amount=Math.Min(20-BodyWater,Math.Min(w.Cells[drink].BulkWater,dt*.5));
                double dirty=w.Cells[drink].Dirtiness;BodyNitrogen+=w.DrinkWater(drink,amount);if(dirty>.002){Health=Math.Max(0,Health-Math.Min(2,dirty*100)*amount);Hygiene=Math.Max(0,Hygiene-amount*dirty*5);}BodyWater+=amount;IsDrinking=BodyWater<19.99;Goal=IsDrinking?"Drinking":"Refreshed";OrderStatus=Goal;
                if(AutomaticOrder){HasOrder=false;AutomaticOrder=false;}
            }
            else IsDrinking=false;
            RetreatCooldown=Math.Max(0,RetreatCooldown-dt);
            if(!AutonomyEnabled)return;
            bool ordered=WorkJobId!=0 || HasOrder && !AutomaticOrder;
            int priority=ActiveWorkPriority(w);
            bool danger=RapidDanger(w,X,Y);
            double thermalComfort=ThermalComfort(w,X,Y);
            ThermalSeeking+=(thermalComfort-ThermalSeeking)*(1-Math.Exp(-dt/5));
            bool recovering=NeedsHeatRecovery;
            if(!recovering && ordered && (priority==2 && CanWork(w,priority) || !danger && Health>70-12*priority &&
                CoreTemperature>308.15-.45*priority && CoreTemperature<311.15+.45*priority && BodyWater>=19.8))return;
            ThinkTimer-=dt;if(ThinkTimer>0)return;ThinkTimer=2;
            bool seekTemperature=ThermalSeeking>.85;
            double current=Comfort(w,X,Y,false)+(recovering?CoolingSiteCost(w,X,Y):seekTemperature?thermalComfort:0)+(danger?50:0);
            bool thirsty=BodyWater<19.8;
            if(!recovering && !thirsty && current<1 && Condition==ColonistCondition.Healthy && !Occupied(w,X,Y))return;
            if(Occupied(w,X,Y))current+=5;
            int bestX=X,bestY=Y;double best=current;bool foundWater=false;
            var distances=NavigationDistances(w,danger || BodyWater<17.5?2:0);
            for(int i=0;i<distances.Length;i++)
            {
                if(distances[i]<=0)continue;
                int nx=i%w.Width,ny=i/w.Width;
                bool hazardous=RapidDanger(w,nx,ny);
                bool water=thirsty && !hazardous && DrinkingSource(w,nx,ny)>=0;
                if(!danger && !water && distances[i]>12)continue;
                double score=Comfort(w,nx,ny,seekTemperature && !recovering)+
                    (recovering?CoolingSiteCost(w,nx,ny):0)+.12*routeCost[i]+(Occupied(w,nx,ny)?5:0)
                    +(hazardous?50+ExposureCost(w,nx,ny):0);
                if(water && score<12)score-=100;
                if(score>=best-(danger?.05:.5))continue;
                best=score;bestX=nx;bestY=ny;foundWater=water;
            }
            if(bestX!=X || bestY!=Y)
            {
                if(WorkJobId!=0)w.Work.Release(this);
                if(ordered || danger)RetreatCooldown=8;
                TargetX=bestX;TargetY=bestY;HasOrder=AutomaticOrder=true;
                Goal=foundWater?"Seeking water":danger?"Escaping dangerous air":recovering?"Cooling down":"Seeking comfort";OrderStatus=Goal;
            }
            else if(recovering && !HasOrder)Goal=OrderStatus="Cooling down";
        }
        bool InteractWith(EntropySimulation w,SimulationDevice device,int x,int y)
        {
            for(int h=0;h<2;h++)if(Math.Abs(device.X-x)+Math.Abs(device.Y-y-h)<=1 && !w.HatchBetween(x,y+h,device.X,device.Y))return true;
            return false;
        }
        SimulationDevice NearbyNeed(EntropySimulation w,DeviceKind kind,bool service=false)
        {
            foreach(var d in w.Devices)if(d.Kind==kind && d.Enabled && d.Integrity>0 && InteractWith(w,d,X,Y) && (kind!=DeviceKind.Toilet || (service?d.WasteWater>.01:d.WasteWater<d.WasteCapacity-.01)))return d;
            return null;
        }
        bool SeekNeed(EntropySimulation w,DeviceKind kind,string goal,bool service=false)
        {
            bool emergency=kind==DeviceKind.StarterStore && FoodReserve<.15;
            int bx=-1,by=-1;double best=double.PositiveInfinity;
            bool mask=BreathingMask,coat=WinterClothing;
            int available=emergency?w.Work.AvailableGear(this):0;
            for(int attempt=0;attempt<=(available!=0?1:0) && bx<0;attempt++)
            {
                BreathingMask=mask || attempt!=0 && (available&MaskGear)!=0;
                WinterClothing=coat || attempt!=0 && (available&CoatGear)!=0;
                try
                {
                    int[] distances=NavigationDistances(w,emergency?2:0);
                    foreach(var device in w.Devices)
                    {
                        if(device.Kind!=kind || !device.Enabled || device.Integrity<=0 ||
                            kind==DeviceKind.Toilet && (service?device.WasteWater<device.WasteCapacity*.7:
                                device.WasteWater>=device.WasteCapacity-.01))continue;
                        for(int y=device.Y-2;y<=device.Y+1;y++)for(int x=device.X-1;x<=device.X+1;x++)
                        {
                            if(!Fits(w,x,y) || !Supported(w,x,y) || !InteractWith(w,device,x,y) ||
                                RapidDanger(w,x,y) || distances[w.Index(x,y)]<0)continue;
                            double score=RouteCost(w,x,y)+(Occupied(w,x,y)?20:0);
                            if(score>=best)continue;
                            best=score;bx=x;by=y;
                        }
                    }
                }
                finally{BreathingMask=mask;WinterClothing=coat;}
            }
            if(bx<0)return false;
            if(WorkJobId!=0)w.Work.Release(this);
            TargetX=bx;TargetY=by;HasOrder=X!=bx || Y!=by;AutomaticOrder=HasOrder;Goal=OrderStatus=goal;NeedsBusy=true;return true;
        }
        // Needs remain game-speed systems; environmental exchanges still use
        // the existing explicit external-biological mass/energy boundary.
        private bool TickNeeds(EntropySimulation w,double dt)
        {
            NeedsBusy=false;if(!w.NeedsEnabled){NeedGoal=0;return false;}
            double activity=Math.Max(0,MetabolicWatts)*Math.Max(1,MetabolismScale);
            FoodReserve=PhysicsData.Clamp(FoodReserve-activity*dt/EntropySimulation.FoodReserveJoules,0,1);
            double urine=Math.Min(Math.Max(0,BodyWater-1),.00055*Math.Max(0,MetabolismScale)/10*dt);BodyWater-=urine;BladderWater+=urine;double wasteN=Math.Min(BodyNitrogen,urine*.01);BodyNitrogen-=wasteN;BladderNitrogen+=wasteN;
            Hygiene=PhysicsData.Clamp(Hygiene+.0001*dt,0,1);
            if(BladderWater>=.32)
            {
                double spill=BladderWater-.02,nitrogen=BladderNitrogen*spill/BladderWater;BladderWater-=spill;BladderNitrogen-=nitrogen;w.ApplyBiologicalWaste(w.Index(X,Y),spill,nitrogen);Hygiene=Math.Max(0,Hygiene-.35);
                Goal=OrderStatus="Accident — needs a toilet";NeedGoal=0;
            }
            if(WorkJobId!=0 && ActiveWorkPriority(w)==2 && CanWork(w,2)){NeedGoal=0;return false;}
            bool safeToStay=!RapidDanger(w,X,Y);
            bool hungry=FoodReserve<.55,urgentToilet=BladderWater>=.18;
            // A healthy actor obeys manual movement until the need is urgent.
            if(HasOrder && !AutomaticOrder && WorkJobId==0 && FoodReserve>.15 && BladderWater<.28)return false;
            var toilet=urgentToilet || NeedGoal==2?NearbyNeed(w,DeviceKind.Toilet):null;
            if(safeToStay && toilet!=null && BladderWater>.005)
            {
                if(WorkJobId!=0)w.Work.Release(this);double mass=Math.Min(BladderWater,Math.Min(toilet.WasteCapacity-toilet.WasteWater,dt*.08));
                double nitrogen=BladderNitrogen*mass/Math.Max(1e-12,BladderWater);w.CollectToiletWater(toilet,mass,nitrogen);BladderWater-=mass;BladderNitrogen-=nitrogen;NeedGoal=2;NeedsBusy=true;HasOrder=AutomaticOrder=false;Goal=OrderStatus="Using toilet";
                if(BladderWater<.005){NeedGoal=0;Hygiene=Math.Min(1,Hygiene+.3);}return true;
            }
            var store=hungry || NeedGoal==1?NearbyNeed(w,DeviceKind.StarterStore):null;
            if(safeToStay && store!=null && w.FoodCarbon>0 && FoodReserve<.995)
            {
                if(WorkJobId!=0)w.Work.Release(this);double request=Math.Min(.008*dt,(1-FoodReserve)*EntropySimulation.FoodReserveJoules/EntropySimulation.FoodDietaryPerKg);
                double meal=w.EatFood(this,request);FoodReserve=Math.Min(1,FoodReserve+meal*EntropySimulation.FoodDietaryPerKg/EntropySimulation.FoodReserveJoules);LastMealTime=w.Time;NeedGoal=1;NeedsBusy=true;HasOrder=AutomaticOrder=false;Goal=OrderStatus="Eating";if(FoodReserve>=.995)NeedGoal=0;return true;
            }
            if(NeedGoal==3)
            {
                var full=NearbyNeed(w,DeviceKind.Toilet,true);
                if(safeToStay && full!=null){if(WorkJobId!=0)w.Work.Release(this);w.ServiceToilet(full,.15*dt);NeedsBusy=true;HasOrder=AutomaticOrder=false;Goal=OrderStatus="Clearing toilet outlet";if(full.WasteWater<.01)NeedGoal=0;return true;}
            }
            NeedsThinkTimer-=dt;
            if(NeedGoal!=0 && HasOrder && AutomaticOrder){NeedsBusy=true;return true;}
            if(NeedsThinkTimer>0)return false;NeedsThinkTimer=2;
            if(hungry && w.FoodCarbon>0 && SeekNeed(w,DeviceKind.StarterStore,"Seeking food")){NeedGoal=1;return true;}
            if(urgentToilet && SeekNeed(w,DeviceKind.Toilet,"Seeking toilet")){NeedGoal=2;return true;}
            if(urgentToilet && SeekNeed(w,DeviceKind.Toilet,"Servicing full toilet",true)){NeedGoal=3;return true;}
            if(!hungry && !urgentToilet && WorkJobId==0 && !HasOrder && w.Devices.Exists(d=>d.Kind==DeviceKind.StarterStore) && SeekNeed(w,DeviceKind.Toilet,"Servicing toilet",true)){NeedGoal=3;return true;}
            NeedGoal=0;return false;
        }
        public void Tick(EntropySimulation w,double dt)
        {
            if(Condition==ColonistCondition.Dead)return;
            if(!Fits(w,X,Y)){Health=Math.Max(0,Health-dt*30);Hazard="Crushed / blocked";return;}
            UpdateHeatRecovery();
            ReturnIdleGear(w,dt);
            if(!TickNeeds(w,dt))Think(w,dt);
            MoveProgress=Math.Min(2,MoveProgress+dt*WalkTilesPerSecond*Performance);
            if(MoveProgress>=1)
            {
                MoveProgress-=1;
                if(!Supported(w,X,Y) && Y>0 && Fits(w,X,Y-1) && w.ColonistPassage(X,Y,X,Y-1)){Y--;OrderStatus="Falling";}
                else if(HasOrder)
                {
                    int next=w.Work.PrepareTravelStep(this,TargetX,TargetY);
                    if(next>=0)
                    {
                        w.CompleteColonistPassage(X,Y,next%w.Width,next/w.Width);
                        X=next%w.Width;Y=next/w.Width;
                        w.Work.CollectPassingSupplies(this);
                        if(X==TargetX && Y==TargetY){HasOrder=false;AutomaticOrder=false;OrderStatus="Arrived";}
                    }
                }
            }
            if(Cargo!=null && (Cargo.X!=X || Cargo.Y!=Y))Cargo.MoveTo(w,X,Y);
            CellState air=w.At(X,Y+1);
            if(Suit!=null && (Suit.X!=X || Suit.Y!=Y))Suit.MoveTo(w,X,Y);
            double volume=air.GasVolume(w.CellVolume),p=air.Pressure(w.CellVolume);
            bool suited=UsingSuit(air,w.CellVolume);
            bool cylinder=UsingCylinder(air,w.CellVolume);
            double o2=Inspired(air,w.CellVolume,0),co2=Inspired(air,w.CellVolume,3);
            double humidity=air.Moles[4]*PhysicsData.R*air.Temperature/volume/Math.Max(1e-12,PhysicsData.SaturationPressure(air.Temperature));
            double need=Math.Max(0,OxygenPerSecond)*Math.Max(1,MetabolismScale)*(1+PhysicsData.Clamp((309.65-CoreTemperature)*2,0,2))*dt;
            double ammoniaPressure=Inspired(air,w.CellVolume,5);
            // Finite ventilation even with oxygen-free gas. Empty the tank proportionally.
            double share=cylinder?Math.Min(1,need/Math.Max(Suit.SuitOxygen,.1*Suit.CylinderTotal)):0;
            double used=cylinder?Math.Min(need,share*Suit.SuitOxygen):Math.Min(need,air.Moles[0]);
            used=Math.Min(used,BodyCarbon/EntropySimulation.FoodCarbonMolarMass*.925);double burnedCarbon=used/.925*EntropySimulation.FoodCarbonMolarMass;BodyCarbon=Math.Max(0,BodyCarbon-burnedCarbon);BodyWater+=burnedCarbon*EntropySimulation.FoodWaterPerCarbon;
            double metabolic=burnedCarbon*EntropySimulation.FoodChemicalPerKg/Math.Max(1e-12,dt); // shivering
            double skin=CoreTemperature-2;
            double vessel=PhysicsData.Clamp((CoreTemperature-309.15)/1.0,.2,1);
            double difference=skin-air.Temperature;
            double sensible=8*Math.Max(1,MetabolismScale)*vessel*difference/(1+ContactInsulation)*Math.Sqrt(PhysicsData.Clamp(p/101325,0,2));
            double transferLimit=.2*air.HeatCapacity*Math.Abs(difference)/Math.Max(1e-9,dt);
            sensible=PhysicsData.Clamp(sensible,-transferLimit,transferLimit);
            double sweatDemand=.000005*Math.Max(1,MetabolismScale)+(CoreTemperature>310.15?Math.Max(0,metabolic-sensible)/PhysicsData.VaporizationHeat:0)+Math.Max(0,CoreTemperature-310.15)*.00015*Math.Max(1,MetabolismScale);
            sweatDemand=Math.Min(.0005*Math.Max(1,MetabolismScale),sweatDemand);
            double vapourPressure=air.Moles[4]*PhysicsData.R*air.Temperature/volume;
            double evaporativeCapacity=Math.Max(0,PhysicsData.SaturationPressure(skin)-vapourPressure)*3e-8*Math.Max(1,MetabolismScale)*Math.Max(0,EvaporationEfficiency);
            double sweat=Math.Min(BodyWater,sweatDemand*(CoreTemperature<=310.35?.2:1)*dt),evaporated=Math.Min(sweat,evaporativeCapacity*dt/(1+ContactInsulation));
            BodyWater-=sweat;LastSweatRate=sweat/Math.Max(dt,1e-9);LastEvaporationRate=evaporated/Math.Max(dt,1e-9);
            double baseline=Math.Min(BodyWater,Math.Max(0,BaselineWaterLoss)*dt);BodyWater-=baseline;
            // Immersion adds a separate, bounded water contact exchange at the
            // feet. Heat is deposited in the actual contacted cell, not the air.
            CellState feet=w.At(X,Y);
            double immersion=PhysicsData.Clamp(feet.BulkWater/(PhysicsData.WaterDensity*w.CellVolume),0,1);
            double waterHeat=0;
            if(immersion>0)
            {
                double bodyCapacity=EffectiveHeatCapacity;
                double differenceWater=skin-feet.Temperature;
                double conductance=50*Math.Max(1,MetabolismScale)*immersion/(1+ContactInsulation);
                double reduced=1/(1/bodyCapacity+1/Math.Max(1e-9,feet.HeatCapacity));
                waterHeat=differenceWater*reduced*(1-Math.Exp(-conductance*dt/reduced));
                w.ApplyBiology(w.Index(X,Y),0,0,waterHeat,source:this);
            }
            double cooling=Math.Max(0,ActiveCoolingWatts);
            double oxygenHeat=0;
            if(share>0)
            {
                double energy=Suit.SuitOxygenEnergy*share,mass=0;
                Suit.SuitOxygenEnergy-=energy;
                for(int g=0;g<PhysicsData.GasCount;g++)
                {
                    double n=Suit.CylinderMoles(g)*share;
                    if(g==0){Suit.SuitOxygen-=n;n-=used;}
                    else if(Suit.CylinderExtras!=null)Suit.CylinderExtras[g]-=n;
                    air.Moles[g]+=n;
                    mass+=n*PhysicsData.MolarMass[g];
                }
                oxygenHeat=used*PhysicsData.MolarCv[0]*(air.Temperature-PhysicsData.ReferenceTemperature);
                air.Energy+=energy-oxygenHeat-mass*w.Gravity*w.CellSize;
            }
            double airHeat=w.ApplyBiology(w.Index(X,Y+1),used,evaporated,(sensible+cooling)*dt,
                sweat-evaporated+baseline,this,cylinder?used:0);
            CoreTemperature+=(burnedCarbon*EntropySimulation.FoodChemicalPerKg+oxygenHeat-waterHeat-airHeat)/EffectiveHeatCapacity;
            UpdateHeatRecovery();
            double moderateHypoxia=PhysicsData.Clamp((18000-o2)/8000,0,1);
            double adaptationTarget=moderateHypoxia*PhysicsData.Clamp((o2-6500)/4500,0,1);
            Acclimatization+=(adaptationTarget-Acclimatization)*(1-Math.Exp(-dt/Math.Max(1,AcclimatizationSeconds)));
            double altitudeLoad=PhysicsData.Clamp((16500-3000*Acclimatization-o2)/7500,0,1);
            double altitudeSeconds=altitudeLoad>AltitudeStress?90:65;
            AltitudeStress+=(altitudeLoad-AltitudeStress)*(1-Math.Exp(-dt/altitudeSeconds));
            
            double irritation=PhysicsData.Clamp((ammoniaPressure-AmmoniaWarningPa)/(AmmoniaInjuryPa-AmmoniaWarningPa),0,1);
            double breathlessness=Math.Max(AltitudeStress,PhysicsData.Clamp((15500-1800*Acclimatization-o2)/11000,0,1));
            double thermalPreference=ThermalPreference;
            bool coatHelps=air.Temperature>Math.Max(318.15,CoreTemperature+5) || air.Temperature<288.15 && CoreTemperature<=310.65;
            double ambientScale=40*(coatHelps?1+ContactInsulation:1);
            double coldDiscomfort=Math.Max((291.15+thermalPreference-air.Temperature)/ambientScale,(309.15-CoreTemperature)/2);
            double heatDiscomfort=Math.Max((air.Temperature-300.15-thermalPreference)/ambientScale,(CoreTemperature-310.65)/2);
            double thermalDiscomfort=PhysicsData.Clamp(Math.Max(coldDiscomfort,heatDiscomfort),0,1);
            Discomfort=Math.Max(irritation,Math.Max(thermalDiscomfort,breathlessness));
            double risk=0;
            Hazard=Discomfort<=0?"Comfortable":irritation>=thermalDiscomfort && irritation>=breathlessness?"Ammonia irritation":
                breathlessness>=thermalDiscomfort?"Thin air":heatDiscomfort>=coldDiscomfort?"Too warm":"Too cold";
            if(ammoniaPressure>AmmoniaInjuryPa)
            {
                double excess=(ammoniaPressure-AmmoniaInjuryPa)/35;
                risk+=Math.Min(4,.15*excess*excess);Hazard="Ammonia exposure causing injury";
            }
            double altitudeInjury=Math.Max(0,(AltitudeStress-.5)*2);
            double acuteRisk=AcuteOxygenRisk(o2);
            risk+=.9*altitudeInjury*altitudeInjury+acuteRisk;
            if(acuteRisk>=.35)Hazard="Acute oxygen shortage";
            else if(AltitudeStress>=.65)Hazard="Severe altitude sickness";
            else if(AltitudeStress>=.23 && irritation<breathlessness)Hazard="Altitude strain";
            if(o2>60000){risk+=(o2-60000)/60000*.02;Hazard="Excess oxygen";}
            if(co2>1000)
            {
                Discomfort=Math.Max(Discomfort,PhysicsData.Clamp((co2-1000)/4000,0,1));
                risk+=Math.Min(1,Math.Max(0,co2-3000)/20000);
                if(ammoniaPressure<=AmmoniaInjuryPa)Hazard="High CO2";
            }
            if(!suited && (p<20000 || p>200000)){risk+=Math.Min(8,Math.Abs(p-101325)/25000);Hazard="Unsafe pressure";}
            if(CoreTemperature>=312.15){risk+=(CoreTemperature-312.15)*.1;Hazard="Overheating";}
            if(CoreTemperature<307.15){risk+=(307.15-CoreTemperature)*.06;Hazard="Hypothermia";}
            if(CoreTemperature>=315.15 || CoreTemperature<=301.15){Health=0;Hazard="Fatal core temperature";}
            // Air burns/frost injury apply only at extreme temperatures. Ordinary
            // heat/cold discomfort must first alter the body energy balance.
            HotExposure=air.Temperature>353.15
                ?Math.Min(4,HotExposure+dt*HotExposureRate(air.Temperature)/(1+ContactInsulation))
                :Math.Max(0,HotExposure-dt*.15);
            if(air.Temperature>353.15 || air.Temperature<233.15)
            {
                double protection=1+(WinterClothing?9:Suit?.Equipment==DeviceKind.SpaceSuit?5:0)*Math.Max(0,1-HotExposure);
                risk+=Math.Abs(air.Temperature-293.15)/(200*protection);Hazard="Extreme exposure";
            }
            if(w.NeedsEnabled && FoodReserve<=0){risk+=.2;Hazard="Starving";}
            if(w.NeedsEnabled && Hygiene<.5){risk+=(.5-Hygiene)*.04;Hazard="Poor hygiene";}
            if(BodyWater<17.5){risk+=.3;Hazard="Dehydration";}
            if(!suited && air.BulkWater/w.CellVolume/PhysicsData.WaterDensity>.6){risk+=5;Hazard="Submerged";}
            Health=PhysicsData.Clamp(Health+(risk>0?-risk:.03)*dt,0,100);
            if(Health<=0){Hazard="Dead";HasOrder=false;OrderStatus="Dead";}
        }
    }
}
