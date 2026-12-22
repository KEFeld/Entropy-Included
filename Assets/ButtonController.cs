using System;
using System.Collections.Generic;
using EntropyIncluded;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public partial class ButtonController : MonoBehaviour
{
    // Keep the original scene references and GUID. The sandbox builds its own layout.
    public GameObject buttonPrefab;
    public Canvas canvas;
    public Button[] overlays;
    public GameObject tooltipPrefab;
    private TextMeshProUGUI gpuLabel;
    private TextMeshProUGUI configText;
    private RectTransform configPanel,logicPanel,alarmPanel,alertPanel;private TextMeshProUGUI alarmText,alertText;
    private TextMeshProUGUI alarmLocationLabel;
    private int nextAlarmLocation;
    public void ShowAlarm(string message)
    {
        if(!alarmPanel.gameObject.activeSelf)nextAlarmLocation=0;
        alarmText.text=message;
        int count=grid.World.PendingAlertLocations.Count;
        alarmLocationLabel.transform.parent.gameObject.SetActive(count>0);
        alarmLocationLabel.text=count>1?$"Go to location ({nextAlarmLocation%count+1}/{count})":"Go to location";
        alarmPanel.SetAsLastSibling();
        alarmPanel.gameObject.SetActive(true);
    }
    private void FocusNextAlarm()
    {
        var locations=grid.World.PendingAlertLocations;
        if(locations.Count==0)return;
        var location=locations[nextAlarmLocation%locations.Count];
        grid.FocusAlertLocation(location.x,location.y);
        nextAlarmLocation++;
        ShowAlarm(grid.World.PendingAlert);
    }
    bool muteAlarm;
    TextMeshProUGUI muteAlarmLabel;
    public void HideAlarm(){muteAlarm=false;if(muteAlarmLabel!=null)muteAlarmLabel.text="[ ] Don’t show these warnings again";if(alarmPanel!=null)alarmPanel.gameObject.SetActive(false);}
    private TMP_InputField co2AlertMessage,heatAlertMessage;private TMP_InputField logicName,logicSource;private TextMeshProUGUI logicStatus,logicRunLabel;
    private bool logicRunning=true,logicTab;
    public bool TypingLogic {get{return editAmount!=null && editAmount.gameObject.activeInHierarchy && editAmount.isFocused || doseInput!=null && doseInput.gameObject.activeInHierarchy && doseInput.isFocused || scalePanel!=null && scalePanel.gameObject.activeInHierarchy && (scaleLower.isFocused || scaleUpper.isFocused) || alertPanel!=null && alertPanel.gameObject.activeInHierarchy && (co2AlertMessage.isFocused || heatAlertMessage.isFocused) || logicPanel!=null && logicPanel.gameObject.activeInHierarchy && (logicName.isFocused || logicSource.isFocused);}}
    private TextMeshProUGUI logicTabButton;
    private RectTransform logicReferencePanel;
    private TextMeshProUGUI logicReference;
    private ScrollRect logicReferenceScroll;
    private void ShowLogicReference(bool show)
    {
        logicPanel.gameObject.SetActive(!show);
        logicReferencePanel.gameObject.SetActive(show);
        if(show)
        {
            logicReference.text=grid.World.LogicVariableReference(grid.SelectedDevice,grid.SelectedAir);
            logicReferenceScroll.content.sizeDelta=new Vector2(0,Mathf.Max(460,logicReference.preferredHeight+12));
            logicReferenceScroll.verticalNormalizedPosition=1;
        }
    }
    private void BuildingTab(bool logic)
    {
        if(logic && (grid.HasSelectedPipe || grid.SelectedManualControls))return;
        portsPanel.gameObject.SetActive(false);
        ratioDown.transform.parent.gameObject.SetActive(false);ratioUp.transform.parent.gameObject.SetActive(false);
        historyPanel.gameObject.SetActive(false);
        logicReferencePanel.gameObject.SetActive(false);
        logicTab=logic;logicPanel.gameObject.SetActive(logic);buildingScroll.gameObject.SetActive(!logic);
        for(int i=0;i<configButtons.Length;i++)configButtons[i].transform.parent.gameObject.SetActive(!logic);
        swapLabel.transform.parent.gameObject.SetActive(!logic);polarityLabel.transform.parent.gameObject.SetActive(!logic);
        if(!logic){ShowBuilding();return;}var program=grid.SelectedLogic;
        logicName.text=grid.SelectedNetworkName;logicSource.text=program==null?"":program.Source;logicRunning=program==null || program.Running;
        logicRunLabel.text=logicRunning?"Logic: running":"Logic: stopped";
        RefreshEquipmentTabs();
    }
    private TMP_InputField LogicInput(string title,RectTransform parent,float y,float height,bool multi,float width=550)
    {
        var box=Positioned(title,parent,0,y,width,height);
        var bg=box.gameObject.AddComponent<Image>();bg.color=new Color(.059f,.093f,.128f);
        FinishSurface(bg,false);
        var viewport=Rect(title+" viewport",box);viewport.anchorMin=Vector2.zero;viewport.anchorMax=Vector2.one;viewport.offsetMin=new Vector2(8,5);viewport.offsetMax=new Vector2(-8,-5);viewport.gameObject.AddComponent<RectMask2D>();
        var text=Text("",viewport,0,0,width-18,height-10,15);text.richText=false;text.overflowMode=TextOverflowModes.Overflow;
        var input=box.gameObject.AddComponent<TMP_InputField>();input.textViewport=viewport;input.textComponent=text;input.lineType=multi?TMP_InputField.LineType.MultiLineNewline:TMP_InputField.LineType.SingleLine;input.characterLimit=multi?4096:40;return input;
    }

    private RectTransform scalePanel;
    private TMP_InputField scaleLower,scaleUpper;
    private TextMeshProUGUI scaleLowerLabel,scaleUpperLabel,scaleFeedback,scaleModeButton,scaleColourButton;
    private SandboxOverlay editedScaleOverlay;
    private void ShowScalePanel()
    {
        if(!grid.HasOverlayScale)return;
        editedScaleOverlay=grid.Overlay;
        var range=grid.ScaleInputs();
        scaleLower.text=range.lower.ToString("G",System.Globalization.CultureInfo.InvariantCulture);
        scaleUpper.text=range.upper.ToString("G",System.Globalization.CultureInfo.InvariantCulture);
        bool electrical=grid.Overlay==SandboxOverlay.Electricity;
        string unit=grid.Overlay==SandboxOverlay.Temperature?"°C":grid.Overlay==SandboxOverlay.Pressure?"kPa":"m/s";
        scaleLowerLabel.text=electrical?"Voltage maximum (V)":"Minimum ("+unit+")";
        scaleUpperLabel.text=electrical?"Current maximum (A)":"Maximum ("+unit+")";
        scaleColourButton.transform.parent.gameObject.SetActive(electrical);
        scaleFeedback.text=electrical?"Wire colour shows the selected quantity. Arrow size shows current.":"";
        RefreshScalePanelControls();
        scalePanel.SetAsLastSibling();
        scalePanel.gameObject.SetActive(true);
    }
    private void RefreshScalePanelControls()
    {
        scaleModeButton.text=grid.ScaleLogarithmic?"Curve: logarithmic":"Curve: linear";
        scaleColourButton.text=grid.ElectricalByCurrent?"Colour: current":"Colour: voltage";
    }
    private void ApplyScale()
    {
        var culture=System.Globalization.CultureInfo.InvariantCulture;
        if(grid.Overlay==editedScaleOverlay &&
            double.TryParse(scaleLower.text.Trim().Replace(',','.'),System.Globalization.NumberStyles.Float,culture,out double lower) &&
            double.TryParse(scaleUpper.text.Trim().Replace(',','.'),System.Globalization.NumberStyles.Float,culture,out double upper) &&
            grid.UseCustomScale(lower,upper))scalePanel.gameObject.SetActive(false);
        else scaleFeedback.text="Enter valid scale bounds or positive electrical limits.";
    }

    private TextMeshProUGUI swapLabel,polarityLabel;
    private TextMeshProUGUI testingLabel;
    private TextMeshProUGUI jobSizeLabel,jobRotateLabel;
    public void HideBuilding()
    {
        if (configPanel != null) configPanel.gameObject.SetActive(false);
        if (inspectionPanel != null) inspectionPanel.gameObject.SetActive(true);
    }
    public void CloseWindows()
    {
        if(UnityEngine.EventSystems.EventSystem.current!=null)
            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
        HideBuilding();
        foreach(var window in new[]{scalePanel,alertPanel,buildOptions,drawer,speedMenu,worldMenu})
            if(window!=null)window.gameObject.SetActive(false);
        if(alarmPanel!=null && alarmPanel.gameObject.activeSelf)
            grid.AcknowledgeAlarm(false);
        HideTooltip();
        ResetInspectionScroll();
        RefreshSelection();
    }
    public void RefreshToolMode()
    {
        paletteTestingTab.SetActive(grid.TestingMode);
        testingLabel.text = grid.TestingMode ? "Switch to play mode" : "Switch to testing mode";
        SelectCategory(grid.TestingMode ? TestingCategory : 0);
        drawer.gameObject.SetActive(grid.TestingMode);
        RefreshSelection();
    }
    private RectTransform buildOptions;
    private GameObject pipeOptions,wireOptions,pumpOptions,liquidPumpOptions,controlOptions;
    private TextMeshProUGUI buildOptionsTitle;
    private SandboxBrush optionsBrush;
    private readonly List<Action> optionHighlights=new List<Action>();
    private Image Option(string label,RectTransform parent,int x,int y,int width,Action select,Func<bool> active)
    {
        var button=MakeButton(label,parent,x,y,width,()=>{select();RefreshSelection();});
        var image=button.transform.parent.GetComponent<Image>();
        optionHighlights.Add(()=>image.color=active()?Selected:ButtonColour);
        return image;
    }
    private void ShowBuildOptions(SandboxBrush brush)
    {
        optionsBrush=brush;
        bool wire=brush==SandboxBrush.WireJob;
        bool pump=brush==SandboxBrush.GasPumpJob;
        bool liquid=brush==SandboxBrush.LiquidPumpJob;
        bool controls=GridManager.HasControlOptions(brush);
        controlOptions.SetActive(controls);
        liquidPumpOptions.SetActive(liquid);
        pipeOptions.SetActive(!wire && !pump && !liquid && !controls);
        wireOptions.SetActive(wire);
        pumpOptions.SetActive(pump);
        buildOptionsTitle.text=controls?"Equipment controls":liquid?"Liquid pumps":pump?"Compressors and turbines":wire?"Wire options":brush==SandboxBrush.LiquidPipeJob?"Liquid pipe options":brush==SandboxBrush.GasPipeJob?"Gas pipe options":"Valve options";
        buildOptions.SetAsLastSibling();
        buildOptions.gameObject.SetActive(true);
        RefreshSelection();
    }
    private void ChooseControls(bool manual)
    {
        grid.SetManualBuild(optionsBrush,manual);
        if(optionsBrush==SandboxBrush.GasVentJob || optionsBrush==SandboxBrush.LiquidVentJob)
            buildOptions.gameObject.SetActive(false);
    }
    private static bool HasBuildOptions(SandboxBrush brush)
    {
        return brush==SandboxBrush.WireJob || brush==SandboxBrush.GasPipeJob || brush==SandboxBrush.LiquidPipeJob || brush==SandboxBrush.GasPumpJob || brush==SandboxBrush.LiquidPumpJob || GridManager.HasControlOptions(brush);
    }
    private readonly List<GameObject> palettePanels=new List<GameObject>();private GameObject paletteTestingTab,paletteTemperature;
    private TextMeshProUGUI suitGear,chooseGear,fillGear;
    private TextMeshProUGUI priorityDown,priorityUp,winterGear,maskGear,recoverPlastic,equipmentRecoverPlastic;
    private RectTransform inspectViewport,inspectContent;private ScrollRect inspectorScroll,buildingScroll;
    public void ResetInspectionScroll(){if(inspectorScroll!=null)inspectorScroll.verticalNormalizedPosition=1;}

private TextMeshProUGUI[] configButtons=new TextMeshProUGUI[8];
    private static string ValveModeLabel(SimulationDevice device)
    {
        if(device.PortMode==0)return "Flow: both ways";
        if(!device.InlineValve)return device.PortMode==1?"Flow: pipe → room":"Flow: room → pipe";
        if(device.Horizontal)return device.PortMode==1?"Flow: bottom → top":"Flow: top → bottom";
        return device.PortMode==1?"Flow: left → right":"Flow: right → left";
    }
    private TextMeshProUGUI ratioDown,ratioUp;
    private static readonly string[] EquipmentActions={"Reverse","Change axis","Cycle mode","Enable / stop",
        "Power / head −","Power / head +","Rate / capacity −","Rate / capacity +"};
    public void ShowBuilding(){portsPanel.gameObject.SetActive(false);logicTabButton.transform.parent.gameObject.SetActive(!grid.SelectedManualControls && !grid.HasSelectedPipe);ratioDown.transform.parent.gameObject.SetActive(false);ratioUp.transform.parent.gameObject.SetActive(false);logicTab=false;if(logicPanel!=null)logicPanel.gameObject.SetActive(false);logicReferencePanel.gameObject.SetActive(false);historyPanel.gameObject.SetActive(false);historyButton.transform.parent.gameObject.SetActive(HistoryEquipment!=null);buildingScroll.gameObject.SetActive(true);polarityLabel.transform.parent.gameObject.SetActive(grid.SelectedAir!=null || grid.SelectedDevice!=null && (grid.SelectedDevice.Kind==DeviceKind.Generator || grid.SelectedDevice.Kind==DeviceKind.Battery || grid.SelectedDevice.Kind==DeviceKind.FuelCell || grid.SelectedDevice.IsInlinePump));configPanel.gameObject.SetActive(true);inspectionPanel.gameObject.SetActive(false);RefreshEquipmentTabs();RefreshBuildingText();buildingScroll.verticalNormalizedPosition=1;
        for(int i=0;i<configButtons.Length;i++)configButtons[i].text=EquipmentActions[i];
        if(grid.HasSelectedPipe)
        {
            HideBrokenControls();
            if(!grid.SelectedEquipmentBroken)
                foreach(var control in configButtons)control.transform.parent.gameObject.SetActive(false);
            return;
        }
        for(int j=0;j<configButtons.Length;j++)configButtons[j].transform.parent.gameObject.SetActive(true);configButtons[2].text="Cycle mode";configButtons[6].text="Rate / capacity -";configButtons[7].text="Rate / capacity +";
        if(grid.SelectedDevice!=null && grid.SelectedDevice.Kind==DeviceKind.StarterStore){for(int j=0;j<configButtons.Length;j++)configButtons[j].transform.parent.gameObject.SetActive(false);swapLabel.transform.parent.gameObject.SetActive(false);return;}
        configButtons[4].text=grid.SelectedDevice!=null && grid.SelectedDevice.Kind==DeviceKind.Battery?"Lower voltage":"Power / head -";configButtons[5].text=grid.SelectedDevice!=null && grid.SelectedDevice.Kind==DeviceKind.Battery?"Higher voltage":"Power / head +";
        bool air=grid.SelectedAir!=null;swapLabel.transform.parent.gameObject.SetActive(grid.SelectedDevice!=null && (grid.SelectedDevice.Kind==DeviceKind.Scrubber || grid.SelectedDevice.Kind==DeviceKind.StarterStore));for(int i=0;i<4;i++)configButtons[i].transform.parent.gameObject.SetActive(air || i==1 && grid.SelectedDevice!=null && grid.SelectedDevice.Kind==DeviceKind.Generator);
        if(air && grid.World.WiringEnabled){configButtons[2].transform.parent.gameObject.SetActive(false);for(int i=4;i<8;i++)configButtons[i].transform.parent.gameObject.SetActive(false);}
        if(grid.SelectedDevice!=null)configButtons[3].transform.parent.gameObject.SetActive(true);
        configButtons[3].text=grid.SelectedAir!=null && grid.SelectedAir.IsHatch?"Open / close":"Enable / stop";
        bool extra=air && !grid.World.WiringEnabled || grid.SelectedDevice!=null && (grid.SelectedDevice.Kind==DeviceKind.Scrubber || grid.SelectedDevice.Kind==DeviceKind.StarterStore || grid.SelectedDevice.Kind==DeviceKind.Generator || grid.SelectedDevice.Kind==DeviceKind.Dehumidifier);
        for(int i=6;i<8;i++)configButtons[i].transform.parent.gameObject.SetActive(extra);
        if(grid.SelectedAir!=null)configButtons[1].transform.parent.gameObject.SetActive(false);
        if(grid.SelectedDevice!=null && grid.SelectedDevice.IsVent)
        {
            for(int i=0;i<8;i++)configButtons[i].transform.parent.gameObject.SetActive(i==2 || i==3 || i==6 || i==7 || i==1 && grid.SelectedDevice.InlineValve);
            configButtons[2].text=ValveModeLabel(grid.SelectedDevice);configButtons[6].text="Rate -";configButtons[7].text="Rate +";
        }
        if(grid.SelectedAir!=null && grid.SelectedAir.IsHatch){for(int i=0;i<8;i++)configButtons[i].transform.parent.gameObject.SetActive(i==3 || i==2 && !grid.SelectedAir.Airlock);configButtons[2].text=grid.SelectedAir.AutomaticHatch?"Passage: automatic":"Passage: manual";if(grid.SelectedAir.Airlock)configButtons[3].text=grid.SelectedAir.Enabled?"Lock airlock":"Unlock airlock";polarityLabel.transform.parent.gameObject.SetActive(false);}
        if(grid.SelectedDevice!=null && grid.SelectedDevice.Kind==DeviceKind.Dehumidifier){configButtons[4].text="Power limit −";configButtons[5].text="Power limit +";configButtons[6].text="Humidity target -5%";configButtons[7].text="Humidity target +5%";}
        if(grid.SelectedDevice!=null && !grid.SelectedDevice.IsVent && EntropySimulation.IsIndustrialDevice(grid.SelectedDevice.Kind)){for(int i=0;i<8;i++)configButtons[i].transform.parent.gameObject.SetActive(i!=0);configButtons[1].transform.parent.gameObject.SetActive(grid.SelectedDevice.Kind==DeviceKind.Electrolyser || grid.SelectedDevice.Kind==DeviceKind.FuelCell || grid.SelectedDevice.IsInlinePump || grid.SelectedDevice.Kind==DeviceKind.VoltageRegulator);configButtons[2].transform.parent.gameObject.SetActive(grid.SelectedDevice.Kind==DeviceKind.Refinery || grid.SelectedDevice.Kind==DeviceKind.GasPump || grid.SelectedDevice.Kind==DeviceKind.LiquidPump || grid.SelectedDevice.Kind==DeviceKind.VoltageRegulator);configButtons[2].text=(grid.SelectedDevice.IsPump || grid.SelectedDevice.Kind==DeviceKind.VoltageRegulator)?grid.PumpModeLabel(grid.SelectedDevice):"Cycle recipe";configButtons[6].text="Rate -";configButtons[7].text="Rate +";
            if(EntropySimulation.MachinePortCount(grid.SelectedDevice.Kind)>0)
            {
                configButtons[1].transform.parent.gameObject.SetActive(false);
                configButtons[2].transform.parent.gameObject.SetActive(false);
            }
        }
        if(grid.SelectedDevice?.Kind==DeviceKind.GasCanister)
        {
            for(int i=0;i<8;i++)configButtons[i].transform.parent.gameObject.SetActive(i==2 || i==3);
            configButtons[2].text=EntropySimulation.CanisterModeLabel(grid.SelectedDevice);
            
            polarityLabel.transform.parent.gameObject.SetActive(false);
        }
        if(grid.SelectedDevice!=null && (grid.SelectedDevice.Kind==DeviceKind.Toilet || grid.SelectedDevice.Kind==DeviceKind.AlgaePlanter)){for(int i=0;i<8;i++)configButtons[i].transform.parent.gameObject.SetActive(i==3 || grid.SelectedDevice.Kind==DeviceKind.AlgaePlanter && (i==4 || i==5));}
        if(grid.SelectedDevice!=null && grid.SelectedDevice.Kind==DeviceKind.EnvironmentMonitor){for(int i=0;i<8;i++)configButtons[i].transform.parent.gameObject.SetActive(i==3);}
        var selected=grid.SelectedDevice;
        if(selected?.Kind==DeviceKind.FillingStation)
        {
            for(int i=0;i<8;i++)configButtons[i].transform.parent.gameObject.SetActive(i==3);
            polarityLabel.transform.parent.gameObject.SetActive(false);
        }
        if(selected?.Kind==DeviceKind.GearWorkstation || selected?.Kind==DeviceKind.RescueRocket)
        {
            bool rocket=selected.Kind==DeviceKind.RescueRocket;
            for(int i=0;i<8;i++)configButtons[i].transform.parent.gameObject.SetActive(rocket ? i==3 || i==4 : i==0 || i==1);
            if(rocket){configButtons[3].text="Launch rocket";configButtons[4].text="Load food";}
            else {configButtons[0].text="Make space suit";configButtons[1].text="Make breathing mask";}
        }
        if(selected?.Kind==DeviceKind.GasPump)
        {
            configButtons[4].text="Power limit −";
            configButtons[5].text="Power limit +";
            configButtons[6].text="Rated flow −";
            configButtons[7].text="Rated flow +";
        }
        if(selected!=null && !selected.IsSteamTurbine && grid.World.UsesShaftPump(selected))
        {
            configButtons[4].transform.parent.gameObject.SetActive(false);
            configButtons[5].transform.parent.gameObject.SetActive(false);
            configButtons[6].text=selected.Kind==DeviceKind.LiquidPump?"Target flow −":"Nominal flow −";
            configButtons[7].text=selected.Kind==DeviceKind.LiquidPump?"Target flow +":"Nominal flow +";
        }
        if(selected?.Kind==DeviceKind.Generator)
        {
            configButtons[0].transform.parent.gameObject.SetActive(true);
            configButtons[0].text="Reset defaults";
            configButtons[4].text="Power limit −";configButtons[5].text="Power limit +";
            configButtons[6].text="Heat transfer −";configButtons[7].text="Heat transfer +";
        }
        bool regulator=selected!=null && selected.Kind==DeviceKind.VoltageRegulator;
        bool rated=selected!=null && EntropySimulation.HasRatedInput(selected.Kind);
        bool ratio=selected!=null && selected.Integrity>0 && (selected.IsInlinePump || selected.Kind==DeviceKind.Generator || regulator || rated);
        ratioDown.transform.parent.gameObject.SetActive(ratio);
        ratioUp.transform.parent.gameObject.SetActive(ratio);
        ratioDown.text=rated?"Rated input −":regulator?"Output voltage −":selected?.IsSteamTurbine==true?"Turbine gearing −":selected!=null && selected.IsPump?"Gearing −":"Voltage ratio −";
        ratioUp.text=rated?"Rated input +":regulator?"Output voltage +":selected?.IsSteamTurbine==true?"Turbine gearing +":selected!=null && selected.IsPump?"Gearing +":"Voltage ratio +";
        if(rated)RefreshRatedVoltage();
        HideBrokenControls();
    }
    internal void RefreshRatedVoltage()
    {
        var device=grid?.SelectedDevice;
        if(device==null || ratioDown==null || ratioUp==null || !EntropySimulation.HasRatedInput(device.Kind))return;
        double volts=grid.RatedVoltageSetting(device);
        string label=volts>0?"Rated "+volts.ToString("0.#")+" V":"Rated input";
        ratioDown.text=label+" −";
        ratioUp.text=label+" +";
        if(!grid.World.IsBusy && configPanel.gameObject.activeSelf)RefreshBuildingText();
    }
    private bool showedBrokenControls;
    private void HideBrokenControls()
    {
        showedBrokenControls=grid.SelectedEquipmentBroken;
        if(!showedBrokenControls)return;
        foreach(var control in configButtons)control.transform.parent.gameObject.SetActive(false);
        configButtons[3].transform.parent.gameObject.SetActive(true);
        configButtons[3].text=grid.TestingMode?"Repair now":"Queue repair";
        
        polarityLabel.transform.parent.gameObject.SetActive(false);
        swapLabel.transform.parent.gameObject.SetActive(false);
    }
    private GridManager grid;
    private TMP_FontAsset font;
    private RectTransform root;
    private TextMeshProUGUI status, inspector, brushInfo, legend, notice;
    private TextMeshProUGUI scaleLabel, rotateLabel;
    private TextMeshProUGUI blendLabel;
    private string committedStatus = "", committedBudget = "";
    private readonly Dictionary<SandboxBrush, Image> brushImages = new Dictionary<SandboxBrush, Image>();
    private readonly Dictionary<SandboxOverlay, Image> overlayImages = new Dictionary<SandboxOverlay, Image>();
    private readonly Dictionary<float, Image> speedImages = new Dictionary<float, Image>();
    private static readonly Color Panel = new Color(.081f, .123f, .171f, .982f);
    private static readonly Color ButtonColour = new Color(.173f, .239f, .301f);
    private static readonly Color Selected = new Color(.075f, .415f, .458f);
    private static readonly Color Ink = new Color(.929f, .959f, .987f);

    public void Initialize(GridManager manager, TMP_FontAsset defaultFont)
    {
        grid = manager; font = defaultFont;
        if (canvas == null) canvas = FindObjectOfType<Canvas>();
        if (canvas == null) throw new InvalidOperationException("A screen-space Canvas is required.");
        for (int i = canvas.transform.childCount - 1; i >= 0; i--) canvas.transform.GetChild(i).gameObject.SetActive(false);
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.transform.localScale = Vector3.one;
        CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler == null) scaler = canvas.gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1440, 810);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        root = Rect("Entropy Included HUD", canvas.transform);
        root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one; root.offsetMin = root.offsetMax = Vector2.zero;
        InitializeHeader();
        InitializeViews();
        // The guide belongs behind the material options, drawers and equipment windows.
        InitializeGuide();
        InitializeDock();
        InitializeBuildDrawer();
        scalePanel=StretchPanel("Overlay ranges",root,.5f,.5f,.5f,.5f,-300,-150,300,150);
        Text("Overlay range",scalePanel,25,12,350,35,21);
        MakeButton("Close",scalePanel,484,13,88,()=>scalePanel.gameObject.SetActive(false));
        var scaleFields=Positioned("Range inputs",scalePanel,25,51,550,140);
        scaleLowerLabel=Text("",scaleFields,0,0,540,21,15);
        scaleLower=LogicInput("Lower or voltage limit",scaleFields,23,32,false);
        scaleUpperLabel=Text("",scaleFields,0,61,540,21,15);
        scaleUpper=LogicInput("Upper or current limit",scaleFields,84,32,false);
        scaleFeedback=Text("",scalePanel,25,179,545,32,14);
        scaleModeButton=MakeButton("Curve: linear",scalePanel,25,224,165,()=>{grid.ToggleScaleCurve();RefreshScalePanelControls();});
        scaleColourButton=MakeButton("Colour: voltage",scalePanel,200,224,162,()=>{grid.ToggleElectricalColour();RefreshScalePanelControls();});
        MakeButton("Apply range",scalePanel,426,224,145,ApplyScale);
        scalePanel.gameObject.SetActive(false);
        RectTransform side = StretchPanel("Cell inspector", root, 1, 0, 1, 1, -334, 332, -12, -64);
        inspectionPanel = side;
        PutIcon(side,"Inspect",HudIcon("inspect"),14,10,19,19,Accent);
        inspectorHeading = Text("Inspector", side, 41, 8, 191, 26, 18);
        inspectorHeading.fontStyle = FontStyles.Bold;
        inspectorState=Text("",side,236,10,70,18,11);
        inspectorState.alignment=TextAlignmentOptions.MidlineRight;
        InitializeCrewControls(side);
        Rule(side,12,74,298,1,Divider);
        recoverPlastic=MakeButton("Recover plastic",side,10,77,293,grid.QueuePlasticRecovery);
        recoverPlastic.transform.parent.gameObject.SetActive(false);
        priorityDown=MakeButton("Priority −",side,10,77,143,()=>grid.ChangeJobPriority(-1));
        priorityUp=MakeButton("Priority +",side,160,77,143,()=>grid.ChangeJobPriority(1));
        InitializeDeliveryEditor(side);
        winterGear=MakeButton("Equip winter gear",side,10,77,143,()=>grid.ToggleColonistGear(true));
        maskGear=MakeButton("Equip mask",side,160,77,143,()=>grid.ToggleColonistGear(false));
        chooseGear=MakeButton("Next gear",side,10,115,92,()=>grid.CycleColonistGear());
        fillGear=MakeButton("Fill cylinder",side,107,115,92,()=>grid.FillColonistCylinder());
        suitGear=MakeButton("Don gear",side,204,115,99,()=>grid.ToggleColonistSuit());
        foreach(var control in new[]{priorityDown,priorityUp,winterGear,maskGear,chooseGear,fillGear,suitGear})
            control.transform.parent.gameObject.SetActive(false);
        inspectViewport=Rect("Inspector viewport",side);inspectViewport.anchorMin=Vector2.zero;inspectViewport.anchorMax=Vector2.one;inspectViewport.offsetMin=new Vector2(10,10);inspectViewport.offsetMax=new Vector2(-10,-77);
        inspectViewport.gameObject.AddComponent<RectMask2D>();Image inputSurface=inspectViewport.gameObject.AddComponent<Image>();inputSurface.color=new Color(0,0,0,0);inputSurface.raycastTarget=true;
        inspectContent=Rect("Inspection text",inspectViewport);inspectContent.anchorMin=new Vector2(0,1);inspectContent.anchorMax=Vector2.one;inspectContent.pivot=new Vector2(0,1);inspectContent.sizeDelta=new Vector2(-8,1000);
        inspector=inspectContent.gameObject.AddComponent<TextMeshProUGUI>();StyleText(inspector,14.5f);inspector.enableAutoSizing=false;inspector.alignment=TextAlignmentOptions.TopLeft;inspector.overflowMode=TextOverflowModes.Overflow;
        ScrollRect scroll=inspectViewport.gameObject.AddComponent<ScrollRect>();inspectorScroll=scroll;scroll.viewport=inspectViewport;scroll.content=inspectContent;scroll.horizontal=false;scroll.vertical=true;scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=25;
        buildOptions=StretchPanel("Build options",root,0,0,0,0,74,370,804,546);
        buildOptionsTitle=Text("",buildOptions,18,8,620,25,18);
        MakeButton("Done",buildOptions,620,5,94,()=>buildOptions.gameObject.SetActive(false));
        var pipes=Positioned("Pipe choices",buildOptions,16,43,700,156);
        pipeOptions=pipes.gameObject;
        foreach(var material in new[]{SolidKind.Rock,SolidKind.Aluminium,SolidKind.Iron,SolidKind.Copper,SolidKind.HeatResistantAlloy})
        {
            int column=material==SolidKind.Rock?0:material==SolidKind.Aluminium?1:material==SolidKind.Iron?2:material==SolidKind.Copper?3:4;
            string name=(material==SolidKind.Iron?"Steel":material==SolidKind.HeatResistantAlloy?"Hot alloy":material.ToString())+
                $" | {Conduit.NominalDifferentialRating(material)/1e5:0} bar ΔP";
            Option(name,pipes,column*140,0,136,()=>grid.PipeBuildMaterial=material,()=>grid.PipeBuildMaterial==material);
        }
        Option("Bare",pipes,0,40,220,()=>grid.PipeBuildInsulated=false,()=>!grid.PipeBuildInsulated);
        Option("Insulated",pipes,231,40,220,()=>grid.PipeBuildInsulated=true,()=>grid.PipeBuildInsulated);
        Text("Ratings show minimum outward burst pressure. Drag across borders to connect.",pipes,0,80,700,30,16);
        var wires=Positioned("Wire choices",buildOptions,16,43,700,156);
        wireOptions=wires.gameObject;
        string[] gauges={"Light · 0.1 kg/m","Medium · 0.4 kg/m","Heavy · 1.6 kg/m"};
        for(int i=0;i<gauges.Length;i++)
        {
            int gauge=i;
            var choice=Option(gauges[i],wires,231*i,0,220,()=>grid.WireBuildGauge=gauge,()=>grid.WireBuildGauge==gauge);
            if(gauge==2)heavyChoice=choice;else if(gauge==0)lightChoice=choice;
        }
        var wireMaterials=new[]{SolidKind.Copper,SolidKind.Aluminium,SolidKind.Iron};
        for(int i=0;i<wireMaterials.Length;i++)
        {
            var material=wireMaterials[i];
            var choice=Option(material.ToString(),wires,231*i,40,220,()=>grid.WireBuildMaterial=material,()=>grid.WireBuildMaterial==material);
            if(material==SolidKind.Copper)copperChoice=choice;
        }
        bareChoice=Option("Bare · 48 V",wires,0,80,220,()=>SetJacket(false,false),()=>!grid.WireBuildInsulated);
        Option("Plastic jacket · 500 V",wires,231,80,220,()=>SetJacket(true,false),
            ()=>grid.WireBuildInsulated && !grid.WireBuildHighVoltage);
        Option("Transmission · 2 kV",wires,462,80,220,()=>SetJacket(true,true),()=>grid.WireBuildHighVoltage);
        void SetJacket(bool insulated,bool highVoltage)
        {
            grid.WireBuildInsulated=insulated;
            grid.WireBuildHighVoltage=highVoltage;
        }
        var controls=Positioned("Controls",buildOptions,16,43,700,156);
        controlOptions=controls.gameObject;
        Option("Manual controls",controls,0,0,225,()=>ChooseControls(true),()=>grid.ManualBuildFor(optionsBrush));
        Option("Programmable",controls,240,0,225,()=>ChooseControls(false),()=>!grid.ManualBuildFor(optionsBrush));
        Text("Manual equipment uses no microcontrollers. Operate it directly from Settings.",controls,0,44,700,42,15);
        var liquids=Positioned("Liquid pump models",buildOptions,16,43,700,156);
        liquidPumpOptions=liquids.gameObject;
        Option("Circulation pump",liquids,0,0,270,()=>grid.SmallLiquidPumpBuild=true,()=>grid.SmallLiquidPumpBuild);
        Option("Transfer pump",liquids,290,0,270,()=>grid.SmallLiquidPumpBuild=false,()=>!grid.SmallLiquidPumpBuild);
        Text("0.1 kg/s nominal | 4 kg iron, 1 kg copper, 1 microcontroller",liquids,0,44,285,40,13);
        Text("2 kg/s nominal | 10 kg iron, 2 kg copper, 1 microcontroller",liquids,290,44,300,40,13);
        Text("A built-in pipe adds 2 kg iron.",liquids,0,99,600,30,14);
        var pumps=Positioned("Pump models",buildOptions,16,43,700,156);
        pumpOptions=pumps.gameObject;
        for(int i=0;i<4;i++)
        {
            var model=(GasPumpModel)(i+1);
            var spec=GasPumpSpec.For(model);
            int column=i*175;
            Option(spec.Name,pumps,column,0,171,()=>grid.GasPumpBuildModel=model,()=>grid.GasPumpBuildModel==model);
            Text(model==GasPumpModel.SteamTurbine?$"{spec.RatedFlow:0.###} kg/s nominal":
                $"{spec.RatedHead/1e5:0} bar head | {spec.RatedFlow:0.###} kg/s nominal",
                pumps,column,42,170,27,12);
            Text($"{spec.Iron:0} kg iron + {spec.Copper:0} kg copper + {spec.Chips} microcontroller(s)",
                pumps,column,73,170,26,11);
        }
        Text("Built-in segments add 2 kg iron. The steam turbine uses an alloy segment.",
            pumps,0,108,695,28,14);
        buildOptions.gameObject.SetActive(false);
        configPanel=StretchPanel("Equipment inspector",root,1,1,1,1,-612,-699,-12,-64);
        configPanel.pivot = new Vector2(1,1);
        configPanel.anchoredPosition = new Vector2(-12,-64);
        configPanel.localScale = new Vector3(.8f,.8f,1);
        Rule(configPanel,20,15,3,22,Accent);
        Rule(configPanel,20,85,555,1,Divider);
        equipmentHeading=Text("",configPanel,33,11,490,32,23);
        equipmentHeading.fontStyle=FontStyles.Bold;
        settingTab=MakeButton("Settings",configPanel,20,48,132,()=>BuildingTab(false));
        logicTabButton=MakeButton("Logic",configPanel,160,48,132,()=>BuildingTab(true));
        IconControl("Close equipment", "close", configPanel, 540, 10, 40, 34, HideBuilding, "Close equipment details.");
        var buildingViewport=Positioned("Building details scroll",configPanel,20,92,555,195);
        buildingViewport.gameObject.AddComponent<RectMask2D>();
        var buildingInput=buildingViewport.gameObject.AddComponent<Image>();
        buildingInput.color=new Color(0,0,0,0);buildingInput.raycastTarget=true;
        var buildingContent=Rect("Building details",buildingViewport);
        buildingContent.anchorMin=new Vector2(0,1);buildingContent.anchorMax=Vector2.one;
        buildingContent.pivot=new Vector2(0,1);
        configText=buildingContent.gameObject.AddComponent<TextMeshProUGUI>();
        StyleText(configText,17);configText.enableAutoSizing=false;
        configText.alignment=TextAlignmentOptions.TopLeft;configText.overflowMode=TextOverflowModes.Overflow;
        buildingScroll=buildingViewport.gameObject.AddComponent<ScrollRect>();
        buildingScroll.viewport=buildingViewport;buildingScroll.content=buildingContent;
        buildingScroll.horizontal=false;buildingScroll.vertical=true;buildingScroll.movementType=ScrollRect.MovementType.Clamped;
        buildingScroll.scrollSensitivity=25;
        ratioDown=MakeButton("Voltage ratio −",configPanel,20,295,270,()=>grid.ConfigureBuilding(12));
        ratioUp=MakeButton("Voltage ratio +",configPanel,305,295,270,()=>grid.ConfigureBuilding(13));
        for(int i=0;i<EquipmentActions.Length;i++){int action=i;configButtons[i]=MakeButton(EquipmentActions[i],configPanel,20+(i%2)*285,335+(i/2)*43,270,()=>grid.ConfigureBuilding(action));}
        equipmentRecoverPlastic=MakeButton("Recover plastic below",configPanel,20,565,270,grid.QueuePlasticRecovery);
        swapLabel=MakeButton("Swap cartridge",configPanel,305,520,270,()=>grid.ConfigureBuilding(8));
        polarityLabel=MakeButton("Reverse wire polarity",configPanel,20,520,270,()=>grid.ConfigureBuilding(9));
        
        logicPanel=Positioned("Device logic",configPanel,20,90,550,430);
        Text("Network name (unique; letters, digits, underscore)",logicPanel,0,0,550,22,14);
        logicName=LogicInput("Name",logicPanel,24,33,false);
        Text("Rules — one action per line. # starts a comment.",logicPanel,0,62,550,22,14);
        logicSource=LogicInput("Program",logicPanel,86,176,true);
        Text("if room.temperature > 30 then alert(\"Room is getting too hot\")\nlog(\"Room temperature\", room.temperature)  ·  Graph under History.\nControls: enabled, power, target, voltage, polarity,\nopen, head, flow_limit, rate, recipe, mode.\nFeedback: self.body_temperature (C), self.saturation (%).\nStation units: C, Pa, RH %, gas %.",logicPanel,0,268,550,110,13);
        MakeButton("Apply",logicPanel,0,378,100,()=>grid.SaveSelectedLogic(logicName.text,logicSource.text,logicRunning));
        logicRunLabel=MakeButton("Logic: running",logicPanel,110,378,150,()=>{logicRunning=!logicRunning;logicRunLabel.text=logicRunning?"Logic: running":"Logic: stopped";});
        logicStatus=Text("",logicPanel,0,416,550,22,12);logicPanel.gameObject.SetActive(false);
        MakeButton("Variables",logicPanel,420,378,125,()=>ShowLogicReference(true));
        logicReferencePanel=Positioned("Logic variables",configPanel,20,90,550,520);
        Text("Device logic variables",logicReferencePanel,0,0,400,28,18);
        MakeButton("Back to Logic",logicReferencePanel,409,0,137,()=>ShowLogicReference(false));
        var referenceViewport=Positioned("Variable reference",logicReferencePanel,0,38,550,460);
        referenceViewport.gameObject.AddComponent<RectMask2D>();
        var referenceBackground=referenceViewport.gameObject.AddComponent<Image>();
        referenceBackground.color=new Color(.055f,.085f,.128f);
        var referenceContent=Rect("Variable names",referenceViewport);
        referenceContent.anchorMin=new Vector2(0,1);referenceContent.anchorMax=Vector2.one;
        referenceContent.pivot=new Vector2(0,1);
        logicReference=referenceContent.gameObject.AddComponent<TextMeshProUGUI>();
        StyleText(logicReference,15);logicReference.enableAutoSizing=false;
        logicReference.alignment=TextAlignmentOptions.TopLeft;
        logicReference.overflowMode=TextOverflowModes.Overflow;
        logicReferenceScroll=referenceViewport.gameObject.AddComponent<ScrollRect>();
        logicReferenceScroll.viewport=referenceViewport;logicReferenceScroll.content=referenceContent;
        logicReferenceScroll.horizontal=false;logicReferenceScroll.vertical=true;
        logicReferenceScroll.movementType=ScrollRect.MovementType.Clamped;
        logicReferenceScroll.scrollSensitivity=25;
        logicReferencePanel.gameObject.SetActive(false);
        AddScrollHint(inspectorScroll);
        AddScrollHint(buildingScroll);
        AddScrollHint(logicReferenceScroll);
        InitializeHistory();
        InitializePortSettings();
        configPanel.gameObject.SetActive(false);
        noticeRect = StretchPanel("Messages", root, .5f, 1, .5f, 1, -350, -108, 224, -64);
        noticeRect.GetComponent<Image>().raycastTarget = false;
        Rule(noticeRect,8,9,3,26,Amber);
        notice = Text("", noticeRect, 20, 5, 542, 34, 14);
        notice.alignment = TextAlignmentOptions.MidlineLeft;
        noticeRect.gameObject.SetActive(false);
        notice.fontStyle = FontStyles.Bold;
        notice.color = Amber;
        notice.overflowMode = TextOverflowModes.Ellipsis;
        alertPanel=StretchPanel("Alert settings",root,.5f,.5f,.5f,.5f,-300,-270,300,270);Text("ENVIRONMENT ALERTS",alertPanel,20,15,450,30,22);MakeButton("Close",alertPanel,490,15,90,()=>alertPanel.gameObject.SetActive(false));alertText=Text("",alertPanel,20,60,550,130,16);
        var messageFields=Positioned("Alert messages",alertPanel,20,165,550,135);Text("CO2 message",messageFields,0,0,550,20,14);co2AlertMessage=LogicInput("CO2 message",messageFields,22,32,false);co2AlertMessage.characterLimit=240;Text("Temperature message",messageFields,0,65,550,20,14);heatAlertMessage=LogicInput("Temperature message",messageFields,87,32,false);heatAlertMessage.characterLimit=240;
        MakeButton("Apply messages",alertPanel,305,480,270,()=>grid.SaveAlertMessages(co2AlertMessage.text,heatAlertMessage.text));
        string[] alertActions={"Toggle high CO2","Toggle high temperature","CO2 -0.1%","CO2 +0.1%","Temperature -1 C","Temperature +1 C"};for(int i=0;i<6;i++){int action=i;MakeButton(alertActions[i],alertPanel,20+i%2*280,320+i/2*50,270,()=>grid.ConfigureAlert(action));}MakeButton("Restore muted warnings",alertPanel,20,480,270,()=>grid.ResetMutedWarnings());alertPanel.gameObject.SetActive(false);
        alarmPanel=StretchPanel("Colony alarm",root,.5f,.5f,.5f,.5f,-310,-210,310,210);Text("ALERT — SIMULATION PAUSED",alarmPanel,20,15,570,32,22);alarmText=Text("",alarmPanel,20,65,570,238,17);alarmText.enableAutoSizing=true;alarmText.fontSizeMin=11;alarmText.fontSizeMax=17;muteAlarmLabel=MakeButton("[ ] Don’t show these warnings again",alarmPanel,20,310,365,()=>{muteAlarm=!muteAlarm;muteAlarmLabel.text=(muteAlarm?"[✓]":"[ ]")+" Don’t show these warnings again";});alarmLocationLabel=MakeButton("Go to location",alarmPanel,400,310,200,FocusNextAlarm);MakeButton("Acknowledge / stay paused",alarmPanel,20,355,280,()=>grid.AcknowledgeAlarm(false,muteAlarm));MakeButton("Acknowledge / resume",alarmPanel,320,355,280,()=>grid.AcknowledgeAlarm(true,muteAlarm));alarmPanel.gameObject.SetActive(false);
        InitializeTooltip();
        RefreshToolMode();
        RefreshSelection();
    }
    private readonly List<Action> buildCostLabels = new List<Action>();
    public void RefreshSelection()
    {
        if (grid == null) return;
        if(buildOptions!=null && grid.Brush!=optionsBrush)buildOptions.gameObject.SetActive(false);
        foreach(var highlight in optionHighlights)highlight();
        foreach(var update in buildCostLabels)update();
        foreach (KeyValuePair<SandboxBrush, Image> p in brushImages) p.Value.color = p.Key == grid.Brush ? Selected : ButtonColour;
        foreach (KeyValuePair<SandboxOverlay, Image> p in overlayImages) p.Value.color = p.Key == grid.Overlay ? Selected : ButtonColour;
        foreach (KeyValuePair<float, Image> p in speedImages) p.Value.color = p.Key == grid.PlaybackSpeed ? Selected : ButtonColour;
        RefreshHudSelection();
    }
    public void CaptureCommittedStatistics()
    {
        if (grid == null || grid.World == null || grid.World.IsBusy || grid.World.Fault!=null) return;
        if(configPanel!=null && configPanel.gameObject.activeSelf && !logicTab && !historyPanel.gameObject.activeSelf && !portsPanel.gameObject.activeSelf)
            committedBuildingText=grid.BuildingDescription;
        EntropySimulation w = grid.World;
        CaptureHudReadings(w);
        if(GuideOpen && !GuideModal)RoomAdvice((ColonyGuide.Step)guideIndex);
            committedBudget = "\n\nWORLD BUDGET\nNet electrical power: " + w.LastElectricalPower.ToString("0.0") + " W\nExternal heat: " + (w.ExternalHeat / 1000).ToString("0.00") +
                " kJ\nEditing: " + (w.EditedEnergy / 1000).ToString("0.00") + " kJ\nMass error: " + w.MassResidual.ToString("0.00E+00") +
                " kg\nKinetic energy: " + w.KineticEnergy.ToString("0.000000") + " J\nNet electricity: " + (w.ExportedElectricity/1000).ToString("0.00") + " kJ (+ out / - in)"+"\nChemical reference energy: "+(w.ChemicalEnergy/1000).ToString("0.0")+" kJ"+"\nPipe mass: "+w.ConduitMass.ToString("0.000")+" kg"+"\nEscaped gas: "+w.EscapedMass.ToString("0.000000")+" kg\nEnergy carried out: "+(w.EscapedEnergy/1000).ToString("0.00")+" kJ\nRadiated: "+(w.RadiatedEnergy/1000).ToString("0.00")+" kJ\nTop boundary: "+(w.OpenTop?"open":"closed");
    }
    private string committedBuildingText="";
    private void RefreshBuildingText()
    {
        bool storage=grid.SelectedDevice?.Kind==DeviceKind.StarterStore && !grid.SelectedEquipmentBroken;
        bool plastic=grid.HasPinnedPlasticDeposit;
        equipmentRecoverPlastic.transform.parent.gameObject.SetActive(plastic);
        buildingScroll.viewport.sizeDelta=new Vector2(555,storage?(plastic?453:525):195);
        if(!grid.World.IsBusy)committedBuildingText=grid.BuildingDescription;
        configText.text=committedBuildingText;
        buildingScroll.content.sizeDelta=new Vector2(-8,Mathf.Max(buildingScroll.viewport.rect.height,configText.preferredHeight+14));
    }

    public void Refresh(string inspection)
    {
        if (grid == null || grid.World == null || status == null) return;
        if(alertText!=null){var a=grid.World.Alerts;alertText.text="At enabled monitoring stations (not unexplored gas pockets).\nHigh CO2: "+(a.HighCO2?"ON":"off")+" >= "+a.CO2Percent.ToString("0.0")+"%\nHigh temperature: "+(a.HighTemperature?"ON":"off")+" >= "+a.TemperatureC.ToString("0")+" C\nCritical colonists always alert. Logic: if condition then alert(\"message\")";}
        EntropySimulation w = grid.World;
        if(w.Fault==null && configText!=null && configPanel.gameObject.activeSelf){if(historyPanel.gameObject.activeSelf)RefreshHistory();else if(portsPanel.gameObject.activeSelf)RefreshPortSettings();else if(!logicTab){if(showedBrokenControls && !grid.SelectedEquipmentBroken)ShowBuilding();HideBrokenControls();RefreshBuildingText();
            if(grid.SelectedAir?.IsHatch==true && !grid.SelectedEquipmentBroken)
            {
                var hatch=grid.SelectedAir;
                configButtons[2].text=hatch.AutomaticHatch?"Passage: automatic":"Passage: manual";
                configButtons[3].text=hatch.Airlock?(hatch.Enabled?"Lock airlock":"Unlock airlock"):
                    (hatch.HatchOpen?"Close hatch":"Hold hatch open");
            }
            var d=grid.SelectedDevice;if(d!=null){if(!grid.SelectedEquipmentBroken)configButtons[3].text=d.Kind==DeviceKind.RescueRocket?"Launch rocket":d.Enabled?"Enabled — stop":"Stopped — enable";if(d.Kind==DeviceKind.GasCanister && !grid.SelectedEquipmentBroken){configButtons[2].text=EntropySimulation.CanisterModeLabel(d);configButtons[3].text=d.Enabled?"Open — close":"Closed — open";}if(d.IsVent)configButtons[2].text=ValveModeLabel(d);else if(d.IsPump || d.Kind==DeviceKind.VoltageRegulator)configButtons[2].text=grid.PumpModeLabel(d);else if(d.Kind==DeviceKind.Refinery)configButtons[2].text="Feed: "+EntropySimulation.RefineryRecipeName(d.Recipe);}}else{var program=grid.SelectedLogic;logicStatus.text=program!=null && !string.IsNullOrEmpty(program.Error)?"ERROR: "+program.Error:"0.5 s cycle. Apply saves changes; stopped logic retains its last outputs.";}}
        CaptureCommittedStatistics();
        RefreshHudReadings(w);
        RefreshGuide();
        if(grid.PerformancePanel)
        {
            inspector.text = "PERFORMANCE\n"+grid.RenderFramesPerSecond.ToString("0")+" FPS / "+grid.PlaybackReadout+committedBudget+
                "\n"+grid.SimulationWorkStatus+
                "\n\nLAST 1.5 S OF SIMULATION WORK\n"+w.PerformanceSummary+
                "\n\nTIMESTEPS\nWorld: "+w.LastSimulationStep.ToString("G4")+" s • "+w.LastStepLimit+
                "\nPowered machines and electricity: "+w.LastDeviceInterval.ToString("G4")+" s"+
                "\nPassive machines: ≤"+w.LastPassiveInterval.ToString("G4")+" s"+
                "\nAmmonia and carbonate: "+EntropySimulation.ChemistryPeriod.ToString("G4")+" s per cell (staggered)"+
                (w.LocalGasTimesteps?"\nShortest gas interval: "+w.LastGasShortestInterval.ToString("G4")+" s • "+w.LastGasIntervalLimit:"")+
                "\n\nPRESSURE AND GAS\nPressure: "+w.LastPressureBackend+" | CPU iterations: "+w.PressureIterations+
                "\nGPU iterations: "+w.LastGpuIterations+" / "+w.LastGpuMilliseconds.ToString("0.0")+" ms elapsed"+
                "\n"+grid.PressureStatus+"\nCompleted steps: "+w.CompletedSteps+
                "\nGas regions: "+w.LastGasComponents+" | active faces: "+w.LastGasActiveFaces+
                "\nFace updates last step: "+w.LastGasFaceUpdates+" | max per face: "+w.LastGasSubsteps;
        }
        else inspector.text=inspection;
        if(w.Fault!=null){UpdateNotice(w.Fault);return;}
        RefreshCrewControls(w);
        var person=grid.GearTarget;
        bool canManageJobs = !grid.ColonyPanel && !grid.PerformancePanel;
        bool hasPriorityTargets = canManageJobs && grid.HasPriorityTargets;
        bool hasGearTarget = canManageJobs && !hasPriorityTargets && grid.Brush != SandboxBrush.SelectJobs &&
            person != null && person.Condition != ColonistCondition.Dead;
        priorityDown.transform.parent.gameObject.SetActive(hasPriorityTargets);
        priorityUp.transform.parent.gameObject.SetActive(hasPriorityTargets);
        winterGear.transform.parent.gameObject.SetActive(hasGearTarget);
        maskGear.transform.parent.gameObject.SetActive(hasGearTarget);
        suitGear.transform.parent.gameObject.SetActive(hasGearTarget);
        chooseGear.transform.parent.gameObject.SetActive(hasGearTarget && person.Suit==null);
        fillGear.transform.parent.gameObject.SetActive(hasGearTarget && person.Suit==null);
        bool canRecoverPlastic=!hasGearTarget && !hasPriorityTargets && !grid.PerformancePanel &&
            !grid.ColonyPanel && grid.HasPinnedPlasticDeposit;
        recoverPlastic.transform.parent.gameObject.SetActive(canRecoverPlastic);
        bool editingDelivery=RefreshDeliveryEditor(hasPriorityTargets?grid.PriorityTarget:null);
        inspectViewport.offsetMax=new Vector2(-12,editingDelivery || hasGearTarget?-156:hasPriorityTargets || canRecoverPlastic?-118:-83);
        if(hasGearTarget)
        {
            suitGear.text=person.Suit!=null?"Return gear":"Don gear";
            winterGear.text=person.WinterClothing?"Remove winter gear":"Equip winter gear";
            maskGear.text=person.BreathingMask?"Remove mask":"Equip mask";
        }
        inspectContent.sizeDelta=new Vector2(-8,Mathf.Max(inspectViewport.rect.height,inspector.preferredHeight+20));
        if(scalePanel.gameObject.activeSelf && grid.Overlay!=editedScaleOverlay)scalePanel.gameObject.SetActive(false);
        UpdateNotice(grid.Message);
        RefreshSelection();
    }
    private void UpdateNotice(string message)
    {
        notice.text = message ?? "";
        noticeRect.gameObject.SetActive(!string.IsNullOrEmpty(message));
    }

    private RectTransform Rect(string name, Transform parent)
    {
        RectTransform r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        r.SetParent(parent, false); r.localScale = Vector3.one; return r;
    }
    private RectTransform StretchPanel(string name, Transform parent, float ax0, float ay0, float ax1, float ay1,
        float left, float bottom, float right, float top, bool background = true)
    {
        RectTransform r = Rect(name, parent); r.anchorMin = new Vector2(ax0, ay0); r.anchorMax = new Vector2(ax1, ay1);
        r.offsetMin = new Vector2(left, bottom); r.offsetMax = new Vector2(right, top);
        if (background)
        {
            var surface=r.gameObject.AddComponent<Image>();
            surface.color=Panel;
            if(name!="Command bar")FinishSurface(surface,true);
        }
        return r;
    }
    private RectTransform Positioned(string name, Transform parent, float x, float y, float width, float height)
    {
        RectTransform r = Rect(name, parent); r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(0, 1);
        r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(width, height); return r;
    }
    private void StyleText(TextMeshProUGUI t, float size)
    {
        t.font = font; t.fontSize = size; t.color = Ink; t.raycastTarget = false;
        t.enableWordWrapping = true; t.richText = false;
    }
    private TextMeshProUGUI Text(string value, Transform parent, float x, float y, float width, float height, float size)
    {
        TextMeshProUGUI t = Positioned(value.Length > 0 ? value : "Label", parent, x, y, width, height).gameObject.AddComponent<TextMeshProUGUI>();
        StyleText(t, size); t.text = value; return t;
    }
    private TextMeshProUGUI MakeButton(string label, Transform parent, float x, float y, float width, Action action)
    {
        RectTransform r = Positioned(label, parent, x, y, width, 31);
        Image image = r.gameObject.AddComponent<Image>(); image.color = ButtonColour; FinishSurface(image,false);
        Button b = r.gameObject.AddComponent<Button>(); b.targetGraphic = image;
        ColorBlock colours = b.colors; colours.normalColor = Color.white; colours.highlightedColor = new Color(1.29f, 1.32f, 1.34f);
        colours.pressedColor = new Color(0.7f, 0.85f, 0.9f); colours.selectedColor = Color.white; b.colors = colours;
        Navigation navigation = b.navigation; navigation.mode = Navigation.Mode.None; b.navigation = navigation;
        b.onClick.AddListener(() => { HideTooltip(); action(); if (UnityEngine.EventSystems.EventSystem.current != null)
            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null); });
        TextMeshProUGUI text = Text(label, r, 2, 1, width - 4, 29, 14);
        text.alignment = TextAlignmentOptions.Center;
        text.enableAutoSizing = true;
        text.fontSizeMin = 10;
        text.fontSizeMax = 14;
        text.overflowMode = TextOverflowModes.Ellipsis;
        return text;
    }
}
