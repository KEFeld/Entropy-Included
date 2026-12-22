using System;
namespace EntropyIncluded
{
    public static class ColonyWorldGenerator
    {
        public static void Generate(EntropySimulation w,int seed)
        {
            if(w.Width<16 || w.Height<16)throw new ArgumentException("Colony worlds need at least 16 x 16 tiles");
            Array.Clear(w.GasPipes,0,w.GasPipes.Length);Array.Clear(w.LiquidPipes,0,w.LiquidPipes.Length);w.LogicVariables.Clear();w.RestoreLogic(null,0);w.ClearDeviceHistories();
            w.NeedsEnabled=true;w.FoodNitrogen=EntropySimulation.FoodNitrogenRatio;w.StoredWasteNitrogen=0;w.FoodCarbon=1;w.FoodEnergy=EntropySimulation.FoodChemicalPerKg;w.StoredWasteWater=w.StoredWasteEnergy=0;
            w.OpenTop=true;w.WiringEnabled=true;w.WireStock=0;Array.Clear(w.WireSpans,0,w.WireSpans.Length);Array.Clear(w.WireAutoNodes,0,w.WireAutoNodes.Length);Array.Clear(w.Wires,0,w.Wires.Length);Array.Clear(w.WireFaulted,0,w.WireFaulted.Length);Array.Clear(w.WireMetal,0,w.WireMetal.Length);Array.Clear(w.WireClosedEdges,0,w.WireClosedEdges.Length);Array.Clear(w.WireEnergy,0,w.WireEnergy.Length);Array.Clear(w.WireHeat,0,w.WireHeat.Length);Array.Clear(w.WireGauge,0,w.WireGauge.Length);Random random=new Random(seed);w.Devices.Clear();w.AirMovers.Clear();w.Colonists.Clear();w.Work.Jobs.Clear();w.Work.Piles.Clear();Array.Clear(w.Work.Structures,0,w.Work.Structures.Length);Array.Clear(w.Stairs,0,w.Stairs.Length);Array.Clear(w.Ladders,0,w.Ladders.Length);Array.Clear(w.Platforms,0,w.Platforms.Length);
            for(int y=0;y<w.Height;y++)for(int x=0;x<w.Width;x++)w.Cells[w.Index(x,y)]=Rock(w,TerrainTemperature(x,y,seed,w.Height));
            // Compact volcanic intrusions, surrounded by warm solid rock. Loose
            // molten cells use the existing conservative, slow magma flow.
            for(int vent=0;vent<Math.Max(1,w.Cells.Length/1400);vent++)
            {
                int cx=random.Next(4,w.Width-4),cy=random.Next(3,Math.Max(4,w.Height/5)),rx=random.Next(4,Math.Max(6,w.Width/5)),ry=random.Next(3,Math.Max(5,w.Height/10));
                for(int y=Math.Max(1,cy-ry);y<=Math.Min(w.Height-6,cy+ry);y++)for(int x=Math.Max(1,cx-rx);x<=Math.Min(w.Width-2,cx+rx);x++)
                {
                    double r=(x-cx)*(x-cx)/(double)(rx*rx)+(y-cy)*(y-cy)/(double)(ry*ry);if(r>1)continue;
                    double ambient=TerrainTemperature(x,y,seed,w.Height),t=ambient+(2300-ambient)*PhysicsData.Clamp((1-r)*3,0,1);var c=Rock(w,t);c.LooseMaterial=c.MeltFraction>0;w.Cells[w.Index(x,y)]=c;
                }
            }
            int left=w.Width/2-6,bottom=Math.Min(w.Height/2-3,w.Height-13);
            var exclusion=PocketExclusion(w,left,bottom);
            int reservoirCount=Math.Max(4,w.Cells.Length/610);
            int pocketCount=Math.Max(2,w.Cells.Length/200);
            // Reserve space for water chambers first, then fill in with dry caves.
            int reservoirs=0;
            for(int attempt=0;attempt<reservoirCount*18 && reservoirs<reservoirCount;attempt++)
            {
                bool upper=(attempt+reservoirs)%3==0;
                int x=random.Next(4,w.Width-4);
                int y=upper?random.Next(Math.Min(w.Height-6,w.Height*2/3),w.Height-5):
                    random.Next(4,Math.Max(5,w.Height/2));
                double pressure=15000+random.NextDouble()*180000;
                if(CarvePocket(w,seed,random,exclusion,x,y,random.Next(3,5),2,pressure,true))reservoirs++;
            }
            int pockets=0,carbonSeams=0;
            for(int attempt=0;attempt<pocketCount*10 && pockets<pocketCount;attempt++)
            {
                int x=random.Next(4,w.Width-4),y=random.Next(4,w.Height-5);
                double pressure=PocketPressure(random.NextDouble());
                // Put concentrated carbon in a few sealed lower chambers, away from the landing.
                bool carbon=y<w.Height*.38 && carbonSeams<Math.Max(1,pocketCount/12);
                if(CarvePocket(w,seed,random,exclusion,x,y,random.Next(2,4),random.Next(1,3),pressure,false,carbon))
                {
                    pockets++;
                    if(carbon)carbonSeams++;
                }
            }
            SeedOreVeins(w,random);
            // A guaranteed sealed starter pocket overrides random terrain.
            for(int y=bottom-2;y<=bottom+7;y++)for(int x=left-1;x<=left+12;x++)
            {
                bool room=x>=left && x<left+12 && y>=bottom && y<bottom+7;
                w.Cells[w.Index(x,y)]=room?Gas(w,293.15,101325,0):Rock(w,293.15);
            }
            for(int x=left+9;x<left+12;x++)
            {
                CellState c=Gas(w,293.15,101325*.4,0);c.LiquidMass=w.CellVolume*PhysicsData.WaterDensity*.75;c.CollectedWater=c.LiquidMass;c.SetTemperature(293.15);w.Cells[w.Index(x,bottom-1)]=c;
            }
            int storeX=left+6;
            var housing=new CellState{Solid=SolidKind.Machine,SolidMass=100};housing.SetTemperature(293.15);w.Cells[w.Index(storeX,bottom)]=housing;
            w.Devices.Add(new SimulationDevice{Kind=DeviceKind.StarterStore,X=storeX,Y=bottom,HeatPower=0,ScrubCapacityKg=5,ScrubRateKgPerSecond=.02});
            foreach(SolidKind kind in new[]{SolidKind.Aluminium,SolidKind.Iron,SolidKind.Copper})
            {
                double mass=kind==SolidKind.Aluminium?120:kind==SolidKind.Iron?180:40;
                w.Work.Drop(new MaterialStack{Kind=kind,X=storeX,Y=bottom,Mass=mass,Energy=mass*PhysicsData.Solids[(int)kind].HeatCapacity*20});
            }
            w.Work.Drop(new MaterialStack{Kind=SolidKind.Plastic,X=storeX,Y=bottom,Mass=4,Energy=4*1900*20});
            w.Work.Drop(new MaterialStack{Kind=SolidKind.Chip,X=storeX,Y=bottom,Mass=24,Energy=24*750*20});
            w.Work.Drop(new MaterialStack{Kind=SolidKind.Aluminium,X=storeX,Y=bottom,Mass=10,Energy=100000,
                Equipment=DeviceKind.HeatSource,PackedDevice=new SimulationDevice{Kind=DeviceKind.HeatSource,HeatPower=EntropySimulation.DefaultRtgHeatPower}});
            for(int i=0;i<2;i++)
                w.Work.Drop(new MaterialStack{Kind=SolidKind.Aluminium,BodyKind=SolidKind.Generator,X=storeX,Y=bottom,
                    Mass=12,Energy=12*700*20,Equipment=DeviceKind.Generator,PackedDevice=SimulationDevice.NewPeltier()});
            for(int i=0;i<3;i++)
                w.Work.Drop(new MaterialStack{Kind=SolidKind.Aluminium,X=storeX,Y=bottom,Mass=5,Energy=90000,
                    Equipment=DeviceKind.Scrubber,PackedDevice=new SimulationDevice{Kind=DeviceKind.Scrubber,SpareCartridges=new double[0]}});
            var oxygen=new CellState();
            oxygen.Moles[0]=20/PhysicsData.MolarMass[0];
            oxygen.SetTemperature(293.15);
            w.Work.Drop(new MaterialStack{Kind=SolidKind.Iron,X=storeX,Y=bottom,Mass=14,
                Energy=14*PhysicsData.Solids[(int)SolidKind.Iron].HeatCapacity*20,
                Equipment=DeviceKind.GasCanister,PackedDevice=new SimulationDevice
                {Kind=DeviceKind.GasCanister,Enabled=false,CanisterGas=oxygen}});
            for(int x=0;x<w.Width;x++){int depth=1+(int)Math.Round(2+2*Math.Sin(x*.13+seed*.17));depth=Math.Max(1,Math.Min(5,depth));for(int y=w.Height-depth;y<w.Height;y++)w.Cells[w.Index(x,y)]=new CellState();}
            PackStackedLiquids(w);
            SeedCarbonate(w,random);
            SeedRichCarbonate(w,random,left,bottom);
            w.Colonists.Add(new Colonist{Name="Ada",X=left+2,Y=bottom});w.Colonists.Add(new Colonist{Name="Bo",X=left+4,Y=bottom});w.ResetLedger();
        }
        // Keep the original single draw per pocket so seeds retain their geology.
        internal static double PocketPressure(double u)
        {
            // A thin tail, then the common range, then compressed chambers.
            if(u<.1)return 300*Math.Pow(100,u/.1);
            if(u<.9)return 30000*Math.Pow(6,(u-.1)/.8);
            return 180000*Math.Pow(2.5,(u-.9)/.1);
        }
        private const double FullFill=.9999;

