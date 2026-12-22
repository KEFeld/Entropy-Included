using System;
using System.Collections.Generic;
using EntropyIncluded;
using K = EntropyIncluded.ColonyJobKind;
using D = EntropyIncluded.DeviceKind;
using B = SandboxBrush;
using V = SandboxOverlay;

// Lessons observe the current colony. Nothing is spawned, reserved or switched on by the guide.
internal sealed class ColonyGuide
{
    internal const int Seed=3812;
    internal enum Step
    {
        Controls, Heat, Survey, Store, Mine, Expansion, Orders, Source, Element, Jacket, Tune, Battery, Wire, Charge, Window,
        Air, Scrub, Dry, Bed, Collect, Pour, Toilet, Intake, Planter, Pipe, Harvest, Balance,
        Ore, Smelt, Split, Polymer, Chips, Outdoors, Home
    }
    internal static readonly string[] Titles={
        "Take a look around", "A warmer welcome", "What’s in that cave?",
        "What came through?", "One lump of geology", "Room for one more", "Who does what?",
        "Unpack the little sun", "Give heat a way out", "Keep the heat in", "Check the polarity",
        "Somewhere for the watts", "Make the connection", "Catch the first charge", "A window underground",
        "A finite number of breaths", "Catch the carbon", "A lighter branch", "Dig a growing bed", "Borrow a bucket",
        "Water the bed", "The other end of lunch", "Tap the water", "Plant the algae",
        "Join the liquid line", "Lunch on a wire", "Read the limits", "Read the rock", "Smelt your first ore",
        "Split water safely", "Turn gas into plastic", "Make a microcontroller",
        "Beyond the pocket", "A rather long way home"
    };
    internal static string Chapter(Step s)=>s<=Step.Orders?"Arrival":s<=Step.Window?"Power":
        s<=Step.Balance?"Life support":s<=Step.Chips?"Industry":"Expedition";

    // r139 stored a signed one-based page number. New saves identify the lesson
    // by name so that moving a chapter does not change where the player resumes.
    internal static int RestorePage(int bookmark,string lessonName)
    {
        if(bookmark==0)return 0;
        int sign=Math.Sign(bookmark);
        if(!string.IsNullOrEmpty(lessonName))
            return Enum.TryParse(lessonName,out Step s) && Enum.IsDefined(typeof(Step),s)?sign*((int)s+1):0;
        if(bookmark>28 || bookmark< -28)return 0;
        int page=Math.Abs(bookmark);
        // The Peltier now goes in before the corners seal the socket.
        if(page==5 || page==6)return sign*((int)Step.Element+1);
        int mapped=page+(page<=2?3:page<=10?4:5);
        return sign*(mapped>(int)Step.Dry?mapped+1:mapped);
    }

    internal string Body,Hint,Status;
    internal B Tool;
    internal V? Overlay;
    internal bool Done,Reading;
    internal readonly List<(int x,int y)> Targets=new List<(int,int)>();
    private readonly EntropySimulation w;
    private readonly int left,floor;
    private SimulationDevice Device(D kind)=>w.Devices.Find(d=>d.Kind==kind && !d.ThermallyDestroyed);
    private void Mark(int x,int y){if(w.Contains(x,y))Targets.Add((x,y));}
    private void Mark(SimulationDevice d){if(d!=null)Mark(d.X,d.Y);}
    private void Site(int x,int y)=>Mark(left+x,floor+y);
    private bool Insulated(int x,int y)=>w.Contains(x,y) && w.At(x,y).Solid==SolidKind.Insulation;
    private void Order(K kind,string initial)
    {
        var job=w.Work.Jobs.Find(j=>j.Kind==kind && !j.Background);
        Status=job==null?initial:"Ordered · "+job.Status;
    }
    private void Build(D kind,K job,B tool,int x,int y,string prompt)
    {
        Tool=tool;
        var d=Device(kind);
        Done=d!=null;
        if(Done){Mark(d);Status="Installed at ("+d.X+", "+d.Y+")";}
        else {Site(x,y);Order(job,prompt);}
    }

