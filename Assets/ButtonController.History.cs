using System;
using EntropyIncluded;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public partial class ButtonController
{
    const int HistoryWidth=468,HistoryHeight=310;
    static readonly int[] HistoryWindows={60,300,1800};
    static readonly int[] HistorySpans={10,20,30,60,120,180,300,600,1200,1800};
    static readonly string[] HistoryWindowLabels={"1 min","5 min","30 min"};
    static readonly Color HistoryBackground=new Color(.042f,.068f,.10f);
    static readonly Color HistoryGrid=new Color(.17f,.248f,.31f);
    static readonly Color HistoryTrace=new Color(1f, .99f, .94f);

    RectTransform historyPanel;
    TextMeshProUGUI historyButton,historyHeading,historyLatest,historyStatus;
    readonly TextMeshProUGUI[] historyMetricButtons=new TextMeshProUGUI[6];
    readonly TextMeshProUGUI[] historyRangeButtons=new TextMeshProUGUI[3];
    readonly TextMeshProUGUI[] historyVerticalLabels=new TextMeshProUGUI[7];
    readonly TextMeshProUGUI[] historyTimeLabels=new TextMeshProUGUI[3];
    Texture2D historyTexture;
    Color[] historyPixels;
    DeviceHistory displayedHistory;
    double displayedSampleTime=double.NaN;
    int historyMetric,historyWindow=1,historyCustomIndex=-1;
    TextMeshProUGUI historySourceLabel,historyPrevious,historyNext;

    object HistoryEquipment=>(object)grid.SelectedDevice??grid.SelectedAir;

    void InitializeHistory()
    {
        historyButton=MakeButton("History",configPanel,300,48,132,ShowHistory);
        historyPanel=Positioned("Device history",configPanel,20,90,560,525);
        historyHeading=Text("",historyPanel,0,0,560,25,17);
        historyPrevious=MakeButton("< Series",historyPanel,0,91,92,()=>CycleHistorySource(-1));
        historyNext=MakeButton("Series >",historyPanel,461,91,92,()=>CycleHistorySource(1));
        historySourceLabel=Text("",historyPanel,100,96,355,24,13);
        historySourceLabel.alignment=TextAlignmentOptions.Top;
        for(int i=0;i<historyMetricButtons.Length;i++)
        {
            int metric=i;
            historyMetricButtons[i]=MakeButton("",historyPanel,(i%3)*187,27+(i/3)*31,181,()=>{
                historyMetric=metric;
                InvalidateHistory();
            });
        }
        Text("Time range",historyPanel,0,132,105,28,14);
        for(int i=0;i<HistoryWindows.Length;i++)
        {
            int window=i;
            historyRangeButtons[i]=MakeButton(HistoryWindowLabels[i],historyPanel,107+i*82,126,76,()=>{
                historyWindow=window;
                InvalidateHistory();
            });
        }
        historyLatest=Text("",historyPanel,360,132,195,27,15);
        historyLatest.color=Accent;
        historyLatest.fontStyle=FontStyles.Bold;
        historyLatest.alignment=TextAlignmentOptions.TopRight;
        historyHeading.fontStyle=FontStyles.Bold;
        var plot=Positioned("History plot",historyPanel,81,165,HistoryWidth,HistoryHeight).gameObject.AddComponent<RawImage>();
        plot.raycastTarget=false;
        historyTexture=new Texture2D(HistoryWidth,HistoryHeight,TextureFormat.RGBA32,false,false);
        historyTexture.filterMode=FilterMode.Point;
        historyTexture.wrapMode=TextureWrapMode.Clamp;
        historyPixels=new Color[HistoryWidth*HistoryHeight];
        plot.texture=historyTexture;
        for(int i=0;i<historyVerticalLabels.Length;i++)
        {
            historyVerticalLabels[i]=Text("",historyPanel,0,156,76,24,14);
            historyVerticalLabels[i].alignment=TextAlignmentOptions.TopRight;
        }
        for(int i=0;i<historyTimeLabels.Length;i++)
        {
            historyTimeLabels[i]=Text("",historyPanel,81+i*194,480,80,23,14);
            historyTimeLabels[i].alignment=i==0?TextAlignmentOptions.TopLeft:
                i==1?TextAlignmentOptions.Top:TextAlignmentOptions.TopRight;
        }
        historyStatus=Text("",historyPanel,0,504,555,33,13);
        historyPanel.gameObject.SetActive(false);
    }

    void ShowHistory()
    {
        if(HistoryEquipment==null)return;
        portsPanel.gameObject.SetActive(false);
        buildingScroll.gameObject.SetActive(false);
        logicTab=false;
        logicPanel.gameObject.SetActive(false);
        logicReferencePanel.gameObject.SetActive(false);
        foreach(var control in configButtons)control.transform.parent.gameObject.SetActive(false);
        foreach(var control in new[]{ratioDown,ratioUp,swapLabel,polarityLabel})
            control.transform.parent.gameObject.SetActive(false);
        historyMetric=0;historyCustomIndex=-1;
        historyPanel.gameObject.SetActive(true);
        displayedHistory=null;
        RefreshEquipmentTabs();
        InvalidateHistory();
    }

    void InvalidateHistory()
    {
        displayedSampleTime=double.NaN;
        RefreshHistory();
    }

    void CycleHistorySource(int direction)
    {
        int count=grid.World.CustomHistories.Count+1;
        historyCustomIndex=((historyCustomIndex+1+direction+count)%count)-1;
        historyMetric=0;
        InvalidateHistory();
    }

    void RefreshHistory()
    {
        var device=grid.SelectedDevice;
        bool battery=device?.Kind==DeviceKind.Battery;
        var custom=grid.World.CustomHistories;
        if(historyCustomIndex>=custom.Count)historyCustomIndex=-1;
        var log=historyCustomIndex>=0?custom[historyCustomIndex]:null;
        historyPrevious.transform.parent.gameObject.SetActive(custom.Count>0);
        historyNext.transform.parent.gameObject.SetActive(custom.Count>0);
        historySourceLabel.text=log==null
            ?(custom.Count==0?"Start a custom series with log(...) in Logic.":"Equipment history")
            :$"Custom series {historyCustomIndex+1} of {custom.Count}";
        var history=log?.History??grid.World.HistoryFor(HistoryEquipment);
        double lastTime=history==null || history.Count==0?double.NegativeInfinity:history[history.Count-1].Time;
        if(log==null && battery && !grid.World.IsBusy)
            historyHeading.text=$"{grid.World.DeviceVoltage(device):0.0} V   ·   {device.LastPower:+0;-0;0} W   ·   {100*device.BatteryEnergy/device.BatteryCapacity:0}% charge";
        if(history==displayedHistory && lastTime==displayedSampleTime)return;
        displayedHistory=history;
        displayedSampleTime=lastTime;
        if(!battery)
            historyHeading.text=device!=null
                ? $"{grid.SelectedNetworkName}  ·  ({device.X}, {device.Y})"
                : grid.SelectedAir!=null ? grid.SelectedNetworkName : "";
        if(log!=null)
        {
            var d=log.Owner as SimulationDevice;var mover=log.Owner as AirMover;
            string source=d!=null?grid.World.LogicDeviceName(d.Logic,d.X,d.Y):grid.World.EdgeLogicName(mover);
            historyHeading.text=log.Name+"  ·  "+source;
        }
        int metrics=log==null?(history?.Metrics.Length??0):0;
        if(historyMetric>=metrics)historyMetric=0;
        for(int i=0;i<historyMetricButtons.Length;i++)
        {
            var label=historyMetricButtons[i];
            label.transform.parent.gameObject.SetActive(i<metrics);
            if(i>=metrics)continue;
            label.text=history.Metrics[i];
            label.transform.parent.GetComponent<Image>().color=i==historyMetric?Selected:ButtonColour;
        }
        for(int i=0;i<historyRangeButtons.Length;i++)
            historyRangeButtons[i].transform.parent.GetComponent<Image>().color=i==historyWindow?Selected:ButtonColour;

        PaintHistoryGrid();
        if(history==null || history.Count==0)
        {
            historyLatest.text="";
            historyStatus.text="Run the simulation to collect the first sample.";
            foreach(var label in historyVerticalLabels)label.text="";
            foreach(var label in historyTimeLabels)label.text="";
        }
        else DrawHistory(history,lastTime, log==null && battery && historyMetric==0);
        historyTexture.SetPixels(historyPixels);
        historyTexture.Apply(false,false);
    }

    void PaintHistoryGrid()
    {
        for(int y=0;y<HistoryHeight;y++)
            for(int x=0;x<HistoryWidth;x++)
                historyPixels[y*HistoryWidth+x]=y==0 || y==HistoryHeight-1 ||
                    x==0 || x==HistoryWidth/2 || x==HistoryWidth-1?HistoryGrid:HistoryBackground;
    }

    void DrawHistory(DeviceHistory history,double lastTime,bool chargePercent)
    {
        double duration=lastTime-history[0].Time;
        double span=HistoryWindows[historyWindow];
        foreach(int candidate in HistorySpans)
        {
            if(candidate<duration)continue;
            span=Math.Min(span,candidate);
            break;
        }
        double firstTime=lastTime-span;
        double minimum=double.PositiveInfinity,maximum=double.NegativeInfinity;
        int first=0;
        while(first<history.Count-1 && history[first].Time<firstTime)first++;
        for(int i=first;i<history.Count;i++)
        {
            double value=history[i].Value(historyMetric);
            if(!PhysicsData.Finite(value))continue;
            minimum=Math.Min(minimum,value);maximum=Math.Max(maximum,value);
        }
        historyStatus.text="Sampled every 2 simulated seconds · History resets when you load a world.";
        double latest=history[history.Count-1].Value(historyMetric);
        historyLatest.text=PhysicsData.Finite(latest)?"Latest  "+HistoryNumber(latest)+(chargePercent?"%":""):"Reading unavailable";
        historyTimeLabels[0].text="-"+HistoryDuration(span);
        historyTimeLabels[1].text="-"+HistoryDuration(span/2);
        historyTimeLabels[2].text="Latest";
        if(double.IsInfinity(minimum))
        {
            foreach(var label in historyVerticalLabels)label.text="";
            return;
        }
        double padding=maximum>minimum?(maximum-minimum)*.05:Math.Max(Math.Abs(maximum)*.05,.001);
        double step=HistoryTickStep((maximum-minimum+2*padding)/4);
        double lowerTick=Math.Floor((minimum-padding)/step);
        double upperTick=Math.Ceiling((maximum+padding)/step);
        if(chargePercent)
        {
            step=25;
            lowerTick=0;
            upperTick=4;
        }
        int intervals=(int)(upperTick-lowerTick);
        minimum=lowerTick*step;
        maximum=upperTick*step;
        for(int i=0;i<historyVerticalLabels.Length;i++)
        {
            var label=historyVerticalLabels[i];
            label.text=i<=intervals?HistoryNumber((upperTick-i)*step)+(chargePercent?"%":""):"";
            if(i>intervals)continue;
            int offset=(int)Math.Round((HistoryHeight-1)*(double)i/intervals);
            ((RectTransform)label.transform).anchoredPosition=new Vector2(0,-156-offset);
            int row=HistoryHeight-1-offset;
            for(int x=0;x<HistoryWidth;x++)historyPixels[row*HistoryWidth+x]=HistoryGrid;
        }
        int lastX=-1,lastY=0;
        for(int i=first;i<history.Count;i++)
        {
            var sample=history[i];
            double value=sample.Value(historyMetric);
            if(!PhysicsData.Finite(value)){lastX=-1;continue;}
            int x=(int)Math.Round((sample.Time-firstTime)/span*(HistoryWidth-1));
            int y=(int)Math.Round((value-minimum)/(maximum-minimum)*(HistoryHeight-1));
            PlotHistoryLine(lastX<0?x:lastX,lastX<0?y:lastY,x,y);
            lastX=x;lastY=y;
        }
        if(lastX>=0)
            for(int y=Math.Max(0,lastY-4);y<=Math.Min(HistoryHeight-1,lastY+4);y++)
                for(int x=Math.Max(0,lastX-4);x<=Math.Min(HistoryWidth-1,lastX+4);x++)
                    if((x-lastX)*(x-lastX)+(y-lastY)*(y-lastY)<=16)
                        historyPixels[y*HistoryWidth+x]=Accent;
    }

    void PlotHistoryLine(int x,int y,int endX,int endY)
    {
        int dx=Math.Abs(endX-x),dy=-Math.Abs(endY-y);
        int sx=x<endX?1:-1,sy=y<endY?1:-1,error=dx+dy;
        while(true)
        {
            if(x>=0 && x<HistoryWidth && y>=0 && y<HistoryHeight)
            {
                historyPixels[y*HistoryWidth+x]=HistoryTrace;
                if(y>0)historyPixels[(y-1)*HistoryWidth+x]=HistoryTrace;
                if(y+1<HistoryHeight)historyPixels[(y+1)*HistoryWidth+x]=HistoryTrace;
            }
            if(x==endX && y==endY)return;
            int next=2*error;
            if(next>=dy){error+=dy;x+=sx;}
            if(next<=dx){error+=dx;y+=sy;}
        }
    }

    static double HistoryTickStep(double target)
    {
        double magnitude=Math.Pow(10,Math.Floor(Math.Log10(target)));
        double fraction=target/magnitude;
        return magnitude*(fraction<=1?1:fraction<=2?2:fraction<=2.5?2.5:fraction<=5?5:10);
    }

    static string HistoryDuration(double seconds)
        =>seconds>=60?(seconds/60).ToString("0.#")+" min":seconds.ToString("0")+" s";

    static string HistoryNumber(double value)
        =>value.ToString("G5");

    void OnDestroy()
    {
        if(historyTexture!=null)Destroy(historyTexture);
        DestroyHudGraphics();
    }
}