        private static bool[] PocketExclusion(EntropySimulation world,int left,int bottom)
        {
            var excluded=new bool[world.Cells.Length];
            for(int y=0;y<world.Height;y++)for(int x=0;x<world.Width;x++)
            {
                bool starter=x>=left-4 && x<=left+14 && y>=bottom-4 && y<=bottom+9;
                if(starter || y<=1 || y>=world.Height-7)excluded[world.Index(x,y)]=true;
                var cell=world.At(x,y);
                if(cell.MeltFraction<=0 && cell.Temperature<600)continue;
                for(int dy=-4;dy<=4;dy++)for(int dx=-4;dx<=4;dx++)
                    if(world.Contains(x+dx,y+dy))excluded[world.Index(x+dx,y+dy)]=true;
            }
            return excluded;
        }

        private static bool CarvePocket(EntropySimulation world,int seed,Random random,bool[] excluded,int cx,int cy,
            int radiusX,int radiusY,double pressure,bool reservoir,bool carbon=false)
        {
            double phase=random.NextDouble()*2*Math.PI;
            double shoulder=random.NextDouble()*.7+.1;
            if(random.Next(2)==0)shoulder=-shoulder;
            double level=cy-.05+.45*random.NextDouble();
            var shape=new System.Collections.Generic.List<int>();
            for(int dy=-radiusY;dy<=radiusY;dy++)for(int dx=-radiusX-1;dx<=radiusX+1;dx++)
            {
                double roughness=.16*Math.Sin(dx*1.17+dy*.83+phase);
                if(Square((dx-shoulder*dy)/radiusX)+Square((double)dy/radiusY)>1+roughness)continue;
                int x=cx+dx,y=cy+dy;
                if(!world.Contains(x,y) || excluded[world.Index(x,y)])return false;
                shape.Add(world.Index(x,y));
            }
            if(shape.Count<4)return false;
            // Only carve the component containing the center. The irregular
            // outline can otherwise leave a diagonally detached fringe tile.
            var connected=new System.Collections.Generic.List<int>{world.Index(cx,cy)};
            shape.Remove(connected[0]);
            for(int k=0;k<connected.Count;k++)
            {
                int i=connected[k];
                foreach(int n in new[]{i-1,i+1,i-world.Width,i+world.Width})
                    if(shape.Remove(n))connected.Add(n);
            }
            var gas=PocketMixture(random,reservoir);
            if(carbon)
            {
                gas=new double[PhysicsData.GasCount];gas[3]=.97;gas[2]=.03;
                pressure=600000+pressure;
            }
            foreach(int i in connected)
            {
                int x=i%world.Width,y=i/world.Width;
                double temperature=TerrainTemperature(x,y,seed,world.Height);
                var cell=Gas(world,temperature,pressure,gas);
                double fill=reservoir?PhysicsData.Clamp(level-y+.5,0,FullFill):0;
                if(fill>0)SetGeneratedWater(cell,world.CellVolume,fill,temperature<PhysicsData.ReferenceTemperature);
                world.Cells[i]=cell;
                // Preserve two tiles of intact rock around each chamber.
                for(int dy=-2;dy<=2;dy++)for(int dx=-2;dx<=2;dx++)
                    if(world.Contains(x+dx,y+dy))excluded[world.Index(x+dx,y+dy)]=true;
            }
            return true;
        }

