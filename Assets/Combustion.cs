using System;
namespace EntropyIncluded
{
    public sealed partial class EntropySimulation
    {
        int[] flameQueue;bool[] flameVisited,flameBarriers,hotStructure;double nextIgnitionNotice;
        public const double IgnitionTemperature=850;
        readonly System.Collections.Generic.HashSet<int> electricalSparks=new System.Collections.Generic.HashSet<int>();
        public readonly System.Collections.Generic.Dictionary<int,double> SparkDose=new System.Collections.Generic.Dictionary<int,double>();
        public void ElectricalIgnitionRisk(int x,int y,double joules){int i=Index(x,y);if(!Combustible(Cells[i],CellVolume)){SparkDose.Remove(i);return;}double old;SparkDose.TryGetValue(i,out old);old+=Math.Abs(joules);double threshold=20+(i*7919%180);if(old>=threshold){electricalSparks.Add(i);SparkDose.Remove(i);}else SparkDose[i]=old;}
        public static bool Combustible(CellState c,double volume)
        {
            double n=c.GasMoles;if(c.IsSolid || n<1e-9 || c.Pressure(volume)<5000 || c.LiquidMass/PhysicsData.WaterDensity+c.IceMass/PhysicsData.IceDensity>volume*.8)return false;
            double h=c.Moles[1]/n,o=c.Moles[0]/n;
            return h>=.04 && o>=.05;
        }
        void BurnParcel(CellState c,int room)
        {
            double n=Math.Min(c.Moles[1],2*c.Moles[0]);double mass=n*(PhysicsData.MolarMass[1]+.5*PhysicsData.MolarMass[0]);
            c.Moles[1]-=n;c.Moles[0]-=.5*n;c.Moles[4]+=mass/PhysicsData.WaterMolarMass;
            c.Energy+=n*PhysicsData.HydrogenChemicalPerMole;RefreshFluid(c,room);
        }
        // One bounded graph flood per connected ignition region. Pressure and
        // kinetic response remain the responsibility of the normal gas solver.
        public int IgniteHydrogen()
        {
            int burned=0,firstIgnition=-1;if(flameQueue==null){flameQueue=new int[Cells.Length];flameVisited=new bool[Cells.Length];hotStructure=new bool[Cells.Length];flameBarriers=new bool[faceA.Length];}
            Array.Clear(hotStructure,0,hotStructure.Length);
            foreach(var d in Devices)if(d.CartridgeBody!=null && d.CartridgeBody.Temperature>=IgnitionTemperature)hotStructure[Index(d.X,d.Y)]=true;
            foreach(var p in Work.Structures)if(p!=null && StackTemperature(p)>=IgnitionTemperature)hotStructure[Index(p.X,p.Y)]=true;
            foreach(var m in AirMovers)if(m.Body!=null && StackTemperature(m.Body)>=IgnitionTemperature){hotStructure[Index(m.X,m.Y)]=true;hotStructure[Index(m.Edge.OtherX,m.Edge.OtherY)]=true;}
            for(int i=0;i<GasPipes.Length;i++)if(GasPipes[i]!=null && GasPipes[i].DisplayWall!=null && StackTemperature(GasPipes[i].DisplayWall)>=IgnitionTemperature)hotStructure[i]=true;
            Array.Clear(flameBarriers,0,flameBarriers.Length);foreach(var m in AirMovers)if(m.IsHatch && !m.HatchOpen){int i=Index(m.X,m.Y),f=m.Vertical?topFaceIndex[i]:rightFaceIndex[i];if(f>=0)flameBarriers[f]=true;if(m.Airlock)flameBarriers[rightFaceIndex[i+Width]]=true;}
            for(int layer=0;layer<2;layer++)
            {
                Array.Clear(flameVisited,0,flameVisited.Length);double volume=layer==0?CellVolume:GasPipeVolume;
                for(int seed=0;seed<Cells.Length;seed++)
                {
                    var start=layer==0?Cells[seed]:GasPipes[seed]==null?null:GasPipes[seed].Contents;
                    if(flameVisited[seed] || start==null || !Combustible(start,volume))continue;
                    bool ignition=start.Temperature>=IgnitionTemperature || layer==0 && (electricalSparks.Contains(seed) || hotStructure[seed]) || layer==1 && hotStructure[seed];if(layer==0 && !ignition)for(int direction=0;direction<4;direction++){int j=PipeNeighbour(seed,direction);if(j>=0 && (Cells[j].IsSolid || Cells[j].LooseMaterial) && Cells[j].Temperature>=IgnitionTemperature)ignition=true;}
                    if(!ignition)continue;
                    if(firstIgnition<0)firstIgnition=seed;
                    int count=1;flameQueue[0]=seed;flameVisited[seed]=true;
                    for(int read=0;read<count;read++)
                    {
                        int i=flameQueue[read];
                        for(int d=0;d<4;d++)
                        {
                            int j=PipeNeighbour(i,d);if(j<0 || flameVisited[j])continue;
                            if(layer==0){int f=d==0?rightFaceIndex[j]:d==1?rightFaceIndex[i]:d==2?topFaceIndex[j]:topFaceIndex[i];if(f<0 || Cells[j].IsSolid || flameBarriers[f])continue;}
                            var c=layer==0?Cells[j]:GasPipes[j]==null?null:GasPipes[j].Contents;if(c==null || !Combustible(c,volume))continue;flameVisited[j]=true;flameQueue[count++]=j;
                        }
                    }
                    for(int k=0;k<count;k++){int i=flameQueue[k];BurnParcel(layer==0?Cells[i]:GasPipes[i].Contents,layer==0?i:-1);}burned+=count;
                }
            }
            electricalSparks.Clear();
            if(burned>0 && Time>=nextIgnitionNotice){QueueWarning("ignition","Hydrogen ignition: "+burned+" gas cells / pipe segments burned.",(firstIgnition%Width,firstIgnition/Width));nextIgnitionNotice=Time+5;}
            return burned;
        }
        public double WindStress(int x,int y){int i=Index(x,y);var c=Cells[i];double rho=c.GasMass/Math.Max(1e-12,c.GasVolume(CellVolume));return .5*rho*(velocityX[i]*velocityX[i]+velocityY[i]*velocityY[i]);}
        public double EquipmentStress(int x,int y)
        {
            int i=Index(x,y);var c=Cells[i];double rho=c.GasMass/Math.Max(1e-12,c.GasVolume(CellVolume));double dynamic=.5*rho*(velocityX[i]*velocityX[i]+velocityY[i]*velocityY[i]);double difference=0;
            for(int axis=0;axis<2;axis++){int a=axis==0?PipeNeighbour(i,0):PipeNeighbour(i,2),b=axis==0?PipeNeighbour(i,1):PipeNeighbour(i,3);if(a>=0 && b>=0 && !Cells[a].IsSolid && !Cells[b].IsSolid)difference=Math.Max(difference,Math.Abs(Cells[a].Pressure(CellVolume)-Cells[b].Pressure(CellVolume)));}
            return Math.Max(dynamic,difference);
        }
        public bool RepairEquipment(int x,int y,AirMover mover,int pipeLayer=0)
        {
            if(pipeLayer!=0)return Contains(x,y) && RepairPipe(Index(x,y),pipeLayer==2);
            if(mover!=null)
            {
                if(!AirMovers.Contains(mover))return false;
                mover.Integrity=1;mover.Enabled=false;
                if(mover.IsHatch)mover.HatchOpen=false;
                return true;
            }
            var device=DeviceAt(x,y);
            if(device==null || device.ThermallyDestroyed)return false;
            device.Integrity=1;device.Enabled=false;return true;
        }
        private static double DeviceStressRating(SimulationDevice device)
            =>device.Kind==DeviceKind.LiquidPump?2000000:50000;

