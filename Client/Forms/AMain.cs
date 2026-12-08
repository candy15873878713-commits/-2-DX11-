using System.Diagnostics;
using System.Net;
using Client;

using System.Net.Http.Headers;
using System.Net.Http.Handlers;
using Client.Utils;

namespace Launcher
{
    public partial class AMain : Form
    {
        long _totalBytes, _completedBytes;
        private int _fileCount, _currentCount;

        public bool Completed, Checked, CleanFiles, LabelSwitch, ErrorFound;

        public List<FileInformation> OldList;
        public Queue<FileInformation> DownloadList = new Queue<FileInformation>();
        private volatile Download currentDownload;

        private Stopwatch _stopwatch = Stopwatch.StartNew();

        public Thread _workThread;

        private bool dragging = false;
        private Point dragCursorPoint;
        private Point dragFormPoint;

        private Config ConfigForm = new Config();

        private bool Restart = false;

        private readonly CelestialLauncher artwork;
        private bool updateStarted;

        public AMain()
        {
            InitializeComponent();
            InterfaceTimer.Stop();
            // 旧控件仍供配置窗和补丁代码使用，视觉入口统一由动态画面接管。
            var legacy = new Panel { Visible = false };
            foreach (Control control in Controls.Cast<Control>().ToArray()) legacy.Controls.Add(control);
            Controls.Add(legacy);
            BackgroundImage = null;
            TransparencyKey = Color.Empty;
            BackColor = Color.FromArgb(28, 37, 56);
            AutoScaleMode = AutoScaleMode.None;
            var work = Screen.FromPoint(Cursor.Position).WorkingArea;
            double scale = Math.Min(1, Math.Min(work.Width / 1280d, work.Height / 721d));
            ClientSize = new Size((int)(1280 * scale), (int)(721 * scale));
            artwork = new CelestialLauncher(ActivateAction) { Dock = DockStyle.Fill };
            Controls.Add(artwork);
            artwork.BringToFront();
            FormClosing += (_, e) =>
            {
                if (_workThread?.IsAlive == true && e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    artwork.ShowStatus(Settings.IsChinese ? "正在更新，完成后可退出" : "Updating. Please wait before closing.");
                }
            };
        }

        private void ActivateAction(int index)
        {
            switch (index)
            {
                case 0: if (Launch_pb.Enabled) Launch(); break;
                case 1: Close(); break;
                case 2: StartUpdate(); break;
                case 3:
                    using (var options = new GraphicsOptions())
                    {
                        var layout = (TableLayoutPanel)options.Controls[0];
                        var more = new Button { Text = Settings.IsChinese ? "更多设置…" : "More settings…", AutoSize = true };
                        layout.Controls.Add(more, 0, layout.RowCount - 1);
                        more.Click += (_, _) =>
                        {
                            options.DialogResult = DialogResult.Cancel;
                            ConfigForm.ShowDialog(this);
                        };
                        if (options.ShowDialog(this) != DialogResult.OK) break;
                        Settings.Save();
                        Settings.Load();
                        ApplyLanguage();
                    }
                    break;
            }
        }

        internal void StartUpdate(bool clean = false)
        {
            if (_workThread?.IsAlive == true || InterfaceTimer.Enabled) return;
            if (Program.UpdatePatcher()) { Close(); return; }
            RepairOldFiles();
            updateStarted = true;
            CleanFiles = clean;
            Completed = Checked = ErrorFound = false;
            Restart = false;
            _completedBytes = _totalBytes = _fileCount = _currentCount = 0;
            DownloadList.Clear();
            Launch_pb.Enabled = false;
            artwork.SetBusy(true);
            artwork.ShowStatus(Settings.IsChinese ? "正在检查更新…" : "Checking for updates…");
            InterfaceTimer.Start();
            _workThread = new Thread(Start) { IsBackground = true };
            _workThread.Start();
        }

