using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Client;

namespace Launcher;

// 动画只重绘卦盘及眼部区域，文字按钮沿用参考图中的位置和热区。
internal sealed class CelestialLauncher : Control
{
    private readonly Bitmap scene = LoadArt("Scene"), wheel = LoadArt("Bagua"), eyes = LoadArt("Eyelids");
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 33 };
    private readonly Button[] actions = new Button[4];
    private static readonly string[] Chinese = ["进入", "退出", "更新", "设置"];
    private static readonly string[] English = ["Play", "Exit", "Update", "Settings"];
    private static readonly int[] Tops = [175, 268, 358, 447];
    private string status = "";
    private double lastBlink;
    private Point dragOrigin, windowOrigin;

    internal CelestialLauncher(Action<int> activate)
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw, true);
        for (int i = 0; i < actions.Length; i++)
        {
            int index = i;
            var button = actions[i] = new ArtButton(scene, new Rectangle(914, Tops[i], 326, 80), i);
            button.Click += (_, _) => activate(index);
            Controls.Add(button);
        }
        SetLanguage();
        timer.Tick += (_, _) =>
        {
            if (!Visible || FindForm()?.WindowState == FormWindowState.Minimized) return;
            Invalidate(ScaleBox(new Rectangle(534, 203, 272, 272)));
            double blink = BlinkAt(clock.Elapsed.TotalSeconds);
            if (blink != lastBlink) Invalidate(ScaleBox(new Rectangle(388, 123, 164, 108)));
            lastBlink = blink;
        };
        timer.Start();
    }

    private static Bitmap LoadArt(string name)
    {
        using var input = typeof(CelestialLauncher).Assembly.GetManifestResourceStream($"Launcher.{name}.png");
        using var bitmap = new Bitmap(input);
        return new Bitmap(bitmap);
    }

    internal void SetLanguage()
    {
        for (int i = 0; i < actions.Length; i++)
        {
            actions[i].Text = actions[i].AccessibleName = (Settings.IsChinese ? Chinese : English)[i];
            actions[i].Invalidate();
        }
    }

    internal void SetBusy(bool busy)
    {
        actions[0].Enabled = actions[2].Enabled = actions[3].Enabled = !busy;
    }

    internal void ShowStatus(string value)
    {
        if (value == status) return;
        status = value;
        Invalidate(ScaleBox(new Rectangle(907, 536, 338, 62)));
    }

    private Rectangle ScaleBox(Rectangle r) => Rectangle.FromLTRB(
        r.Left * Width / 1280, r.Top * Height / 721,
        (r.Right * Width + 1279) / 1280, (r.Bottom * Height + 720) / 721);

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (actions == null) return;
        for (int i = 0; i < actions.Length; i++)
            if (actions[i] != null) actions[i].Bounds = ScaleBox(new Rectangle(914, Tops[i], 326, 80));
    }

    private static double BlinkAt(double seconds)
    {
        double phase = seconds % 5.8;
        double amount = phase < 3.9 ? 0 : phase < 4.55 ? (phase - 3.9) / .65 :
            phase < 4.72 ? 1 : Math.Max(0, 1 - (phase - 4.72) / .85);
        return amount * amount * (3 - 2 * amount);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.ScaleTransform(Width / 1280f, Height / 721f);
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        // 按脏区取景，限制高分屏上背景采样的开销。
        var clip = Rectangle.Intersect(new Rectangle(0, 0, 1280, 721), Rectangle.Ceiling(g.ClipBounds));
        clip.Inflate(2, 2);
        clip.Intersect(new Rectangle(0, 0, 1280, 721));
        g.DrawImage(scene, clip, clip, GraphicsUnit.Pixel);
        double time = clock.Elapsed.TotalSeconds;
        if (clip.IntersectsWith(new Rectangle(534, 203, 272, 272)))
        {
            var state = g.Save();
            g.TranslateTransform(670, 339);
            g.RotateTransform((float)(time * 9 % 360));
            g.DrawImage(wheel, -134, -134, 268, 268);
            g.Restore(state);
        }
        float blink = (float)BlinkAt(time);
        if (blink > 0 && clip.IntersectsWith(new Rectangle(388, 123, 164, 108)))
        {
            using var fade = new ImageAttributes();
            fade.SetColorMatrix(new ColorMatrix { Matrix33 = blink });
            var lid = new Rectangle(391, 128 - (int)((1 - blink) * 5), 155, 100);
            g.DrawImage(eyes, lid, 0, 0, 155, 100, GraphicsUnit.Pixel, fade);
        }
        if (status.Length > 0)
        {
            var box = new Rectangle(911, 539, 330, 54);
            using var brush = new SolidBrush(Color.FromArgb(205, 25, 34, 57));
            g.FillRectangle(brush, box);
            using var font = new Font("Microsoft YaHei UI", 14, GraphicsUnit.Pixel);
            using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(status, font, Brushes.White, box, format);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        dragOrigin = MousePosition;
        windowOrigin = FindForm().Location;
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Capture && e.Button == MouseButtons.Left)
            FindForm().Location = windowOrigin + (Size)(MousePosition - (Size)dragOrigin);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { timer.Dispose(); scene.Dispose(); wheel.Dispose(); eyes.Dispose(); }
        base.Dispose(disposing);
    }

    // 原生按钮提供键盘、焦点和辅助功能；绘制时使用参考图的装饰边框。
    private sealed class ArtButton(Bitmap art, Rectangle source, int index) : Button
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.DrawImage(art, ClientRectangle, source, GraphicsUnit.Pixel);
            if (!Settings.IsChinese)
            {
                var label = new Rectangle(Width * 39 / 100, Height / 5, Width * 45 / 100, Height * 3 / 5);
                using var ink = new SolidBrush(Color.FromArgb(45, 56, 77));
                g.FillRectangle(ink, label);
                using var font = new Font("Georgia", Math.Max(10, Height * .36f), GraphicsUnit.Pixel);
                TextRenderer.DrawText(g, English[index], font, label, Color.Ivory,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            bool hover = ClientRectangle.Contains(PointToClient(MousePosition));
            if (hover || !Enabled || Focused && ShowFocusCues)
            {
                using var shade = new SolidBrush(!Enabled ? Color.FromArgb(96, 20, 27, 40) : Color.FromArgb(30, 255, 229, 166));
                g.FillEllipse(shade, new Rectangle(Width / 16, Height / 7, Width * 7 / 8, Height * 5 / 7));
            }
        }
    }
}
