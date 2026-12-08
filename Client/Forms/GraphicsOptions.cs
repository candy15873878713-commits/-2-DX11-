using SlimDX.Direct3D9;

namespace Client;

// 用户确认后统一保存。语言和设备在下次启动客户端时生效。
internal sealed class GraphicsOptions : Form
{
    internal GraphicsOptions()
    {
        bool zh = Settings.Language.Equals("Chinese", StringComparison.OrdinalIgnoreCase);
        string T(string chinese,string english) => zh ? chinese : english;
        Text = T("图形与语言", "Graphics and language");
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MinimizeBox = MaximizeBox = false;
        var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Padding = new Padding(12), Dock = DockStyle.Fill };
        Controls.Add(layout);
        ComboBox Choice(string title, IEnumerable<string> options,int selected)
        {
            int row = layout.RowCount++;
            layout.Controls.Add(new Label { Text = title, AutoSize = true, Anchor = AnchorStyles.Left },0,row);
            var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 270 };
            box.Items.AddRange(options.Cast<object>().ToArray());
            box.SelectedIndex = Math.Clamp(selected,0,box.Items.Count-1);
            layout.Controls.Add(box,1,row);
            return box;
        }
        var names = new List<string> { T("自动识别", "Automatic") };
        try
        {
            using var graphics = new Direct3D();
            foreach (var adapter in graphics.Adapters)
                names.Add(adapter.Details.Description.Trim());
        }
        catch (Exception e) { CMain.SaveError(e.Message); }
        // DXGI 还能枚举仅支持新后端的设备，兼容旧驱动显示名称。
        try
        {
            using var factory = Vortice.DXGI.DXGI.CreateDXGIFactory1<Vortice.DXGI.IDXGIFactory1>();
            for (uint i=0; factory.EnumAdapters1(i,out var gpu).Success; i++)
                using (gpu)
                {
                    var id=gpu.Description1;
                    string name=id.Description.Trim();
                    if ((id.Flags & Vortice.DXGI.AdapterFlags.Software)==0 && !names.Contains(name,StringComparer.OrdinalIgnoreCase))
                        names.Add(name);
                }
        }
        catch (Exception e) { CMain.SaveError(e.Message); }
        var language = Choice("语言 / Language",["中文","English"],zh ? 0 : 1);
        var renderer = Choice(T("渲染输出","Renderer"),["DX9","DX11"],Settings.Renderer=="DX11" ? 1 : 0);
        var adapterBox = Choice(T("显卡","Graphics adapter"),names,names.IndexOf(Settings.AdapterName));
        string[] filters = ["Linear","FSR","CAS","Soft"];
        var filter = Choice(T("DX11 滤镜","DX11 filter"),[T("线性缩放","Linear scaling"),"FSR 1.0 (EASU + RCAS)","CAS",T("柔和","Soft")],Array.IndexOf(filters,Settings.Filter));
        int[] widths = [1024,1280,1366,1920,2560,3840];
        var resolution = Choice(T("游戏分辨率（受服务端上限约束）","Game resolution (server limit applies)"),
            ["1024 × 768","1280 × 800","1366 × 768","1920 × 1080","2560 × 1440","3840 × 2160"],Array.IndexOf(widths,Settings.Resolution));
        var mode = Choice(T("窗口模式","Window mode"),[T("全屏","Fullscreen"),T("无边框窗口","Borderless window"),T("普通窗口","Window")],Settings.FullScreen ? 0 : Settings.Borderless ? 1 : 2);
        var particles = Choice(T("天气粒子","Weather particles"),[T("原版","Classic"),T("高清细节","HD detail")],Settings.HdParticles ? 1 : 0);
        // 更新与当前启动目录共享配置，用户可直接指定自己的整合版补丁服务器。
        int patchRow = layout.RowCount++;
        layout.Controls.Add(new Label { Text = T("更新地址", "Patch URL"), AutoSize = true, Anchor = AnchorStyles.Left }, 0, patchRow);
        var patchHost = new TextBox { Text = Settings.P_Host, Width = 270 };
        layout.Controls.Add(patchHost, 1, patchRow);
        var save = new Button { Text = T("保存","Save"),AutoSize = true,DialogResult = DialogResult.OK };
        layout.Controls.Add(save,1,layout.RowCount++);
        AcceptButton = save;
        save.Click += (_,_) =>
        {
            string host = patchHost.Text.Trim();
            if (!Uri.TryCreate(host, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
            {
                DialogResult = DialogResult.None;
                MessageBox.Show(this, T("请输入完整的 HTTP 或 HTTPS 更新地址。", "Enter a complete HTTP or HTTPS patch URL."));
                return;
            }
            Settings.P_Host = host.TrimEnd('/') + "/";
            Settings.Language = language.SelectedIndex==0 ? "Chinese" : "English";
            Settings.Renderer = (string)renderer.SelectedItem;
            Settings.AdapterName = adapterBox.SelectedIndex==0 ? "" : names[adapterBox.SelectedIndex];
            Settings.Filter = filters[filter.SelectedIndex];
            Settings.Resolution = widths[resolution.SelectedIndex];
            Settings.FullScreen = mode.SelectedIndex==0;
            Settings.Borderless = mode.SelectedIndex==1;
            Settings.HdParticles = particles.SelectedIndex==1;
        };
    }
}
