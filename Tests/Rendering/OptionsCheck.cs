using System.Reflection;

// 直接调用用户界面的保存事件，并验证三种窗口模式下的客户区与鼠标映射。
internal static class OptionsCheck
{
    internal static void Run(Assembly client, Form game)
    {
        const BindingFlags flags=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        var settings=client.GetType("Client.Settings",true);
        var options=client.GetType("Client.GraphicsOptions",true);
        var main=client.GetType("Client.CMain",true);
        var bounds=main.GetMethod("ApplyDisplayBounds",BindingFlags.Instance|BindingFlags.NonPublic);
        var mouse=main.GetMethod("MapMouseEvent",flags);
        object Get(string key)=>settings.GetField(key,flags).GetValue(null);
        for(int mode=0;mode<3;mode++)
        {
            using var dialog=(Form)Activator.CreateInstance(options,true);
            var table=(TableLayoutPanel)dialog.Controls[0];
            ComboBox Row(int row)=>(ComboBox)table.GetControlFromPosition(1,row);
            Row(0).SelectedIndex=mode%2;
            Row(1).SelectedIndex=1;
            if(Row(2).Items.Count<2) throw new InvalidOperationException("没有可选择的显卡");
            Row(2).SelectedIndex=1;
            Row(3).SelectedIndex=2;
            Row(4).SelectedIndex=5;
            Row(5).SelectedIndex=mode;
            Row(6).SelectedIndex=1;
            Row(7).SelectedIndex=3;
            ((NumericUpDown)table.GetControlFromPosition(1,8)).Value=0;
            ((NumericUpDown)table.GetControlFromPosition(1,9)).Value=80;
            ((NumericUpDown)table.GetControlFromPosition(1,10)).Value=20;
            ((CheckBox)table.GetControlFromPosition(1,11)).Checked=false;
            ((NumericUpDown)table.GetControlFromPosition(1,12)).Value=40;
            typeof(Button).GetMethod("OnClick",BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(dialog.AcceptButton,[EventArgs.Empty]);
            if((string)Get("Renderer")!="DX11" || (string)Get("Filter")!="CAS" || (int)Get("Resolution")!=3840 ||
                (string)Get("Language")!=(mode%2==0 ? "Chinese" : "English") || (string)Get("AdapterName")!=(string)Row(2).SelectedItem ||
                !(bool)Get("HdParticles") || (int)Get("XianWeather")!=3 || (int)Get("SharpenStrength")!=0 || (int)Get("WeatherIntensity")!=80 || (int)Get("WeatherWind")!=20 || (bool)Get("WeatherAudio") || (int)Get("WeatherAudioVolume")!=40 || (bool)Get("FullScreen")!=(mode==0) || (bool)Get("Borderless")!=(mode==1))
                throw new InvalidOperationException("设置窗口保存结果不符");
            bounds.Invoke(game,null);
            if(mode==0 && game.Bounds!=Screen.FromControl(game).Bounds) throw new InvalidOperationException("全屏范围错误");
            if(game.FormBorderStyle!=(mode==2 ? FormBorderStyle.FixedDialog : FormBorderStyle.None)) throw new InvalidOperationException("窗口边框错误");
            int x=game.ClientSize.Width/2,y=game.ClientSize.Height/2;
            var e=(MouseEventArgs)mouse.Invoke(null,[new MouseEventArgs(MouseButtons.Left,1,x,y,0)]);
            if(e.X!=x*(int)Get("ScreenWidth")/game.ClientSize.Width || e.Y!=y*(int)Get("ScreenHeight")/game.ClientSize.Height)
                throw new InvalidOperationException("鼠标坐标错误");
        }
        Console.WriteLine("PASS 中英文设置、手选显卡、三种窗口模式和输入坐标");
    }
}