        private static void SeedCarbonate(EntropySimulation world,Random random)
        {
            var candidates=new System.Collections.Generic.List<int>();
            for(int y=2;y<world.Height-6;y++)for(int x=2;x<world.Width-2;x++)
            {
                var cell=world.At(x,y);
                if(CarbonateHost(cell) && cell.Temperature<325)
                    candidates.Add(world.Index(x,y));
            }
            for(int seam=0;seam<Math.Max(2,world.Cells.Length/1050) && candidates.Count>0;seam++)
            {
                int pick=random.Next(candidates.Count),i=candidates[pick];
                candidates.RemoveAt(pick);
                int x=i%world.Width,y=i/world.Width,dx=random.Next(2)==0?-1:1;
                Place(x,y);Place(x+dx,y);Place(x+2*dx,y+random.Next(-1,2));
            }

            void Place(int x,int y)
            {
                if(!world.Contains(x,y))return;
                var cell=world.At(x,y);
                if(!CarbonateHost(cell) || cell.AmmoniumCarbonate>0)return;
                double temperature=cell.Temperature;
                cell.AmmoniumCarbonate=(2+6*random.NextDouble())*world.CellVolume;
                cell.SetTemperature(temperature);
            }
        }

        // Grow compact deposits from buried host rock. Measure distance to the
        // edge of the actual starter room, including its water reservoir.
        private static void SeedRichCarbonate(EntropySimulation w,Random random,int left,int bottom)
        {
            int clearance=Math.Max(12,Math.Min(w.Width,w.Height)*3/10);
            int target=Math.Min(4,Math.Max(2,w.Cells.Length/2200));
            var candidates=new System.Collections.Generic.List<int>();
            var eligible=new bool[w.Cells.Length];
            for(int y=2;y<w.Height-6;y++)
            for(int x=2;x<w.Width-2;x++)
            {
                int dx=Math.Max(0,Math.Max(left-x,x-(left+11)));
                int dy=Math.Max(0,Math.Max(bottom-1-y,y-(bottom+6)));
                if(dx*dx+dy*dy<clearance*clearance)continue;
                int i=w.Index(x,y);
                var rock=w.Cells[i];
                if(rock.Solid!=SolidKind.Rock || !rock.IsSolid || rock.Temperature>=300 ||
                    rock.AmmoniumCarbonate>0 || !w.Cells[i-1].IsSolid || !w.Cells[i+1].IsSolid ||
                    !w.Cells[i-w.Width].IsSolid || !w.Cells[i+w.Width].IsSolid)continue;
                eligible[i]=true;
                candidates.Add(i);
            }
            var offsets=new[]{-1,1,-w.Width,w.Width};
            var cluster=new System.Collections.Generic.List<int>(7);
            var rim=new System.Collections.Generic.List<int>(20);
            while(target>0 && candidates.Count>0)
            {
                int pick=random.Next(candidates.Count),seed=candidates[pick];
                candidates[pick]=candidates[candidates.Count-1];
                candidates.RemoveAt(candidates.Count-1);
                if(!eligible[seed])continue;
                int size=random.Next(4,8);
                cluster.Clear();rim.Clear();rim.Add(seed);
                while(cluster.Count<size && rim.Count>0)
                {
                    int k=random.Next(rim.Count),i=rim[k];
                    rim.RemoveAt(k);cluster.Add(i);
                    foreach(int offset in offsets)
                    {
                        int n=i+offset;
                        if(eligible[n] && !cluster.Contains(n) && !rim.Contains(n))rim.Add(n);
                    }
                }
                if(cluster.Count<4)continue;
                foreach(int i in cluster)
                {
                    var rock=w.Cells[i];
                    double temperature=rock.Temperature;
                    rock.AmmoniumCarbonate=(60+60*random.NextDouble())*w.CellVolume;
                    // Replace an equal volume of host rock.
                    rock.SolidMass-=rock.CarbonateVolume*PhysicsData.Solids[(int)rock.Solid].Density;
                    rock.SetTemperature(temperature);
                    int cx=i%w.Width,cy=i/w.Width;
                    for(int y=Math.Max(0,cy-10);y<=Math.Min(w.Height-1,cy+10);y++)
                    for(int x=Math.Max(0,cx-10);x<=Math.Min(w.Width-1,cx+10);x++)
                        if(Square(x-cx)+Square(y-cy)<=100)eligible[w.Index(x,y)]=false;
                }
                target--;
            }
        }

