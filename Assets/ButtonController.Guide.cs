using System;
using System.Collections.Generic;
using EntropyIncluded;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The briefing and contents stop input to the map. The small field guide leaves the
// world live and never places a building or changes the simulation speed.
public partial class ButtonController
{
    private const string SuppressBriefing="EntropyIncluded.SkipBriefing";
    private RectTransform guidePanel,guideShade,briefing,contents,guideProgress;
    private TextMeshProUGUI guideHeading,guideTitle,guideBody,guideHint,guideStatus,
        guideAdvance,guideBack,guideLocate,guideToggle,briefingOption,guideCounter;
    private readonly List<TextMeshProUGUI> contentsRows=new List<TextMeshProUGUI>();
    private readonly List<SpriteRenderer> guideMarkers=new List<SpriteRenderer>();
    private Sprite targetSprite;
    private ColonyGuide lesson;
    private bool skipBriefing,observedAction,pressureSeen,mixSeen;
    private int guideIndex;
    internal bool GuideOpen=>guidePanel!=null && guidePanel.gameObject.activeSelf;
    internal bool GuideModal=>guideShade!=null && guideShade.gameObject.activeSelf;
    internal string CurrentLesson=>((ColonyGuide.Step)guideIndex).ToString();
    internal int GuideBookmark=>GuideOpen?guideIndex+1:-(guideIndex+1);

    private TextMeshProUGUI GuideText(string copy,RectTransform parent,float x,float y,float width,float height,
        float size,Color tint,bool bold=false)
    {
        var label=Text(copy,parent,x,y,width,height,size);
        label.color=tint;
        label.enableAutoSizing=true;label.fontSizeMin=size-2;label.fontSizeMax=size;
        label.alignment=TextAlignmentOptions.TopLeft;
        if(bold)label.fontStyle=FontStyles.Bold;
        return label;
    }

