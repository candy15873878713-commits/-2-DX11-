using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;

internal static class LauncherCheck
{
    // 用本机临时 HTTP 服务投递一个真实补丁，并从正常按钮入口检查界面、动画与状态。
    internal static int Run(Assembly client, string output)
    {
        output=Path.GetFullPath(output);
        Directory.CreateDirectory(output);
        string temp=Directory.CreateTempSubdirectory("crystal-launcher-").FullName;
        string original=Environment.CurrentDirectory;
        var server=new TcpListener(IPAddress.Loopback,0);
        try
        {
            Environment.CurrentDirectory=temp;
            const BindingFlags fields=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static;
            var settings=client.GetType("Client.Settings",true);
            void Set(string key,object value)=>settings.GetField(key,fields).SetValue(null,value);
            Set("Language","Chinese"); Set("P_Client",temp+Path.DirectorySeparatorChar);
            Set("P_AutoStart",false); Set("P_PatchFileName","PList.gz");
            server.Start();
            int port=((IPEndPoint)server.LocalEndpoint).Port;
            Set("P_Host",$"http://127.0.0.1:{port}/");
            byte[] payload=Encoding.UTF8.GetBytes("太易传奇登录器回归");
            using var manifest=new MemoryStream();
            using(var w=new BinaryWriter(manifest,Encoding.UTF8,true))
            {
                w.Write(1);w.Write("probe.txt");w.Write(payload.Length);w.Write(payload.Length);
                w.Write(new DateTime(2026,12,1,10,0,0,DateTimeKind.Local).ToBinary());
            }
            var serve=Task.Run(async ()=>
            {
                foreach(string path in new[]{"PList.gz","probe.txt"})
                {
                    using var peer=await server.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(20));
                    using var stream=peer.GetStream();
                    using var reader=new StreamReader(stream,Encoding.ASCII,leaveOpen:true);
                    if(!(await reader.ReadLineAsync()).StartsWith("GET /"+path+" ")) throw new Exception("补丁请求路径错误");
                    while(!string.IsNullOrEmpty(await reader.ReadLineAsync())) { }
                    byte[] body=path=="probe.txt" ? payload : manifest.ToArray();
                    await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n"));
                    await stream.WriteAsync(body);
                }
            });
            Type type=client.GetType("Launcher.AMain",true);
            using var form=(Form)Activator.CreateInstance(type);
            form.Show();
            var art=form.Controls.Cast<Control>().Single(c=>c.GetType().Name=="CelestialLauncher");
            var buttons=art.Controls.OfType<Button>().ToDictionary(b=>b.Text);
            if(buttons.Count!=4 || form.Text!="太易传奇") throw new Exception("登录器标题或按钮错误");
            Bitmap Snapshot()
            {
                var bmp=new Bitmap(art.Width,art.Height);
                art.DrawToBitmap(bmp,new Rectangle(Point.Empty,art.Size));
                return bmp;
            }
            using var open=Snapshot();
            open.Save(Path.Combine(output,"睁眼.png"));
            var timer=(Stopwatch)art.GetType().GetField("clock",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(art);
            while(timer.Elapsed.TotalSeconds%5.8<4.57 || timer.Elapsed.TotalSeconds%5.8>4.68)
            { Application.DoEvents();Thread.Sleep(10); }
            using var closed=Snapshot();
            closed.Save(Path.Combine(output,"闭眼.png"));
            void Different(Rectangle box)
            {
                int changed=0;
                for(int y=box.Top;y<box.Bottom;y+=2)
                    for(int x=box.Left;x<box.Right;x+=2)
                    {
                        int px=x*art.Width/1280,py=y*art.Height/721;
                        if(open.GetPixel(px,py)!=closed.GetPixel(px,py)) changed++;
                    }
                if(changed<20) throw new Exception("动画区域未变化 "+box);
            }
            Different(new Rectangle(403,143,68,35));Different(new Rectangle(498,182,39,36));Different(new Rectangle(560,239,218,192));
            using var check=new System.Windows.Forms.Timer { Interval=100 };
            bool options=false;
            check.Tick+=(_,_)=>{
                var dialog=Application.OpenForms.Cast<Form>().FirstOrDefault(f=>f.GetType().Name=="GraphicsOptions");
                if(dialog==null)return;
                options=dialog.Text=="图形与语言" && ((TableLayoutPanel)dialog.Controls[0]).Controls.OfType<ComboBox>().Count()==7;
                check.Stop();dialog.Close();
            };
            check.Start();buttons["设置"].PerformClick();
            if(!options)throw new Exception("图形设置入口错误");
            buttons["更新"].PerformClick();
            var timeout=Stopwatch.StartNew();
            while(!buttons["进入"].Enabled && timeout.Elapsed.TotalSeconds<20){Application.DoEvents();Thread.Sleep(10);}
            serve.GetAwaiter().GetResult();
            if(!buttons["进入"].Enabled || !File.ReadAllBytes("probe.txt").SequenceEqual(payload))throw new Exception("更新文件校验失败");
            buttons["进入"].PerformClick();
            var program=client.GetType("Client.Program").GetField("Launch",fields);
            if(!(bool)program.GetValue(null) || form.Visible) throw new Exception("进入按钮错误");
            program.SetValue(null,false);
            Set("Language","English");
            using var english=(Form)Activator.CreateInstance(type);
            english.Show();
            english.Controls.Cast<Control>().Single(c=>c.GetType().Name=="CelestialLauncher").Controls.OfType<Button>().Single(b=>b.Text=="Exit").PerformClick();
            if((bool)program.GetValue(null) || english.Visible)throw new Exception("退出按钮错误");
            Console.WriteLine("PASS 双眼及卦盘像素变化、中英文、进入与退出、七项图形设置、本机 HTTP 补丁下载和字节校验");
            return 0;
        }
        finally
        {
            server.Stop();
            Environment.CurrentDirectory=original;
            Directory.Delete(temp,true);
        }
    }
}
