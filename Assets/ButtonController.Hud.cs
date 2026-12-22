using System;
using System.Collections.Generic;
using EntropyIncluded;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public partial class ButtonController
{
    private const int DrawerWidth = 864;
    private const int DrawerBottom = 70;
    private const int DrawerHeight = 292;
    private const int JobsCategory = 4;
    private const int TestingCategory = 5;
    private static readonly Color Muted = new Color(.655f, .747f, .817f);
    private static readonly Color Accent = new Color(.343f, .929f, .831f);
    private static readonly Color Amber = new Color(1f, .73f, .34f);

    private static readonly string[] ViewNames = { "Materials", "Temperature", "Pressure", "Flow", "Gas mix", "Pipes", "Electricity" };
    private static readonly string[] ViewHelp = {
        "Read terrain, water and breathable air.",
        "Show heat across tiles and equipment.",
        "Compare room and pipe pressure.",
        "See which way gas travels and how fast.",
        "See the gases that make up the atmosphere.",
        "Trace gas and liquid lines. Select a pipe to inspect it.",
        "Inspect voltage, current and electrical demand."
    };
    private static readonly string[] ViewIcons = { "layers", "temperature", "pressure", "flow", "gas", "pipe", "power" };
    private readonly List<Image> categoryImages = new List<Image>();
    private readonly Dictionary<string, Sprite> hudIcons = new Dictionary<string, Sprite>();
    private readonly List<Texture2D> hudTextures = new List<Texture2D>();
    private RectTransform drawer, drawerFooter, speedMenu, worldMenu, viewKey, tooltip, toolSummary, noticeRect;
    private int[] categoryFooters;
    private GameObject currentControl, rangeControl, curveBar, toolOptionsControl, compositionKey;
    private Image buildTabImage, jobsTabImage, alarmImage, pauseIcon;
    private readonly Image[] viewGlyphs = new Image[ViewNames.Length];
    private TextMeshProUGUI speedReadout, viewTitle, scaleLeft, scaleRight, voltageColour, currentColour;
    private TextMeshProUGUI inspectorHeading, equipmentHeading, tipTitle, tipBody, toolName, warningCountLabel, statusRoom;
    private TextMeshProUGUI settingTab, crewButton, performanceButton, queueButton;
    private RectTransform inspectionPanel, tipTarget;
    private string tipName, tipDescription;
    private float tipTime;
    private int category;
    private string roomReadout = "";
    private readonly Vector3[] tipCorners = new Vector3[4];

    private static readonly Color Divider=new Color(.198f,.276f,.342f);
    private readonly Image[] viewMarkers=new Image[ViewNames.Length];
    private readonly List<Image> categoryMarkers=new List<Image>();
    private TextMeshProUGUI runState,inspectorState,gasLocation,drawerHint;
    private readonly RectTransform[] gasBars=new RectTransform[PhysicsData.GasCount];
    private readonly TextMeshProUGUI[] gasValues=new TextMeshProUGUI[PhysicsData.GasCount];
    private Image runPlate;
    private RectTransform doseControls;
    private TMP_InputField doseInput;
    private TextMeshProUGUI doseHint;
    private readonly List<TextMeshProUGUI> dosePresets=new List<TextMeshProUGUI>();
    private static readonly int[] doses={100,1000,10000,100000};

    // Two small, shared nine-slices keep borders and corners crisp on resizable panels.
    private void FinishSurface(Image image,bool panel)
    {
        string key=panel?"panel-bg":"control-bg";
        if(!hudIcons.TryGetValue(key,out Sprite sprite))
        {
            const int width=32;
            float radius=panel?9:5;
            var pixels=new Color[width*width];
            for(int y=0;y<width;y++)
            for(int x=0;x<width;x++)
            {
                float dx=Math.Max(0,radius-Math.Min(x+.5f,width-x-.5f));
                float dy=Math.Max(0,radius-Math.Min(y+.5f,width-y-.5f));
                float depth=radius-(float)Math.Sqrt(dx*dx+dy*dy);
                float rim=Mathf.Clamp01(1.55f-depth);
                float value=(panel?.795f:.825f)+rim*.175f;
                if(y==0)value*=.72f;
                pixels[y*width+x]=new Color(value,value,value,Mathf.Clamp01(depth+.5f));
            }
            var texture=new Texture2D(width,width,TextureFormat.RGBA32,false,false);
            texture.filterMode=FilterMode.Bilinear;texture.wrapMode=TextureWrapMode.Clamp;
            texture.SetPixels(pixels);texture.Apply(false,false);hudTextures.Add(texture);
            sprite=Sprite.Create(texture,new Rect(0,0,width,width),new Vector2(.5f,.5f),100,0,
                SpriteMeshType.FullRect,new Vector4(11,11,11,11));
            hudIcons.Add(key,sprite);
        }
        image.sprite=sprite;
        image.type=Image.Type.Sliced;
    }

    private Image Rule(Transform parent,float x,float y,float w,float h,Color tint)
    {
        var rule=Positioned("Detail",parent,x,y,w,h).gameObject.AddComponent<Image>();
        rule.raycastTarget=false;rule.color=tint;return rule;
    }

    private void InitializeHeader()
    {
        var top = StretchPanel("Command bar", root, 0, 1, 1, 1, 0, -52, 0, 0);
        PutIcon(top,"Strata",HudIcon("strata"),14,12,28,28,Accent);
        var title = Text("ENTROPY INCLUDED", top, 48, 16, 163, 24, 15);
        title.fontStyle = FontStyles.Bold;
        title.enableWordWrapping=false;title.enableAutoSizing=true;
        title.fontSizeMin=12;title.fontSizeMax=15;
        Rule(top,255,12,1,28,Divider);
        Rule(top,451,12,1,28,Divider);
        var revision = Text("r143", top, 216, 18, 36, 20, 12);
        revision.color = Muted;
        var pause = IconControl("Run or pause", "play", top, 268, 7, 42, 38, grid.TogglePause, "Start or pause the simulation.  [Space]");
        runControl=pause.GetComponent<Image>();
        pauseIcon = pause.GetChild(1).GetComponent<Image>();
        IconControl("Step", "step", top, 314, 7, 42, 38, grid.Step, "Advance one simulation step.  [.]");
        speedReadout = MakeButton("1×", top, 361, 10, 77, () => ToggleHudMenu(speedMenu));
        Tip((RectTransform)speedReadout.transform.parent, "Simulation speed", "Choose a playback speed.");
        runPlate=Rule(top,467,13,88,26,Selected);
        FinishSurface(runPlate,false);
        runState=Text("",top,467,13,88,26,11);
        runState.alignment=TextAlignmentOptions.Center;
        runState.fontStyle=FontStyles.Bold;
        status = Text("", top, 569, 12, 235, 28, 16);
        status.alignment = TextAlignmentOptions.MidlineLeft;
        status.enableWordWrapping = false;
        status.overflowMode = TextOverflowModes.Ellipsis;

        var right = StretchPanel("Colony status controls", top, 1, 0, 1, 1, -620, 0, 0, 0, false);
        guideToggle=MakeButton("Tutorial",right,0,10,85,ToggleGuide);
        Tip((RectTransform)guideToggle.transform.parent,"Field guide","Open or hide the tutorial. The guide remembers your page.");
        statusRoom = Text("", right, 90, 12, 252, 28, 15);
        statusRoom.alignment = TextAlignmentOptions.MidlineRight;
        statusRoom.enableWordWrapping = false;
        statusRoom.overflowMode = TextOverflowModes.Ellipsis;
        var roomHit = Positioned("Crew environment", right, 90, 5, 257, 42).gameObject.AddComponent<Image>();
        roomHit.color = new Color(0, 0, 0, 0);
        Tip((RectTransform)roomHit.transform, "Crew environment", "Lowest oxygen partial pressure among the living crew, and air temperature at that colonist.");
        crewButton = MakeButton("Crew", right, 354, 10, 86, () => { HideBuilding(); grid.ToggleColonyPanel(); ResetInspectionScroll(); RefreshSelection(); });
        Tip((RectTransform)crewButton.transform.parent, "Crew and jobs", "Open the crew roster and the construction queue.");
        var alerts = IconControl("Alerts", "bell", right, 449, 7, 66, 38, OpenAlertSettings, "Configure colony warnings or reopen an active alert.");
        alarmImage = alerts.GetComponent<Image>();
        warningCountLabel = Text("", alerts, 40, 6, 20, 26, 13);
        warningCountLabel.alignment = TextAlignmentOptions.Center;
        IconControl("World menu", "menu", right, 524, 7, 79, 38, () => ToggleHudMenu(worldMenu), "Save, load, camera views, simulation diagnostics and testing tools.");

        speedMenu = StretchPanel("Simulation speeds", root, 0, 1, 0, 1, 356, -183, 562, -59);
        float[] speeds = { .25f, .5f, 1, 2, 4, 10 };
        for (int i = 0; i < speeds.Length; i++)
        {
            float speed = speeds[i];
            var label = MakeButton(speed.ToString("0.##") + "×", speedMenu, 9 + i % 2 * 95, 9 + i / 2 * 36, 92,
                () => { grid.SetSpeed(speed); speedMenu.gameObject.SetActive(false); RefreshSelection(); });
            speedImages.Add(speed, label.transform.parent.GetComponent<Image>());
        }
        speedMenu.gameObject.SetActive(false);

        worldMenu = StretchPanel("World menu", root, 1, 1, 1, 1, -260, -390, -12, -59);
        MenuAction("Save game…", 12, grid.Save, "Name a new save or update an existing one.  [Ctrl+S]");
        MenuAction("Main menu / Load game", 47, grid.Load, "Load a save, start a new colony or read the FAQ.  [Ctrl+L]");
        MenuAction("World overview", 82, grid.FitCamera, "Fit the map to the screen.  [Home]");
        MenuAction("Focus starter pocket", 117, grid.FocusStarter);
        performanceButton = MenuAction("Performance", 152, () => { HideBuilding(); grid.TogglePerformance(); ResetInspectionScroll(); });
        blendLabel = MenuAction("Visual blending", 187, grid.ToggleSmoothDisplay);
        gpuLabel = MenuAction("Pressure solver", 222, grid.CyclePressureExecution);
        testingLabel = MenuAction("Switch to testing mode", 257, grid.ToggleTestingMode, "Testing tools edit the map instantly. Play mode queues colonist jobs.");
        var reset = MenuAction("Reset world…", 292, grid.ResetWorld);
        reset.color = Amber;
        worldMenu.gameObject.SetActive(false);
    }

    private TextMeshProUGUI MenuAction(string title, float y, Action action, string help = null)
    {
        var label = MakeButton(title, worldMenu, 10, y, 228, () => { worldMenu.gameObject.SetActive(false); action(); RefreshSelection(); });
        if (help != null) Tip((RectTransform)label.transform.parent, title, help);
        return label;
    }

    private void ToggleHudMenu(RectTransform menu)
    {
        bool show = !menu.gameObject.activeSelf;
        speedMenu.gameObject.SetActive(false);
        worldMenu.gameObject.SetActive(false);
        menu.gameObject.SetActive(show);
        if (show) menu.SetAsLastSibling();
    }

    private void OpenAlertSettings()
    {
        if (!string.IsNullOrEmpty(grid.World.PendingAlert))
        {
            ShowAlarm(grid.World.PendingAlert);
            return;
        }
        co2AlertMessage.text = grid.World.Alerts.CO2Message;
        heatAlertMessage.text = grid.World.Alerts.TemperatureMessage;
        alertPanel.SetAsLastSibling();
        alertPanel.gameObject.SetActive(true);
    }

    private void InitializeViews()
    {
        var rail = StretchPanel("View rail", root, 0, 1, 0, 1, 12, -426, 72, -64);
        var railLabel = Text("VIEWS", rail, 0, 8, 60, 20, 10);
        railLabel.alignment = TextAlignmentOptions.Center;
        railLabel.color = Muted;
        for (int i = 0; i < ViewNames.Length; i++)
        {
            var overlay = (SandboxOverlay)i;
            var control = IconControl(ViewNames[i], ViewIcons[i], rail, 9, 26 + 47*i, 43, 42, () =>
            {
                scalePanel.gameObject.SetActive(false);
                grid.SetOverlay(overlay);
            }, ViewHelp[i] + "  [" + (i + 1) + "]");
            overlayImages.Add(overlay, control.GetComponent<Image>());
            viewGlyphs[i] = control.GetChild(1).GetComponent<Image>();
            viewMarkers[i]=Rule(rail,3,35+47*i,3,24,Accent);
            var key=Text((i+1).ToString(),control,4,2,10,12,9);
            key.color=Muted;
        }
        viewKey = StretchPanel("Overlay legend", root, 0, 1, 0, 1, 82, -224, 350, -64);
        Rule(viewKey,13,12,3,16,Accent);
        viewTitle = Text("", viewKey, 24, 9, 230, 24, 16);
        viewTitle.fontStyle = FontStyles.Bold;
        curveBar = Positioned("Scale gradient", viewKey, 13, 39, 242, 7).gameObject;
        var gradient = curveBar.AddComponent<RawImage>();
        gradient.raycastTarget = false;
        var texture = new Texture2D(64, 1, TextureFormat.RGBA32, false, false);
        var colours = new Color[64];
        for (int i = 0; i < colours.Length; i++) colours[i] = Color.HSVToRGB(.66f*(1-i/63f), .85f, 1);
        texture.SetPixels(colours);
        texture.Apply(false, false);
        hudTextures.Add(texture);
        gradient.texture = texture;
        scaleLeft = Text("", viewKey, 13, 49, 113, 19, 12);
        scaleRight = Text("", viewKey, 142, 49, 113, 19, 12);
        scaleRight.alignment = TextAlignmentOptions.TopRight;
        legend = Text("", viewKey, 13, 73, 242, 52, 12.5f);
        legend.color = Muted;
        currentControl = Positioned("Electrical colour", viewKey, 13, 108, 244, 30).gameObject;
        voltageColour = MakeButton("Voltage", currentControl.transform, 0, 0, 117, () => SelectElectricalColour(false));
        currentColour = MakeButton("Current", currentControl.transform, 125, 0, 117, () => SelectElectricalColour(true));
        var range = Positioned("Overlay scale controls", viewKey, 13, 145, 244, 31);
        scaleLabel = MakeButton("Fixed scale", range, 0, 0, 139, () => { grid.ToggleScale(); RefreshViewLegend(); });
        MakeButton("Range…", range, 147, 0, 95, ShowScalePanel);
        rangeControl = range.gameObject;
        var composition = Positioned("Fluid colour key",viewKey,13,36,242,186);
        compositionKey=composition.gameObject;
        string[] species={"Oxygen","Hydrogen","Nitrogen","CO2","Water vapour","Ammonia"};
        gasLocation=Text("",composition,102,-28,139,22,12);
        gasLocation.color=Muted;gasLocation.alignment=TextAlignmentOptions.MidlineRight;
        for(int i=0;i<species.Length;i++)
        {
            int y=i*23;
            var colour=i==3?GridManager.CO2Tint:i==5?GridManager.AmmoniaTint:GridManager.GasColours[i];
            Rule(composition,0,y+5,9,9,colour);
            Text(species[i],composition,16,y,92,21,13);
            Rule(composition,109,y+7,60,5,Divider);
            gasBars[i]=(RectTransform)Rule(composition,109,y+7,0,5,colour).transform;
            gasValues[i]=Text("",composition,169,y-2,73,22,12.5f);
            gasValues[i].alignment=TextAlignmentOptions.MidlineRight;
        }
        Rule(composition,0,140,242,1,Divider);
        Text("CO2 and ammonia tints are amplified to reveal traces.",composition,0,148,241,37,12).color=Muted;
    }

    private void RefreshGasKey()
    {
        if(grid.World==null || grid.World.IsBusy)return;
        var cell=grid.InspectionCell(out int x,out int y);
        double total=cell?.GasMoles??0;
        gasLocation.text=cell==null?"Point at a tile":(grid.InspectionPinned?"Pinned  ":"Tile  ")+x+", "+y;
        for(int i=0;i<gasBars.Length;i++)
        {
            double fraction=total>1e-15?cell.Moles[i]/total:0;
            gasBars[i].sizeDelta=new Vector2(60*(float)fraction,5);
            gasValues[i].text=total<=1e-15?"—":fraction>0 && fraction<.001?
                (fraction<.000001?"<1 ppm":(fraction*1e6).ToString("0")+" ppm"):(fraction*100).ToString("0.##")+"%";
        }
    }

    private void SelectElectricalColour(bool byCurrent)
    {
        if (grid.ElectricalByCurrent != byCurrent) grid.ToggleElectricalColour();
        RefreshViewLegend();
        if (scalePanel.gameObject.activeSelf) RefreshScalePanelControls();
    }

    private void RefreshViewLegend()
    {
        var overlay = grid.Overlay;
        bool scale = grid.HasOverlayScale;
        bool electricity = overlay == SandboxOverlay.Electricity;
        viewTitle.text = ViewNames[(int)overlay];
        for (int i = 0; i < viewGlyphs.Length; i++)
            {
                bool active=i==(int)overlay;
                viewMarkers[i].gameObject.SetActive(active);
                viewGlyphs[i].color=active?Accent:Muted;
            }
        curveBar.SetActive(scale);
        scaleLeft.gameObject.SetActive(scale);
        scaleRight.gameObject.SetActive(scale);
        currentControl.SetActive(electricity);
        compositionKey.SetActive(overlay == SandboxOverlay.Composition);
        if(overlay==SandboxOverlay.Composition)RefreshGasKey();
        rangeControl.SetActive(scale);
        float keyX=GuideOpen?446:82;
        viewKey.offsetMax=new Vector2(keyX+268,-64);
        viewKey.offsetMin = new Vector2(keyX, electricity ? -264 : scale ? -214 :
            overlay==SandboxOverlay.Composition ? -293 : overlay==SandboxOverlay.Materials ? -159 : -144);
        ((RectTransform)rangeControl.transform).anchoredPosition = new Vector2(13, electricity ? -121 : -83);
        ((RectTransform)currentControl.transform).anchoredPosition = new Vector2(13, -84);
        ((RectTransform)legend.transform).anchoredPosition = new Vector2(13, electricity ? -155 : scale ? -118 : -35);
        legend.text = "";
        if (scale)
        {
            double low = grid.ScaleMin, high = grid.ScaleMax;
            string unit = "m/s";
            if (electricity)
            {
                low = 0;
                high = grid.ElectricalByCurrent ? grid.DisplayCurrentLimit : grid.DisplayVoltageLimit;
                unit = grid.ElectricalByCurrent ? "A" : "V";
                legend.text = "Arrows show current · ✓ Running\n↓ Power starved · ! Overvoltage";
                SetSelected(voltageColour, !grid.ElectricalByCurrent);
                SetSelected(currentColour, grid.ElectricalByCurrent);
            }
            else if (overlay == SandboxOverlay.Temperature) { low -= 273.15; high -= 273.15; unit = "°C"; }
            else if (overlay == SandboxOverlay.Pressure) { low /= 1000; high /= 1000; unit = "kPa"; }
            scaleLeft.text = $"{low:G3} {unit}";
            scaleRight.text = $"{high:G3} {unit}";
            scaleLabel.text = electricity ? grid.ElectricalAuto ? "Auto scale" : "Fixed scale" :
                grid.HasCustomScale ? "Custom scale" : grid.LivableScale && overlay == SandboxOverlay.Temperature ? "Livable scale" :
                grid.AutomaticScale ? "Auto scale" : "Fixed scale";
            if (!electricity)
                legend.text = overlay == SandboxOverlay.Pressure ? "Room and pipe pressure" :
                    grid.ScaleLogarithmic ? "Logarithmic scale" : "";
            return;
        }
        if (overlay == SandboxOverlay.Materials)
            legend.text = "Air: cyan breathable · grey inert\nAmber toxic · dark vacuum\nWater: green with dissolved nitrogen";
        else if (overlay == SandboxOverlay.Pipes)
            legend.text = "Gas: grey · Liquid: dark blue\nSelect a pipe to inspect it";
    }

    private void InitializeDock()
    {
        var dock = StretchPanel("Action dock", root, 0, 0, 0, 0, 12, 12, 476, 62);
        AddDockBrush(SandboxBrush.Inspect, "Inspect", "inspect", 6, "Click to pin details. Drag to pan.  [C]");
        AddDockBrush(SandboxBrush.MineJob, "Mine", "mine", 94, "Drag a rectangle to queue mining or select equipment to pack.");
        AddDockToggle("Build", "build", 182, ToggleBuildDrawer, out buildTabImage);
        AddDockToggle("Jobs", "jobs", 270, ToggleJobsDrawer, out jobsTabImage);
        IconControl("Undo", "undo", dock, 365, 6, 42, 38, grid.Undo, "Undo the last world edit.  [Ctrl+Z]");
        IconControl("Redo", "redo", dock, 412, 6, 42, 38, grid.Redo, "Redo a world edit.  [Ctrl+Y]");

        void AddDockBrush(SandboxBrush brush, string label, string icon, float x, string help)
        {
            var control = IconControl(label, icon, dock, x, 6, 83, 38, () => { CloseDrawer(); grid.SetBrush(brush); }, help, label);
            brushImages.Add(brush, control.GetComponent<Image>());
        }
        void AddDockToggle(string label, string icon, float x, Action action, out Image image)
        {
            var control = IconControl(label, icon, dock, x, 6, 83, 38, action, label == "Build" ?
                "Open construction tools and material costs." : "Select, cancel or recycle jobs and view the work queue.", label);
            image = control.GetComponent<Image>();
        }

        Rule(dock,358,13,1,24,Divider);
        toolSummary = StretchPanel("Active tool", root, 0, 0, 0, 0, 486, 12, 938, 62);
        Rule(toolSummary,7,10,3,30,Accent);
        toolName = Text("", toolSummary, 17, 5, 426, 19, 14);
        toolName.fontStyle = FontStyles.Bold;toolName.color=Accent;
        toolName.enableWordWrapping = false;
        toolName.overflowMode = TextOverflowModes.Ellipsis;
        brushInfo = Text("", toolSummary, 17, 25, 426, 20, 12);
        brushInfo.color = Muted;
        brushInfo.enableWordWrapping = false;
        brushInfo.overflowMode = TextOverflowModes.Ellipsis;

        InitializeDoseControls();
        collectControls=Positioned("Collection mode",toolSummary,15,0,430,50);
        Text("Collect water",collectControls,0,14,124,24,15);
        onceButton=MakeButton("One trip",collectControls,130,10,140,()=>{grid.CollectOnce=true;RefreshSelection();});
        drainButton=MakeButton("Drain tile",collectControls,277,10,143,()=>{grid.CollectOnce=false;RefreshSelection();});
        Tip((RectTransform)onceButton.transform.parent,"One trip","Take up to 200 L per tile and stop.");
        Tip((RectTransform)drainButton.transform.parent,"Drain tile","Keep returning until the tile is dry. A continuous source can keep the job running.");
        drawer = StretchPanel("Construction drawer", root, 0, 0, 0, 0, 74, DrawerBottom, 74 + DrawerWidth, DrawerBottom + DrawerHeight);
    }

    private readonly Dictionary<SandboxBrush, int> toolCategories = new Dictionary<SandboxBrush, int>();
    private readonly Dictionary<SandboxBrush, string> toolNames = new Dictionary<SandboxBrush, string>();

    private RectTransform collectControls;
    private TextMeshProUGUI onceButton,drainButton;
    private RectTransform deliveryEditor;
    private TMP_InputField editAmount;
    private TextMeshProUGUI editUnit,cycleDelivery,doseTitle;
    private ColonyJob editingOrder;
    private int editingUnits;
    private bool waterDose;
    private string waterText="200",carbonateText="0.1";

    private void InitializeDeliveryEditor(RectTransform side)
    {
        deliveryEditor=Positioned("Delivery amount",side,10,115,302,33);
        editAmount=LogicInput("Amount",deliveryEditor,0,32,false,82);
        editAmount.characterLimit=9;
        editUnit=Text("",deliveryEditor,88,6,24,22,14);
        MakeButton("Apply",deliveryEditor,112,0,74,()=>
            grid.EditDelivery(editingOrder,GridManager.ParseDeliveryUnits(editAmount.text)));
        cycleDelivery=MakeButton("Next",deliveryEditor,193,0,100,()=>
        {
            grid.CycleDelivery();
            RefreshDeliveryEditor(grid.PriorityTarget);
        });
        Tip((RectTransform)cycleDelivery.transform.parent,"Next delivery","Cycle between orders on this tile. Apply any edits before switching.");
        Tip((RectTransform)editAmount.transform,"Delivery amount","Enter 0.001 to 200 and click Apply. A short load completes the order. With no stock the crew will wait.");
        deliveryEditor.gameObject.SetActive(false);
    }

    private bool RefreshDeliveryEditor(ColonyJob job)
    {
        bool visible=job?.IsDelivery==true;
        deliveryEditor.gameObject.SetActive(visible);
        if(!visible){editingOrder=null;return false;}
        if(editingOrder!=job || editingUnits!=job.DeliveryUnits)
        {
            editingOrder=job;editingUnits=job.DeliveryUnits;
            editUnit.text=job.Kind==ColonyJobKind.DumpWater?"L":"kg";
            editAmount.text=(editingUnits*.001).ToString("0.###",System.Globalization.CultureInfo.InvariantCulture);
        }
        var stack=grid.DeliveriesAt(job);
        cycleDelivery.transform.parent.gameObject.SetActive(stack.Count>1);
        cycleDelivery.text="Next  "+(stack.IndexOf(job)+1)+" / "+stack.Count;
        return true;
    }

    private void InitializeDoseControls()
    {
        doseControls=Positioned("Delivery amount",toolSummary,15,0,430,50);
        doseTitle=Text("Carbonate",doseControls,0,6,101,20,14);
        doseTitle.fontStyle=FontStyles.Bold;
        doseHint=Text("kg per tile",doseControls,0,25,101,19,12);
        var field=Positioned("Mass per tile",doseControls,99,7,95,36);
        doseInput=LogicInput("Amount",field,0,36,false,95);
        doseInput.characterLimit=9;
        doseInput.text="0.1";
        doseInput.onValueChanged.AddListener(value=>
        {
            if(waterDose){waterText=value;grid.WaterMillilitres=GridManager.ParseDeliveryUnits(value);}
            else {carbonateText=value;grid.CarbonateGrams=GridManager.ParseDeliveryUnits(value);}
            RefreshDose();
        });
        Tip(field,"Amount per tile","Enter 0.001 to 200 L or kg. Each click adds an order. A short load completes the order.");
        for(int i=0;i<doses.Length;i++)
        {
            int grams=doses[i];
            string kg=(grams*.001).ToString("0.###",System.Globalization.CultureInfo.InvariantCulture);
            var preset=MakeButton(kg,doseControls,202+57*i,10,53,()=>doseInput.text=kg);
            dosePresets.Add(preset);
            Tip((RectTransform)preset.transform.parent,"Set "+kg,"Apply this amount to each new order.");
        }
        RefreshDose();
        doseControls.gameObject.SetActive(false);
    }

    private void RefreshDose()
    {
        int units=waterDose?grid.WaterMillilitres:grid.CarbonateGrams;
        doseTitle.text=waterDose?"Water":"Carbonate";
        doseHint.color=units>0?Muted:Amber;
        doseHint.text=units>0?(waterDose?"L per tile":"kg per tile"):"0.001–200";
        for(int i=0;i<dosePresets.Count;i++)SetSelected(dosePresets[i],units==doses[i]);
    }

    private void InitializeBuildDrawer()
    {
        SandboxBrush[][] tools = {
            new[] { SandboxBrush.WallJob, SandboxBrush.AluminiumJob, SandboxBrush.IronJob, SandboxBrush.InsulationJob,
                SandboxBrush.LadderJob, SandboxBrush.PlatformJob, SandboxBrush.StairsJob },
            new[] { SandboxBrush.WireJob, SandboxBrush.GasPipeJob, SandboxBrush.LiquidPipeJob, SandboxBrush.GasVentJob,
                SandboxBrush.LiquidVentJob, SandboxBrush.HatchJob, SandboxBrush.AirlockJob, SandboxBrush.AirMoverJob,
                SandboxBrush.MonitorJob, SandboxBrush.GasPumpJob, SandboxBrush.LiquidPumpJob, SandboxBrush.GasValve,
                SandboxBrush.WaterValve, SandboxBrush.RemoveGasPipeJob, SandboxBrush.RemoveLiquidPipeJob, SandboxBrush.RemoveWireJob },
            new[] { SandboxBrush.RTGJob, SandboxBrush.ScrubberJob, SandboxBrush.PeltierJob, SandboxBrush.BatteryJob,
                SandboxBrush.HeaterJob, SandboxBrush.DehumidifierJob, SandboxBrush.RefineryJob, SandboxBrush.ElectrolyserJob,
                SandboxBrush.FuelCellJob, SandboxBrush.VoltageRegulatorJob, SandboxBrush.GasCanisterJob, SandboxBrush.EmptyGasCanisterJob,
                SandboxBrush.FabricatorJob, SandboxBrush.ChipFabricatorJob },
            new[] { SandboxBrush.StorageJob, SandboxBrush.ToiletJob, SandboxBrush.AlgaePlanterJob, SandboxBrush.HaberBoschJob,
                SandboxBrush.AmmoniaCatalystJob, SandboxBrush.CollectWaterJob, SandboxBrush.DumpWaterJob, SandboxBrush.AddCarbonateJob, SandboxBrush.GearWorkstationJob, SandboxBrush.FillingStationJob,
                SandboxBrush.RescueRocketJob },
            new[] { SandboxBrush.SelectJobs, SandboxBrush.CancelJob, SandboxBrush.RecycleJob },
            new[] { SandboxBrush.RemoveEquipment, SandboxBrush.Water, SandboxBrush.Ice, SandboxBrush.AluminiumOre,
                SandboxBrush.IronOre, SandboxBrush.Air, SandboxBrush.Vacuum, SandboxBrush.Oxygen, SandboxBrush.Hydrogen,
                SandboxBrush.Nitrogen, SandboxBrush.CarbonDioxide, SandboxBrush.Steam, SandboxBrush.Warm, SandboxBrush.Cool,
                SandboxBrush.Thermostat, SandboxBrush.AmmoniumCarbonate }
        };
        string[][] labels = {
            new[] { "Rock wall", "Aluminium wall", "Iron wall", "Insulation", "Ladder", "Platform", "Stairs" },
            new[] { "Wire", "Gas pipe", "Liquid pipe", "Gas vent", "Liquid vent", "Hatch", "Airlock", "Fan", "Monitor",
                "Gas machine", "Liquid pump", "Gas inline valve", "Liquid inline valve", "Remove gas pipe", "Remove liquid pipe", "Remove wire" },
            new[] { "RTG", "CO2 scrubber", "Peltier", "Battery", "Space heater", "Dehumidifier", "Refinery", "Electrolyser",
                "Fuel cell", "Voltage regulator", "Deploy canister", "Empty canister", "Plastic reactor", "Microcontroller maker" },
            new[] { "Stasis storage", "Dry toilet", "Algae planter", "Ammonia reactor", "NH3 catalyst", "Collect water", "Dump stored water",
                "Add carbonate", "Gear workstation", "Filling station", "Rescue rocket" },
            new[] { "Select jobs", "Cancel orders", "Recycle machine" },
            new[] { "Remove equipment", "Water", "Ice", "Aluminium ore", "Iron ore", "Air", "Vacuum", "Oxygen", "Hydrogen",
                "Nitrogen", "CO2", "Steam", "Warm +10 K", "Cool −10 K", "Thermostat", "Carbonate" }
        };
        string[] categories = { "Structure", "Utilities", "Machines", "Life support", "Jobs", "Testing" };
        categoryFooters = new int[tools.Length];
        for (int g = 0; g < tools.Length; g++)
        {
            int tabIndex = g;
            categoryFooters[g] = g == JobsCategory ? 168 : 52 + 67*((tools[g].Length+5)/6);
            var panel = Positioned(categories[g] + " tools", drawer, 10, 47, DrawerWidth-20, 202);
            palettePanels.Add(panel.gameObject);
            for (int j = 0; j < tools[g].Length; j++)
            {
                toolCategories.Add(tools[g][j],g);
                AddBuildCard(tools[g][j], labels[g][j], panel, (j%6)*141, (j/6)*67);
            }
            var tab = MakeButton(categories[g], drawer, 10 + g*131, 8, 124, () => SelectCategory(tabIndex));
            categoryImages.Add(tab.transform.parent.GetComponent<Image>());
            categoryMarkers.Add(Rule(tab.transform.parent,12,28,100,2,Accent));
            if (g == TestingCategory) paletteTestingTab = tab.transform.parent.gameObject;
            if (g == JobsCategory)
                queueButton = MakeButton("Work queue", panel, 0, 82, 136, () =>
                {
                    HideBuilding();
                    grid.ToggleColonyPanel();
                    ResetInspectionScroll();
                    RefreshSelection();
                });
        }
        IconControl("Close drawer", "close", drawer, DrawerWidth-48, 8, 38, 31, CloseDrawer, "Collapse the tool drawer.");
        drawerFooter = Positioned("Tool controls", drawer, 0, DrawerHeight-39, DrawerWidth, 31);
        Rule(drawerFooter,12,-5,840,1,Divider);
        var options = IconControl("Tool options", "sliders", drawerFooter, 130, 0, 124, 31, ToggleSelectedOptions,
            "Choose materials, controls or equipment models.", "Options");
        toolOptionsControl = options.gameObject;
        jobSizeLabel = MakeButton("Brush: 1", drawerFooter, 10, 0, 112, grid.CycleBrushSize);
        jobRotateLabel = MakeButton("Rotate", drawerFooter, 267, 0, 205, grid.RotateGenerator);
        Tip((RectTransform)jobRotateLabel.transform.parent, "Rotate or reverse", "Change the direction of the selected tool.  [R]");
        drawerHint=Text("",drawerFooter,482,5,367,24,12.5f);
        drawerHint.color=Muted;drawerHint.alignment=TextAlignmentOptions.MidlineRight;
        var temp = Positioned("Placement temperature", drawerFooter, 480, 0, 372, 31);
        paletteTemperature = temp.gameObject;
        MakeButton("−10 K", temp, 0, 0, 90, () => grid.SetBrushTemperature(grid.BrushTemperature-10));
        MakeButton("+10 K", temp, 96, 0, 90, () => grid.SetBrushTemperature(grid.BrushTemperature+10));
        rotateLabel = Text("", temp, 197, 7, 170, 20, 13);
        SelectCategory(0);
        drawer.gameObject.SetActive(false);
    }

    private void AddBuildCard(SandboxBrush brush, string label, RectTransform panel, float x, float y)
    {
        toolNames.Add(brush, label);
        var caption = MakeButton(label, panel, x, y, 134, () =>
        {
            if (grid.Brush == brush && HasBuildOptions(brush)) { ToggleSelectedOptions(); return; }
            buildOptions.gameObject.SetActive(false);
            grid.SetBrush(brush);
        });
        var card = (RectTransform)caption.transform.parent;
        card.sizeDelta = new Vector2(134, 62);
        brushImages.Add(brush, card.GetComponent<Image>());
        var icon = grid.BuildMenuSprite(brush);
        var well=Rule(card,6,5,33,33,new Color(.067f,.105f,.143f));
        FinishSurface(well,false);
        var artwork=(RectTransform)(icon != null ? PutIcon(card, label + " sprite", icon, 9, 8, 27, 27, Color.white)
            : PutIcon(card, label + " symbol", HudIcon(brush == SandboxBrush.CancelJob || brush == SandboxBrush.RemoveEquipment ||
            brush == SandboxBrush.RemoveGasPipeJob || brush == SandboxBrush.RemoveLiquidPipeJob || brush == SandboxBrush.RemoveWireJob ?
            "close" : brush == SandboxBrush.SelectJobs ? "jobs" :
            brush==SandboxBrush.AddCarbonateJob || brush==SandboxBrush.AmmoniumCarbonate?"salt":"build"), 11, 10, 23, 23, Ink)).transform;
        var labelRect = (RectTransform)caption.transform;
        labelRect.anchoredPosition = new Vector2(44, -3);
        labelRect.sizeDelta = new Vector2(86, 36);
        caption.fontSize = 12.5f;
        caption.fontSizeMax=12.5f;
        caption.fontSizeMin=10;
        caption.enableAutoSizing=true;
        caption.alignment=TextAlignmentOptions.MidlineLeft;
        caption.fontStyle = FontStyles.Bold;
        caption.enableWordWrapping = true;
        caption.overflowMode = TextOverflowModes.Ellipsis;
        var costLabel = Text("", card, 7, 40, 121, 18, 11.5f);
        costLabel.alignment = TextAlignmentOptions.MidlineLeft;
        costLabel.enableWordWrapping=false;
        costLabel.color = Muted;
        costLabel.overflowMode = TextOverflowModes.Ellipsis;
        string lastCost=null;
        buildCostLabels.Add(() =>
        {
            if(!panel.gameObject.activeInHierarchy)return;
            string cost = grid.TestingMode && brush!=SandboxBrush.AddCarbonateJob ? "" : grid.BuildMenuCost(brush);
            if (lastCost != cost)
            {
                lastCost=cost;
                int split=cost.IndexOf(" + ",StringComparison.Ordinal);
                costLabel.text=split<0?cost:cost.Substring(0,split)+"  +"+(cost.Split('+').Length-1);
                bool plain=cost.Length==0;
                labelRect.anchoredPosition=new Vector2(44,plain?-13:-3);
                ((RectTransform)well.transform).anchoredPosition=new Vector2(6,plain?-15:-5);
                artwork.anchoredPosition=new Vector2(artwork.anchoredPosition.x,(icon!=null?-8:-10)-(plain?10:0));
            }
        });
        Tip(card, () => label, () =>
        {
            string cost = grid.TestingMode ? "" : grid.BuildMenuCost(brush);
            string hint = ToolHint(brush);
            return string.IsNullOrEmpty(cost) ? hint : cost + "\n" + hint;
        });
    }

    private void SelectCategory(int index)
    {
        category = index;
        for (int i = 0; i < palettePanels.Count; i++)
        {
            palettePanels[i].SetActive(i == index);
            categoryImages[i].color = i == index ? Selected : Panel;
            categoryMarkers[i].gameObject.SetActive(i==index);
        }
        paletteTemperature.SetActive(index == TestingCategory && grid.TestingMode);
        drawerHint.gameObject.SetActive(index!=TestingCategory);
        foreach(var update in buildCostLabels)update();
        float footerY = categoryFooters[index];
        float drawerTop = DrawerBottom+footerY+39;
        drawer.offsetMax = new Vector2(74+DrawerWidth, drawerTop);
        drawerFooter.anchoredPosition = new Vector2(0,-footerY);
        if (buildOptions != null)
        {
            buildOptions.offsetMin = new Vector2(74,drawerTop+8);
            buildOptions.offsetMax = new Vector2(804,drawerTop+184);
            buildOptions.gameObject.SetActive(false);
        }
        RefreshHudSelection();
    }

    private void ToggleBuildDrawer()
    {
        if (drawer.gameObject.activeSelf && category != JobsCategory) { CloseDrawer(); return; }
        drawer.gameObject.SetActive(true);
        if (toolCategories.TryGetValue(grid.Brush, out int index) && index != JobsCategory) SelectCategory(index);
        else if (category == JobsCategory) SelectCategory(0);
        RefreshSelection();
    }

    private void ToggleJobsDrawer()
    {
        if (drawer.gameObject.activeSelf && category == JobsCategory) { CloseDrawer(); return; }
        drawer.gameObject.SetActive(true);
        SelectCategory(JobsCategory);
        RefreshSelection();
    }

    private void CloseDrawer()
    {
        drawer.gameObject.SetActive(false);
        buildOptions.gameObject.SetActive(false);
        RefreshSelection();
    }

    private void ToggleSelectedOptions()
    {
        if (!HasBuildOptions(grid.Brush)) return;
        if (buildOptions.gameObject.activeSelf) buildOptions.gameObject.SetActive(false);
        else ShowBuildOptions(grid.Brush);
    }

    private string ToolHint(SandboxBrush brush)
    {
        switch (brush)
        {
            case SandboxBrush.MineJob: return "Drag a rectangle to queue mining.";
            case SandboxBrush.SelectJobs: return "Drag around queued jobs. Adjust priority with − or +.";
            case SandboxBrush.CancelJob: return "Drag around the orders to cancel.";
            case SandboxBrush.RecycleJob: return "Recover raw materials from equipment.";
            case SandboxBrush.WireJob: return "Cost per edge. Drag across tile edges to connect wire.";
            case SandboxBrush.GasPipeJob: case SandboxBrush.LiquidPipeJob:
                return "Cost per edge. Drag across tile edges to connect pipe.";
            case SandboxBrush.GasValve: case SandboxBrush.WaterValve:
                return "Place on a straight pipe. Press R to rotate.";
            case SandboxBrush.AirlockJob: return "Place on the lower edge of a two-tile doorway.";
            case SandboxBrush.GasPumpJob: case SandboxBrush.LiquidPumpJob: return "Press R to rotate. Open Options to select a model.";
            case SandboxBrush.GasCanisterJob: return "Deploy the packed oxygen canister from storage.";
            case SandboxBrush.EmptyGasCanisterJob: return "Build a new, empty gas canister.";
            case SandboxBrush.RemoveGasPipeJob: case SandboxBrush.RemoveLiquidPipeJob:
                return "Click to remove a pipe. Drag across borders to disconnect.";
            case SandboxBrush.RemoveWireJob: return "Click a border or drag across it to disconnect.";
            case SandboxBrush.CollectWaterJob: return "Mark wet tiles to collect water in batches of up to 200 L.";
            case SandboxBrush.AddCarbonateJob: return "Set kg per tile in the bottom bar. Click water to dose it or open space to drop crystals.";
            case SandboxBrush.FillingStationJob: return "Connect a gas pipe and select nearby crew to fill mask or suit cylinders.";
            case SandboxBrush.AmmoniaCatalystJob: return "Heat ammonia here to split it into nitrogen and hydrogen. Lower pressure favours splitting.";
            case SandboxBrush.DumpWaterJob: return "Set litres below. Click again to stack orders. Short loads are OK.";
            case SandboxBrush.RescueRocketJob: return "Choose a supported site open to the sky near the surface.";
            case SandboxBrush.AirMoverJob: return "Move a large volume of air across a tile edge.";
            case SandboxBrush.LadderJob: case SandboxBrush.PlatformJob: case SandboxBrush.StairsJob:
                return "Drag to designate construction.";
            default: return grid.TestingMode ? "Place on the map in testing mode." : "Place on the map to queue construction.";
        }
    }

    private void RefreshHudSelection()
    {
        if (drawer == null || toolOptionsControl == null) return;
        bool jobs = drawer.gameObject.activeSelf && category == JobsCategory;
        bool build = drawer.gameObject.activeSelf && !jobs;
        jobsTabImage.color = jobs ? Selected : ButtonColour;
        buildTabImage.color = build ? Selected : ButtonColour;
        bool hasOptions = HasBuildOptions(grid.Brush);
        toolOptionsControl.SetActive(hasOptions && toolCategories.TryGetValue(grid.Brush, out int toolCategory) && category == toolCategory);
        toolSummary.gameObject.SetActive(grid.Brush != SandboxBrush.Inspect);
        bool dosing=grid.Brush==SandboxBrush.AddCarbonateJob || grid.Brush==SandboxBrush.DumpWaterJob;
        if(dosing && waterDose!=(grid.Brush==SandboxBrush.DumpWaterJob))
        {
            waterDose=!waterDose;
            doseInput.text=waterDose?waterText:carbonateText;
            RefreshDose();
        }
        doseControls.gameObject.SetActive(dosing);
        drawerHint.text=jobs?"Drag a rectangle to select or cancel orders.":
            dosing && category==toolCategories[SandboxBrush.AddCarbonateJob]?"Choose an amount below. Click again to stack deliveries.":
            toolOptionsControl.activeSelf?"Click the selected tool again for options.":
            "Hover over a tool for its full recipe and controls.";
        bool collecting=grid.Brush==SandboxBrush.CollectWaterJob;
        collectControls.gameObject.SetActive(collecting);
        SetSelected(onceButton,grid.CollectOnce);SetSelected(drainButton,!grid.CollectOnce);
        brushInfo.gameObject.SetActive(!dosing && !collecting);
        toolName.gameObject.SetActive(!dosing && !collecting);
        toolName.text = grid.Brush == SandboxBrush.MineJob ? "Mine / pack" :
            toolNames.TryGetValue(grid.Brush, out var name) ? name : grid.Brush.ToString();
        string cost = grid.TestingMode ? "" : grid.BuildCost();
        brushInfo.text = cost.Length > 0 ? cost + "  ·  " + ToolHint(grid.Brush) : ToolHint(grid.Brush);
        if (hasOptions)
        {
            string configuration = SelectedToolConfiguration();
            if (configuration.Length > 0) toolName.text += "  ·  " + configuration;
        }
        SetSelected(crewButton, grid.ColonyPanel);
        SetSelected(queueButton, grid.ColonyPanel);
        SetSelected(performanceButton, grid.PerformancePanel);
        RefreshViewLegend();
    }

    private string SelectedToolConfiguration()
    {
        if (grid.Brush == SandboxBrush.WireJob)
        {
            string gauge = grid.WireBuildGauge == 0 ? "Light" : grid.WireBuildGauge == 1 ? "Medium" : "Heavy";
            string jacket = grid.WireBuildHighVoltage ? " · Transmission" : grid.WireBuildInsulated ? " · Insulated" : "";
            return gauge + " " + grid.WireBuildMaterial.ToString().ToLowerInvariant() + jacket;
        }
        if (grid.Brush == SandboxBrush.GasPipeJob || grid.Brush == SandboxBrush.LiquidPipeJob)
        {
            string material = grid.PipeBuildMaterial == SolidKind.Iron ? "Steel" :
                grid.PipeBuildMaterial == SolidKind.HeatResistantAlloy ? "Hot alloy" : grid.PipeBuildMaterial.ToString();
            return material + (grid.PipeBuildInsulated ? " · Insulated" : "");
        }
        if (grid.Brush == SandboxBrush.GasPumpJob) return GasPumpSpec.For(grid.GasPumpBuildModel).Name;
        if (grid.Brush == SandboxBrush.LiquidPumpJob) return grid.SmallLiquidPumpBuild ? "Circulation" : "Transfer";
        if (GridManager.HasControlOptions(grid.Brush)) return grid.ManualBuildFor(grid.Brush) ? "Manual" : "Programmable";
        return "";
    }

    private static void SetSelected(TextMeshProUGUI button, bool active)
    {
        button.transform.parent.GetComponent<Image>().color = active ? Selected : ButtonColour;
    }

    private static bool UsesRotation(SandboxBrush brush)
    {
        switch(brush)
        {
            case SandboxBrush.HatchJob: case SandboxBrush.StairsJob: case SandboxBrush.PeltierJob:
            case SandboxBrush.VoltageRegulatorJob: case SandboxBrush.GasPumpJob: case SandboxBrush.LiquidPumpJob:
            case SandboxBrush.FuelCellJob: case SandboxBrush.ElectrolyserJob: case SandboxBrush.Generator:
            case SandboxBrush.GasValve: case SandboxBrush.WaterValve:return true;
            default:return false;
        }
    }

    private void RefreshHudReadings(EntropySimulation world)
    {
        bool fault = world.Fault != null;
        pauseIcon.sprite = HudIcon(grid.isPaused ? "play" : "pause");
        pauseIcon.color = grid.isPaused ? Accent : Ink;
        speedReadout.text = grid.PlaybackSpeed.ToString("0.##") + "×";
        status.text = fault ? "Simulation stopped" : world.ExpeditionWon ? "Expedition complete" :
            committedStatus;
        bool stopped=fault || grid.isPaused;
        runState.text=fault?"STOPPED":grid.isPaused?"PAUSED":"RUNNING";
        runState.color=stopped?Amber:Accent;
        runPlate.color=stopped?new Color(.36f,.236f,.12f):new Color(.08f,.298f,.29f);
        status.color = fault ? Amber : Ink;
        statusRoom.text = roomReadout;
        int warningCount = world.PendingAlertLocations.Count;
        bool alert = !string.IsNullOrEmpty(world.PendingAlert);
        warningCountLabel.text = alert ? Math.Max(1, warningCount).ToString() : "";
        alarmImage.color = alert ? new Color(.33f, .21f, .095f) : ButtonColour;
        gpuLabel.text = "Pressure solver · " + grid.pressureExecution;
        blendLabel.text = grid.SmoothDisplay ? "Visual blending · On" : "Visual blending · Off";
        rotateLabel.text = $"Placement {grid.BrushTemperature-273.15:0.#} °C";
        int size=grid.BrushRadius*2+1;
        jobSizeLabel.text = $"Brush  {size} × {size}";
        jobRotateLabel.transform.parent.gameObject.SetActive(UsesRotation(grid.Brush));
        switch (grid.Brush)
        {
            case SandboxBrush.VoltageRegulatorJob: case SandboxBrush.PeltierJob: case SandboxBrush.GasPumpJob: case SandboxBrush.Generator:
            case SandboxBrush.GasValve: case SandboxBrush.WaterValve:
                jobRotateLabel.text=grid.HorizontalGenerator?"Horizontal  [R]":"Vertical  [R]";break;
            case SandboxBrush.LiquidPumpJob: jobRotateLabel.text = "Outlet " + grid.LiquidPumpBuildDirectionLabel; break;
            case SandboxBrush.StairsJob: jobRotateLabel.text = grid.HorizontalGenerator ? "Stairs up-left" : "Stairs up-right"; break;
            case SandboxBrush.ElectrolyserJob: case SandboxBrush.FuelCellJob:
                jobRotateLabel.text = grid.HorizontalGenerator ? "H2 bottom · O2 top" : "H2 left · O2 right"; break;
            case SandboxBrush.HatchJob: jobRotateLabel.text = grid.HorizontalGenerator ? "Hatch edge right" : "Hatch edge top"; break;
            default: jobRotateLabel.text = "Rotate / reverse"; break;
        }
        bool building = configPanel.gameObject.activeSelf && !grid.PerformancePanel && !grid.ColonyPanel;
        inspectionPanel.gameObject.SetActive(!building);
        bool persistent = grid.GearTarget != null || grid.PerformancePanel || grid.ColonyPanel || grid.HasPriorityTargets;
        inspectionPanel.offsetMin = new Vector2(-334, persistent ? 88 : 332);
        inspectorHeading.text = grid.PerformancePanel ? "Performance" : grid.ColonyPanel ? "Crew & jobs" :
            grid.GearTarget != null ? grid.GearTarget.Name : grid.Brush == SandboxBrush.SelectJobs ? "Selected jobs" : "Inspector";
        inspectorState.text=grid.PerformancePanel || grid.ColonyPanel || grid.HasPriorityTargets?"":
            grid.InspectionPinned?"PINNED":"LIVE";
        inspectorState.color=grid.InspectionPinned?Amber:Accent;
        if (building) RefreshEquipmentTabs();

    }

    private void RefreshEquipmentTabs()
    {
        equipmentHeading.text = grid.SelectedEquipmentTitle;
        bool detailed=logicTab || historyPanel.gameObject.activeSelf;
        float scale=detailed?1.15f:.8f;
        if(configPanel.localScale.x!=scale)configPanel.localScale=new Vector3(scale,scale,1);
        equipmentRecoverPlastic.transform.parent.gameObject.SetActive(
            !detailed && !portsPanel.gameObject.activeSelf && grid.HasPinnedPlasticDeposit);
        SetSelected(settingTab, !logicTab && !historyPanel.gameObject.activeSelf && !portsPanel.gameObject.activeSelf);
        int portCount=grid.SelectedDevice==null?0:EntropySimulation.MachinePortCount(grid.SelectedDevice.Kind);
        portsTab.transform.parent.gameObject.SetActive(portCount>0 && !grid.SelectedEquipmentBroken);
        SetSelected(portsTab,portsPanel.gameObject.activeSelf);
        SetSelected(logicTabButton, logicTab);
        SetSelected(historyButton, historyPanel.gameObject.activeSelf);
    }

    private RectTransform portsPanel;
    private TextMeshProUGUI portsTab;
    private readonly TextMeshProUGUI[] portNames = new TextMeshProUGUI[4];
    private readonly Image[] portSwatches = new Image[4];
    private readonly TextMeshProUGUI[,] portChoices = new TextMeshProUGUI[4,5];

    private void InitializePortSettings()
    {
        portsTab=MakeButton("Ports",configPanel,440,48,132,ShowPortSettings);
        portsPanel=Positioned("Machine ports",configPanel,20,94,555,360);
        Text("Choose a side for each port.",portsPanel,0,0,548,25,18);
        for(int role=0;role<4;role++)
        {
            int port=role;
            int y=42+role*49;
            portSwatches[role]=Positioned("Port colour",portsPanel,0,y+8,12,14).gameObject.AddComponent<Image>();
            portSwatches[role].raycastTarget=false;
            portNames[role]=Text("",portsPanel,19,y+5,140,25,16);
            for(int side=0;side<5;side++)
            {
                int direction=side;
                portChoices[role,side]=MakeButton(GridManager.MachinePortSideName(side),portsPanel,156+side*79,y,74,
                    ()=>{grid.ConfigureMachinePort(port,direction);RefreshPortSettings();});
            }
        }
        Text("Choosing an occupied side swaps the ports. Check the Pipes view to see the new connections.",
            portsPanel,0,254,548,55,15).color=Muted;
        portsPanel.gameObject.SetActive(false);
    }

    private void ShowPortSettings()
    {
        if(grid.SelectedDevice==null || EntropySimulation.MachinePortCount(grid.SelectedDevice.Kind)==0 ||
           grid.SelectedEquipmentBroken)return;
        buildingScroll.gameObject.SetActive(false);
        logicTab=false;
        logicPanel.gameObject.SetActive(false);
        logicReferencePanel.gameObject.SetActive(false);
        historyPanel.gameObject.SetActive(false);
        foreach(var control in configButtons)control.transform.parent.gameObject.SetActive(false);
        foreach(var control in new[]{ratioDown,ratioUp,swapLabel,polarityLabel})
            control.transform.parent.gameObject.SetActive(false);
        portsPanel.gameObject.SetActive(true);
        RefreshPortSettings();
        RefreshEquipmentTabs();
    }

    private void RefreshPortSettings()
    {
        var device=grid.SelectedDevice;
        if(device==null || grid.SelectedEquipmentBroken){ShowBuilding();return;}
        int count=EntropySimulation.MachinePortCount(device.Kind);
        bool waterMachine=EntropySimulation.HasWaterMachinePorts(device.Kind);
        for(int role=0;role<4;role++)
        {
            bool visible=role<count;
            portNames[role].gameObject.SetActive(visible);
            portSwatches[role].gameObject.SetActive(visible);
            if(visible)
            {
                portNames[role].text=GridManager.MachinePortName(device.Kind,role);
                portSwatches[role].color=GridManager.MachinePortColour(device.Kind,role);
            }
            int selected=visible?EntropySimulation.MachinePortSide(device,role):-1;
            for(int side=0;side<5;side++)
            {
                var choice=portChoices[role,side];
                choice.transform.parent.gameObject.SetActive(visible &&
                    (side<4 || waterMachine && role==2));
                SetSelected(choice,side==selected);
            }
        }
    }

    private void CaptureHudReadings(EntropySimulation world)
    {
        var elapsed = TimeSpan.FromSeconds(Math.Min(world.Time, TimeSpan.MaxValue.TotalSeconds / 2));
        committedStatus = $"Day {elapsed.Days+1}  ·  {elapsed.Hours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
        roomReadout = "No crew air reading";
        double lowest = double.PositiveInfinity;
        foreach (var person in world.Colonists)
        {
            if (person.Condition == ColonistCondition.Dead || !world.Contains(person.X, person.Y+1)) continue;
            var cell = world.At(person.X, person.Y+1);
            if (cell.IsSolid) continue;
            double oxygen = cell.Moles[0]*PhysicsData.R*cell.Temperature/(1000*cell.GasVolume(world.CellVolume));
            if (oxygen >= lowest) continue;
            lowest = oxygen;
            roomReadout = $"{person.Name}  ·  O2 {oxygen:0.0} kPa  ·  {cell.Temperature-273.15:0.0} °C";
        }
    }

    private readonly TextMeshProUGUI[] crewShortcuts = new TextMeshProUGUI[2];
    private TextMeshProUGUI crewNext;
    private int firstCrewShortcut;

    private void InitializeCrewControls(RectTransform parent)
    {
        for (int i = 0; i < crewShortcuts.Length; i++)
        {
            int slot = i;
            crewShortcuts[i] = MakeButton("", parent, 10+i*129, 39, 122, () =>
            {
                grid.SelectCrewMember(firstCrewShortcut+slot);
                RefreshCrewControls(grid.World);
            });
        }
        crewNext = MakeButton("›", parent, 268, 39, 44, () =>
        {
            int count = grid.World.Colonists.Count;
            if (count <= crewShortcuts.Length) return;
            int next = firstCrewShortcut+crewShortcuts.Length;
            firstCrewShortcut = next < count ? next : 0;
            RefreshCrewControls(grid.World);
        });
        Tip((RectTransform)crewNext.transform.parent, "More crew", "Cycle through the crew roster.");
    }

    private void RefreshCrewControls(EntropySimulation world)
    {
        int count = world.Colonists.Count;
        if (firstCrewShortcut >= count) firstCrewShortcut = 0;
        for (int i = 0; i < crewShortcuts.Length; i++)
        {
            int index = firstCrewShortcut+i;
            var button = crewShortcuts[i];
            button.transform.parent.gameObject.SetActive(index < count);
            if (index >= count) continue;
            var colonist = world.Colonists[index];
            button.text = colonist.Name;
            SetSelected(button, grid.GearTarget == colonist);
        }
        crewNext.transform.parent.gameObject.SetActive(count > crewShortcuts.Length);
    }

    private RectTransform IconControl(string title, string icon, Transform parent, float x, float y, float width,
        float height, Action click, string help, string caption = null)
    {
        var label = MakeButton("", parent, x, y, width, click);
        var control = (RectTransform)label.transform.parent;
        control.name = title;
        control.sizeDelta = new Vector2(width, height);
        label.text = caption ?? "";
        if (caption != null)
        {
            var textRect = (RectTransform)label.transform;
            textRect.anchoredPosition = new Vector2(25, -2);
            textRect.sizeDelta = new Vector2(width-26, height-4);
            label.fontSize = 12;
            label.enableWordWrapping = false;
        }
        float iconX = caption != null ? 7 : width > 50 ? 15 : (width-20)/2;
        PutIcon(control, icon, HudIcon(icon), iconX, (height-20)/2, 20, 20, Ink);
        Tip(control, title, help);
        return control;
    }

    private Image PutIcon(Transform parent, string title, Sprite icon, float x, float y, float w, float h, Color colour)
    {
        var image = Positioned(title, parent, x, y, w, h).gameObject.AddComponent<Image>();
        image.sprite = icon;
        image.preserveAspect = true;
        image.color = colour;
        image.raycastTarget = false;
        return image;
    }

    private void Tip(RectTransform target, string title, string description)
        => Tip(target, () => title, () => description);

    private void Tip(RectTransform target, Func<string> title, Func<string> description)
    {
        var trigger = target.gameObject.AddComponent<EventTrigger>();
        var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
        enter.callback.AddListener(_ =>
        {
            tipTarget = target;
            tipTime = Time.unscaledTime + .32f;
            tipName = title();
            tipDescription = description();
            if (tooltip != null) tooltip.gameObject.SetActive(false);
        });
        trigger.triggers.Add(enter);
        var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
        exit.callback.AddListener(_ => { if (tipTarget == target) HideTooltip(); });
        trigger.triggers.Add(exit);
    }

    private void InitializeTooltip()
    {
        tooltip = StretchPanel("Tool hint", root, 0, 0, 0, 0, 0, 0, 278, 83);
        tooltip.GetComponent<Image>().raycastTarget = false;
        tipTitle = Text("", tooltip, 11, 8, 256, 21, 14);
        tipTitle.fontStyle = FontStyles.Bold;
        tipTitle.color = Accent;
        tipBody = Text("", tooltip, 11, 31, 256, 72, 12);
        tipBody.color = Ink;
        tooltip.gameObject.SetActive(false);
    }

    private void HideTooltip()
    {
        tipTarget = null;
        if (tooltip != null) tooltip.gameObject.SetActive(false);
    }

    private readonly List<(ScrollRect scroll,RectTransform thumb)> scrollHints=new List<(ScrollRect,RectTransform)>();
    private void AddScrollHint(ScrollRect scroll)
    {
        var thumb=(RectTransform)Rule(scroll.viewport,0,0,3,32,Muted).transform;
        thumb.anchorMin=thumb.anchorMax=Vector2.one;
        thumb.pivot=Vector2.one;
        scrollHints.Add((scroll,thumb));
    }

    private void Update()
    {
        foreach(var pair in scrollHints)
        {
            var scroll=pair.scroll;
            if(!scroll.gameObject.activeInHierarchy)continue;
            float h=scroll.viewport.rect.height,full=scroll.content.rect.height;
            bool show=h>1 && full>h+1;
            if(pair.thumb.gameObject.activeSelf!=show)pair.thumb.gameObject.SetActive(show);
            if(!show)continue;
            float length=Mathf.Clamp(h*h/full,18,h);
            pair.thumb.sizeDelta=new Vector2(3,length);
            pair.thumb.anchoredPosition=new Vector2(0,-(h-length)*(1-Mathf.Clamp01(scroll.verticalNormalizedPosition)));
        }
        if (tipTarget == null || tooltip == null) return;
        if (!tipTarget.gameObject.activeInHierarchy || Input.GetMouseButtonDown(0)) { HideTooltip(); return; }
        if (tooltip.gameObject.activeSelf || Time.unscaledTime < tipTime) return;
        tipTitle.text = tipName;
        tipBody.text = tipDescription;
        float tipHeight = Mathf.Max(56, Mathf.Min(106, 40 + tipBody.preferredHeight));
        tipTarget.GetWorldCorners(tipCorners);
        Vector3 min = root.InverseTransformPoint(tipCorners[0]);
        Vector3 max = root.InverseTransformPoint(tipCorners[2]);
        Rect bounds = root.rect;
        float x = max.x + 8;
        float y = max.y-tipHeight;
        if (x + 278 > bounds.xMax-8) x = min.x-286;
        if (x < bounds.xMin+8) { x = min.x; y = max.y+8; }
        x = Mathf.Clamp(x, bounds.xMin+8, bounds.xMax-286) - bounds.xMin;
        y = Mathf.Clamp(y, bounds.yMin+8, bounds.yMax-tipHeight-8) - bounds.yMin;
        tooltip.offsetMin = new Vector2(x, y);
        tooltip.offsetMax = new Vector2(x+278, y+tipHeight);
        tooltip.SetAsLastSibling();
        tooltip.gameObject.SetActive(true);
    }

    private Sprite HudIcon(string name)
    {
        if (hudIcons.TryGetValue(name, out var sprite)) return sprite;
        // These are interface glyphs drawn from line segments. World sprites are supplied by GridManager.
        const int size = 48;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
        texture.filterMode = FilterMode.Bilinear;
        texture.wrapMode = TextureWrapMode.Clamp;
        var pixels = new Color[size*size];
        switch (name)
        {
            case "strata": Path(3,7,12,3,21,7,12,11,3,7); Path(3,12,12,16,21,12); Path(3,17,12,21,21,17);break;
            case "salt": Path(2,17,6,9,11,18,2,17);Path(9,12,14,3,21,15,14,20,11,18);Path(14,3,14,20);break;
            case "play": Path(8,5,19,12,8,19,8,5); break;
            case "pause": Path(9,6,9,18); Path(15,6,15,18); break;
            case "step": Path(5,6,14,12,5,18,5,6); Path(18,6,18,18); break;
            case "bell": Path(4,17,7,14,7,8,9,5,12,4,15,5,17,8,17,14,20,17,4,17); Path(10,20,14,20); break;
            case "menu": Path(4,6,20,6); Path(4,12,20,12); Path(4,18,20,18); break;
            case "layers": Path(3,9,12,4,21,9,12,14,3,9); Path(3,14,12,19,21,14); break;
            case "temperature": Path(10,14,10,5,12,3,14,5,14,14,17,17,16,20,12,21,8,20,7,17,10,14); Path(12,9,12,17); break;
            case "pressure": Path(4,17,3,13,4,8,8,4,16,4,20,8,21,13,20,17,4,17); Path(12,13,16,8); break;
            case "flow": Path(3,7,14,7,16,5,15,3); Path(3,12,19,12,21,10,20,8); Path(5,17,15,17,17,19,15,21); break;
            case "gas": Ring(7,8,2.6f); Ring(16,7,2.6f); Ring(13,17,3); break;
            case "pipe": Path(3,14,9,14,9,7,20,7); Path(3,19,13,19,13,11,20,11); Path(3,12,3,21); Path(20,5,20,13); break;
            case "power": Path(14,3,5,13,11,13,9,21,19,10,13,10,14,3); break;
            case "inspect": Ring(10,10,5.5f); Path(14,14,21,21); break;
            case "mine": Path(4,20,16,7); Path(6,7,10,4,15,4,19,8,21,13); break;
            case "build": Path(4,20,14,10); Path(10,7,14,3,21,10,17,14,10,7); break;
            case "jobs": Path(6,4,20,4,20,21,6,21,6,4); Path(9,9,16,9); Path(9,13,16,13); Path(9,17,14,17); break;
            case "undo": Path(9,5,4,10,9,15); Path(4,10,14,10,18,12,19,16,16,19,12,19); break;
            case "redo": Path(15,5,20,10,15,15); Path(20,10,10,10,6,12,5,16,8,19,12,19); break;
            case "close": Path(6,6,18,18); Path(18,6,6,18); break;
            case "sliders": Path(3,7,20,7); Path(3,16,20,16); Path(9,4,9,10); Path(15,13,15,19); break;
        }
        texture.SetPixels(pixels);
        texture.Apply(false, false);
        hudTextures.Add(texture);
        sprite = Sprite.Create(texture, new Rect(0,0,size,size), new Vector2(.5f,.5f), size);
        hudIcons.Add(name, sprite);
        return sprite;

        void Path(params float[] points)
        {
            for (int i = 2; i < points.Length; i += 2)
                Segment(points[i-2], points[i-1], points[i], points[i+1]);
        }
        void Ring(float x, float y, float radius)
        {
            const int sides = 16;
            for (int i = 0; i < sides; i++)
            {
                double a = i*2*Math.PI/sides, b = (i+1)*2*Math.PI/sides;
                Segment(x+radius*(float)Math.Cos(a), y+radius*(float)Math.Sin(a),
                    x+radius*(float)Math.Cos(b), y+radius*(float)Math.Sin(b));
            }
        }
        void Segment(float ax, float ay, float bx, float by)
        {
            float dx = bx-ax, dy = by-ay;
            for (int row = 0; row < size; row++)
            for (int col = 0; col < size; col++)
            {
                float x = (col+.5f)*24/size-ax, y = 24-(row+.5f)*24/size-ay;
                float t = Mathf.Clamp01((x*dx+y*dy)/(dx*dx+dy*dy));
                float rx = x-t*dx, ry = y-t*dy;
                float coverage = Mathf.Clamp01((1.14f-(float)Math.Sqrt(rx*rx+ry*ry))*2);
                int index = row*size+col;
                if (coverage > pixels[index].a) pixels[index] = new Color(1,1,1,coverage);
            }
        }
    }

    private void DestroyHudGraphics()
    {
        DisposeGuide();
        foreach (var icon in hudIcons.Values) Destroy(icon);
        foreach (var texture in hudTextures) Destroy(texture);
    }
}
