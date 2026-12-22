using System;
using EntropyIncluded;
using UnityEngine;

public partial class GridManager
{
    private Sprite toiletSprite,algaeSprite;
    private Texture2D toiletTexture,algaeTexture;
    private void EnsureNeedsSprites()
    {
        if(toiletSprite!=null)return;
        toiletSprite=CreateNeedsSprite(false,out toiletTexture);algaeSprite=CreateNeedsSprite(true,out algaeTexture);
    }
    private static Sprite CreateNeedsSprite(bool algae,out Texture2D texture)
    {
        const int n=64;var pixels=new Color[n*n];
        for(int y=0;y<n;y++)for(int x=0;x<n;x++)
        {
            Color c=new Color(0,0,0,0);
            if(algae)
            {
                if(x>=7 && x<=56 && y>=5 && y<=52)c=x<11 || x>52 || y<9 || y>48?new Color(.5f,.6f,.63f):new Color(.08f,.22f,.16f);
                if(x>=12 && x<=51 && y>=10 && y<=44)c=new Color(.12f,.45f,.24f);
                if(x>=14 && x<=49 && y>=11 && y<=42 && (x*7+y*3)%19<5)c=new Color(.45f,.8f,.28f);
                if(x>9 && x<55 && y>54 && y<59)c=new Color(.65f,.85f,1);
            }
            else
            {
                if(x>=34 && x<=53 && y>=29 && y<=57)c=x<38 || x>49 || y>53?new Color(.5f,.6f,.66f):new Color(.8f,.88f,.9f);
                if(x>=14 && x<=44 && y>=7 && y<=29)c=new Color(.72f,.81f,.84f);
                double a=(x-28)/19.0,b=(y-30)/9.0;
                if(a*a+b*b<1)c=a*a+b*b>.5?new Color(.9f,.95f,.96f):new Color(.08f,.15f,.2f);
                if(x>=17 && x<=43 && y>=5 && y<=10)c=new Color(.4f,.5f,.55f);
            }
            pixels[x+y*n]=c;
        }
        texture=new Texture2D(n,n,TextureFormat.RGBA32,false,true);texture.filterMode=FilterMode.Point;texture.SetPixels(pixels);texture.Apply(false,false);return Sprite.Create(texture,new Rect(0,0,n,n),new Vector2(.5f,.5f),n);
    }
    private string NeedsStoreDescription()
    {
        var inventory=new System.Text.StringBuilder("RAW MATERIALS (stored / total)");
        for(int k=1;k<PhysicsData.Solids.Length;k++)
        {
            if(k==(int)SolidKind.Rock || k==(int)SolidKind.MixedRock)continue;
            double stored=0,total=0;
            foreach(var pile in World.Work.Piles)if((int)pile.Kind==k && pile.Equipment==DeviceKind.None)
            {
                total+=pile.Mass;
                if(World.DeviceAt(pile.X,pile.Y)?.Kind==DeviceKind.StarterStore)stored+=pile.Mass;
            }
            if(k==(int)SolidKind.Carbonate)
            {
                if(total>0)inventory.Append($"\nAmmonium carbonate: {stored:0.###} / {total:0.###} kg");
                continue;
            }
            if(k==(int)SolidKind.Chip)
            {
                if(total>0)inventory.Append("\nMicrocontrollers: ").Append(stored.ToString("0")).Append(" / ").Append(total.ToString("0"));
                continue;
            }
            if(total>0)inventory.Append("\n").Append(k==(int)SolidKind.WaterCargo?"Water":((SolidKind)k).ToString()).Append(": ").Append(stored.ToString(k==(int)SolidKind.Plastic?"0.00":"0.#")).Append(" / ").Append(total.ToString(k==(int)SolidKind.Plastic?"0.00":"0.#")).Append((SolidKind)k==SolidKind.WaterCargo?" L":" kg");
        }
        var ore=new System.Collections.Generic.SortedDictionary<int,(double stored,double total)>();
        foreach(var pile in World.Work.Piles)
        {
            if(pile.Equipment!=DeviceKind.None || pile.Kind!=SolidKind.Rock && pile.Kind!=SolidKind.MixedRock)continue;
            int key=ColonyWork.OreBin(pile.Minerals);
            ore.TryGetValue(key,out var amount);
            amount.total+=pile.Mass;
            if(World.DeviceAt(pile.X,pile.Y)?.Kind==DeviceKind.StarterStore)amount.stored+=pile.Mass;
            ore[key]=amount;
        }
        foreach(var bin in ore)
            inventory.Append("\n").Append(ColonyWork.OreBinName(bin.Key)).Append(": ")
                .Append(bin.Value.stored.ToString("0.#")).Append(" / ").Append(bin.Value.total.ToString("0.#")).Append(" kg");
        var packed=new System.Collections.Generic.Dictionary<string,int>();
        foreach(var pile in World.Work.Piles)
            if(pile.Equipment!=DeviceKind.None && World.DeviceAt(pile.X,pile.Y)?.Kind==DeviceKind.StarterStore)
            {
                string name=pile.PackedMover!=null?(pile.PackedMover.IsHatch?"Hatch":"Fan"):
                    pile.Equipment==DeviceKind.GasPump && pile.PackedDevice!=null?GasPumpSpec.For(pile.PackedDevice.PumpModel).Name:
                    pile.Equipment==DeviceKind.GasCanister && pile.PackedDevice?.CanisterGas!=null?
                        "Gas canister ("+pile.StoredGasMass.ToString("0.##")+" kg gas, "+
                        (pile.PackedDevice.CanisterGas.Moles[0]*PhysicsData.MolarMass[0]).ToString("0.##")+" kg O2)":
                    pile.Equipment==DeviceKind.SpaceSuit?"Pressurized space suit":pile.Equipment==DeviceKind.CylinderMask?"Cylinder mask":pile.Equipment.ToString();
                packed[name]=packed.TryGetValue(name,out int count)?count+1:1;
            }
        if(packed.Count>0)inventory.Append("\n\nPACKED EQUIPMENT");
        foreach(var entry in packed)inventory.Append("\n").Append(entry.Key).Append(" × ").Append(entry.Value);
        if(!World.NeedsEnabled)return inventory.ToString();
        return inventory+"\n\nFOOD\nFood: "+(World.FoodCarbon*EntropySimulation.FoodBaseMassPerCarbon+EntropySimulation.NutrientMass(World.FoodNitrogen)).ToString("0.000")+" kg algae bars\nCarbon: "+World.FoodCarbon.ToString("0.000")+" kg | Hydrogen: "+(World.FoodCarbon*1.7*.00100814/.012012+World.FoodNitrogen*(EntropySimulation.NutrientMassFactor-1)).ToString("0.000")+" kg\nOxygen: "+(World.FoodCarbon*.015999/.012012).ToString("0.000")+" kg\nFood nitrogen: "+World.FoodNitrogen.ToString("0.0000")+" kg";
    }
    private string NeedsDeviceDescription(SimulationDevice d)
    {
        if(d.Kind==DeviceKind.Toilet)return "DRY TOILET\nTank: "+d.WasteWater.ToString("0.00")+" / "+d.WasteCapacity.ToString("0.00")+" kg\nWaste nitrogen: "+d.WasteNitrogen.ToString("0.00000")+" kg\nWastewater drains into this tile; use water pipes/pumps to collect it.\nPassable; no water supply or power required.";
        return "ALGAE PLANTER\n"+d.ProcessStatus+"\nDraw: "+(-d.LastPower).ToString("0.0")+" W / "+d.MaximumPower.ToString("0")+" W maximum\nFood production: "+(d.LastProduction*3600).ToString("0.000")+" / "+(d.ProcessingRate*3600).ToString("0.000")+" kg carbon/hour\nUses room CO2 and draws water and nitrogen from its pass-through water pipe.";
    }
    private bool ConfigureNeedsDevice(SimulationDevice d,int action)
    {
        if(d.Kind!=DeviceKind.Toilet && d.Kind!=DeviceKind.AlgaePlanter)return false;
        if(action==10)return false;
        if(action==3)d.Enabled=!d.Enabled;
        if(d.Kind==DeviceKind.AlgaePlanter && (action==4 || action==5))d.MaximumPower=PhysicsData.Clamp(d.MaximumPower*(action==4?.5:2),0,1e7);
        return true;
    }
    private void DisposeNeedsSprites()
    {
        foreach(var sprite in new[]{toiletSprite,algaeSprite})if(sprite!=null)Destroy(sprite);
        foreach(var texture in new[]{toiletTexture,algaeTexture})if(texture!=null)Destroy(texture);
    }
}