        private static bool CarbonateHost(CellState cell)=>
            cell.IsSolid && (cell.Solid==SolidKind.Rock || cell.Solid==SolidKind.MixedRock);

        private static double Square(double x)=>x*x;

        private static void SeedOreVeins(EntropySimulation world,Random random)
        {
            int count=Math.Max(10,world.Cells.Length/190);
            for(int vein=0;vein<count;vein++)
            {
                // A short, drifting seam. Occasional adjacent tiles form thicker knots.
                int mineral=vein%9==8?3:vein%3;
                int x=random.Next(2,world.Width-2),y=random.Next(2,world.Height-5);
                if(mineral==3)y=random.Next(2,Math.Max(3,world.Height/2));
                int dx=random.Next(2)==0?-1:1,dy=random.Next(2)==0?-1:1;
                bool horizontal=random.Next(2)==0;
                int length=random.Next(3,9);
                double richness=mineral==3?.025+.03*random.NextDouble():.14+.27*random.NextDouble();
                for(int step=0;step<length;step++)
                {
                    Paint(x,y,richness*(.55+.45*random.NextDouble()));
                    if(random.NextDouble()<.3)
                        Paint(x+(horizontal?0:dx),y+(horizontal?dy:0),richness*.55);
                    if(horizontal || random.Next(4)==0)x+=dx;
                    if(!horizontal || random.Next(4)==0)y+=dy;
                    if(random.Next(5)==0)
                    {
                        if(horizontal)dy=-dy;
                        else dx=-dx;
                    }
                }
                void Paint(int px,int py,double grade)
                {
                    if(px<2 || px>=world.Width-2 || py<2 || py>=world.Height-5)return;
                    var cell=world.At(px,py);
                    if(cell.LooseMaterial || cell.Solid!=SolidKind.Rock && cell.Solid!=SolidKind.MixedRock)return;
                    var mix=cell.Minerals;
                    switch(mineral)
                    {
                        case 0:mix.Alumina=Math.Max(mix.Alumina,grade);break;
                        case 1:mix.IronOxide=Math.Max(mix.IronOxide,grade);break;
                        case 2:mix.CopperOxide=Math.Max(mix.CopperOxide,grade);break;
                        default:mix.UraniumOxide=Math.Max(mix.UraniumOxide,grade);break;
                    }
                    if(mix.Grade>.85)mix=RockComposition.Mix(default,mix.Grade-.85,mix,.85);
                    double temperature=cell.Temperature;
                    cell.Solid=SolidKind.MixedRock;
                    cell.SolidMass=PhysicsData.Solids[(int)cell.Solid].Density*world.CellVolume;
                    cell.Minerals=mix;cell.OreGrade=mix.Grade;
                    cell.SetTemperature(temperature);
                }
            }
        }

