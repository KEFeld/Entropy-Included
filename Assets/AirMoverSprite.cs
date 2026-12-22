using EntropyIncluded;
using UnityEngine;
// Code-native edge-device sprite: steel rim, teal rotor and direction arrow.
public static class AirMoverSprite
{
    public static Sprite CreatePrecipitation(int frame)
    {
        const int size=24;
        var pixels=new Color[size*size];
        for(int flake=0;flake<(frame==-2?23:7);flake++)
        {
            int x=2+(flake*7)%20;
            int y=(size+(flake*11)%size-(frame<0?0:3*frame))%size;
            pixels[y*size+x]=Color.white;
            if(frame<0)
            {
                pixels[y*size+x-1]=new Color(.73f,.83f,.91f);
                pixels[y*size+x+1]=new Color(.85f,.93f,1);
                if(y+1<size)pixels[(y+1)*size+x]=new Color(.9f,.97f,1);
            }
        }
        var texture=new Texture2D(size,size,TextureFormat.RGBA32,false,true);
        texture.filterMode=FilterMode.Point;texture.SetPixels(pixels);texture.Apply(false,false);
        return Sprite.Create(texture,new Rect(0,0,size,size),new Vector2(.5f,.5f),size);
    }

    public static Sprite CreateRocket(out Texture2D texture)
    {
        const int width=96,height=160,pixelsPerTile=32;
        var pixels=new Color[width*height];
        var outline=new Color(.09f,.13f,.18f);
        var steel=new Color(.65f,.72f,.78f);
        var enamel=new Color(.88f,.92f,.93f);
        var rust=new Color(.80f,.31f,.17f);
        var oxygen=new Color(.28f,.80f,1);
        var hydrogen=new Color(.78f,.48f,1);
        void RectFill(int x0,int y0,int x1,int y1,Color colour)
        {
            for(int y=y0;y<y1;y++)for(int x=x0;x<x1;x++)pixels[y*width+x]=colour;
        }
        for(int y=20;y<158;y++)for(int x=0;x<width;x++)
        {
            double dx=System.Math.Abs(x-47.5),half=y<115?32:
                32*System.Math.Sqrt(1-System.Math.Pow((y-115)/43.0,2));
            double fin=y<61?46-(y-20)*.44:0;
            if(dx>=half && dx>=fin)continue;
            Color colour=dx>=System.Math.Max(half,fin)-2 || y<22?outline:
                dx>=half?rust:x<30 || x>69?steel:enamel;
            if(dx<half-2 && (y==41 || y==112 || y==121))colour=steel;
            if(dx<half-2 && (y==37 || y==38 || y==115 || y==116))colour=rust;
            if(dx<half-2 && y%18==0 && (x==20 || x==75))colour=outline;
            pixels[y*width+x]=colour;
        }
        RectFill(34,128,62,141,outline);
        RectFill(36,130,60,139,new Color(.26f,.53f,.67f));
        RectFill(37,136,58,138,new Color(.64f,.85f,.91f));
        RectFill(47,129,49,140,outline);

        DrawTank(33,oxygen);
        DrawTank(63,hydrogen);
        DrawConnector(16,oxygen,33);
        DrawConnector(48,new Color(.34f,.89f,.60f),48);
        DrawConnector(80,hydrogen,63);
        void DrawTank(int center,Color colour)
        {
            RectFill(center-12,47,center+12,109,outline);
            RectFill(center-10,49,center+10,107,new Color(.15f,.21f,.27f));
            RectFill(center-9,51,center+9,105,new Color(.10f,.16f,.22f));
            RectFill(center-10,47,center+10,49,colour);
            for(int y=55;y<107;y+=8)RectFill(center-10,y,center-9,y+1,steel);
        }
        void DrawConnector(int center,Color colour,int tank)
        {
            RectFill(tank-2,26,tank+2,47,outline);
            RectFill(System.Math.Min(tank,center)-2,24,System.Math.Max(tank,center)+2,28,colour);
            RectFill(center-3,0,center+3,12,outline);
            RectFill(center-1,0,center+1,12,colour);
            RectFill(center-5,12,center+5,25,outline);
            RectFill(center-7,12,center+7,16,steel);
            RectFill(center-3,16,center+3,23,colour);
        }
        texture=new Texture2D(width,height,TextureFormat.RGBA32,false,true);
        texture.filterMode=FilterMode.Point;texture.SetPixels(pixels);texture.Apply(false,false);
        return Sprite.Create(texture,new Rect(0,0,width,height),new Vector2(.5f,.5f),pixelsPerTile);
    }

