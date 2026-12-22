using System;
using UnityEngine;

// Small pixel panorama for the title screen, generated once like the HUD symbols.
// Use a private seed so opening the menu never touches the colony's random state.
internal static class MenuLandscape
{
    internal static Texture2D Create(Color night)
    {
        const int width=320,height=114;
        var pixels=new Color[width*height];
        var random=new System.Random(82);
        Color RGB(int rgb)=>new Color((rgb>>16)/255f,((rgb>>8)&255)/255f,(rgb&255)/255f);
        void Dot(int x,int y,Color c)
        {
            if(x>=0 && x<width && y>=0 && y<height)pixels[y*width+x]=c;
        }
        void Box(int x,int y,int w,int h,int rgb)
        {
            for(int row=y;row<y+h;row++)for(int col=x;col<x+w;col++)Dot(col,row,RGB(rgb));
        }
        for(int y=0;y<height;y++)for(int x=0;x<width;x++)
        {
            float glow=Mathf.Clamp01((height-y)/76f);
            float amber=Mathf.Clamp01((69-y)/34f)*Mathf.Clamp01(1-Math.Abs(x-130)/193f);
            Color sky=Color.Lerp(night,RGB(0x246180),glow*glow);
            sky=Color.Lerp(sky,RGB(0xf6a55e),amber*amber);
            if(y>60 && y<109 && random.Next(115)==0)
                sky=Color.Lerp(sky,RGB(0xf0ffff),.25f+.75f*(float)random.NextDouble());
            Dot(x,y,sky);
        }
        foreach(int x in new[]{37,121,274})
        {
            int y=x==37?83:x==121?96:90;
            Box(x-1,y,3,1,0x4891a2);Box(x,y-2,1,5,0x4891a2);Dot(x,y,RGB(0xfafff4));
        }

        // A crescent with two separated arcs of ice and dust.
        for(int y=21;y<110;y++)for(int x=113;x<286;x++)
        {
            int u=x-202,v=y-62;
            double r=Math.Sqrt(u*u+v*v),h=v-.23*u;
            double ring=Math.Sqrt(u*u+28*h*h);
            if(r<39)
            {
                int bands=(int)(v+u*.15+.003*u*u);
                float lit=Mathf.Clamp01((float)(Math.Sqrt((u-14)*(u-14)+(v+10)*(v+10))-38)/4);
                var dark=Color.Lerp(RGB(0x163247),RGB(0x255269),(39-v)/78f);
                var light=Color.Lerp(RGB(0x4aa9b9),RGB(0xa6f3dc),(v+39)/78f);
                if(bands%12==1 || bands%12==2)light=Color.Lerp(light,RGB(0x388695),.22f);
                Dot(x,y,r>37.8 && lit>.6f?RGB(0xbef7df):Color.Lerp(dark,light,lit));
            }
            if((ring>50 && ring<68 || ring>70 && ring<72) && (r>=39 || h<0))
                Dot(x,y,RGB(ring>70?0x739fae:ring<54?0x46758b:h<0?0x86cbcd:0x477e91));
        }
        // Three successive ridgelines and a near ledge.
        for(int layer=0;layer<4;layer++)
        {
            int last=0;
            int[] values=layer==0?new[]{48,55,73,52,49,40,41,52,69,48,59}:
                layer==1?new[]{62,53,44,41,32,36,34,44,49,60,78}:
                layer==2?new[]{62,46,43,32,27,23,25,30,43,40,57}:
                new[]{36,30,32,30,10,6,9,17,19,28,34};
            int rock=layer==0?0x35657d:layer==1?0x204258:layer==2?0x10283f:0x091524;
            int rim=layer==0?0x6a969e:layer==1?0x447885:layer==2?0x305369:0x1c3948;
            for(int x=0;x<width;x++)
            {
                double f=(x%32)/32.0;
                int top=(int)(values[x/32]*(1-f)+values[x/32+1]*f+1.6*Math.Sin(x*.29+layer)+random.Next(3));
                if(layer==3 && x>47 && x<97)top=33;
                Box(x,0,1,top,rock);
                Box(x,top,1,1,rim);
                if(last>top && x<152)Box(x,top,1,last-top,layer==3?0x91634d:0xeba76c);
                if(layer<3 && top>last+1)Box(x,top-3,1,3,rim);
                if(random.Next(6)==0)Box(x,top-random.Next(3,9),random.Next(1,5),1,rim);
                last=top;
            }
        }

        void Explorer(int x,int y,int coat,int trim)
        {
            Box(x-3,y,2,6,0x07111e);Box(x+1,y,2,6,0x07111e);
            Box(x+2,y,2,1,trim);Box(x-2,y,1,3,coat);
            Box(x-4,y+4,9,8,0x081729);Box(x-3,y+5,7,6,coat);
            Box(x+3,y+5,1,5,trim);Box(x-5,y+5,3,5,0x435b6a);Box(x-5,y+8,2,1,trim);
            Box(x-3,y+11,7,6,trim);Box(x-2,y+17,5,1,trim);
            Box(x-2,y+12,7,4,0x102c42);Box(x+1,y+15,4,1,0x90e0ef);Box(x+4,y+13,1,2,0x35778f);
            Box(x-2,y+10,6,1,0x081729);
        }
        Explorer(62,34,0x237c83,0x99f5de);
        Explorer(76,34,0xb65835,0xffc572);
        Box(92,34,1,21,0x92aebb);Box(93,50,9,5,0x39aeab);Box(93,54,9,1,0x8befde);
        Box(96,52,3,1,0x114253);
        for(int y=0;y<height;y++)for(int x=0;x<width;x++)
        {
            float edge=Math.Min(Math.Min(x,width-1-x)/17f,Math.Min(y,height-1-y)/10f);
            int i=y*width+x;
            pixels[i]=Color.Lerp(night,pixels[i],Mathf.Clamp01(edge));
        }
        var texture=new Texture2D(width,height,TextureFormat.RGBA32,false,false);
        texture.filterMode=FilterMode.Point;texture.wrapMode=TextureWrapMode.Clamp;
        texture.SetPixels(pixels);texture.Apply(false,true);
        return texture;
    }
}