    internal ColonyGuide(Step step,EntropySimulation world,V view,SimulationDevice selected,bool crew,bool pressureSeen=false,bool mixSeen=false,bool livable=false)
    {
        w=world;
        // The pocket has a fixed 12 x 7 interior, independent of the geology seed.
        left=w.Width/2-6;floor=Math.Min(w.Height/2-3,w.Height-13);
        var rtg=Device(D.HeatSource);
        int hx=rtg?.X??left-2,hy=rtg?.Y??floor+3;
        var peltier=w.Devices.Find(d=>d.Kind==D.Generator && !d.ThermallyDestroyed &&
            Math.Abs(d.X-hx)+Math.Abs(d.Y-hy)==1);
        var battery=Device(D.Battery);
        int dx=peltier!=null?peltier.X-hx:hx==left-2?1:!Insulated(hx+1,hy)?1:!Insulated(hx,hy+1)?0:
            !Insulated(hx-1,hy)?-1:0;
        int dy=peltier!=null?peltier.Y-hy:dx!=0?0:!Insulated(hx,hy+1)?1:-1;
        bool aligned=peltier!=null && peltier.Horizontal==(dx!=0);
        bool polarity=aligned && (dx+dy)*peltier.TerminalPolarity>0;
        bool linked=peltier!=null && battery!=null && step>=Step.Wire && step<=Step.Charge &&
            w.SameCircuit(peltier,battery);
        var planter=Device(D.AlgaePlanter);
        var vent=w.Devices.Find(d=>d.Kind==D.LiquidVent && !d.InlineValve);
        switch(step)
        {
            case Step.Controls:
                Body="Leave time paused for now. In Inspect, drag the map to pan and turn the wheel to zoom. Hover over a tile to read the inspector on the right.";
                Hint="The icons on the left switch views. Try Materials [1]. Find the water at the bottom right and the rock sealing us in.";
                Overlay=V.Materials;Reading=true;
                Status="Esc closes windows · C selects Inspect";
                break;
            case Step.Heat:
                Body="Open Temperature [2]. Click the scale button until it reads Livable scale. This highlights differences between 0 and 40 C around the crew.";
                Hint="Hover for exact readings. Look for nearby heat sources and cold rock that might help cool machinery. Base brings you back.";
                Overlay=V.Temperature;Done=view==V.Temperature && livable;
                Status=Done?"Temperature open · compare two tiles":view==V.Temperature?"Switch to Livable scale":"Open Temperature [2] while paused";
                break;
            case Step.Survey:
                Body="Before breaking into a cave, check Pressure [3] on both sides. Then open Gas mix [5] and hover inside. Look for CO2 and ammonia (NH3).";
                Hint="Even at equal pressure, gases mix. One pocket rich in CO2 or ammonia can poison the whole colony. Leave the wall intact if in doubt.";
                pressureSeen|=view==V.Pressure;mixSeen|=view==V.Composition;
                Done=pressureSeen && mixSeen;
                Overlay=pressureSeen?V.Composition:V.Pressure;
                Status=Done?"Both views checked · inspect the gas values":pressureSeen?"Now inspect the cave with Gas mix [5]":"Check Pressure [3] and Gas mix [5]";
                break;
            case Step.Store:
                Body="Return to Materials [1]. Click the stasis cabinet in the gold brackets. Scroll through the supplies. There is food, spare oxygen and one radioisotope heat source.";
                Hint="Nothing ages or heats up inside the cabinet. Esc closes it. The speed control at the top starts at 1×. Keep time paused until your first order.";
                Overlay=V.Materials;
                Mark(Device(D.StarterStore));Done=selected?.Kind==D.StarterStore;
                Status=Done?"Supplies checked · Esc to close":"Inspect the stasis cabinet";
                break;
            case Step.Mine:
                Body="Metal is in short supply. Luckily, rock is everywhere and our acoustic spanners can shape it into almost anything. Click Mine and dig out a square or two of the surrounding rock.";
                Hint="Try the marked square in the left wall. Press Space to unpause and let the crew work. Space pauses again.";
                Tool=B.MineJob;Site(-1,2);
                Done=w.Contains(left-1,floor+2) && !w.At(left-1,floor+2).IsSolid ||
                    w.Work.Piles.Exists(p=>p.Kind==SolidKind.Rock && p.Mass>=560) || rtg!=null;
                if(Done)Status="Rock recovered";else Order(K.Mine,"Mine one block · Space to run");
                break;
            case Step.Expansion:
                Body="Oops. Our air expanded into that hole. We brought a little atmosphere from home, but each room we dig spreads it thinner. Eventually it will be too thin to breathe.";
                Hint="Press Esc to put the spanner away. Try Gas mix [5]. The oxygen percentage can look fine even as the crew’s O2 pressure drops. Watch the top bar.";
                Overlay=V.Composition;Reading=true;
                var air=w.Contains(left+4,floor+1)?w.At(left+4,floor+1):null;
                Status=air==null || air.IsSolid?"Check pressure before expanding":
                    $"Pocket air {air.Pressure(w.CellVolume)/1000:0.0} kPa  ·  started at 101.3 kPa";
                break;
            case Step.Orders:
                Body="Open Crew at the top. Check where both colonists are going. You give orders. They fetch materials and choose where to stand.";
                Hint="Pin a job and press + or − for priority. Drag with Jobs / Cancel orders to clear a mistake. Priority 5 can put people at risk.";
                Done=crew;Status=Done?"Roster open · Esc to close":"Open Crew to see jobs and health";
                break;
            case Step.Source:
                Body="Build / Machines / RTG. Place it directly in the marked rock. The crew digs for you. It releases 8 kW of heat as soon as it leaves stasis.";
                Hint="Click Build again to fold the menu. Space pauses while you plan. Watch Temperature [2]. Even an RTG can melt.";
                Build(D.HeatSource,K.RTG,B.RTGJob,-2,3,"Place the RTG in the marked tile");
                break;
            case Step.Element:
                Body="Build / Machines / Peltier. Tap R until horizontal. Place it directly in the rock to the RIGHT of the RTG. Waste heat will warm the room.";
                Hint="It comes ready for the full 8 kW heat source. Only part becomes electricity. Watch the room temperature as the colony warms up.";
                Tool=B.PeltierJob;Mark(hx+dx,hy+dy);Done=aligned && rtg!=null;
                if(peltier==null)Order(K.Peltier,"Bridge the hot and cold sides");
                else Status=aligned?"Axis aligned with the source":"Inspect the Peltier · Change axis";
                break;
            case Step.Jacket:
                Body="We want a hot core so we can generate electricity. Choose Build / Structure / Insulation. Place it directly over rock around the RTG, including corners.";
                Hint="Work from left to right. Finish each marked column before starting the next so displaced air has a way out. Each tile takes 80 kg of rock.";
                Tool=B.InsulationJob;
                int count=0;
                for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)
                {
                    if((x==0 && y==0) || (x==dx && y==dy))continue;
                    if(Insulated(hx+x,hy+y))count++;else if(Targets.Count==0 || Targets[0].x==hx+x)Mark(hx+x,hy+y);
                }
                Done=rtg!=null && count==7 && peltier!=null;
                Status=rtg==null?"Unpack the RTG first":Insulated(hx+dx,hy+dy)?"Mine one face free for the Peltier":peltier==null?"Fit the Peltier first":count+" / 7 insulation tiles";
                break;
            case Step.Tune:
                Body="Press C and inspect the Peltier. The RTG heats its left side. Leave the default polarity to get positive voltage.";
                Hint="At 0.2 V/K, a 120 K difference makes 24 V. Reverse polarity only if the hot side is on the right.";
                Mark(peltier);
                Done=polarity && peltier.Enabled;
                Status=!aligned?"Align the Peltier first":!polarity?"Use Reverse wire polarity":!peltier.Enabled?"Enable the Peltier":
                    $"Limit {peltier.MaximumPower:0} W  ·  Rate {peltier.HeatConductance:0} W/K";
                break;
            case Step.Battery:
                Body="Build / Machines / Battery. Place it just inside the room, level with the RTG. Leave it at 24 V. It starts empty.";
                Hint="A full battery stops accepting power. You will need a load or a second way to shed heat before that happens.";
                Tool=B.BatteryJob;Done=battery!=null;
                if(Done){Mark(battery);Status=$"Battery installed · {battery.BatteryVoltage:0.#} V";}
                else
                {
                    int bx=hx+dx+(dx==0?2:0),by=hy+dy-(dx==0?0:2);
                    if(hx==left-2){bx=left;by=hy;}
                    if(w.Contains(bx,by) && !w.At(bx,by).IsSolid)Mark(bx,by);
                    Order(K.Battery,"Build an empty battery");
                }
                break;
            case Step.Wire:
                Body="Choose Build / Utilities / Wire. Click Wire again and pick Heavy copper. Fold the drawer. Drag from the Peltier straight right to the battery.";
                Hint="Only crossed borders connect. Wires can pass through rock. Touching a machine with the end of a wire connects it.";
                Tool=B.WireJob;Mark(peltier);Mark(battery);Done=linked;
                if(linked)Status="Peltier and battery share a circuit";else Order(K.Wire,"Connect the Peltier to the battery");
                break;
            case Step.Charge:
                Body="Open Electricity [7] and let the RTG warm up. At 0.2 V/K, a 120 K difference gives 24 V. The battery starts charging once the voltage rises above its setting.";
                Hint="Allow about 2–3 simulated minutes. Use the speed menu. If power stalls, check polarity, connections and the hot and cold sides.";
                Overlay=V.Electricity;Mark(battery);
                Done=view==V.Electricity && linked && battery.BatteryEnergy>0;
                Status=!linked?"Check the path to the battery":
                    $"{w.CircuitVoltage(battery.X,battery.Y):0.0} V  ·  {peltier.LastPower:0} W  ·  {battery.BatteryEnergy/1000:0.0} kJ stored";
                break;
            case Step.Window:
                Body="Optional experiment. Insulation keeps warmth in. Our Peltier now warms the room. For cooling, put a programmable hatch between the room and a sealed alcove of cold rock.";
                Hint="In Utilities, place a monitor in the room. Name it room in Logic. On the hatch, enable Logic and apply these two lines to open above 26 °C and close below 22 °C.";
                Status="if room.temperature > 26 then open = 1\nif room.temperature < 22 then open = 0";
                Reading=true;Overlay=V.Temperature;break;
            case Step.Air:
                Body="Open Gas mix [5]. Hover near the crew to see what they breathe. They consume oxygen and exhale CO2. Compare Pressure [3] before opening any cave.";
                Hint="The crew need oxygen pressure, even when the mix looks good. The top bar shows the lowest reading. Try Crew to see who is struggling.";
                Overlay=V.Composition;Done=view==V.Composition;
                Status=Done?"Gas mix open · hover over a room":"Open Gas mix [5]";
                break;
            case Step.Scrub:
                Body="Return to Materials [1]. Build / Machines / CO2 scrubber. Place a cartridge in open air. It captures CO2 without a wire, heats up and eventually fills.";
                Hint="A scrubber adds no oxygen. If O2 falls, use Machines / Deploy canister. Select Tank → room, open briefly and close again.";
                Build(D.Scrubber,K.Scrubber,B.ScrubberJob,5,2,"Fit one of the three scrubbers");
                break;
            case Step.Dry:
                var dryer=Device(D.Dehumidifier);
                if(dryer==null)
                {
                    Body="Fog makes it hard to see. Build / Machines / Dehumidifier. Place it just above the battery. Leave it disconnected for now.";
                    Hint="It condenses water vapour into droplets. Watch where they land. The machine also warms the room.";
                    Tool=B.DehumidifierJob;
                    if(battery!=null)Mark(battery.X,battery.Y+1);
                    Order(K.Dehumidifier,"Optional · install a dehumidifier");
                }
                else if(dryer.MaximumPower>150)
                {
                    Body="Press C and select the dehumidifier. Use Power limit − to bring it down to 150 W. Three clicks halve 1,200 W to 600, then 300, then 150.";
                    Hint="At 24 V that cuts the current from 50 A to 6.25 A. A short branch can now use our cheapest wire.";
                    Tool=B.Inspect;Mark(dryer);Status=$"Power limit · {dryer.MaximumPower:0} W";
                }
                else
                {
                    Body="Open Utilities / Wire. Click Wire again and choose Light copper. Drag from the battery up to the dehumidifier. Keep the main line heavy.";
                    Hint="Inspect the water output. Once the air reaches the humidity target, the dryer can idle. Check its draw on Electricity [7].";
                    Mark(battery);Mark(dryer);Tool=B.WireJob;
                    Done=w.SameCircuit(battery,dryer);
                    if(Done)Status=$"Connected · {Math.Max(0,-dryer.LastPower):0} W · {dryer.LastHeatFlow*3600:0.00} kg/h";
                    else Order(K.Wire,"Connect the light branch");
                }
                break;
            case Step.Bed:
                Body="On the left, drag Mine across the three marked floor blocks. The shallow pit will keep fertiliser out of your drinking pool on the right.";
                Hint="Keep a solid bottom. The crew can step out of a one-tile dip. Leave the tiles above the pit open to room air.";
                Tool=B.MineJob;int dug=0;
                for(int x=0;x<=2;x++)
                    if(w.Contains(left+x,floor-1) && !w.At(left+x,floor-1).IsSolid)dug++;else Site(x,-1);
                Done=dug==3;Status=dug+" / 3 floor blocks removed";
                for(int x=0;x<=2;x++)
                {
                    if(!w.Contains(left+x,floor-2))continue;
                    double rock=w.At(left+x,floor-2).Temperature-273.15;
                    if(rock>5 && rock<40)continue;
                    Status=$"Check Temperature [2]  ·  rock below {rock:0} °C";
                    Hint="Algae need 5 to 40 °C. Check below the floor before digging. Insulate the bed from extreme temperatures or choose another site.";
                    break;
                }
                break;
            case Step.Collect:
                Body="Build / Life support / Collect water. Choose One trip on the bottom bar. Mark one wet tile in the right pool. Wait for the crew to store up to 200 L.";
                Hint="Leave water for drinking. If you chose Drain tile, use Jobs / Cancel orders after one trip and return any extra water.";
                Tool=B.CollectWaterJob;Site(9,-1);
                double litres=0;
                foreach(var p in w.Work.Piles)if(p.Kind==SolidKind.WaterCargo && w.DeviceAt(p.X,p.Y)?.Kind==D.StarterStore)litres+=p.Mass;
                bool collecting=w.Work.Jobs.Exists(j=>j.Kind==K.CollectWater);
                Done=litres>0 && !collecting;
                Status=$"{litres:0.#} L stored"+(litres>0 && collecting?" · cancel collection now":"");
                break;
            case Step.Pour:
                Body="Life support / Dump stored water. Enter 200 L and click inside the new pit. Water spreads sideways. A short load is fine.";
                Hint="Each click queues another delivery. Pin the job to edit its amount. Add carbonate works the same way. Keep it away from drinking water.";
                Tool=B.DumpWaterJob;Site(1,-1);
                double water=0;
                for(int x=0;x<=2;x++)if(w.Contains(left+x,floor-1))water+=w.At(left+x,floor-1).BulkWater;
                Done=water>.01;
                if(Done)Status=$"{water:0.#} L in the growing bed";else Order(K.DumpWater,"Pour into the left pit");
                break;
            case Step.Toilet:
                Body="Build / Life support / Dry toilet. Put it in the leftmost tile of the pit. Yes, in the shallows. Its waste mixes straight into the water, carrying nitrogen for our algae.";
                Hint="No power or plumbing needed here. Check Gas mix for ammonia. Keep wastewater separate and dilute it if the smell gets out of hand.";
                Build(D.Toilet,K.Toilet,B.ToiletJob,0,-1,"Install the toilet at the left end");
                break;
            case Step.Intake:
                Body="Build / Utilities / Liquid vent. Put it in the middle tile of the pit. This opening lets water enter a pipe. Both ways is fine for this shallow bed.";
                Hint="Vents are passive. If the planter is higher than the water supply, add a powered liquid pump pointing towards it.";
                Tool=B.LiquidVentJob;Done=vent!=null;
                if(Done){Mark(vent);Status="Liquid vent installed";}else{Site(1,-1);Order(K.LiquidVent,"Install the submerged intake");}
                break;
            case Step.Planter:
                Body="Build / Life support / Algae planter. Place it in the rightmost tile beside the vent. Keep it open to CO2 in the room and between 5 and 40 °C.";
                Hint="Bo suggests naming it Basil. It needs water carrying dissolved nitrogen. Next we’ll check the built-in pipe connection.";
                Build(D.AlgaePlanter,K.AlgaePlanter,B.AlgaePlanterJob,2,-1,"Set the planter beside the vent");
                break;
            case Step.Pipe:
                Body="Build / Utilities / Liquid pipe. Drag from the submerged vent to the planter. Open Pipes [6] and inspect the line to check its contents.";
                Hint="Pipes follow your stroke just like wires. An empty pipe can mean a dry intake, a closed valve or too little pressure.";
                Tool=B.LiquidPipeJob;Mark(vent);Mark(planter);
                Done=w.GuideLiquidPath(vent,planter);
                if(Done)
                {
                    Status="Intake connected to the planter";
                    Body="Open Pipes [6] and check the line. The intake is already connected. For longer runs, drag Liquid pipe from the vent across each border to the planter.";
                    Tool=B.Inspect;Overlay=V.Pipes;
                }
                else Order(K.LiquidPipe,"Join the vent to the planter");
                break;
            case Step.Harvest:
                Body="Run Heavy copper wire from the battery right to the column above the planter, then down onto it. It makes algae bars and oxygen. Inspect it to see what limits growth.";
                Hint="The planter can draw up to 8 kW. Our RTG produces 8 kW of heat. Only a fraction becomes electricity. Watch the battery.";
                Tool=B.WireJob;Mark(battery);Mark(planter);
                Done=w.SameCircuit(battery,planter);
                Status=planter==null?"Build a planter first":!Done?"Connect power to the planter":
                    planter.LastProduction>0?$"Growing · {planter.LastProduction*3600:0.###} kg carbon/h":"Wired · inspect the planter for limits";
                break;
            case Step.Balance:
                Body="Inspect the planter. If it needs nitrogen, wait for a toilet visit. Short of CO2? Pause the scrubber and watch Gas mix. If charge falls, lower the planter’s power limit.";
                Hint="Use History to spot a trend before it becomes an emergency. A falling battery is a useful warning. So is a hot, fully charged one.";
                Mark(planter);Done=planter!=null && selected==planter;
                Status=planter==null?"Inspect a planter when ready":planter.LastProduction>0?
                    $"Growing · {planter.LastProduction*3600:0.###} kg carbon/h":string.IsNullOrEmpty(planter.ProcessStatus)?"Check the planter’s status":planter.ProcessStatus;
                break;
            case Step.Ore:
                Body="Inspect coloured rock beyond the pocket. Rust carries iron, blue aluminium and teal copper. Mine some ore. Use Structure / Ladder to keep a route back.";
                Hint="Read the grade before digging. Check heat, gas and pressure on both sides of a wall. Leave a barrier between yourself and a bad surprise.";
                Tool=B.MineJob;
                Done=w.Work.Piles.Exists(EntropySimulation.IsRefinableOre);
                if(Done)Status="Ore available";else Order(K.Mine,"Find and mine metal-bearing rock");
                break;
            case Step.Smelt:
                Body="Build / Machines / Refinery. Leave its right side open for oxygen and connect power. Auto accepts available ore. The crew haul feed within three tiles.";
                Hint="Open History to see output. Metal and rock appear here. If the battery drains, stop the planter while you smelt.";
                Tool=B.RefineryJob;
                var refinery=Device(D.Refinery);Mark(refinery);
                Done=refinery!=null && refinery.TotalProduction>0;
                if(refinery==null)Order(K.Refinery,"Build and power a refinery");
                else Status=Done?"First batch processed":refinery.ProcessStatus;
                break;
            case Step.Split:
                Body="Machines / Electrolyser splits water into H2 and O2. Open Ports and route magenta hydrogen and light blue oxygen to separate gas lines before connecting power.";
                Hint="Dark blue is water. Open ports can exchange with the room. Keep hydrogen away from oxygen, heat and sparks.";
                Note(B.ElectrolyserJob,"Plan the outlets before switching on");break;
            case Step.Polymer:
                Body="Feed a Plastic reactor hydrogen and CO2. In Ports, choose a side for each, then drag pipes across those edges. Drain the water output and route grey exhaust away.";
                Hint="Orange marks CO2. Check Temperature [2]. Leave room for cooling. Distant white crystals supply carbonate, which can release CO2 and ammonia.";
                Note(B.FabricatorJob,"Two gas feeds · waste gas · water");break;
            case Step.Chips:
                Body="Build a Microcontroller maker near storage. For each controller it needs 0.6 kg of metal-free rock, 0.2 kg copper and 0.2 kg plastic within three tiles.";
                Hint="Save controllers by choosing manual vents. Programmable equipment has Logic and History. Variables lists the readings and controls.";
                Note(B.ChipFabricatorJob,"Reserve controllers for the maker");break;
            case Step.Outdoors:
                Body="Use an airlock before opening the colony to a new atmosphere. Order a mask or suit at a Gear workstation. Pipe breathable gas to a Filling station.";
                Hint="Select a nearby colonist, choose gear, fill its cylinder and put it on. A mask needs ambient pressure. A suit supplies its own. Check the mix!";
                Note(B.GearWorkstationJob,"Check tank contents before departure");break;
            case Step.Home:
                Body="Somewhere above you is the sky. Build a Rescue rocket on a supported 3 × 5 site with a clear path up. Supply liquid oxygen, liquid hydrogen, water and food.";
                Hint="Save from the top-right menu. Reopen Tutorial any time. Home Office has classified the return flight as a routine test. Bo has requested a second opinion.";
                Note(B.RescueRocketJob,"From here, the experiments are yours.");break;
        }
        if(!Done && step>=Step.Source && step<=Step.Jacket)
        {
            foreach(var j in w.Work.Jobs)
            {
                if(Math.Abs(j.X-hx)>1 || Math.Abs(j.Y-hy)>1 || !w.Work.AirTrapped(j))continue;
                Targets.Clear();Mark(j.X,j.Y);Tool=B.MineJob;
                Status=$"Trapped air at ({j.X}, {j.Y})";
                Body="The marked block would trap air. The crew needs somewhere to push it. A diagonal gap won’t work. Leave this order in place.";
                Hint="Mine rock or insulation beside it. Let the crew finish the blocked tile before you close the gap. Next time, build from the back towards the room.";
                break;
            }
        }
    }
    private void Note(B tool,string text){Tool=tool;Reading=true;Status=text;}
}

namespace EntropyIncluded
{
    public sealed partial class EntropySimulation
    {
        internal bool SameCircuit(SimulationDevice a,SimulationDevice b)
            =>a!=null && b!=null && Circuit(a.X,a.Y).Contains(Index(b.X,b.Y));

        internal bool GuideLiquidPath(SimulationDevice a,SimulationDevice b)
        {
            if(a==null || b==null)return false;
            int start=Index(a.X,a.Y),end=Index(b.X,b.Y);
            if(LiquidPipes[start]==null || LiquidPipes[end]==null)return false;
            var seen=new HashSet<int>{start};
            var visit=new List<int>{start};
            for(int k=0;k<visit.Count;k++)for(int d=0;d<4;d++)
            {
                int i=visit[k];
                if(!PipeLinkOpen(LiquidPipes,i,d))continue;
                int next=PipeNeighbour(i,d);
                if(next==end)return true;
                if(seen.Add(next))visit.Add(next);
            }
            return false;
        }
    }
}
