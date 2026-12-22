using System;
namespace EntropyIncluded
{
    // Canonical interior edge: lower/left cell plus axis of the cell-to-cell link.
    // Vertical means the link goes upward (the visible boundary is horizontal).
    [Serializable] public struct GridEdge : IEquatable<GridEdge>
    {
        public int X,Y;public bool Vertical;
        public GridEdge(int x,int y,bool vertical){X=x;Y=y;Vertical=vertical;}
        public int OtherX {get{return X+(Vertical?0:1);}}
        public int OtherY {get{return Y+(Vertical?1:0);}}
        public bool Valid(EntropySimulation w){return w.Contains(X,Y) && w.Contains(OtherX,OtherY);}
        public bool Equals(GridEdge e){return X==e.X && Y==e.Y && Vertical==e.Vertical;}
        public override bool Equals(object o){return o is GridEdge && Equals((GridEdge)o);}
        public override int GetHashCode(){return (X*397^Y)*2+(Vertical?1:0);}
        public static GridEdge Nearest(double x,double y)
        {
            int cx=(int)Math.Floor(x+.5),cy=(int)Math.Floor(y+.5);double dx=x-cx,dy=y-cy;
            return Math.Abs(dx)>=Math.Abs(dy)?new GridEdge(dx<0?cx-1:cx,cy,false):new GridEdge(cx,dy<0?cy-1:cy,true);
        }
    }
    public enum AirMoverMode { Pump, Turbine, DisplacementPump, ExpansionGenerator }
    [Serializable]
    public sealed class AirMover
    {
        public bool ManualControls;
        public MaterialStack Body;
        public DeviceLogic Logic=new DeviceLogic();public bool IsHatch,HatchOpen,AutomaticHatch,Airlock;
        public double Integrity=1;[NonSerialized] public double LastStress;
        public int ConnectionSide;
        public GridEdge Edge {get{return new GridEdge(X,Y,Vertical);}set{X=value.X;Y=value.Y;Vertical=value.Vertical;}}
        public GridEdge UpperEdge=>new GridEdge(X,Y+1,false);
        public bool Covers(GridEdge edge)=>Edge.Equals(edge) || Airlock && UpperEdge.Equals(edge);
        public int TerminalPolarity=1;
        [NonSerialized] public double TerminalCurrent,LastVolumeFlow;
        public int X,Y;
        public int SettingsVersion=1;
        public bool Vertical;
        public AirMoverMode Mode;
        public bool SealedMachine {get{return Mode==AirMoverMode.DisplacementPump || Mode==AirMoverMode.ExpansionGenerator;}}
        public double HeadLimit=>SealedMachine?2000000:1000;
        public double FanVoltage(double volts)=>PhysicsData.Clamp(volts,-HeadLimit/(24*.05),HeadLimit/(24*.05));
        public double PressureRisePa=250,Drag=20,Efficiency=.8;
        public double VolumePerSecond=1;
        public bool Enabled=true;
        public double LastElectricalWatts;
        [NonSerialized] public double RecoveredWork;
        [NonSerialized] public double ElectricalScale=1;
        public AirMover Copy(){var m=(AirMover)MemberwiseClone();m.Logic=Logic==null?new DeviceLogic():Logic.Copy();m.Body=Body==null?null:Body.Copy();return m;}
    }
}