    private void InitializeGuide()
    {
        guidePanel=StretchPanel("Field guide",root,0,1,0,1,82,-421,436,-64);
        guideHeading=GuideText("",guidePanel,16,14,192,21,13,Accent,true);
        MakeButton("Index",guidePanel,209,7,68,OpenContents);
        MakeButton("Hide",guidePanel,282,7,60,()=>ShowGuide(false));
        Rule(guidePanel,16,45,322,3,Divider);
        guideProgress=(RectTransform)Rule(guidePanel,16,45,1,3,Accent).transform;
        guideTitle=GuideText("",guidePanel,16,58,322,30,21,Ink,true);
        guideBody=GuideText("",guidePanel,16,93,322,92,16,Ink);
        guideHint=GuideText("",guidePanel,16,189,322,70,14,Muted);
        Rule(guidePanel,16,263,322,1,Divider);
        guideStatus=GuideText("",guidePanel,16,269,322,36,14,Amber,true);
        guideStatus.overflowMode=TextOverflowModes.Ellipsis;
        guideBack=MakeButton("Back",guidePanel,12,313,98,()=>Page(guideIndex-1));
        guideLocate=MakeButton("Locate",guidePanel,120,313,110,LocateLesson);
        guideAdvance=MakeButton("Next",guidePanel,240,313,102,AdvanceGuide);
        Tip((RectTransform)guideLocate.transform.parent,"Locate","Centre the camera on the highlighted tiles.");
        Tip((RectTransform)guideAdvance.transform.parent,"Turn the page","You can skip any task and return through Index.");
        climatePanel=StretchPanel("Room advice",guidePanel,0,0,0,0,0,-122,354,-6);
        climateTitle=GuideText("",climatePanel,14,9,239,27,16,Amber,true);
        MakeButton("Got it",climatePanel,264,5,78,()=>{dismissedTips|=currentTip;climatePanel.gameObject.SetActive(false);});
        climateText=GuideText("",climatePanel,14,40,326,70,15,Ink);
        climatePanel.gameObject.SetActive(false);
        guidePanel.gameObject.SetActive(false);

        guideShade=StretchPanel("Briefing backdrop",root,0,0,1,1,0,0,0,0,false);
        var shade=guideShade.gameObject.AddComponent<Image>();
        shade.color=new Color(.017f,.034f,.056f,.75f);shade.raycastTarget=true;
        briefing=StretchPanel("Arrival transmission",guideShade,.5f,.5f,.5f,.5f,-349,-256,349,256);
        Rule(briefing,30,28,4,53,Accent);
        GuideText("FIELD REPORT   /   TEST 001",briefing,48,24,480,23,14,Accent,true);
        GuideText("The teaspoon is fine.",briefing,47,46,590,43,31,Ink,true);
        PutIcon(briefing,"Supply cabinet",grid.BuildMenuSprite(SandboxBrush.StorageJob),609,25,55,55,Color.white);
        Rule(briefing,30,100,638,1,Divider);
        GuideText("The combobulator was meant to move a teaspoon three metres to the left. It did. It also stranded Ada and Bo in a sealed cave several light-years down and a little to the right.",briefing,31,118,636,79,18,Ink);
        GuideText("Just before discombobulation was complete, their mates back home stuffed a stasis cabinet with whatever looked useful and shoved it through. The cabinet arrived. The instruction manual is still in the printer.",briefing,31,204,636,91,18,Ink);
        GuideText("Luckily, both engineers carry acoustic spanners. They can shape raw materials through several metres of solid rock. Bo once used his to tighten a nut.",briefing,31,306,636,73,18,Ink);
        GuideText("Air runs out. Heat builds up. Keep them alive and build a rocket home.",briefing,31,389,636,32,17,Accent,true);
        Rule(briefing,30,430,638,1,Divider);
        briefingOption=MakeButton("Show intro",briefing,30,451,190,ToggleBriefingPreference);
        MakeButton("Play on my own",briefing,304,451,164,()=>{EndModal();ShowGuide(false);});
        SetSelected(MakeButton("Start tutorial",briefing,478,451,190,()=>{EndModal();Page(0);}),true);
        skipBriefing=PlayerPrefs.GetString(SuppressBriefing)=="1";
        RefreshBriefingPreference();

        contents=StretchPanel("Tutorial contents",guideShade,.5f,.5f,.5f,.5f,-370,-350,370,350);
        GuideText("FIELD GUIDE",contents,24,20,400,20,14,Accent,true);
        GuideText("Choose a lesson",contents,23,44,410,38,27,Ink,true);
        guideCounter=GuideText("",contents,441,52,267,22,15,Muted);
        guideCounter.alignment=TextAlignmentOptions.MidlineRight;
        for(int i=0;i<ColonyGuide.Titles.Length;i++)
        {
            int page=i;
            var row=MakeButton((i+1).ToString("00")+"    "+ColonyGuide.Titles[i],contents,
                24+(i/17)*349,88+(i%17)*32,341,()=>{EndModal();Page(page);});
            row.alignment=TextAlignmentOptions.MidlineLeft;
            var caption=(RectTransform)row.transform;
            caption.anchoredPosition=new Vector2(13,-1);
            caption.sizeDelta=new Vector2(315,29);
            contentsRows.Add(row);
        }
        Rule(contents,24,643,692,1,Divider);
        MakeButton("Read introduction",contents,24,655,196,WelcomeAgain);
        MakeButton("Leave tutorial",contents,372,655,163,()=>{EndModal();ShowGuide(false);});
        SetSelected(MakeButton("Return",contents,543,655,171,EndModal),true);
        guideShade.gameObject.SetActive(false);
    }

