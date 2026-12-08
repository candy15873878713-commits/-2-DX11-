namespace Client;

// 仅修改客户端天象参数，保留渲染设备、分辨率和网络连接。
internal sealed class LiveWeatherOptions : Form
{
    internal LiveWeatherOptions()
    {
        bool zh=Settings.IsChinese;
        string T(string a,string b)=>zh?a:b;
        Text=T("太易传奇 · 天象设置","Weather settings");
        AutoSize=true;AutoSizeMode=AutoSizeMode.GrowAndShrink;StartPosition=FormStartPosition.CenterParent;
        FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=MinimizeBox=false;
        var layout=new TableLayoutPanel {AutoSize=true,ColumnCount=2,Padding=new Padding(12)};
        Controls.Add(layout);
        void Add(string label,Control control)
        {
            int row=layout.RowCount++;
            layout.Controls.Add(new Label {Text=label,AutoSize=true,Anchor=AnchorStyles.Left},0,row);
            layout.Controls.Add(control,1,row);
        }
        var modes=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=210};
        modes.Items.AddRange(zh?new object[]{"随地图","关闭","仙阳普照","烟雨江南","九天飞雪","仙雾缭绕","九霄雷劫","月华凝灵","桃花飞舞","天地灵潮"}:
            new object[]{"Map weather","Off","Sun rays","Rain","Snow","Mist","Thundercloud","Moon spirits","Petals","Spirit tide"});
        modes.SelectedIndex=Math.Clamp(Settings.XianWeather,0,9);
        Add(T("天气模式","Weather mode"),modes);
        NumericUpDown Percent(string label,int value)
        {
            var box=new NumericUpDown {Minimum=0,Maximum=100,Value=Math.Clamp(value,0,100),Width=100};
            Add(label,box);return box;
        }
        var amount=Percent(T("强度","Intensity"),Settings.WeatherIntensity);
        var wind=Percent(T("风力","Wind"),Settings.WeatherWind);
        var audio=new CheckBox {Checked=Settings.WeatherAudio};
        Add(T("环境声音","Ambience"),audio);
        var volume=Percent(T("声音音量","Volume"),Settings.WeatherAudioVolume);
        var hd=new CheckBox {Checked=Settings.HdParticles};
        Add(T("随地图使用仙侠效果","Use Xianxia map effects"),hd);
        var save=new Button {Text=T("应用并保存","Apply and save"),AutoSize=true,DialogResult=DialogResult.OK};
        var cancel=new Button {Text=T("取消","Cancel"),AutoSize=true,DialogResult=DialogResult.Cancel};
        var buttons=new FlowLayoutPanel {AutoSize=true};buttons.Controls.Add(save);buttons.Controls.Add(cancel);
        Add("",buttons);AcceptButton=save;CancelButton=cancel;
        save.Click+=(_,_)=>{
            Settings.XianWeather=modes.SelectedIndex;Settings.WeatherIntensity=(int)amount.Value;
            Settings.WeatherWind=(int)wind.Value;Settings.WeatherAudio=audio.Checked;
            Settings.WeatherAudioVolume=(int)volume.Value;Settings.HdParticles=hd.Checked;
            Settings.Save();
            if(MirScenes.GameScene.Scene?.MapControl is {} map) map.Redraw();
        };
    }
}