    public static Sprite CreatePriorityBadge(int rank,out Texture2D texture)
    {
        // Tiny bitmap digits stay legible without a world-space text canvas.
        string[] digits={"111101101101111","010110010010111","111001111100111",
            "111001111001111","101101111001001","111100111001111",
            "111100111101111","111001010010010","111101111101111","111101111001111"};
        const int size=16;
        var pixels=new Color[size*size];
        bool decimalRank=rank%10!=0;
        int left=decimalRank?2:4,right=decimalRank?13:11;
        for(int y=3;y<=13;y++)for(int x=left;x<=right;x++)
            pixels[y*size+x]=new Color(.08f,.12f,.15f,.93f);
        void Draw(int digit,int x0)
        {
            string rows=digits[digit];
            int scale=decimalRank?1:2;
            for(int row=0;row<5;row++)for(int col=0;col<3;col++)
            {
                if(rows[row*3+col]!='1')continue;
                for(int dy=0;dy<scale;dy++)for(int dx=0;dx<scale;dx++)
                    pixels[(decimalRank?6+(4-row):4+(4-row)*scale+dy)*size+x0+col*scale+dx]=Color.white;
            }
        }
        Draw(rank/10,decimalRank?3:5);
        if(decimalRank){pixels[6*size+7]=Color.white;Draw(rank%10,9);}
        texture=new Texture2D(size,size,TextureFormat.RGBA32,false,true);
        texture.filterMode=FilterMode.Point;texture.SetPixels(pixels);texture.Apply(false,false);
        return Sprite.Create(texture,new Rect(0,0,size,size),new Vector2(.5f,.5f),size);
    }

    public static Sprite CreateInputStatus(InputPowerState state,out Texture2D texture)
    {
        const int size=16;
        var pixels=new Color[size*size];
        Color accent=state==InputPowerState.Running?new Color(.25f,1,.54f):
            state==InputPowerState.Overvoltage?new Color(1,.32f,.29f):
            state==InputPowerState.Starved?new Color(1,.76f,.25f):new Color(.66f,.73f,.8f);
        for(int y=1;y<15;y++)for(int x=1;x<15;x++)
        {
            if((x==1 || x==14) && (y==1 || y==14))continue;
            bool glyph=false;
            switch(state)
            {
                case InputPowerState.Running:
                    glyph=x>=3 && x<=7 && System.Math.Abs(y-(10-x))<=1 ||
                          x>=7 && x<=12 && System.Math.Abs(y-(x-4))<=1;
                    break;
                case InputPowerState.Overvoltage:
                    glyph=(x==7 || x==8) && (y>=7 && y<=12 || y==4 || y==5);
                    break;
                case InputPowerState.Starved:
                    glyph=(x==7 || x==8) && y>=5 && y<=12 ||
                          y>=4 && y<=8 && System.Math.Abs(2*x-15)<=2*(y-4)+1 &&
                          System.Math.Abs(2*x-15)>=2*(y-5);
                    break;
                default:
                    glyph=x>=5 && x<=10 && (y==7 || y==8);
                    break;
            }
            pixels[y*size+x]=glyph?accent:new Color(.07f,.1f,.15f,.96f);
        }
        texture=new Texture2D(size,size,TextureFormat.RGBA32,false,true);
        texture.filterMode=FilterMode.Point;texture.SetPixels(pixels);texture.Apply(false,false);
        return Sprite.Create(texture,new Rect(0,0,size,size),new Vector2(.5f,.5f),size);
    }