    private void RefreshBriefingPreference()
    {
        briefingOption.text="Show intro   "+(skipBriefing?"Off":"On");
        SetSelected(briefingOption,!skipBriefing);
    }
    private void ToggleBriefingPreference()
    {
        skipBriefing=!skipBriefing;
        PlayerPrefs.SetString(SuppressBriefing,skipBriefing?"1":"0");
        PlayerPrefs.Save();RefreshBriefingPreference();
    }
    internal void Welcome()
    {
        if(skipBriefing){Page(0);return;}
        grid.isPaused=true;
        WelcomeAgain();
    }
    private void WelcomeAgain()
    {
        HideTooltip();
        CameraController.InputBlocked=true;
        guideShade.SetAsLastSibling();
        guideShade.gameObject.SetActive(true);
        contents.gameObject.SetActive(false);
        briefing.gameObject.SetActive(true);
    }
    internal void DismissGuideModal()
    {
        EndModal();
        if(!GuideOpen)ShowGuide(false);
    }
    private void EndModal()
    {
        guideShade.gameObject.SetActive(false);
        CameraController.InputBlocked=TypingLogic;
    }
    private void OpenContents()
    {
        CameraController.InputBlocked=true;
        guideShade.SetAsLastSibling();
        guideShade.gameObject.SetActive(true);
        briefing.gameObject.SetActive(false);
        contents.gameObject.SetActive(true);
        guideCounter.text=ColonyGuide.Chapter((ColonyGuide.Step)guideIndex)+"  /  "+(guideIndex+1)+" of "+contentsRows.Count;
        for(int i=0;i<contentsRows.Count;i++)SetSelected(contentsRows[i],i==guideIndex);
    }
    internal void RestoreGuide(int bookmark)
    {
        EndModal();
        dismissedTips=currentTip=0;
        if(bookmark>contentsRows.Count || bookmark< -contentsRows.Count)bookmark=0;
        observedAction=pressureSeen=mixSeen=false;
        guideIndex=Math.Max(0,Math.Abs(bookmark)-1);
        ShowGuide(bookmark>0);
    }
    private void ToggleGuide()
    {
        if(GuideOpen){ShowGuide(false);return;}
        if(guideIndex==0)WelcomeAgain();else ShowGuide(true);
    }
    private void ShowGuide(bool visible)
    {
        guidePanel.gameObject.SetActive(visible);
        SetSelected(guideToggle,visible);
        guideToggle.text=visible?"Hide guide":"Tutorial";
        if(visible)RefreshGuide();else {PaintTargets(null);FrameControl(null);}
        RefreshViewLegend();
    }
    private void Page(int index)
    {
        observedAction=pressureSeen=mixSeen=false;
        guideIndex=Math.Max(0,Math.Min(index,contentsRows.Count-1));
        ShowGuide(true);
    }
    private void AdvanceGuide()
    {
        if(guideIndex+1==contentsRows.Count){guideIndex=0;ShowGuide(false);return;}
        Page(guideIndex+1);
    }
    // Reuse a single click-through frame. Its anchors follow the live control,
    // including the drawer, which changes height as categories are selected.
    private RectTransform guideFrame;
    private Image lightChoice,heavyChoice,copperChoice,bareChoice,runControl;
    private void FrameControl(Transform target)
    {
        if(target==null)
        {
            if(guideFrame!=null)guideFrame.gameObject.SetActive(false);
            return;
        }
        if(guideFrame==null)
        {
            guideFrame=StretchPanel("Tutorial brackets",target,0,0,1,1,-2,-2,2,2,false);
            for(int x=0;x<=1;x++)for(int y=0;y<=1;y++)
            for(int axis=0;axis<2;axis++)
            {
                var line=(RectTransform)Rule(guideFrame,0,0,axis==0?11:3,axis==0?3:11,Amber).transform;
                line.anchorMin=line.anchorMax=line.pivot=new Vector2(x,y);
            }
        }
        if(guideFrame.parent!=target)guideFrame.SetParent(target,false);
        guideFrame.gameObject.SetActive(true);
    }
    private Transform SuggestedControl(ColonyGuide.Step step)
    {
        if(lesson.Done)return null;
        if(step==ColonyGuide.Step.Heat && grid.Overlay==SandboxOverlay.Temperature)return scaleLabel.transform.parent;
        if(step==ColonyGuide.Step.Dry && lesson.Tool==SandboxBrush.Inspect &&
            grid.SelectedDevice?.Kind==DeviceKind.Dehumidifier && configPanel.gameObject.activeSelf)
            return configButtons[4].transform.parent;
        if(step==ColonyGuide.Step.Orders)return crewButton.transform.parent;
        if(step==ColonyGuide.Step.Tune && grid.SelectedDevice?.Kind==DeviceKind.Generator &&
            configPanel.gameObject.activeSelf)
        {
            if(lesson.Status.StartsWith("Align"))return configButtons[1].transform.parent;
            if(lesson.Status.StartsWith("Enable"))return configButtons[3].transform.parent;
            return polarityLabel.transform.parent;
        }
        if(lesson.Overlay.HasValue && grid.Overlay!=lesson.Overlay.Value)
            return overlayImages[lesson.Overlay.Value].transform;
        if(lesson.Status.StartsWith("Ordered",StringComparison.Ordinal) && grid.isPaused)return runControl.transform;
        var tool=lesson.Tool;
        if(tool==SandboxBrush.Inspect || tool==SandboxBrush.MineJob)
            return grid.Brush!=tool?brushImages[tool].transform:null;
        if(!toolCategories.TryGetValue(tool,out int group))return null;
        if(grid.Brush==SandboxBrush.CollectWaterJob && tool==grid.Brush && !grid.CollectOnce)
            return onceButton.transform.parent;
        int gauge=step==ColonyGuide.Step.Dry?0:2;
        bool wire=tool==SandboxBrush.WireJob && (grid.WireBuildGauge!=gauge ||
            grid.WireBuildMaterial!=SolidKind.Copper || grid.WireBuildInsulated);
        if(grid.Brush==tool && !wire)return drawer.gameObject.activeSelf?buildTabImage.transform:null;
        if(!drawer.gameObject.activeSelf)return buildTabImage.transform;
        if(category!=group)return categoryImages[group].transform;
        if(wire && grid.Brush==tool && buildOptions.gameObject.activeSelf)
            return (grid.WireBuildGauge!=gauge?(gauge==0?lightChoice:heavyChoice):grid.WireBuildMaterial!=SolidKind.Copper?copperChoice:bareChoice).transform;
        return brushImages[tool].transform;
    }
    internal void ObserveGuideView(SandboxOverlay view)
    {
        if(!GuideOpen || (ColonyGuide.Step)guideIndex!=ColonyGuide.Step.Survey)return;
        pressureSeen|=view==SandboxOverlay.Pressure;
        mixSeen|=view==SandboxOverlay.Composition;
    }
    private void LocateLesson()
    {
        if(lesson==null || lesson.Targets.Count==0){grid.FocusStarter();return;}
        var camera=Camera.main;
        if(camera==null)return;
        float x=0,y=0;
        foreach(var point in lesson.Targets){x+=point.x;y+=point.y;}
        camera.transform.position=new Vector3(x/lesson.Targets.Count,y/lesson.Targets.Count,-10);
        camera.orthographicSize=8;
    }
    private void RefreshGuide()
    {
        if(!GuideOpen || GuideModal)return;
        var step=(ColonyGuide.Step)guideIndex;
        ObserveGuideView(grid.Overlay);
        lesson=new ColonyGuide(step,grid.World,grid.Overlay,grid.SelectedDevice,grid.ColonyPanel,pressureSeen,mixSeen,grid.LivableScale && !grid.HasCustomScale);
        // Closing the roster or cabinet to read this card should not undo the visit.
        if(step==ColonyGuide.Step.Heat || step==ColonyGuide.Step.Store || step==ColonyGuide.Step.Orders || step==ColonyGuide.Step.Air || step==ColonyGuide.Step.Balance)
        {
            observedAction|=lesson.Done;
            if(observedAction && !lesson.Done)
            {
                lesson.Done=true;
                lesson.Status=step==ColonyGuide.Step.Heat?"Temperature checked":step==ColonyGuide.Step.Survey?"Pressure checked":
                        step==ColonyGuide.Step.Store?"Supplies checked":step==ColonyGuide.Step.Orders?
                    "Crew checked":step==ColonyGuide.Step.Balance?"Planter checked":"Atmosphere checked";
            }
        }
        FrameControl(SuggestedControl(step));
        if(!lesson.Done && !lesson.Reading && grid.isPaused && lesson.Status.StartsWith("Ordered",StringComparison.Ordinal))
            lesson.Status="Order queued · press Space to run";
        guideTitle.text=ColonyGuide.Titles[guideIndex];
        guideHeading.text=ColonyGuide.Chapter(step).ToUpperInvariant()+"   /   "+(guideIndex+1).ToString("00")+" of "+contentsRows.Count;
        guideProgress.sizeDelta=new Vector2(322f*(guideIndex+1)/contentsRows.Count,3);
        guideBody.text=lesson.Body;
        guideHint.text=lesson.Hint;
        guideStatus.text=grid.TestingMode?"Testing mode · builds are instant":lesson.Done?"✓  "+lesson.Status:lesson.Status;
        guideStatus.color=lesson.Done?Accent:lesson.Reading?Ink:Amber;
        guideAdvance.text=guideIndex+1==contentsRows.Count?"Finish":lesson.Done || lesson.Reading?"Next":"Skip";
        SetSelected(guideAdvance,lesson.Done || lesson.Reading);
        guideBack.transform.parent.gameObject.SetActive(guideIndex>0);
        guideLocate.text=lesson.Targets.Count>0?"Locate":"Base";
        PaintTargets(lesson);
        RoomAdvice(step);
    }

