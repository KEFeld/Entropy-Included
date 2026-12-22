using System;
using System.IO;
using EntropyIncluded;

public partial class GridManager
{
    private int initialWidth,initialHeight,initialSeed;
    private bool seedKnown=true;
    internal string ActiveSave {get;private set;}
    internal string SeedLabel=>seedKnown?seed.ToString():"Unknown (older save)";

    public void Save()=>OpenColonyMenu(true,false);
    public void Load()=>OpenColonyMenu(false,false);

    // Let any in-flight simulation slice and queued edits settle before showing
    // the blocking menu. Do not suspend an iterator halfway through a save.
    private void OpenColonyMenu(bool saving,bool reset)
    {
        bool wasRunning=!isPaused;
        AtBoundary(()=>
        {
            isPaused=true;
            pendingTime=manualStepRemaining=0;
            dragging=rectangleStroke=inspectHeld=inspectPanning=false;
            utilityStrokeLayer=0;
            buttonController.OpenColonyMenu(false,saving,wasRunning);
            if(reset)buttonController.ConfirmReset();
        },false);
    }

    internal void SaveColony(string name)
    {
        if(World.Fault!=null || World.IsBusy)throw new InvalidOperationException("Restore a valid state before saving.");
        name=ColonySaves.Clean(name);
        var snapshot=World.Capture();
        snapshot.GuidePage=buttonController.GuideBookmark;
        snapshot.GuideLesson=buttonController.CurrentLesson;
        snapshot.HasWorldSeed=seedKnown;
        snapshot.WorldSeed=seed;
        ColonySaves.Write(name,SaveCodec.Encode(snapshot));
        ActiveSave=name;
        Notify("Saved “"+name+"”.");
    }

    internal void LoadColony(ColonySaves.Slot slot)
    {
        // Validate the full snapshot before changing the active colony or HUD.
        WorldSnapshot state=null;
        var restored=ColonySaves.Read(slot,packed=>
        {
            var candidate=SaveCodec.Decode(packed,json=>UnityEngine.JsonUtility.FromJson<WorldSnapshot>(json));
            var next=EntropySimulation.Restore(candidate);
            if(Math.Abs(next.CellSize-1)>1e-9)throw new InvalidDataException("This save uses the old tile scale.");
            state=candidate;
            return next;
        },out bool backup);
        int page=ColonyGuide.RestorePage(state.GuidePage,state.GuideLesson);
        InstallWorld(restored,false);
        seedKnown=state.HasWorldSeed;
        seed=seedKnown?state.WorldSeed:initialSeed;
        ActiveSave=slot.Legacy || backup?null:slot.Name;
        EnterColony(page);
        Notify("Loaded “"+slot.Caption+"”."+(backup?" Recovered the backup.":"")+" Press Space to run.");
    }

    internal void StartColony(int newSeed,bool fromTitle,bool guided=false)
    {
        // The HUD needs a world to initialise. Reuse that pristine world when
        // the player accepts the original scene seed on first launch.
        if(!fromTitle || newSeed!=seed)GenerateColony(newSeed);
        seed=newSeed;
        seedKnown=true;
        ActiveSave=null;
        EnterColony(0);
        if(guided)buttonController.Welcome();
    }

    private void EnterColony(int page)
    {
        isPaused=true;
        SetSpeed(1);
        Message=null;
        TestingMode=false;
        EscapeToInspection();
        buttonController.RefreshToolMode();
        SetOverlay(SandboxOverlay.Materials);
        FocusStarter();
        RefreshVisuals();
        dirty=false;
        nextInterface=nextVisual=0;
        buttonController.CloseColonyMenu(false);
        buttonController.RestoreGuide(page);
        buttonController.Refresh(lastInspection);
        if(World.PendingAlert.Length>0)buttonController.ShowAlarm(World.PendingAlert);
    }
}