    public static Sprite CreateBroken(out Texture2D texture)
    {
        const int size=24;
        var pixels=new Color[size*size];
        for(int y=0;y<size;y++)for(int x=0;x<size;x++)
        {
            int distance=System.Math.Min(System.Math.Abs(x-y),System.Math.Abs(x+y-size+1));
            if(distance<=3)pixels[x+y*size]=distance<=1?new Color(1,.30f,.22f):new Color(.18f,.06f,.05f);
        }
        texture=new Texture2D(size,size,TextureFormat.RGBA32,false,true);
        texture.filterMode=FilterMode.Point;
        texture.SetPixels(pixels);texture.Apply(false,false);
        return Sprite.Create(texture,new Rect(0,0,size,size),new Vector2(.5f,.5f),size);
    }
    public static Sprite CreatePump(bool liquid,out Texture2D texture,int ports=3,int outlet=1)
    {
        const int size=48;
        var pixels=new Color[size*size];
        var accent=liquid?new Color(.24f,.82f,.98f):new Color(1,.70f,.30f);
        for(int y=0;y<size;y++)for(int x=0;x<size;x++)
        {
            double dx=x-23.5,dy=y-23.5,r=System.Math.Sqrt(dx*dx+dy*dy);
            Color pixel=new Color(0,0,0,0);
            int horizontal=dx<0?1:2,vertical=dy<0?4:8;
            double across=(ports&horizontal)!=0 && (ports&vertical)!=0
                ?System.Math.Min(System.Math.Abs(dx),System.Math.Abs(dy)):
                (ports&horizontal)!=0?System.Math.Abs(dy):
                (ports&vertical)!=0?System.Math.Abs(dx):double.PositiveInfinity;
            if(across<4 || across<7 && System.Math.Max(System.Math.Abs(dx),System.Math.Abs(dy))>17)
                pixel=across<2?accent:new Color(.29f,.37f,.44f);
            if(r<17)pixel=r>14?new Color(.47f,.57f,.64f):new Color(.06f,.12f,.17f);
            if(liquid)
            {
                double along=outlet==0?-dx:outlet==1?dx:outlet==2?-dy:dy;
                double acrossArrow=System.Math.Abs(outlet<2?dy:dx);
                if(along>=-9 && along<=2 && acrossArrow<2.5 ||
                    along>=0 && along<11 && acrossArrow<.7*(11-along))pixel=accent;
            }
            else if(r<11)
            {
                double angle=System.Math.Atan2(dy,dx)+r*.13;
                if(r<3 || System.Math.Cos(5*angle)>.15)pixel=accent;
            }
            pixels[x+y*size]=pixel;
        }
        texture=new Texture2D(size,size,TextureFormat.RGBA32,false,true);
        texture.filterMode=FilterMode.Point;
        texture.SetPixels(pixels);texture.Apply(false,false);
        return Sprite.Create(texture,new Rect(0,0,size,size),new Vector2(.5f,.5f),size);
    }
    public static Sprite CreateVent(out Texture2D texture)
    {
        const int n=64;var pixels=new Color[n*n];for(int y=0;y<n;y++)for(int x=0;x<n;x++){double dx=(x-31.5)/32,dy=(y-31.5)/32,r=dx*dx+dy*dy;pixels[x+y*n]=r<.07?new Color(.025f,.04f,.055f):r<.105?new Color(.65f,.73f,.78f):r<.13?new Color(.2f,.28f,.33f):new Color(0,0,0,0);}
        texture=new Texture2D(n,n,TextureFormat.RGBA32,false,true);texture.filterMode=FilterMode.Point;texture.SetPixels(pixels);texture.Apply(false,false);return Sprite.Create(texture,new Rect(0,0,n,n),new Vector2(.5f,.5f),n);
    }
    public static Sprite CreatePipe(int mask,bool liquid,out Texture2D texture,float level=1,bool insulated=false,bool ruptured=false,bool pressure=false)
    {
        const int n=32;var pixels=new Color[n*n];
        for(int y=0;y<n;y++)for(int x=0;x<n;x++)
        {
            bool horizontal=(mask&1)!=0 && x<=16 || (mask&2)!=0 && x>=15,vertical=(mask&4)!=0 && y<=16 || (mask&8)!=0 && y>=15;
            int sleeve=insulated?3:0;
            bool rim=horizontal && y>=11-sleeve && y<=20+sleeve || vertical && x>=11-sleeve && x<=20+sleeve ||
                x>=10-sleeve && x<=21+sleeve && y>=10-sleeve && y<=21+sleeve;
            bool fill=horizontal && y>=14 && y<=17 || vertical && x>=14 && x<=17 || x>=13 && x<=18 && y>=13 && y<=18;
            if(liquid && fill && !pressure){bool column=vertical && x>=14 && x<=17;fill=level>0 && y<=(column?31*level:13+4*level);}
            if(ruptured && x>=9 && x<=22 && y>=9 && y<=22)
            {
                int across=x-(15+(y%5<2?-2:2));
                if(System.Math.Abs(across)<=2)
                {
                    pixels[x+y*n]=System.Math.Abs(across)==2?new Color(1,.27f,.13f):new Color(.09f,.03f,.025f);
                    continue;
                }
            }
            pixels[x+y*n]=pressure?(fill?Color.white:rim?new Color(.32f,.32f,.32f):new Color(0,0,0,0)):fill?(liquid?GridManager.FluidColours[4]:GridManager.OtherFluidColour):rim?new Color(.27f,.35f,.41f):new Color(0,0,0,0);
        }
        texture=new Texture2D(n,n,TextureFormat.RGBA32,false,true);texture.filterMode=FilterMode.Point;texture.SetPixels(pixels);texture.Apply(false,false);return Sprite.Create(texture,new Rect(0,0,n,n),new Vector2(.5f,.5f),n);
    }
    public static Sprite CreateCanister(out Texture2D texture)
    {
        const int size=64;
        var pixels=new Color[size*size];
        for(int y=7;y<58;y++)for(int x=16;x<48;x++)
        {
            int edge=y<14?21-(y-7)/2:y>46?18+(y-46)/2:17;
            if(y>=52)
            {
                if(x>=28 && x<=35 || y>=54 && y<=57 && x>=24 && x<=39)
                    pixels[x+y*size]=y>=54?new Color(.86f,.72f,.31f):new Color(.33f,.38f,.40f);
                continue;
            }
            if(x<edge || x>63-edge)continue;
            float light=1-System.Math.Abs(x-27)/25f;
            bool stripe=y>=26 && y<=36;
            pixels[x+y*size]=x==edge || x==63-edge || y==7?new Color(.09f,.19f,.23f):
                stripe?OxygenStripe(light):new Color(.13f*light,.68f*light,.77f*light);
        }
        texture=new Texture2D(size,size,TextureFormat.RGBA32,false,true);
        texture.filterMode=FilterMode.Point;texture.SetPixels(pixels);texture.Apply(false,false);
        return Sprite.Create(texture,new Rect(0,0,size,size),new Vector2(.5f,.5f),size);
    }
    private static Color OxygenStripe(float light)
    {
        var oxygen=GridManager.FluidColours[0];
        return new Color(oxygen.r*light,oxygen.g*light,oxygen.b*light);
    }