    private RectTransform climatePanel;
    private TextMeshProUGUI climateTitle,climateText;
    private int dismissedTips,currentTip;
    private void RoomAdvice(ColonyGuide.Step step)
    {
        var world=grid.World;
        if(world.IsBusy)return;
        int next=0;
        double temp=0,co2=0,fog=0;
        int n=0;
        // Sample the occupied air in the original room, excluding walls and submerged cells.
        int floor=Math.Min(world.Height/2-3,world.Height-13);
        for(int y=floor;y<floor+7;y++)for(int x=world.Width/2-6;x<world.Width/2+6;x++)
        {
            if(!world.Contains(x,y))continue;
            var c=world.At(x,y);
            if(c.IsSolid || c.GasMoles<=0 || c.GasVolume(world.CellVolume)<world.CellVolume*.5)continue;
            temp+=c.Temperature-273.15;
            co2+=c.Moles[3]*PhysicsData.R*c.Temperature/c.GasVolume(world.CellVolume);
            fog+=c.FogMass/world.CellVolume;
            n++;
        }
        if(n>0 && world.Time>0)
        {
            temp/=n;co2/=n;fog/=n;
            if((dismissedTips&1)==0 && co2>=(currentTip==1?250:400) && step!=ColonyGuide.Step.Scrub)next=1;
            else if((dismissedTips&2)==0 && temp<(currentTip==2?17:14))next=2;
            else if((dismissedTips&4)==0 && fog>(currentTip==4?.000025:.0001) && step!=ColonyGuide.Step.Dry)next=4;
        }
        currentTip=next;
        climatePanel.gameObject.SetActive(next!=0);
        if(next==0)return;
        climateTitle.text=next==1?$"CO2 rising · {co2/1000:0.00} kPa":next==2?$"Cold room · {temp:0.0} °C":"Fog in the room";
        climateText.text=next==1?"Check Gas mix [5]. Place a CO2 scrubber from Machines in open air. Already have one? Check its cartridge and swap it if full.":
            next==2?"Use Temperature [2] on Livable scale. Replace the coldest walls with Structure / Insulation to keep the RTG’s waste heat inside. Leave the Peltier exposed.":
            "A dehumidifier turns vapour into water. Check where it will drip before wiring it. See A lighter branch in the Index.";
    }
    // Brackets leave the centre of each tile visible. Sprite renderers have no
    // colliders and never intercept selection or construction strokes.
    private void PaintTargets(ColonyGuide page)
    {
        int used=0;
        if(page!=null)
        {
            if(targetSprite==null)
            {
                const int n=48;
                var pixels=new Color[n*n];
                for(int y=0;y<n;y++)for(int x=0;x<n;x++)
                {
                    int dx=Math.Min(x,n-1-x),dy=Math.Min(y,n-1-y);
                    if(Math.Max(dx,dy)>14 || Math.Min(dx,dy)>6)continue;
                    pixels[y*n+x]=Math.Min(dx,dy)>=2 && Math.Min(dx,dy)<=4 && Math.Max(dx,dy)<13?
                        Color.white:new Color(.03f,.05f,.08f,.86f);
                }
                var texture=new Texture2D(n,n,TextureFormat.RGBA32,false,false);
                texture.filterMode=FilterMode.Point;
                texture.SetPixels(pixels);texture.Apply(false,false);
                targetSprite=Sprite.Create(texture,new Rect(0,0,n,n),new Vector2(.5f,.5f),n);
            }
            foreach(var target in page.Targets)
            {
                if(used==guideMarkers.Count)
                {
                    var marker=new GameObject("Tutorial target",typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
                    marker.sprite=targetSprite;guideMarkers.Add(marker);
                }
                var view=guideMarkers[used++];
                view.gameObject.SetActive(true);
                view.transform.position=new Vector3(target.x,target.y,-.83f);
                view.color=page.Done?Accent:Amber;
            }
        }
        for(int i=used;i<guideMarkers.Count;i++)guideMarkers[i].gameObject.SetActive(false);
    }
    private void DisposeGuide()
    {
        foreach(var view in guideMarkers)if(view!=null)Destroy(view.gameObject);
        if(targetSprite!=null){Destroy(targetSprite.texture);Destroy(targetSprite);}
        CameraController.InputBlocked=false;
    }
}