        public static void SaveError(string ex)
        {
            try
            {
                if (Settings.RemainingErrorLogs-- > 0)
                {
                    File.AppendAllText(@".\Error.txt",
                                       string.Format("[{0}] {1}{2}", DateTime.Now, ex, Environment.NewLine));
                }
            }
            catch
            {
            }
        }

        public void Start()
        {
            try
            {
                GetOldFileList();

                if (OldList.Count == 0) throw new InvalidDataException(GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.PatchErr));
                _fileCount = OldList.Count;
                foreach (var file in OldList) CheckFile(file);
                _fileCount = DownloadList.Count;
                _currentCount = 0;
                Checked = true;
                ServicePointManager.DefaultConnectionLimit = Settings.P_Concurrency;
                _stopwatch.Restart();
                while (DownloadList.TryDequeue(out var file))
                {
                    currentDownload = new Download { Info = file };
                    DownloadFile(currentDownload);
                    if (ErrorFound) break;
                }
                if (!ErrorFound) CleanUp();
            }
            catch (Exception ex)
            {
                ErrorFound = true;
                SaveError(ex.ToString());
            }
            finally
            {
                currentDownload = null;
                _stopwatch.Stop();
                Completed = true;
            }
        }

        private void CleanUp()
        {
            if (!CleanFiles) return;

            string[] fileNames = Directory.GetFiles(@".\", "*.*", SearchOption.AllDirectories);
            string fileName;
            for (int i = 0; i < fileNames.Length; i++)
            {
                if (fileNames[i].StartsWith(".\\Screenshots\\")) continue;

                fileName = Path.GetFileName(fileNames[i]);

                if (fileName == "Mir2Config.ini" || fileName == System.AppDomain.CurrentDomain.FriendlyName) continue;

                try
                {
                    if (!NeedFile(fileNames[i]))
                        File.Delete(fileNames[i]);
                }
                catch { }
            }
        }
        public bool NeedFile(string fileName)
        {
            for (int i = 0; i < OldList.Count; i++)
            {
                if (fileName.EndsWith(OldList[i].FileName))
                    return true;
            }

            return false;
        }

        private void GetOldFileList()
        {
            OldList = new List<FileInformation>();

            byte[] data = Download(Settings.P_PatchFileName);
            if (data != null)
            {
                using MemoryStream stream = new MemoryStream(data);
                using BinaryReader reader = new BinaryReader(stream);

                if (reader.ReadByte() == 60)
                {
                    //assume we got a html page back with an error code so it's not a patchlist
                    return;
                }
                reader.BaseStream.Seek(0,SeekOrigin.Begin);
                int count = reader.ReadInt32();

                for (int i = 0; i < count; i++)
                {
                    OldList.Add(new FileInformation(reader));
                }
            }
        }


        public void ParseOld(BinaryReader reader)
        {
            int count = reader.ReadInt32();

            for (int i = 0; i < count; i++)
                OldList.Add(new FileInformation(reader));
        }

        public void CheckFile(FileInformation old)
        {
            FileInformation info = GetFileInformation(PatchDestination(old.FileName));
            _currentCount++;

            if (info == null || old.Length != info.Length || old.Creation != info.Creation)
            {
                DownloadList.Enqueue(old);
                _totalBytes += old.Length;
            }
        }

        

        public void DownloadFile(Download dl)
        {
            var info = dl.Info;
            string fileName = info.FileName.Replace(@"\", "/");

            if (fileName != "PList.gz" && (info.Compressed != info.Length || info.Compressed == 0))
            {
                fileName += ".gz";
            }

            try
            {
                HttpClientHandler httpClientHandler = new() { AllowAutoRedirect = true };
                ProgressMessageHandler progressMessageHandler = new(httpClientHandler);

                progressMessageHandler.HttpReceiveProgress += (_, args) =>
                {

                    dl.CurrentBytes = args.BytesTransferred;

                };

                using (HttpClient client = new(progressMessageHandler))
                {
                    client.DefaultRequestHeaders.Accept.Clear();
                    client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                    client.DefaultRequestHeaders.AcceptCharset.Clear();
                    client.DefaultRequestHeaders.AcceptCharset.Add(new StringWithQualityHeaderValue("utf-8"));

                    if (Settings.P_NeedLogin)
                    {
                        string authInfo = Settings.P_Login + ":" + Settings.P_Password;
                        authInfo = Convert.ToBase64String(System.Text.Encoding.Default.GetBytes(authInfo));
                        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", authInfo);
                    }



                    var task = Task.Run(() => client.GetAsync(new Uri($"{Settings.P_Host}{fileName}"), HttpCompletionOption.ResponseHeadersRead));
                    using var response = task.Result;
                    response.EnsureSuccessStatusCode();

                    var task2 = Task.Run(() => response.Content.ReadAsByteArrayAsync());
                    byte[] data = task2.Result;

                    _currentCount++;
                    _completedBytes += info.Length;
                    dl.CurrentBytes = 0;
                    dl.Completed = true;

                    if (info.Compressed > 0 && info.Compressed != info.Length)
                    {
                        data = Functions.DecompressBytes(data);
                    }

                    if (data.Length != info.Length) throw new InvalidDataException(info.FileName);
                    string destination = PatchDestination(info.FileName);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    string staged = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        File.WriteAllBytes(staged, data);
                        File.SetLastWriteTime(staged, info.Creation);
                        bool binary = new[] { ".dll", ".exe", ".pdb" }.Contains(Path.GetExtension(destination), StringComparer.OrdinalIgnoreCase);
                        if (binary && File.Exists(destination))
                        {
                            string backup = Path.Combine(Path.GetDirectoryName(destination), "Old__" + Path.GetFileName(destination));
                            File.Replace(staged, destination, backup);
                            Restart = true;
                        }
                        else File.Move(staged, destination, true);
                    }
                    finally { if (File.Exists(staged)) File.Delete(staged); }
                }
            }
            catch (Exception ex)
            {
                ErrorFound = true;
                SaveError(ex.ToString());
            }
        }

        private static string PatchDestination(string name)
        {
            string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Settings.P_Client)) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(Path.Combine(root, name));
            if (Path.IsPathRooted(name) || !full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("补丁路径超出客户端目录");
            return full;
        }