        private static double MoverStressRating(AirMover mover)
            =>mover.Airlock || !mover.IsHatch?2000000:500000;

        private double EdgePressureDifference(AirMover mover,GridEdge edge)
        {
            var a=At(edge.X,edge.Y);var b=At(edge.OtherX,edge.OtherY);
            return mover.IsHatch && (a.IsSolid || b.IsSolid)?0:
                Math.Abs(a.Pressure(CellVolume)-b.Pressure(CellVolume));
        }

        internal bool CanSafelyRepairEquipment(int x,int y,AirMover mover)
        {
            if(mover!=null)
            {
                double difference=EdgePressureDifference(mover,mover.Edge);
                if(mover.Airlock)difference=Math.Max(difference,EdgePressureDifference(mover,mover.UpperEdge));
                return difference<=MoverStressRating(mover) && WindStress(x,y)<=10000;
            }
            var device=DeviceAt(x,y);
            if(device==null || device.ThermallyDestroyed)return false;
            double stress=device.Kind==DeviceKind.LiquidPump?
                Math.Max(WindStress(x,y),Math.Abs(device.PumpHeadPa)):EquipmentStress(x,y);
            return stress<=DeviceStressRating(device);
        }

        public void DamageEquipment(double dt)
        {
            foreach(var d in Devices)
            {
                if(d.IsVent && !d.InlineValve){d.LastStress=0;continue;}
                double before=d.Integrity;
                // A pump casing is exposed to local wind. It does not seal the
                // room, so the room pressure gradient does not load its shaft.
                double rating=DeviceStressRating(d);
                d.LastStress=d.Kind==DeviceKind.LiquidPump
                    ?Math.Max(WindStress(d.X,d.Y),Math.Abs(d.PumpHeadPa))
                    :EquipmentStress(d.X,d.Y);
                d.Integrity=Math.Max(0,d.Integrity-dt*.2*Math.Max(0,d.LastStress/rating-1));
                if(d.Integrity<=0){d.Enabled=false;if(before>0)QueueWarning("equipment_damage",d.Kind+" broke at ("+d.X+", "+d.Y+") after "+
                    (WindStress(d.X,d.Y)>=d.LastStress?"fast airflow":d.Kind==DeviceKind.LiquidPump?"pressure head in its plumbing":"a pressure difference across the tile")+
                    " overloaded it ("+(d.LastStress/1000).ToString("0.0")+" kPa load, "+(rating/1000).ToString("0")+" kPa rating).",(d.X,d.Y));}
            }
            foreach(var m in AirMovers)
            {
                double before=m.Integrity;
                if(m.IsHatch && !m.Airlock && (At(m.X,m.Y).IsSolid || At(m.Edge.OtherX,m.Edge.OtherY).IsSolid))
                {m.LastStress=0;continue;}
                double dp=EdgePressureDifference(m,m.Edge);
                if(m.Airlock)dp=Math.Max(dp,EdgePressureDifference(m,m.UpperEdge));
                m.LastStress=Math.Max(EquipmentStress(m.X,m.Y),dp);double rating=MoverStressRating(m);m.Integrity=Math.Max(0,m.Integrity-dt*.2*Math.Max(0,Math.Max(dp/rating,WindStress(m.X,m.Y)/10000)-1));if(m.Integrity<=0){m.Enabled=false;m.LastElectricalWatts=m.LastVolumeFlow=0;if(m.IsHatch)m.HatchOpen=true;if(before>0)QueueWarning("equipment_damage",(m.IsHatch?"Hatch":m.SealedMachine?"Legacy edge machine":"Fan")+" broke at ("+m.X+", "+m.Y+") after "+
                    (dp/rating>=WindStress(m.X,m.Y)/10000?
                    "a pressure difference across the edge ("+(dp/1000).ToString("0.0")+" kPa, "+(rating/1000).ToString("0")+" kPa rating)":
                    "fast airflow ("+(WindStress(m.X,m.Y)/1000).ToString("0.0")+" kPa wind load, 10 kPa rating)")+
                    " overloaded it."+(m.IsHatch?" It is stuck open.":""),(m.X,m.Y));}
            }
        }
    }
}