        private static void SetGeneratedWater(CellState cell,double volume,double fill,bool ice)
        {
            double previousGasVolume=cell.GasVolume(volume);
            double temperature=cell.Temperature;
            cell.IceMass=ice?fill*volume*PhysicsData.IceDensity:0;
            cell.LiquidMass=ice?0:fill*volume*PhysicsData.WaterDensity;
            cell.CollectedWater=cell.LiquidMass;
            double gasShare=fill>=FullFill?0:cell.GasVolume(volume)/previousGasVolume;
            for(int g=0;g<PhysicsData.GasCount;g++)cell.Moles[g]*=gasShare;
            cell.SetTemperature(temperature);
            cell.FrozenTile=ice && fill>=FullFill;
        }

        private static void PackStackedLiquids(EntropySimulation world)
        {
            double volume=world.CellVolume;
            for(int i=world.Cells.Length-world.Width-1;i>=0;i--)
            {
                var lower=world.Cells[i];var upper=world.Cells[i+world.Width];
                if(lower.LiquidMass>0 && upper.LiquidMass>0 ||
                   lower.IceMass>0 && upper.IceMass>0)
                    SetGeneratedWater(lower,volume,FullFill,lower.IceMass>0);
                if(!lower.LooseMaterial || !upper.LooseMaterial || lower.Solid!=upper.Solid)continue;
                double temperature=lower.Temperature;
                lower.SolidMass=volume*PhysicsData.Solids[(int)lower.Solid].Density;
                Array.Clear(lower.Moles,0,lower.Moles.Length);
                lower.SetTemperature(temperature);
            }
        }

