using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace ZapGui.Desktop.Services;

internal static class ThemeColors
{
    internal const int Frost = 6, Amoled = 7, Galaxy = 8;
    private static readonly string[] Keys = ["Background","Sidebar","Surface","SurfaceHover","SurfacePressed","Border","BorderHover"];
    private static readonly string[][] Surfaces =
    [
        ["0C0C10","111116","17171E","1E1E27","252530","272730","3A3A46"],
        ["050F20","09172C","0F203A","152B4A","1C375C","243D5E","375678"],
        ["061416","0A1D20","102729","173338","1D4144","234248","386261"],
        ["16080E","200D16","2A111B","381622","451F2B","4D2230","793341"],
        ["160F09","20170D","2B1F12","392919","47321A","50351E","714925"],
        ["170F16","211521","2D1D2B","3A2639","482F43","4D3248","68425E"],
        ["EDF4FB","F8FBFF","FFFFFF","E5EFFB","D9E7F7","C7D7EA","94AFCE"],
        ["000000","000000","000000","101010","191919","262626","484848"],
        ["070619","100D26","16122F","211940","2D2250","35285A","584383"]
    ];

    internal static void Apply(int id)
    {
        var app = Application.Current!;
        bool light = id == Frost;
        app.RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;
        void Set(string key,string hex)
        {
            var color = Color.Parse("#"+hex);
            app.Resources[key+"Color"] = color;
            app.Resources[key+"Brush"] = new SolidColorBrush(color);
        }
        for(int i=0;i<Keys.Length;i++) Set(Keys[i],Surfaces[id][i]);
        Set("TextPrimary",light?"142842":"F4F4F5");
        Set("TextSecondary",light?"425E7B":"A4A4B1");
        Set("TextDisabled",light?"70849B":"626270");
        Set("Success",light?"007243":"4ADE80");
        Set("Warning",light?"915100":"FBBF24");
        Set("Error",light?"B3223B":"F87171");
        Set("Info",light?"1458A5":"60A5FA");
        Set("OnAccent",light?"FFFFFF":"100F17");
        Set("Track",light?"D7E3F1":id==Amoled?"232323":"35303D");
    }
}