    public static Sprite CreateIndustrial(DeviceKind kind,out Texture2D texture)
    {
        const int size=48;
        var pixels=new Color[size*size];
        var dark=new Color(.12f,.18f,.23f);
        var steel=new Color(.53f,.62f,.67f);
        var light=new Color(.80f,.87f,.89f);
        var copper=new Color(.87f,.50f,.29f);
        var amber=new Color(1f,.67f,.27f);
        var teal=new Color(.26f,.76f,.70f);
        switch(kind)
        {
            case DeviceKind.Refinery:
                // Hopper above a tall furnace and a short unloading chute.
                Fill((x,y)=>y>=28 && y<43 && System.Math.Abs(x-23)<(y-23),steel);
                Fill((x,y)=>y>=33 && y<40 && System.Math.Abs(x-23)<(y-28),dark);
                Box(14,5,33,30,steel);Box(17,9,30,27,dark);
                Box(31,11,41,17,steel);
                Box(21,13,26,20,amber);Box(22,15,25,21,light);
                break;
            case DeviceKind.Electrolyser:
                // Two open electrode chambers on a common pedestal.
                Box(6,5,42,11,steel);Box(19,10,29,38,dark);
                Box(8,11,21,36,steel);Box(27,11,40,36,steel);
                Box(11,14,18,33,dark);Box(30,14,37,33,dark);
                Box(11,14,18,24,GridManager.FluidColours[4]);Box(30,14,37,24,GridManager.FluidColours[4]);
                Box(13,22,16,42,light);Box(32,22,35,42,light);
                break;
            case DeviceKind.FuelCell:
                // Horizontal stack of plates and a contrasting terminal bar.
                Box(7,14,40,33,dark);Box(5,13,10,35,steel);Box(38,13,43,35,steel);
                for(int x=13;x<=34;x+=7){Box(x,10,x+3,38,steel);Box(x+1,16,x+2,30,teal);}
                Box(18,5,29,10,copper);Box(8,8,39,10,dark);
                break;
            case DeviceKind.Fabricator:
                // Sloping feed bin into the barrel of a plastic extruder.
                Fill((x,y)=>y>=22 && y<=41 && x>=6 && x<=y-7,steel);
                Box(7,13,26,23,steel);Box(11,15,42,20,dark);Box(27,16,40,18,copper);
                Box(13,7,36,12,steel);Box(39,14,44,21,light);
                Box(10,30,21,36,dark);
                break;
            case DeviceKind.ChipFabricator:
                // A printed circuit board with exposed tracks and gold pins.
                Box(8,7,39,40,steel);Box(10,9,37,38,new Color(.13f,.39f,.32f));
                for(int p=13;p<37;p+=5){Box(p,4,p+2,13,amber);Box(p,34,p+2,43,amber);}
                Box(13,20,35,26,copper);Box(16,16,32,31,dark);Box(19,19,29,28,teal);
                Box(21,22,26,25,light);
                break;
            case DeviceKind.HaberBosch:
                // Unequal pressure vessels joined by a visible manifold.
                Circle(19,32,11,steel);Box(8,14,30,32,steel);Circle(19,14,11,steel);
                Box(12,12,26,33,dark);Box(12,17,26,21,copper);
                Circle(35,17,8,steel);Box(31,14,39,23,dark);
                Box(29,27,37,31,copper);Box(34,21,37,30,copper);Box(9,4,38,7,steel);
                break;
            case DeviceKind.AmmoniaCatalyst:
                // Round catalyst bed with visible pellets.
                Circle(23,24,17,steel);Circle(23,24,13,dark);
                Box(4,20,8,27,steel);Box(38,20,43,27,steel);
                for(int y=17;y<=31;y+=7)for(int x=15;x<=32;x+=8)Circle(x,y,2,amber);
                Box(12,5,35,8,steel);
                break;
            case DeviceKind.VoltageRegulator:
                // Two copper windings on a common laminated core.
                Box(9,11,38,36,steel);Box(12,15,35,32,dark);
                for(int i=0;i<4;i++){Box(6,13+6*i,20,15+6*i,copper);Box(27,13+6*i,41,15+6*i,copper);}
                Box(22,8,25,39,light);
                break;
            case DeviceKind.FillingStation:
                Box(5,5,42,9,steel);
                for(int x=9;x<=27;x+=18){
                    Box(x,10,x+11,32,teal);Box(x+2,12,x+4,30,light);
                    Box(x+3,33,x+8,36,steel);Box(x+5,37,x+6,40,copper);
                }
                Box(14,40,33,42,copper);Box(19,36,28,45,steel);Box(21,38,26,43,light);
                Box(23,39,24,42,dark);
                break;
            case DeviceKind.GearWorkstation:
                Box(7,17,41,21,steel);Box(10,5,14,17,steel);Box(33,5,37,17,steel);
                Box(14,27,35,31,steel);Box(26,20,34,27,steel);
                Box(10,31,16,36,light);Box(35,31,39,36,light);Box(19,32,29,34,copper);
                break;
            default:
                Box(8,7,39,39,steel);Box(12,11,35,35,dark);Box(16,22,31,28,teal);
                break;
        }
        texture=new Texture2D(size,size,TextureFormat.RGBA32,false,true);
        texture.filterMode=FilterMode.Point;
        texture.SetPixels(pixels);
        texture.Apply(false,false);
        return Sprite.Create(texture,new Rect(0,0,size,size),new Vector2(.5f,.5f),size);

        void Box(int x0,int y0,int x1,int y1,Color colour)
        {
            for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)pixels[x+y*size]=colour;
        }
        void Circle(int cx,int cy,int r,Color colour)
            =>Fill((x,y)=>(x-cx)*(x-cx)+(y-cy)*(y-cy)<=r*r,colour);
        void Fill(System.Func<int,int,bool> inside,Color colour)
        {
            for(int y=0;y<size;y++)for(int x=0;x<size;x++)if(inside(x,y))pixels[x+y*size]=colour;
        }
    }
    public static Sprite CreateControl(bool hatch,out Texture2D texture)
    {
        const int n=64;var pixels=new Color[n*n];
        for(int y=0;y<n;y++)for(int x=0;x<n;x++)
        {
            Color c=new Color(0,0,0,0);
            if(hatch){if(x>5 && x<59 && y>1 && y<63)c=new Color(.55f,.63f,.69f);if(x>12 && x<52 && y>6 && y<58)c=new Color(.1f,.18f,.24f);if(x>16 && x<48 && y>8 && y<56)c=y%12<3?new Color(.95f,.7f,.25f):new Color(.3f,.4f,.45f);}
            else {if(x>10 && x<54 && y>8 && y<47)c=new Color(.55f,.65f,.7f);if(x>15 && x<49 && y>20 && y<42)c=new Color(.04f,.14f,.2f);if(x>18 && x<45 && y>25 && y<38)c=new Color(.2f,.95f,.75f);if(x>29 && x<34 && y>45 && y<60)c=new Color(.6f,.7f,.8f);if(x>17 && x<25 && y>12 && y<17)c=new Color(.9f,.5f,.15f);}
            pixels[x+y*n]=c;
        }
        texture=new Texture2D(n,n,TextureFormat.RGBA32,false,true);texture.filterMode=FilterMode.Point;texture.SetPixels(pixels);texture.Apply(false,false);return Sprite.Create(texture,new Rect(0,0,n,n),new Vector2(.5f,.5f),n);
    }
    public static Sprite CreateScaffold(bool ladder,out Texture2D texture)
    {
        const int n=64;Color[] pixels=new Color[n*n];
        for(int y=0;y<n;y++)for(int x=0;x<n;x++)
        {
            bool visible=ladder?((x>=18 && x<=23)||(x>=40 && x<=45)||(x>=18 && x<=45 && y%14<4)):(y>=29 && y<=34);
            bool stripe=ladder?(x==20 || x==42 || y%14==1):(y==33 || y==34);
            pixels[x+y*n]=!visible?new Color(0,0,0,0):stripe?new Color(.96f,.59f,.16f):new Color(.045f,.105f,.16f);
        }
        texture=new Texture2D(n,n,TextureFormat.RGBA32,false,true);texture.filterMode=FilterMode.Point;texture.SetPixels(pixels);texture.Apply(false,false);
        return Sprite.Create(texture,new Rect(0,0,n,n),new Vector2(.5f,.5f),n);
    }
    public static Sprite CreateWire(int mask,out Texture2D texture,int gauge=0,bool insulated=false,bool continuous=false)
    {
        const int n=32;var pixels=new Color[n*n];
        for(int y=0;y<n;y++)for(int x=0;x<n;x++)
        {
            bool horizontal=(mask&1)!=0 && x<=16 || (mask&2)!=0 && x>=15;
            bool vertical=(mask&4)!=0 && y<=16 || (mask&8)!=0 && y>=15;
            bool line=horizontal && (y>=13-gauge && y<=13 || y>=18 && y<=18+gauge) ||
                vertical && (x>=13-gauge && x<=13 || x>=18 && x<=18+gauge);
            int dx=2*x-31,dy=2*y-31;
            bool housing=!continuous && dx*dx+dy*dy<=100;
            bool contact=!continuous && dx*dx+dy*dy<=32;
            bool sleeve=horizontal && y>=12-gauge && y<=19+gauge ||
                vertical && x>=12-gauge && x<=19+gauge;
            if(insulated && sleeve && !housing)
            {
                pixels[x+y*n]=line?new Color(.85f,.94f,1):new Color(.42f,.53f,.65f);
                continue;
            }
            pixels[x+y*n]=contact?new Color(1,.79f,.46f):housing?new Color(.32f,.26f,.20f):
                line?new Color(.96f,.62f,.35f):sleeve?new Color(.28f,.22f,.18f):new Color(0,0,0,0);
        }
        texture=new Texture2D(n,n,TextureFormat.RGBA32,false,true);texture.filterMode=FilterMode.Point;texture.SetPixels(pixels);texture.Apply(false,false);return Sprite.Create(texture,new Rect(0,0,n,n),new Vector2(.5f,.5f),n);
    }
    public static Sprite CreateBattery(out Texture2D texture)
    {
        const int n=64;var pixels=new Color[n*n];
        for(int y=0;y<n;y++)for(int x=0;x<n;x++)
        {
            Color c=new Color(0,0,0,0);
            if(x>=10 && x<=52 && y>=5 && y<=54)c=x<14 || x>48 || y<9 || y>50?new Color(.5f,.58f,.65f):new Color(.12f,.2f,.27f);
            if(y>54 && y<61 && (x>=16 && x<=23 || x>=39 && x<=46))c=new Color(.85f,.7f,.35f);
            if(x>25 && x<37 && y>20 && y<40 && System.Math.Abs(x-31+(y-30)/3)<3)c=new Color(1,.8f,.15f);
            pixels[x+y*n]=c;
        }
        texture=new Texture2D(n,n,TextureFormat.RGBA32,false,true);texture.filterMode=FilterMode.Point;texture.SetPixels(pixels);texture.Apply(false,false);return Sprite.Create(texture,new Rect(0,0,n,n),new Vector2(.5f,.5f),n);
    }
    public static Sprite CreateEquipment(bool cartridge,out Texture2D texture)
    {
        const int n=64;var pixels=new Color[n*n];
        for(int y=0;y<n;y++)for(int x=0;x<n;x++)
        {
            bool inside=cartridge?x>=23 && x<=40 && y>=10 && y<=42:x>=5 && x<=58 && y>=5 && y<=57;
            Color c=new Color(0,0,0,0);
            if(inside){bool rim=cartridge?x<26 || x>37 || y<14 || y>38:x<10 || x>53 || y<10 || y>52 || System.Math.Abs(x-y)<3 || System.Math.Abs(x+y-63)<3;c=rim?new Color(.25f,.3f,.34f):cartridge?new Color(.3f,.8f,.68f):new Color(.6f,.42f,.23f);}
            pixels[x+y*n]=c;
        }
        texture=new Texture2D(n,n,TextureFormat.RGBA32,false,true);texture.filterMode=FilterMode.Point;texture.SetPixels(pixels);texture.Apply(false,false);
        return Sprite.Create(texture,new Rect(0,0,n,n),new Vector2(.5f,.5f),n);
    }
    public static Sprite CreateColonyIcon(int kind,out Texture2D texture)
    {
        const int n=64;Color[] pixels=new Color[n*n];
        for(int y=0;y<n;y++)for(int x=0;x<n;x++)
        {
            bool mark=kind==0?(System.Math.Abs(x-y)<3 && x>10 && x<49 || y>43 && y<49 && x>8 && x<53):kind==1?((x<4 || x>59 || y<4 || y>59) && (x+y)%14<9):kind==2?(y<12+x%9 && y<28 && x>5 && x<59):(x>4 && x<60 && (System.Math.Abs(y-(x/16*16+6))<3 || x%16<3 && y>x-15 && y<x+7));
            pixels[x+y*n]=mark?Color.white:new Color(0,0,0,0);
        }
        texture=new Texture2D(n,n,TextureFormat.RGBA32,false,true);texture.filterMode=FilterMode.Point;texture.SetPixels(pixels);texture.Apply(false,false);
        return Sprite.Create(texture,new Rect(0,0,n,n),new Vector2(.5f,.5f),n);
    }
    public static Sprite Create(out Texture2D texture)
    {
        const int n=64;Color[] pixels=new Color[n*n];
        for(int y=0;y<n;y++)for(int x=0;x<n;x++)
        {
            double px=(x-31.5)/32,py=(y-31.5)/32,r=System.Math.Sqrt(px*px+py*py),angle=System.Math.Atan2(py,px);
            Color c=new Color(0,0,0,0);
            if(r<.95)c=new Color(.08f,.14f,.19f);
            if(r>.78 && r<.95)c=new Color(.65f,.72f,.77f);
            if(r<.74 && r>.17 && System.Math.Sin(angle*3+r*3)>.15)c=new Color(.2f,.75f,.8f);
            if(r<.18)c=new Color(.85f,.9f,.92f);
            // Small white arrow points along positive X.
            if(px>.35 && px<.68 && System.Math.Abs(py)<(.68-px)*.65)c=Color.white;
            pixels[x+y*n]=c;
        }
        texture=new Texture2D(n,n,TextureFormat.RGBA32,false,true);texture.filterMode=FilterMode.Point;texture.SetPixels(pixels);texture.Apply(false,false);
        return Sprite.Create(texture,new Rect(0,0,n,n),new Vector2(.5f,.5f),n);
    }
}
