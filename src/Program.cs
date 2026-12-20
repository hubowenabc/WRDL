using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace WRDL
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    // ---------------- 主题 ----------------

    class Theme
    {
        public string Name = "浅色";
        public Color FormBack = Color.FromArgb(246, 247, 250);
        public Color PanelBack = Color.White;
        public Color Text = Color.FromArgb(32, 36, 44);
        public Color SubText = Color.FromArgb(120, 126, 138);
        public Color Accent = Color.FromArgb(41, 112, 255);
        public Color Border = Color.FromArgb(226, 229, 235);
        public Color RowAlt = Color.FromArgb(250, 251, 253);

        public static Theme Light()
        {
            return new Theme();
        }

        public static Theme Dark()
        {
            var t = new Theme();
            t.Name = "深色";
            t.FormBack = Color.FromArgb(24, 26, 31);
            t.PanelBack = Color.FromArgb(32, 35, 42);
            t.Text = Color.FromArgb(232, 236, 244);
            t.SubText = Color.FromArgb(150, 158, 172);
            t.Accent = Color.FromArgb(64, 200, 255);
            t.Border = Color.FromArgb(56, 61, 72);
            t.RowAlt = Color.FromArgb(37, 40, 48);
            return t;
        }

        public static Theme Fdm()
        {
            var t = new Theme();
            t.Name = "仿 FDM";
            t.FormBack = Color.FromArgb(240, 240, 240);
            t.PanelBack = Color.White;
            t.Text = Color.FromArgb(30, 30, 30);
            t.SubText = Color.FromArgb(110, 110, 110);
            t.Accent = Color.FromArgb(0, 120, 215);
            t.Border = Color.FromArgb(206, 206, 206);
            t.RowAlt = Color.FromArgb(247, 250, 255);
            return t;
        }

        public static Theme ByName(string name)
        {
            if (name == "深色") return Dark();
            if (name == "仿 FDM") return Fdm();
            return Light();
        }
    }

    // ---------------- 设置 ----------------

    class Settings
    {
        public string SaveDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        public int Connections = 16;
        public string ThemeName = "浅色";

        static string FilePath()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WRDL");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return Path.Combine(dir, "settings.ini");
        }

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (File.Exists(FilePath()))
                {
                    foreach (var line in File.ReadAllLines(FilePath()))
                    {
                        int i = line.IndexOf('=');
                        if (i <= 0) continue;
                        string k = line.Substring(0, i).Trim();
                        string v = line.Substring(i + 1).Trim();
                        if (k == "SaveDir" && v.Length > 0) s.SaveDir = v;
                        else if (k == "Connections") { int n; if (int.TryParse(v, out n) && n > 0) s.Connections = n; }
                        else if (k == "Theme" && v.Length > 0) s.ThemeName = v;
                    }
                }
            }
            catch { }
            if (!Directory.Exists(s.SaveDir))
            {
                try { Directory.CreateDirectory(s.SaveDir); }
                catch { s.SaveDir = Path.GetTempPath(); }
            }
            return s;
        }

        public void Save()
        {
            try
            {
                File.WriteAllLines(FilePath(), new string[] {
                    "SaveDir=" + SaveDir,
                    "Connections=" + Connections,
                    "Theme=" + ThemeName
                }, Encoding.UTF8);
            }
            catch { }
        }
    }

    // ---------------- 主界面 ----------------

    class MainForm : Form
    {
        Settings settings = Settings.Load();
        Theme theme;
        DownloadEngine engine = new DownloadEngine();
        List<DownloadTask> tasks = new List<DownloadTask>();

        ListView list = new ListView();
        Panel toolbar = new Panel();
        StatusStrip status = new StatusStrip();
        ToolStripStatusLabel statusText = new ToolStripStatusLabel();
        System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();

        public MainForm()
        {
            Text = "WeR Download Lpcrme 1.0  ·  WRDL";
            Width = 1080;
            Height = 680;
            MinimumSize = new Size(900, 520);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9F);
            theme = Theme.ByName(settings.ThemeName);

            toolbar.Dock = DockStyle.Top;
            toolbar.Height = 52;
            Controls.Add(toolbar);

            AddButton("＋ 新建下载", 12, 10, 108, delegate { NewTask(); });
            AddButton("网盘分享", 128, 10, 96, delegate { OpenQuark(); });
            AddButton("暂停", 236, 10, 70, delegate { PauseSelected(); });
            AddButton("继续", 312, 10, 70, delegate { ResumeSelected(); });
            AddButton("删除", 388, 10, 70, delegate { RemoveSelected(); });
            AddButton("打开目录", 464, 10, 90, delegate { OpenFolder(); });

            var lbl = new Label();
            lbl.Text = "界面风格";
            lbl.AutoSize = true;
            lbl.Left = 590;
            lbl.Top = 18;
            lbl.Name = "lblTheme";
            toolbar.Controls.Add(lbl);

            var cmb = new ComboBox();
            cmb.DropDownStyle = ComboBoxStyle.DropDownList;
            cmb.Left = 664;
            cmb.Top = 14;
            cmb.Width = 120;
            cmb.Name = "cmbTheme";
            cmb.Items.Add("浅色");
            cmb.Items.Add("深色");
            cmb.Items.Add("仿 FDM");
            cmb.SelectedItem = theme.Name;
            if (cmb.SelectedIndex < 0) cmb.SelectedIndex = 0;
            cmb.SelectedIndexChanged += delegate
            {
                settings.ThemeName = Convert.ToString(cmb.SelectedItem);
                settings.Save();
                theme = Theme.ByName(settings.ThemeName);
                ApplyTheme();
            };
            toolbar.Controls.Add(cmb);

            AddButton("设置", 800, 10, 70, delegate { OpenSettings(); });

            list.Dock = DockStyle.Fill;
            list.View = View.Details;
            list.FullRowSelect = true;
            list.GridLines = false;
            list.HideSelection = false;
            list.Columns.Add("文件", 380);
            list.Columns.Add("大小", 110);
            list.Columns.Add("进度", 90);
            list.Columns.Add("速度", 110);
            list.Columns.Add("状态", 110);
            list.DoubleClick += delegate { OpenSelectedFile(); };
            Controls.Add(list);
            list.BringToFront();

            status.Items.Add(statusText);
            statusText.Text = "就绪 · 保存目录：" + settings.SaveDir;
            Controls.Add(status);

            engine.TaskChanged += delegate (DownloadTask t) { SafeRefreshRow(t); };

            timer.Interval = 800;
            timer.Tick += delegate { TickSpeeds(); };
            timer.Start();

            ApplyTheme();
        }

        Button AddButton(string text, int x, int y, int w, EventHandler onClick)
        {
            var b = new Button();
            b.Text = text;
            b.Left = x;
            b.Top = y;
            b.Width = w;
            b.Height = 32;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 1;
            b.Click += onClick;
            b.Name = "btn" + text;
            toolbar.Controls.Add(b);
            return b;
        }

        void ApplyTheme()
        {
            BackColor = theme.FormBack;
            toolbar.BackColor = theme.PanelBack;
            toolbar.Paint += delegate { };
            list.BackColor = theme.PanelBack;
            list.ForeColor = theme.Text;
            status.BackColor = theme.PanelBack;
            statusText.ForeColor = theme.SubText;

            foreach (Control c in toolbar.Controls)
            {
                c.BackColor = theme.PanelBack;
                c.ForeColor = theme.Text;
                var b = c as Button;
                if (b != null) b.FlatAppearance.BorderColor = theme.Border;
                var l = c as Label;
                if (l != null) l.ForeColor = theme.SubText;
            }
            // 表头颜色
            list.OwnerDraw = false;
        }

        // ---- 任务操作 ----

        void NewTask()
        {
            using (var dlg = new NewTaskDialog(settings, tasks))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;

                var t = new DownloadTask();
                t.Url = dlg.Url;
                t.FileName = dlg.FileName;
                t.SaveDir = dlg.SaveDir;
                t.Connections = dlg.Connections;
                if (dlg.UseCookie && dlg.Cookie.Length > 0)
                {
                    t.Headers["Cookie"] = dlg.Cookie;
                    t.Headers["User-Agent"] = dlg.UserAgent;
                }

                if (dlg.ApplyTheme && dlg.ThemeName != settings.ThemeName)
                {
                    settings.ThemeName = dlg.ThemeName;
                    settings.Save();
                    theme = Theme.ByName(settings.ThemeName);
                    ApplyTheme();
                    var cmb = toolbar.Controls["cmbTheme"] as ComboBox;
                    if (cmb != null) cmb.SelectedItem = theme.Name;
                }

                tasks.Add(t);
                AddRow(t);
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try { engine.Start(t); }
                    catch (Exception ex)
                    {
                        t.Status = "失败";
                        t.Error = ex.Message;
                        SafeRefreshRow(t);
                    }
                });
            }
        }

        void OpenQuark()
        {
            using (var dlg = new QuarkDialog(settings))
            {
                dlg.ShowDialog(this);
                if (dlg.ResultTasks.Count == 0) return;
                foreach (var t in dlg.ResultTasks)
                {
                    tasks.Add(t);
                    AddRow(t);
                    var task = t;
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        try { engine.Start(task); }
                        catch (Exception ex)
                        {
                            task.Status = "失败";
                            task.Error = ex.Message;
                            SafeRefreshRow(task);
                        }
                    });
                }
                if (dlg.ChosenTheme.Length > 0 && dlg.ChosenTheme != settings.ThemeName)
                {
                    settings.ThemeName = dlg.ChosenTheme;
                    settings.Save();
                    theme = Theme.ByName(settings.ThemeName);
                    ApplyTheme();
                }
            }
        }

        DownloadTask Selected()
        {
            if (list.SelectedItems.Count == 0) return null;
            return list.SelectedItems[0].Tag as DownloadTask;
        }

        void PauseSelected()
        {
            var t = Selected();
            if (t == null) return;
            if (t.Status == "已完成") return;
            engine.Pause(t);
            RefreshRow(t);
        }

        void ResumeSelected()
        {
            var t = Selected();
            if (t == null) return;
            if (t.Status == "已完成") return;
            engine.Resume(t);
            RefreshRow(t);
        }

        void RemoveSelected()
        {
            var t = Selected();
            if (t == null) return;
            if (MessageBox.Show(this, "删除任务并清理未完成的临时分片？\n（已完成的文件不会删除）", "WRDL",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            engine.Cancel(t);
            foreach (var s in t.Segs) { try { if (File.Exists(s.PartPath)) File.Delete(s.PartPath); } catch { } }
            tasks.Remove(t);
            foreach (ListViewItem it in list.Items)
            {
                if (it.Tag == t) { list.Items.Remove(it); break; }
            }
        }

        void OpenFolder()
        {
            var t = Selected();
            string dir = t != null ? t.SaveDir : settings.SaveDir;
            try { System.Diagnostics.Process.Start("explorer.exe", "\"" + dir + "\""); }
            catch { }
        }

        void OpenSelectedFile()
        {
            var t = Selected();
            if (t == null || t.Status != "已完成") return;
            try { System.Diagnostics.Process.Start(t.FinalPath); } catch { }
        }

        void OpenSettings()
        {
            using (var dlg = new SettingsDialog(settings))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                settings.Save();
                theme = Theme.ByName(settings.ThemeName);
                ApplyTheme();
                var cmb = toolbar.Controls["cmbTheme"] as ComboBox;
                if (cmb != null) cmb.SelectedItem = theme.Name;
                statusText.Text = "保存目录：" + settings.SaveDir;
            }
        }

        // ---- 列表 ----

        void AddRow(DownloadTask t)
        {
            var it = new ListViewItem(t.FileName);
            it.SubItems.Add(t.SizeText);
            it.SubItems.Add(t.Percent + "%");
            it.SubItems.Add("");
            it.SubItems.Add(t.Status);
            it.Tag = t;
            list.Items.Add(it);
            it.EnsureVisible();
        }

        void SafeRefreshRow(DownloadTask t)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action(delegate { RefreshRow(t); })); } catch { }
                return;
            }
            RefreshRow(t);
        }

        void RefreshRow(DownloadTask t)
        {
            foreach (ListViewItem it in list.Items)
            {
                if (it.Tag != t) continue;
                it.Text = t.FileName;
                it.SubItems[1].Text = t.SizeText;
                it.SubItems[2].Text = t.Percent + "%";
                it.SubItems[3].Text = t.SpeedText;
                it.SubItems[4].Text = t.Status == "失败" && t.Error.Length > 0 ? "失败" : t.Status;
                if (t.Status == "已完成") it.ForeColor = Color.FromArgb(30, 150, 90);
                else if (t.Status == "失败") it.ForeColor = Color.FromArgb(200, 70, 70);
                else it.ForeColor = theme.Text;
                return;
            }
        }

        void TickSpeeds()
        {
            foreach (var t in tasks)
            {
                if (t.Status == "下载中")
                {
                    double dt = (DateTime.Now - t.LastTick).TotalSeconds;
                    if (dt >= 0.5)
                    {
                        t.Speed = (t.Downloaded - t.LastTickDownloaded) / dt;
                        t.LastTickDownloaded = t.Downloaded;
                        t.LastTick = DateTime.Now;
                    }
                }
                else t.Speed = 0;
                RefreshRow(t);
            }
            long total = 0;
            foreach (var t in tasks) if (t.Status == "下载中") total += (long)t.Speed;
            statusText.Text = "速度合计 " + Util.Human(total) + "/s    ·    保存目录：" + settings.SaveDir;
        }
    }

    // ---------------- 新建任务对话框 ----------------

    class NewTaskDialog : Form
    {
        public string Url = "";
        public string FileName = "";
        public string SaveDir;
        public int Connections = 16;
        public bool UseCookie;
        public string Cookie = "";
        public string UserAgent = DownloadEngine.DefaultUa;
        public bool ApplyTheme;
        public string ThemeName = "";

        TextBox txtUrl = new TextBox();
        TextBox txtName = new TextBox();
        TextBox txtDir = new TextBox();
        TextBox txtCookie = new TextBox();
        NumericUpDown numConn = new NumericUpDown();
        ComboBox cmbTheme = new ComboBox();
        CheckBox chkCookie = new CheckBox();

        public NewTaskDialog(Settings s, List<DownloadTask> exist)
        {
            Text = "新建下载";
            Width = 640;
            Height = 430;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Font = new Font("Microsoft YaHei UI", 9F);
            SaveDir = s.SaveDir;
            Connections = s.Connections;
            ThemeName = s.ThemeName;

            int y = 18;
            AddLabel("下载链接", 18, y);
            txtUrl.Left = 100; txtUrl.Top = y - 3; txtUrl.Width = 500;
            Controls.Add(txtUrl);

            y += 42;
            AddLabel("文件名", 18, y);
            txtName.Left = 100; txtName.Top = y - 3; txtName.Width = 500;
            AddHint("留空则自动从链接识别", 100, y + 22);
            Controls.Add(txtName);

            y += 66;
            AddLabel("保存到", 18, y);
            txtDir.Left = 100; txtDir.Top = y - 3; txtDir.Width = 400;
            txtDir.Text = SaveDir;
            Controls.Add(txtDir);
            var btnBrowse = new Button();
            btnBrowse.Text = "浏览…";
            btnBrowse.Left = 510; btnBrowse.Top = y - 5; btnBrowse.Width = 90;
            btnBrowse.Click += delegate
            {
                using (var fb = new FolderBrowserDialog())
                {
                    fb.SelectedPath = txtDir.Text;
                    if (fb.ShowDialog() == DialogResult.OK) txtDir.Text = fb.SelectedPath;
                }
            };
            Controls.Add(btnBrowse);

            y += 46;
            AddLabel("同时连接数", 18, y);
            numConn.Left = 100; numConn.Top = y - 3; numConn.Width = 80;
            numConn.Minimum = 1; numConn.Maximum = 32; numConn.Value = Connections;
            Controls.Add(numConn);
            AddHint("分段并发，机械盘建议 8～16，固态盘可 32", 190, y + 1);

            y += 44;
            chkCookie.Text = "这条链接需要 Cookie（网盘直链）";
            chkCookie.Left = 18; chkCookie.Top = y; chkCookie.Width = 300;
            chkCookie.CheckedChanged += delegate { txtCookie.Enabled = chkCookie.Checked; };
            Controls.Add(chkCookie);

            y += 28;
            txtCookie.Left = 18; txtCookie.Top = y; txtCookie.Width = 582; txtCookie.Enabled = false;
            txtCookie.ScrollBars = ScrollBars.Vertical;
            Controls.Add(txtCookie);

            y += 46;
            AddLabel("界面风格", 18, y);
            cmbTheme.Left = 100; cmbTheme.Top = y - 3; cmbTheme.Width = 130;
            cmbTheme.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbTheme.Items.Add("浅色"); cmbTheme.Items.Add("深色"); cmbTheme.Items.Add("仿 FDM");
            cmbTheme.SelectedItem = ThemeName;
            if (cmbTheme.SelectedIndex < 0) cmbTheme.SelectedIndex = 0;
            Controls.Add(cmbTheme);
            AddHint("下载时选择，选中即切换整个界面", 240, y + 1);

            var ok = new Button();
            ok.Text = "开始下载";
            ok.Left = 400; ok.Top = 330; ok.Width = 100; ok.Height = 32;
            ok.Click += delegate
            {
                if (txtUrl.Text.Trim().Length == 0)
                {
                    MessageBox.Show(this, "先粘贴下载链接", "WRDL");
                    return;
                }
                Url = txtUrl.Text.Trim();
                FileName = Util.SafeFileName(txtName.Text.Trim());
                if (txtName.Text.Trim().Length == 0) FileName = "";
                SaveDir = txtDir.Text.Trim();
                Connections = (int)numConn.Value;
                UseCookie = chkCookie.Checked;
                Cookie = txtCookie.Text.Trim();
                ApplyTheme = true;
                ThemeName = Convert.ToString(cmbTheme.SelectedItem);
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(ok);

            var cancel = new Button();
            cancel.Text = "取消";
            cancel.Left = 508; cancel.Top = 330; cancel.Width = 90; cancel.Height = 32;
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(cancel);
        }

        void AddLabel(string text, int x, int y)
        {
            var l = new Label();
            l.Text = text;
            l.Left = x; l.Top = y; l.AutoSize = true;
            Controls.Add(l);
        }

        void AddHint(string text, int x, int y)
        {
            var l = new Label();
            l.Text = text;
            l.Left = x; l.Top = y; l.AutoSize = true;
            l.ForeColor = Color.Gray;
            Controls.Add(l);
        }
    }

    // ---------------- 设置对话框 ----------------

    class SettingsDialog : Form
    {
        public SettingsDialog(Settings s)
        {
            Text = "WRDL 设置";
            Width = 560;
            Height = 300;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Font = new Font("Microsoft YaHei UI", 9F);

            var l1 = new Label(); l1.Text = "默认保存目录"; l1.Left = 18; l1.Top = 22; l1.AutoSize = true;
            Controls.Add(l1);
            var txtDir = new TextBox(); txtDir.Left = 130; txtDir.Top = 18; txtDir.Width = 300; txtDir.Text = s.SaveDir;
            Controls.Add(txtDir);
            var btn = new Button(); btn.Text = "浏览…"; btn.Left = 440; btn.Top = 16; btn.Width = 80;
            btn.Click += delegate
            {
                using (var fb = new FolderBrowserDialog())
                {
                    fb.SelectedPath = txtDir.Text;
                    if (fb.ShowDialog() == DialogResult.OK) txtDir.Text = fb.SelectedPath;
                }
            };
            Controls.Add(btn);

            var l2 = new Label(); l2.Text = "默认连接数"; l2.Left = 18; l2.Top = 66; l2.AutoSize = true;
            Controls.Add(l2);
            var num = new NumericUpDown(); num.Left = 130; num.Top = 62; num.Width = 80;
            num.Minimum = 1; num.Maximum = 32; num.Value = s.Connections;
            Controls.Add(num);

            var l3 = new Label(); l3.Text = "界面风格"; l3.Left = 18; l3.Top = 110; l3.AutoSize = true;
            Controls.Add(l3);
            var cmb = new ComboBox(); cmb.Left = 130; cmb.Top = 106; cmb.Width = 130;
            cmb.DropDownStyle = ComboBoxStyle.DropDownList;
            cmb.Items.Add("浅色"); cmb.Items.Add("深色"); cmb.Items.Add("仿 FDM");
            cmb.SelectedItem = s.ThemeName;
            if (cmb.SelectedIndex < 0) cmb.SelectedIndex = 0;
            Controls.Add(cmb);

            var info = new Label();
            info.Left = 18; info.Top = 150; info.Width = 510; info.Height = 50;
            info.ForeColor = Color.Gray;
            info.Text = "WRDL 1.0：普通链接多线程下载 + 夸克分享解析。\n磁力/BT 暂未包含，避免引入不可控的第三方内核。";
            Controls.Add(info);

            var ok = new Button(); ok.Text = "确定"; ok.Left = 330; ok.Top = 210; ok.Width = 90; ok.Height = 30;
            ok.Click += delegate
            {
                s.SaveDir = txtDir.Text.Trim();
                s.Connections = (int)num.Value;
                s.ThemeName = Convert.ToString(cmb.SelectedItem);
                if (!Directory.Exists(s.SaveDir))
                {
                    try { Directory.CreateDirectory(s.SaveDir); }
                    catch
                    {
                        MessageBox.Show(this, "这个目录不可写，换一个", "WRDL");
                        return;
                    }
                }
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(ok);

            var cancel = new Button(); cancel.Text = "取消"; cancel.Left = 430; cancel.Top = 210; cancel.Width = 90; cancel.Height = 30;
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(cancel);
        }
    }

    // ---------------- 夸克分享对话框 ----------------

    class QuarkDialog : Form
    {
        public List<DownloadTask> ResultTasks = new List<DownloadTask>();
        public string ChosenTheme = "";

        Settings settings;
        List<PanAccount> accounts;
        QuarkClient client;
        ComboBox cbAccount = new ComboBox();
        TextBox txtLink = new TextBox();
        TextBox txtCode = new TextBox();
        TextBox txtLog = new TextBox();
        ListView list = new ListView();
        Button btnOpen = new Button();
        Button btnUp = new Button();
        Button btnAdd = new Button();
        ComboBox cmbTheme = new ComboBox();
        TextBox txtDir = new TextBox();

        List<string> stack = new List<string>();
        List<QuarkFile> current = new List<QuarkFile>();

        public QuarkDialog(Settings s)
        {
            settings = s;
            Text = "夸克网盘分享 → 加入下载";
            Width = 940;
            Height = 640;
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(820, 560);
            Font = new Font("Microsoft YaHei UI", 9F);

            var l0 = new Label(); l0.Text = "账号"; l0.Left = 14; l0.Top = 18; l0.AutoSize = true;
            Controls.Add(l0);
            cbAccount.Left = 60; cbAccount.Top = 14; cbAccount.Width = 220;
            cbAccount.DropDownStyle = ComboBoxStyle.DropDownList;
            Controls.Add(cbAccount);

            var l1 = new Label(); l1.Text = "分享链接"; l1.Left = 296; l1.Top = 18; l1.AutoSize = true;
            Controls.Add(l1);
            txtLink.Left = 362; txtLink.Top = 14; txtLink.Width = 330;
            Controls.Add(txtLink);

            var l2 = new Label(); l2.Text = "提取码"; l2.Left = 700; l2.Top = 18; l2.AutoSize = true;
            Controls.Add(l2);
            txtCode.Left = 756; txtCode.Top = 14; txtCode.Width = 80;
            Controls.Add(txtCode);

            btnOpen.Text = "打开分享";
            btnOpen.Left = 844; btnOpen.Top = 12; btnOpen.Width = 80; btnOpen.Height = 28;
            btnOpen.Click += delegate { OpenShare(); };
            Controls.Add(btnOpen);

            list.Left = 14; list.Top = 52; list.Width = 910; list.Height = 330;
            list.View = View.Details;
            list.CheckBoxes = true;
            list.FullRowSelect = true;
            list.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            list.Columns.Add("文件", 560);
            list.Columns.Add("大小", 130);
            list.Columns.Add("类型", 80);
            list.DoubleClick += delegate { EnterDir(); };
            Controls.Add(list);

            btnUp.Text = "← 返回上级";
            btnUp.Left = 14; btnUp.Top = 392; btnUp.Width = 110; btnUp.Height = 30;
            btnUp.Click += delegate { GoUp(); };
            Controls.Add(btnUp);

            var l3 = new Label(); l3.Text = "保存到"; l3.Left = 140; l3.Top = 400; l3.AutoSize = true;
            Controls.Add(l3);
            txtDir.Left = 196; txtDir.Top = 396; txtDir.Width = 340; txtDir.Text = settings.SaveDir;
            Controls.Add(txtDir);

            var l4 = new Label(); l4.Text = "界面风格"; l4.Left = 552; l4.Top = 400; l4.AutoSize = true;
            Controls.Add(l4);
            cmbTheme.Left = 620; cmbTheme.Top = 396; cmbTheme.Width = 110;
            cmbTheme.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbTheme.Items.Add("浅色"); cmbTheme.Items.Add("深色"); cmbTheme.Items.Add("仿 FDM");
            cmbTheme.SelectedItem = settings.ThemeName;
            if (cmbTheme.SelectedIndex < 0) cmbTheme.SelectedIndex = 0;
            Controls.Add(cmbTheme);

            btnAdd.Text = "把勾选的文件加入下载";
            btnAdd.Left = 744; btnAdd.Top = 392; btnAdd.Width = 180; btnAdd.Height = 32;
            btnAdd.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            btnAdd.Click += delegate { AddPicked(); };
            Controls.Add(btnAdd);

            txtLog.Left = 14; txtLog.Top = 436; txtLog.Width = 910; txtLog.Height = 150;
            txtLog.Multiline = true;
            txtLog.ReadOnly = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.BackColor = Color.WhiteSmoke;
            txtLog.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            Controls.Add(txtLog);

            LoadAccounts();
        }

        void Log(string text)
        {
            if (InvokeRequired) { BeginInvoke(new Action(delegate { Log(text); })); return; }
            txtLog.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + text + "\r\n");
        }

        void LoadAccounts()
        {
            accounts = PanAccounts.Load();
            cbAccount.Items.Clear();
            foreach (var a in accounts) cbAccount.Items.Add(a.Nick);
            if (accounts.Count == 0)
            {
                Log("没找到 GeZi 已保存的账号。请先在 GeZi 里登录一次夸克，再来这里。");
                btnOpen.Enabled = false;
                return;
            }
            cbAccount.SelectedIndex = 0;
            Log("已找到 " + accounts.Count + " 个账号");
        }

        QuarkClient CurrentClient()
        {
            int i = cbAccount.SelectedIndex;
            if (i < 0 || i >= accounts.Count) throw new Exception("先选一个账号");
            string cookie = PanAccounts.DecryptCookie(accounts[i].Cookie);
            return new QuarkClient(cookie);
        }

        void OpenShare()
        {
            if (txtLink.Text.Trim().Length == 0) { Log("先粘贴分享链接"); return; }
            btnOpen.Enabled = false;
            Log("正在打开分享…");
            var th = new Thread(delegate ()
            {
                try
                {
                    client = CurrentClient();
                    string title = client.OpenShare(txtLink.Text.Trim(), txtCode.Text.Trim());
                    var files = client.List("0");
                    stack.Clear();
                    stack.Add("0");
                    BeginInvoke(new Action(delegate
                    {
                        current = files;
                        Fill();
                        btnOpen.Enabled = true;
                        Text = "夸克分享：" + title;
                    }));
                    Log("已打开《" + title + "》，根目录 " + files.Count + " 项");
                }
                catch (Exception ex)
                {
                    BeginInvoke(new Action(delegate { btnOpen.Enabled = true; }));
                    Log("打开失败：" + ex.Message);
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        void Fill()
        {
            list.Items.Clear();
            foreach (var f in current)
            {
                var it = new ListViewItem(f.Name);
                it.SubItems.Add(f.IsDir ? "" : Util.Human(f.Size));
                it.SubItems.Add(f.IsDir ? "文件夹" : "文件");
                it.Tag = f;
                list.Items.Add(it);
            }
        }

        void EnterDir()
        {
            if (list.SelectedItems.Count == 0) return;
            var f = list.SelectedItems[0].Tag as QuarkFile;
            if (f == null || !f.IsDir) return;
            var th = new Thread(delegate ()
            {
                try
                {
                    var files = client.List(f.Fid);
                    stack.Add(f.Fid);
                    BeginInvoke(new Action(delegate
                    {
                        current = files;
                        Fill();
                    }));
                    Log("进入文件夹：" + f.Name + "（" + files.Count + " 项）");
                }
                catch (Exception ex)
                {
                    Log("进入文件夹失败：" + ex.Message);
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        void GoUp()
        {
            if (stack.Count <= 1) { Log("已经在最上层"); return; }
            stack.RemoveAt(stack.Count - 1);
            string parent = stack[stack.Count - 1];
            var th = new Thread(delegate ()
            {
                try
                {
                    var files = client.List(parent);
                    BeginInvoke(new Action(delegate
                    {
                        current = files;
                        Fill();
                    }));
                }
                catch (Exception ex)
                {
                    Log("返回失败：" + ex.Message);
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        void AddPicked()
        {
            if (client == null) { Log("先打开一个分享"); return; }
            var picked = new List<QuarkFile>();
            foreach (ListViewItem it in list.CheckedItems)
            {
                var f = it.Tag as QuarkFile;
                if (f != null && !f.IsDir) picked.Add(f);
            }
            if (picked.Count == 0) { Log("请勾选文件（文件夹要双击进去再勾）"); return; }

            string dir = txtDir.Text.Trim();
            if (dir.Length == 0) dir = settings.SaveDir;
            try { if (!Directory.Exists(dir)) Directory.CreateDirectory(dir); }
            catch { Log("这个保存目录建不出来，换一个"); return; }

            ChosenTheme = Convert.ToString(cmbTheme.SelectedItem);

            int ok = 0;
            foreach (var f in picked)
            {
                try
                {
                    string url = client.DirectUrl(f.Fid);
                    var t = new DownloadTask();
                    t.Url = url;
                    t.FileName = Util.SafeFileName(f.Name);
                    t.SaveDir = dir;
                    t.Connections = settings.Connections;
                    t.Total = f.Size;
                    t.Headers["Cookie"] = client.Cookie;
                    t.Headers["User-Agent"] = QuarkClient.ApiUa;
                    ResultTasks.Add(t);
                    ok++;
                    Log("已加入：" + f.Name + "（" + Util.Human(f.Size) + "）");
                }
                catch (Exception ex)
                {
                    Log("加入失败：" + f.Name + " → " + ex.Message);
                }
            }
            Log("本次加入 " + ok + " 个文件，可以继续勾选别的文件，点右上角关闭后开始下载");
            if (ok > 0) Text = "夸克分享（已加入 " + ResultTasks.Count + " 个）";
        }
    }
}
