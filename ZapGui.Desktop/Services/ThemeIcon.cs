using System;
using System.Collections.Generic;
using System.IO;
using Avalonia.Controls;
using Avalonia.Platform;
using SkiaSharp;

namespace ZapGui.Desktop.Services;

internal static class ThemeIcon
{
    private static readonly Dictionary<(int,int),WindowIcon> Cache=new();
    private static readonly Lazy<SKBitmap> Source=new(()=>
    {
        using var asset=AssetLoader.Open(new Uri("avares://ZapGui.Desktop/Assets/Icons/ZapGui.ico"));
        using var file=new MemoryStream();
        asset.CopyTo(file);
        var bytes=file.ToArray();
        using var reader=new BinaryReader(new MemoryStream(bytes));
        reader.BaseStream.Position=4;
        int count=reader.ReadUInt16();
        for(int i=0;i<count;i++)
        {
            reader.BaseStream.Position=6+i*16+8;
            int length=reader.ReadInt32(), start=reader.ReadInt32();
            if(bytes[start]==137 && bytes[start+1]==80)
                return SKBitmap.Decode(bytes.AsSpan(start,length).ToArray()) ?? throw new InvalidDataException();
        }
        throw new InvalidDataException();
    });

    internal static WindowIcon Get(int tone,int status)
    {
        if(Cache.TryGetValue((tone,status),out var cached)) return cached;
        using var buffer = new MemoryStream(Render(tone,status));
        return Cache[(tone,status)]=new WindowIcon(buffer);
    }

    internal static byte[] Render(int tone,int status)
    {
        var source=Source.Value;
        using var bitmap=new SKBitmap(64,64);
        using var canvas=new SKCanvas(bitmap);
        canvas.DrawBitmap(source,new SKRect(0,0,64,64));
        var accent=SKColor.Parse(AccentPalette.Hex[tone]);
        var bg=SKColor.Parse(tone==ThemeColors.Frost?"#EAF4FF":tone==ThemeColors.Amoled?"#000000":"#0C0B15");
        for(int y=0;y<64;y++)
        for(int x=0;x<64;x++)
        {
            var c=bitmap.GetPixel(x,y);
            if(tone==0 || c.Alpha==0) continue;
            float f=Math.Clamp((c.Blue-22)/215f,0f,1f);
            var target=tone switch
            {
                2 => new SKColor(65,(byte)(200+y/1.3),(byte)(250-y*1.6)),
                ThemeColors.Galaxy=>new SKColor((byte)(101+y*2.35),(byte)(193-y*1.25),255),
                ThemeColors.Amoled=>SKColors.White,
                _=>accent
            };
            byte Mix(byte a,byte b)=>(byte)Math.Round(a+(b-a)*f);
            bitmap.SetPixel(x,y,new SKColor(Mix(bg.Red,target.Red),Mix(bg.Green,target.Green),Mix(bg.Blue,target.Blue),c.Alpha));
        }
        using var paint=new SKPaint { IsAntialias=true,Color=SKColors.White };
        if(tone==ThemeColors.Galaxy)
            foreach(var (x,y) in new[]{(11,17),(17,48),(50,20),(46,8),(9,40),(54,31)})
                canvas.DrawCircle(x,y,1.1f,paint);
        if(status!=0)
        {
            paint.Color=SKColor.Parse("#0B0B12");
            canvas.DrawCircle(51,51,13,paint);
            paint.Color=SKColor.Parse(status switch { 1=>"#42EE92",2=>"#FFCC4D",3=>"#FF485F",_=>"#E6E7F0" });
            canvas.DrawCircle(51,51,10,paint);
        }
        canvas.Flush();
        using var png=bitmap.Encode(SKEncodedImageFormat.Png,100);
        using var buffer=new MemoryStream();
        using var writer=new BinaryWriter(buffer);
        writer.Write(new byte[]{0,0,1,0,1,0,64,64,0,0,1,0,32,0});
        writer.Write((int)png.Size);
        writer.Write(22);
        writer.Write(png.ToArray());
        return buffer.ToArray();
    }
}