        public static double TerrainTemperature(int x,int y,int seed,int height=70)
        {
            double phase=(seed%10000)*.013,depth=PhysicsData.Clamp(1-y/(double)Math.Max(1,height-1),0,1);
            return 235+110*Math.Pow(depth,1.8)+18*Math.Sin(x*.055+y*.026+phase)+12*Math.Cos(y*.065-x*.022+phase*.7);
        }
        private static double[] PocketMixture(Random r,bool wet)
        {
            var mix=new double[PhysicsData.GasCount];int family=r.Next(8);
            mix[0]=.01+.35*r.NextDouble();mix[2]=.3+r.NextDouble();mix[3]=.0003+.005*r.NextDouble();
            if(family==0){mix[0]=.3+.7*r.NextDouble();mix[3]*=.02;}
            if(family==1){mix[3]=1+3*r.NextDouble();mix[0]*=.03;}
            if(family==2 || !wet && family==7)
            {
                mix[1]=(wet?.5:3)+3*r.NextDouble();
                mix[0]=.0001*r.NextDouble();
            }
            if(family==3){mix[0]*=.01;mix[2]=2+r.NextDouble();}
            if(family==4)mix[4]=.1+.7*r.NextDouble();
            if(family==5)mix[5]=.00005+.001*r.NextDouble();
            if(family==6){mix[0]=.15+.15*r.NextDouble();mix[3]=.0002+.002*r.NextDouble();}
            double sum=0;foreach(double n in mix)sum+=n;for(int g=0;g<mix.Length;g++)mix[g]/=sum;return mix;
        }
        private static CellState Gas(EntropySimulation w,double t,double p,double[] mix)
        {
            var c=new CellState();double n=p*w.CellVolume/(PhysicsData.R*t),vapour=Math.Min(mix[4],.8*PhysicsData.SaturationPressure(t)/Math.Max(1,p));
            double dry=1-mix[4];for(int g=0;g<PhysicsData.GasCount;g++)if(g!=4)c.Moles[g]=n*(1-vapour)*mix[g]/Math.Max(1e-12,dry);c.Moles[4]=n*vapour;c.SetTemperature(t);return c;
        }
        private static CellState Rock(EntropySimulation w,double t){var c=new CellState{Solid=SolidKind.Rock,SolidMass=PhysicsData.Solids[(int)SolidKind.Rock].Density*w.CellVolume};c.SetTemperature(t);return c;}
        private static CellState Gas(EntropySimulation w,double t,double p,int mixture)
        {
            var c=new CellState();double n=p*w.CellVolume/(PhysicsData.R*t);
            if(mixture==0){double vapour=Math.Min(.01*p,.4*PhysicsData.SaturationPressure(t))*w.CellVolume/(PhysicsData.R*t);c.Moles[0]=(n-vapour)*.21;c.Moles[2]=(n-vapour)*.7896;c.Moles[3]=(n-vapour)*.0004;c.Moles[4]=vapour;}
            else c.Moles[mixture==1?2:mixture==2?3:mixture==3?1:4]=n;
            c.SetTemperature(t);return c;
        }
    }
}