        public byte[] Download(string fileName)
        {
            using (HttpClient client = new())
            {
                client.DefaultRequestHeaders.Accept.Clear();
                client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                client.DefaultRequestHeaders.AcceptCharset.Clear();
                client.DefaultRequestHeaders.AcceptCharset.Add(new StringWithQualityHeaderValue("utf-8"));

                if (Settings.P_NeedLogin)
                {
                    string authInfo = Settings.P_Login + ":" + Settings.P_Password;
                    authInfo = Convert.ToBase64String(System.Text.Encoding.Default.GetBytes(authInfo));
                    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", authInfo);
                }

                string uriString = Settings.P_Host + Path.ChangeExtension(fileName, ".gz");

                if (Uri.IsWellFormedUriString(uriString, UriKind.Absolute))
                {
                    var task = Task.Run(() => client.GetAsync(new Uri(uriString), HttpCompletionOption.ResponseHeadersRead));
                    using var response = task.Result;
                    response.EnsureSuccessStatusCode();
                    using Stream sm = response.Content.ReadAsStream();
                    using MemoryStream ms = new();
                    sm.CopyTo(ms);
                    byte[] data = ms.ToArray();
                    return data;
                }
                else
                {
                    MessageBox.Show(GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.LauncherHostSettingFormatError), GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.BadHostFormat));
                    return null;
                }
            }
        }

        public FileInformation GetFileInformation(string fileName)
        {
            if (!File.Exists(fileName)) return null;

            FileInfo info = new FileInfo(fileName);
            return new FileInformation
            {
                FileName = fileName.Remove(0, Settings.P_Client.Length),
                Length = (int)info.Length,
                Creation = info.LastWriteTime
            };
        }

        // 语言切换同时更新启动器文字，保留原来的更新、下载及本地启动流程。
        private void ApplyLanguage()
        {
            Text = Settings.IsChinese ? "太易传奇" : "Taiyi Legend";
            artwork.SetLanguage();
            artwork.ShowStatus("");
        }

        private void AMain_Load(object sender, EventArgs e)
        {
            ApplyLanguage();
            Launch_pb.Enabled = true;
        }

        private void Launch_pb_Click(object sender, EventArgs e)
        {
            Launch();
        }

        private void Launch()
        {
            if (ConfigForm.Visible) ConfigForm.Visible = false;

            Program.Launch = true;
            Close();
        }

        private void Close_pb_Click(object sender, EventArgs e)
        {
            if (ConfigForm.Visible) ConfigForm.Visible = false;
            Close();
        }

        private void Movement_panel_MouseClick(object sender, MouseEventArgs e)
        {
            if (ConfigForm.Visible) ConfigForm.Visible = false;
            dragging = true;
            dragCursorPoint = Cursor.Position;
            dragFormPoint = this.Location;
        }

        private void Movement_panel_MouseUp(object sender, MouseEventArgs e)
        {
            dragging = false;
        }

        private void Movement_panel_MouseMove(object sender, MouseEventArgs e)
        {
            if (dragging)
            {
                Point dif = Point.Subtract(Cursor.Position, new Size(dragCursorPoint));
                this.Location = Point.Add(dragFormPoint, new Size(dif));
            }
        }

        private void Launch_pb_MouseEnter(object sender, EventArgs e)
        {
            Launch_pb.Image = Client.Resources.Images.Launch_Hover;
        }

        private void Launch_pb_MouseLeave(object sender, EventArgs e)
        {
            Launch_pb.Image = Client.Resources.Images.Launch_Base1;
        }

        private void Close_pb_MouseEnter(object sender, EventArgs e)
        {
            Close_pb.Image = Client.Resources.Images.Cross_Hover;
        }

        private void Close_pb_MouseLeave(object sender, EventArgs e)
        {
            Close_pb.Image = Client.Resources.Images.Cross_Base;
        }

        private void Launch_pb_MouseDown(object sender, MouseEventArgs e)
        {
            Launch_pb.Image = Client.Resources.Images.Launch_Pressed;
        }

        private void Launch_pb_MouseUp(object sender, MouseEventArgs e)
        {
            Launch_pb.Image = Client.Resources.Images.Launch_Base1;
        }

        private void Close_pb_MouseDown(object sender, MouseEventArgs e)
        {
            Close_pb.Image = Client.Resources.Images.Cross_Pressed;
        }

        private void Close_pb_MouseUp(object sender, MouseEventArgs e)
        {
            Close_pb.Image = Client.Resources.Images.Cross_Base;
        }

        private void ProgressCurrent_pb_SizeChanged(object sender, EventArgs e)
        {
            ProgEnd_pb.Location = new Point((ProgressCurrent_pb.Location.X + ProgressCurrent_pb.Width), ProgressCurrent_pb.Location.Y);
            if (ProgressCurrent_pb.Width == 0) ProgEnd_pb.Visible = false;
            else ProgEnd_pb.Visible = true;
        }

        private void Config_pb_MouseDown(object sender, MouseEventArgs e)
        {
            Config_pb.Image = Client.Resources.Images.Config_Pressed;
        }

        private void Config_pb_MouseEnter(object sender, EventArgs e)
        {
            Config_pb.Image = Client.Resources.Images.Config_Hover;
        }

        private void Config_pb_MouseLeave(object sender, EventArgs e)
        {
            Config_pb.Image = Client.Resources.Images.Config_Base;
        }

        private void Config_pb_MouseUp(object sender, MouseEventArgs e)
        {
            Config_pb.Image = Client.Resources.Images.Config_Base;
        }

        private void Config_pb_Click(object sender, EventArgs e)
        {
            if (ConfigForm.Visible) ConfigForm.Hide();
            else ConfigForm.Show(Program.PForm);
            ConfigForm.Location = new Point(Location.X + Config_pb.Location.X - 183, Location.Y + 36);
        }

        private void TotalProg_pb_SizeChanged(object sender, EventArgs e)
        {
            ProgTotalEnd_pb.Location = new Point((TotalProg_pb.Location.X + TotalProg_pb.Width), TotalProg_pb.Location.Y);
            if (TotalProg_pb.Width == 0) ProgTotalEnd_pb.Visible = false;
            else ProgTotalEnd_pb.Visible = true;
        }

        private void InterfaceTimer_Tick(object sender, EventArgs e)
        {
            bool chinese = Settings.IsChinese;
            if (!Completed || _workThread?.IsAlive == true)
            {
                var file = currentDownload;
                artwork.ShowStatus(Checked
                    ? $"{(chinese ? "更新文件" : "Updating")} {_currentCount}/{_fileCount}  {file?.Info.FileName}"
                    : (chinese ? "正在核对文件…" : "Checking files…"));
                return;
            }
            InterfaceTimer.Stop();
            artwork.SetBusy(false);
            Launch_pb.Enabled = true;
            CleanFiles = false;
            artwork.ShowStatus(ErrorFound
                ? (chinese ? "更新失败，请检查更新地址或查看 Error.txt" : "Update failed. Check the patch URL or Error.txt.")
                : (chinese ? "文件已是最新" : "Files are up to date"));
            if (!ErrorFound && Restart) { Program.Restart = true; Close(); }
            else if (!ErrorFound && Settings.P_AutoStart) Launch();
        }

        private void AMain_Click(object sender, EventArgs e)
        {
            if (ConfigForm.Visible) ConfigForm.Visible = false;
        }

        private void ActionLabel_Click(object sender, EventArgs e)
        {
            LabelSwitch = !LabelSwitch;
        }

        private void Credit_label_Click(object sender, EventArgs e)
        {
            string powered = Settings.Language == "Chinese" ? "由 Crystal M2 提供支持" : "Powered by Crystal M2";
            string designed = Settings.Language == "Chinese" ? "设计：Breezer" : "Designed by Breezer";
            Credit_label.Text = Credit_label.Text == powered ? designed : powered;
        }

        private void AMain_FormClosed(object sender, FormClosedEventArgs e)
        {
            if (updateStarted) MoveOldFilesToCurrent();
            ConfigForm.Dispose();

            Launch_pb?.Dispose();
            Close_pb?.Dispose();
        }

        private static string[] suffixes = new[] { " B", " KB", " MB", " GB", " TB", " PB" };

        private string ToSize(double number, int precision = 2)
        {
            // unit's number of bytes
            const double unit = 1024;
            // suffix counter
            int i = 0;
            // as long as we're bigger than a unit, keep going
            while (number > unit)
            {
                number /= unit;
                i++;
            }
            // apply precision and current suffix
            return Math.Round(number, precision) + suffixes[i];
        }

        private void RepairOldFiles()
        {
            var files = Directory.GetFiles(Settings.P_Client, "*", SearchOption.AllDirectories).Where(x => Path.GetFileName(x).StartsWith("Old__"));

            foreach (var oldFilename in files)
            {
                if (!File.Exists(oldFilename.Replace("Old__", "")))
                {
                    File.Move(oldFilename, oldFilename.Replace("Old__", ""));
                }
                else
                {
                    File.Delete(oldFilename);
                }
            }
        }

        private void MoveOldFilesToCurrent()
        {
            var files = Directory.GetFiles(Settings.P_Client, "*", SearchOption.AllDirectories).Where(x => Path.GetFileName(x).StartsWith("Old__"));

            foreach (var oldFilename in files)
            {
                string originalFilename = Path.Combine(Path.GetDirectoryName(oldFilename), (Path.GetFileName(oldFilename).Replace("Old__", "")));

                if (!File.Exists(originalFilename) && File.Exists(oldFilename))
                    File.Move(oldFilename, originalFilename);
            }
        }
    }
}
