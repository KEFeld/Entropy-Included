using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public partial class ButtonController
{
    private const int RowsPerPage=5;
    private static readonly Color Night=new Color(.027f,.059f,.096f);
    private RectTransform front,about,faq,confirmLayer;
    private TextMeshProUGUI tutorialStart,menuHeading,menuFieldTitle,menuSubmit,menuHint,menuFeedback,menuReturn,faqToggle,
        menuRoll,menuPageNumber,pageLeft,pageRight,menuEmpty,confirmHeading,confirmMessage,confirmYes;
    private TMP_InputField menuInput;
    private readonly TextMeshProUGUI[] slotNames=new TextMeshProUGUI[RowsPerPage],
        slotDates=new TextMeshProUGUI[RowsPerPage],slotActions=new TextMeshProUGUI[RowsPerPage];
    private readonly System.Random seedRoller=new System.Random();
    private List<ColonySaves.Slot> slots;
    private bool atTitle,saveMode,resumeOnReturn;
    private int savePage;
    private Action pendingChoice;
    internal bool MenuOpen=>front!=null && front.gameObject.activeSelf;

    private TextMeshProUGUI MenuButton(string caption,RectTransform parent,int x,int y,int width,int height,Action click)
    {
        var title=MakeButton(caption,parent,x,y,width,click);
        ((RectTransform)title.transform.parent).sizeDelta=new Vector2(width,height);
        ((RectTransform)title.transform).sizeDelta=new Vector2(width-4,height-2);
        title.fontSizeMax=16;
        return title;
    }
    private static void StrongButton(TextMeshProUGUI button,Color tint)
    {
        button.transform.parent.GetComponent<Image>().color=tint;
        button.fontStyle=FontStyles.Bold;
        button.color=Night;
    }

    private void BuildColonyMenu()
    {
        front=StretchPanel("Colony menu",root,0,0,1,1,0,0,0,0,false);
        var bg=front.gameObject.AddComponent<Image>();
        bg.color=Night;bg.raycastTarget=true;
        var layout=StretchPanel("Title",front,.5f,.5f,.5f,.5f,-582,-330,582,330,false);
        PutIcon(layout,"Strata",HudIcon("strata"),0,16,56,56,Accent);
        GuideText("Entropy Included",layout,74,4,566,81,62,Ink,true);
        Rule(layout,0,96,640,1,Divider);
        about=Positioned("About",layout,0,116,640,478);
        GuideText("This game was inspired by Klei Entertainment's brilliant game 'Oxygen not Included'. This is an attempt to make a game in a similar vein, but with as realistic physics as reasonably possible. (See the FAQ for a discussion of the main physical liberties still taken).",
            about,0,0,640,111,19,Ink);
        GuideText("Your crew is stranded below the surface of a planet far from home. They have to survive and find a way to escape to safety and get home.",
            about,0,118,640,73,19,Ink);
        GuideText("Oxygen is still not included (beyond a small starting supply), but this time entropy certainly is.",
            about,0,196,640,61,19,Accent,true);
        var vista=Positioned("Homeward",about,0,250,640,228).gameObject.AddComponent<RawImage>();
        var panorama=MenuLandscape.Create(Night);
        vista.texture=panorama;
        vista.raycastTarget=false;
        hudTextures.Add(panorama);
        BuildPhysicsFAQ(layout);
        Rule(layout,0,607,640,1,Divider);
        faqToggle=MenuButton("Physics FAQ",layout,0,622,154,36,()=>ShowFAQ(!faq.gameObject.activeSelf));
        GuideText("r143",layout,174,630,94,24,15,Muted);
        menuReturn=MenuButton("Back to colony",layout,455,622,185,36,MenuBack);

        var panel=StretchPanel("Colonies",layout,0,1,0,1,696,-660,1164,0);
        Rule(panel,26,30,4,29,Accent);
        menuHeading=GuideText("",panel,43,25,394,40,27,Ink,true);
        menuFieldTitle=GuideText("",panel,26,80,416,26,15,Muted,true);
        var entry=Positioned("Colony settings",panel,26,106,416,44);
        menuInput=LogicInput("Seed or save name",entry,0,44,false,302);
        menuInput.characterLimit=ColonySaves.NameLimit;
        menuInput.textComponent.alignment=TextAlignmentOptions.MidlineLeft;
        menuInput.textComponent.enableWordWrapping=false;
        menuInput.textComponent.fontSize=17;
        menuRoll=MenuButton("Random",panel,338,106,104,44,()=>
        {
            menuInput.text=saveMode?"":seedRoller.Next().ToString(CultureInfo.InvariantCulture);
            menuFeedback.text="";
        });
        menuHint=GuideText("",panel,26,160,416,46,15,Muted);
        menuSubmit=MenuButton("Start new game",panel,26,209,202,45,SubmitColony);
        tutorialStart=MenuButton("Guided colony",panel,240,209,202,45,
            ()=>TryMenuAction(()=>grid.StartColony(ColonyGuide.Seed,true,true)));
        StrongButton(menuSubmit,Accent);
        Rule(panel,26,276,416,1,Divider);
        GuideText("Saved games",panel,26,298,232,33,20,Ink,true);
        pageLeft=MakeButton("<",panel,303,294,39,()=>ListPage(savePage-1));
        menuPageNumber=GuideText("",panel,342,294,61,31,14,Muted);
        menuPageNumber.alignment=TextAlignmentOptions.Center;
        pageRight=MakeButton(">",panel,403,294,39,()=>ListPage(savePage+1));
        menuEmpty=GuideText("",panel,48,402,372,95,17,Muted);
        menuEmpty.alignment=TextAlignmentOptions.Center;
        for(int i=0;i<RowsPerPage;i++)
        {
            int row=i;
            var button=MenuButton("Saved colony",panel,26,337+52*i,416,47,()=>ChooseSlot(row));
            var box=(RectTransform)button.transform.parent;
            slotNames[i]=button;
            var label=(RectTransform)button.transform;
            label.anchoredPosition=new Vector2(13,-2);label.sizeDelta=new Vector2(296,24);
            button.alignment=TextAlignmentOptions.MidlineLeft;
            button.enableWordWrapping=false;
            slotDates[i]=GuideText("",box,13,25,296,19,13,Muted);
            slotActions[i]=GuideText("",box,309,0,93,47,14,Accent,true);
            slotActions[i].alignment=TextAlignmentOptions.MidlineRight;
        }
        menuFeedback=GuideText("",panel,26,606,416,47,15,Amber);
        menuFeedback.overflowMode=TextOverflowModes.Ellipsis;

        confirmLayer=StretchPanel("Confirm choice",front,0,0,1,1,0,0,0,0,false);
        var cover=confirmLayer.gameObject.AddComponent<Image>();
        cover.color=new Color(.01f,.025f,.05f,.85f);cover.raycastTarget=true;
        var dialog=StretchPanel("Confirm action",confirmLayer,.5f,.5f,.5f,.5f,-263,-114,263,114);
        confirmHeading=GuideText("",dialog,27,23,470,40,25,Ink,true);
        confirmMessage=GuideText("",dialog,27,74,470,73,17,Ink);
        MenuButton("Cancel",dialog,150,162,150,40,MenuBack);
        confirmYes=MenuButton("Confirm",dialog,310,162,188,40,()=>
        {
            var choice=pendingChoice;
            ClearChoice();
            TryMenuAction(choice);
        });
        StrongButton(confirmYes,Amber);
    }

    private void BuildPhysicsFAQ(RectTransform layout)
    {
        faq=Positioned("Physics FAQ",layout,0,118,640,480);
        GuideText("Where does the simulation take liberties?",faq,0,0,640,42,25,Accent,true);
        string[] questions={"Why does heat travel through rock so quickly?","What happens inside a tile?",
            "Can a wall hold back an ocean?","How realistic is the wiring?","How does the crew make all this?"};
        string[] answers={
            "Thermal conduction through solids is accelerated by a factor of 1,000 so you can watch a heat front move during a game.",
            "Each metre-wide tile mixes its contents. Gas moves between neighbours. Liquids use fill levels and pressure head. Tiny eddies and individual bubbles are approximated.",
            "Yes. Solid blocks support any load. Pipes in open space can rupture from the pressure difference across their walls. Solid rock supports embedded pipes.",
            "Circuits use direct current. Each wire has resistance and an exaggerated capacitance to smooth voltage changes. Resistive losses can melt a wire.",
            "Manufacturing uses simplified recipes. Acoustic spanners let Ada and Bo work through nearby rock. The stasis cabinet keeps its contents out of thermal contact."};
        for(int i=0;i<questions.Length;i++)
        {
            GuideText(questions[i],faq,0,51+85*i,640,23,17,Ink,true);
            GuideText(answers[i],faq,0,76+85*i,640,58,16,Muted);
        }
    }
    private void ShowFAQ(bool show)
    {
        faq.gameObject.SetActive(show);
        about.gameObject.SetActive(!show);
        faqToggle.text=show?"About the game":"Physics FAQ";
        SetSelected(faqToggle,show);
    }

    internal void OpenColonyMenu(bool initial,bool saving,bool resume=false)
    {
        if(front==null)BuildColonyMenu();
        atTitle=initial;saveMode=saving;resumeOnReturn=resume;
        CameraController.InputBlocked=true;
        HideTooltip();
        if(EventSystem.current!=null)EventSystem.current.SetSelectedGameObject(null);
        front.gameObject.SetActive(true);front.SetAsLastSibling();
        ClearChoice();ShowFAQ(false);
        menuReturn.transform.parent.gameObject.SetActive(!initial);
        menuHeading.text=saving?"Save game":"New colony";
        menuFieldTitle.text=saving?"Save name":"World seed";
        menuInput.text=saving?(grid.ActiveSave??"Colony "+grid.seed):grid.seed.ToString(CultureInfo.InvariantCulture);
        menuRoll.text=saving?"Clear":"Random";
        tutorialStart.transform.parent.gameObject.SetActive(initial && !saving);
        int submitWidth=initial && !saving?202:416;
        ((RectTransform)menuSubmit.transform.parent).sizeDelta=new Vector2(submitWidth,45);
        ((RectTransform)menuSubmit.transform).sizeDelta=new Vector2(submitWidth-4,43);
        menuSubmit.text=saving?"Save game":"Start new game";
        menuHint.text=saving?"Seed "+grid.SeedLabel+"   ·   Choose a new name to keep both versions.":
            initial?"Start new game uses your seed. Guided colony uses tutorial seed "+ColonyGuide.Seed+".":"The same seed recreates the same terrain. You will start paused at 1× speed.";
        menuFeedback.text="";
        slots=new List<ColonySaves.Slot>();
        TryMenuAction(()=>slots=ColonySaves.List());
        if(saving)slots.RemoveAll(s=>s.Legacy);
        ListPage(0);
    }

    private void ListPage(int page)
    {
        int pages=Math.Max(1,(slots.Count+RowsPerPage-1)/RowsPerPage);
        savePage=Math.Max(0,Math.Min(page,pages-1));
        menuEmpty.gameObject.SetActive(slots.Count==0);
        menuEmpty.text=saveMode?"Your first named save will appear here.":"No saved games yet.\nStart a new colony above.";
        menuPageNumber.text=pages>1?(savePage+1)+" / "+pages:"";
        pageLeft.transform.parent.gameObject.SetActive(savePage>0);
        pageRight.transform.parent.gameObject.SetActive(savePage+1<pages);
        for(int i=0;i<RowsPerPage;i++)
        {
            int index=savePage*RowsPerPage+i;
            slotNames[i].transform.parent.gameObject.SetActive(index<slots.Count);
            if(index>=slots.Count)continue;
            var slot=slots[index];
            slotNames[i].text=slot.Caption;
            slotDates[i].text=slot.Legacy?"Original save  ·  kept separately":slot.ModifiedUtc.ToLocalTime().ToString("dd MMM yyyy   HH:mm",CultureInfo.InvariantCulture);
            slotActions[i].text=saveMode?"Use name":"Load";
            SetSelected(slotNames[i],!slot.Legacy && slot.Name==grid.ActiveSave);
        }
    }

    private void ChooseSlot(int row)
    {
        var slot=slots[savePage*RowsPerPage+row];
        menuFeedback.text="";
        if(saveMode){menuInput.text=slot.Name;return;}
        if(atTitle)TryMenuAction(()=>grid.LoadColony(slot));
        else Confirm("Load saved game?","Open “"+slot.Caption+"”? Unsaved progress in the current colony will be lost.","Load game",()=>grid.LoadColony(slot));
    }

    private void SubmitColony()
    {
        menuFeedback.text="";
        if(saveMode)
        {
            TryMenuAction(()=>
            {
                string name=ColonySaves.Clean(menuInput.text);
                var match=ColonySaves.List().Find(slot=>!slot.Legacy && string.Equals(slot.Name,name,StringComparison.OrdinalIgnoreCase));
                if(match==null)CommitSave(name);
                else Confirm("Replace saved game?","Replace “"+match.Name+"” with the current colony? Use a different name to keep both.","Replace",()=>CommitSave(match.Name));
            });
            return;
        }
        if(!int.TryParse(menuInput.text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int seed))
        {
            menuFeedback.text="Enter a whole number from −2147483648 to 2147483647, or choose Random.";
            return;
        }
        if(atTitle)TryMenuAction(()=>grid.StartColony(seed,true));
        else Confirm("Start a new colony?","Start from seed "+seed+"? Unsaved progress in the current colony will be lost.","Start new game",()=>grid.StartColony(seed,false));
    }

    private void CommitSave(string name)
    {
        grid.SaveColony(name);
        CloseColonyMenu(true);
    }
    internal void ConfirmReset()
    {
        Confirm("Reset this world?","Start over with seed "+grid.seed+"? Unsaved progress will be lost.","Reset world",()=>grid.StartColony(grid.seed,false));
    }
    private void Confirm(string heading,string message,string action,Action accept)
    {
        confirmHeading.text=heading;confirmMessage.text=message;confirmYes.text=action;
        pendingChoice=accept;
        confirmLayer.gameObject.SetActive(true);
    }
    private void ClearChoice()
    {
        pendingChoice=null;
        confirmLayer.gameObject.SetActive(false);
    }
    private void TryMenuAction(Action action)
    {
        try{action();}
        catch(Exception error){menuFeedback.text=error.Message;}
    }
    internal void MenuBack()
    {
        if(pendingChoice!=null){ClearChoice();return;}
        if(faq.gameObject.activeSelf){ShowFAQ(false);return;}
        if(!atTitle)CloseColonyMenu(true);
    }
    internal void CloseColonyMenu(bool returning)
    {
        if(EventSystem.current!=null)EventSystem.current.SetSelectedGameObject(null);
        front.gameObject.SetActive(false);
        CameraController.InputBlocked=TypingLogic;
        if(returning && resumeOnReturn && grid.isPaused && grid.World.PendingAlert.Length==0)grid.TogglePause();
    }
}
