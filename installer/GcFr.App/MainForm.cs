using System.Runtime.InteropServices;
using GcFr.Core;
using Microsoft.Win32;

namespace GcFr.App;

sealed class MainForm : Form
{
    static readonly string StateDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GC-FR-Installer");
    static readonly string StateFile = Path.Combine(StateDir, "last_game.txt");
    static readonly string PackagesStateFile = Path.Combine(StateDir, "last_packages.txt");
    static readonly string DefaultPackagesDir = Path.Combine(AppContext.BaseDirectory, "packages");

    // Dark, orange-accented, like the game.
    static readonly Color Back = Color.FromArgb(18, 20, 24);
    static readonly Color Card = Color.FromArgb(27, 30, 36);
    static readonly Color Ink = Color.FromArgb(233, 236, 241);
    static readonly Color Muted = Color.FromArgb(138, 145, 156);
    static readonly Color Accent = Color.FromArgb(232, 130, 43);
    static readonly Color Ok = Color.FromArgb(88, 190, 121);
    static readonly Color Warn = Color.FromArgb(232, 168, 43);
    static readonly Color Bad = Color.FromArgb(226, 88, 82);

    // The window lays itself out in physical pixels: AutoScaleMode.None plus an explicit
    // scale factor read from the window handle.
    float scale;

    readonly TextBox gamePath = new();
    readonly Label packageLabel = new();
    readonly Label stateLabel = new();
    readonly Label stateDot = new();
    readonly FlatButton install = new();
    readonly FlatButton restore = new();
    readonly FlatButton browse = new();
    readonly FlatButton browsePackages = new();
    readonly ProgressBar bar = new();
    readonly TextBox log = new();
    readonly Label journal = new();
    PackageLocator.Found? package;
    bool logShown;

    int S(int value) => (int)Math.Round(value * scale);
    // Point sizes are left alone: Windows already maps points to pixels with the monitor
    // DPI, so scaling them here would apply the 300 % twice.
    static Font F(float size, FontStyle style = FontStyle.Regular) => new("Segoe UI", size, style);

    public MainForm()
    {
        AutoScaleMode = AutoScaleMode.None;
        Text = "Gunman Contracts — doublage français";
        BackColor = Back;
        ForeColor = Ink;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;

        install.Click += async (_, _) => await Run("Installation", p => p.Apply(Log));
        restore.Click += async (_, _) => await Run("Désinstallation", p => p.Restore());
        browse.Click += (_, _) => Browse();
        browsePackages.Click += (_, _) => BrowsePackages();
        journal.Click += (_, _) => ToggleLog();
    }

    bool built;

    [DllImport("user32.dll")]
    static extern uint GetDpiForWindow(IntPtr hwnd);

    // The DPI is read from the window itself: Form.DeviceDpi still answers 96 here, and on a
    // 300 % display that produced a 640x470 *physical* window, i.e. 213x157 with clipped
    // controls.
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (built) return;
        built = true;
        var dpi = GetDpiForWindow(Handle);
        scale = (dpi > 0 ? dpi : (uint)DeviceDpi) / 96f;
        Font = F(9);
        Build();
        ClientSize = new Size(S(620), S(318));
        MinimumSize = ClientSize;
        Init();
    }

    void Build()
    {
        install.Text = "Installer / mettre à jour";
        restore.Text = "Désinstaller";
        browse.Text = "Choisir…";
        browsePackages.Text = "Choisir…";

        Primary(install, S(210));
        Secondary(restore, S(122));
        Small(browse);
        Small(browsePackages);

        gamePath.ReadOnly = true;
        gamePath.BorderStyle = BorderStyle.None;
        gamePath.BackColor = Card;
        gamePath.ForeColor = Ink;
        gamePath.Font = F(9);
        gamePath.Dock = DockStyle.Fill;
        gamePath.Margin = new Padding(0, S(1), S(10), S(1));

        packageLabel.AutoSize = false;
        packageLabel.Dock = DockStyle.Fill;
        packageLabel.TextAlign = ContentAlignment.MiddleLeft;
        packageLabel.ForeColor = Ink;
        packageLabel.Font = F(9);
        packageLabel.Margin = new Padding(0, 0, S(10), 0);

        stateDot.AutoSize = false;
        stateDot.Size = new Size(S(16), S(26));
        stateDot.Font = F(10);
        stateDot.TextAlign = ContentAlignment.MiddleCenter;
        stateDot.ForeColor = Muted;
        stateDot.Margin = new Padding(0);

        stateLabel.AutoSize = false;
        stateLabel.Dock = DockStyle.Fill;
        stateLabel.TextAlign = ContentAlignment.MiddleLeft;
        stateLabel.Font = F(10, FontStyle.Bold);

        log.Multiline = true;
        log.ReadOnly = true;
        log.ScrollBars = ScrollBars.Vertical;
        log.BorderStyle = BorderStyle.None;
        log.BackColor = Color.FromArgb(12, 14, 17);
        log.ForeColor = Color.FromArgb(176, 184, 196);
        log.Font = new Font("Consolas", 8.5f);
        log.Dock = DockStyle.Fill;
        log.Margin = new Padding(0, S(10), 0, 0);
        log.Visible = false;

        journal.Text = "Journal";
        journal.AutoSize = true;
        journal.Font = F(8.5f);
        journal.ForeColor = Muted;
        journal.Cursor = Cursors.Hand;
        journal.Margin = new Padding(0, S(12), 0, 0);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            Padding = new Padding(S(24), S(20), S(24), S(20)),
            BackColor = Back,
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.Controls.Add(Header(), 0, 0);
        root.Controls.Add(Details(), 0, 1);
        root.Controls.Add(Actions(), 0, 2);
        root.Controls.Add(journal, 0, 3);
        root.Controls.Add(log, 0, 4);
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);
    }

    void Primary(FlatButton b, int width)
    {
        b.AutoSize = false;
        b.Width = width;
        b.Height = S(34);
        b.BackColor = Accent;
        b.Hover = Color.FromArgb(246, 150, 66);
        b.ForeColor = Color.FromArgb(24, 16, 8);
        b.DisabledBack = Color.FromArgb(74, 56, 38);
        b.DisabledText = Color.FromArgb(158, 140, 120);
        b.Font = F(9.5f, FontStyle.Bold);
        b.Margin = new Padding(0);
    }

    void Secondary(FlatButton b, int width)
    {
        b.AutoSize = false;
        b.Width = width;
        b.Height = S(34);
        b.BackColor = Card;
        b.Hover = Color.FromArgb(38, 42, 50);
        b.BorderColour = Color.FromArgb(64, 70, 80);
        b.DisabledBack = Color.FromArgb(23, 26, 31);
        b.DisabledText = Color.FromArgb(104, 110, 120);
        b.ForeColor = Ink;
        b.Font = F(9.5f);
        b.Margin = new Padding(S(10), 0, 0, 0);
    }

    void Small(FlatButton b)
    {
        b.AutoSize = false;
        b.Width = S(96);
        b.Height = S(26);
        b.BackColor = Card;
        b.Hover = Color.FromArgb(38, 42, 50);
        b.BorderColour = Color.FromArgb(58, 64, 74);
        b.DisabledBack = Color.FromArgb(23, 26, 31);
        b.DisabledText = Color.FromArgb(104, 110, 120);
        b.ForeColor = Color.FromArgb(196, 203, 213);
        b.Font = F(8.5f);
        b.Margin = new Padding(0);
    }

    Control Header()
    {
        var box = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, AutoSize = true, Margin = new Padding(0) };
        box.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        box.Controls.Add(new Label
        {
            Text = "GUNMAN CONTRACTS",
            Font = F(14, FontStyle.Bold),
            ForeColor = Accent,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 0),
        }, 0, 0);
        box.Controls.Add(new Label
        {
            Text = "Stand Alone — doublage français",
            Font = F(9),
            ForeColor = Muted,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, S(10)),
        }, 0, 1);
        box.Controls.Add(new Panel
        {
            Height = S(2),
            Width = S(56),
            BackColor = Accent,
            Margin = new Padding(0, 0, 0, S(18)),
        }, 0, 2);
        for (var i = 0; i < 3; i++)
            box.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        return box;
    }

    Control Details()
    {
        var card = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            AutoSize = true,
            BackColor = Card,
            Padding = new Padding(S(16), S(14), S(16), S(14)),
            Margin = new Padding(0, 0, 0, S(16)),
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(78)));
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        Label Caption(string text) => new()
        {
            Text = text.ToUpperInvariant(),
            AutoSize = false,
            Height = S(26),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Color.FromArgb(104, 111, 122),
            Font = F(7.5f, FontStyle.Bold),
            Margin = new Padding(0),
        };

        card.Controls.Add(Caption("Jeu"), 0, 0);
        card.Controls.Add(gamePath, 1, 0);
        card.Controls.Add(browse, 2, 0);
        card.Controls.Add(Caption("Package"), 0, 1);
        card.Controls.Add(packageLabel, 1, 1);
        card.Controls.Add(browsePackages, 2, 1);

        var status = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true, Margin = new Padding(0, S(6), 0, 0) };
        status.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        status.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        status.Controls.Add(stateDot, 0, 0);
        status.Controls.Add(stateLabel, 1, 0);
        card.Controls.Add(Caption("État"), 0, 2);
        card.Controls.Add(status, 1, 2);
        card.SetColumnSpan(status, 2);

        for (var i = 0; i < 3; i++)
            card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        return card;
    }

    Control Actions()
    {
        var row = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            WrapContents = false,
            Margin = new Padding(0),
        };
        row.Controls.Add(install);
        row.Controls.Add(restore);

        bar.Style = ProgressBarStyle.Marquee;
        bar.MarqueeAnimationSpeed = 28;
        bar.Height = S(4);
        bar.Width = 0;
        bar.Dock = DockStyle.Bottom;
        bar.Visible = false;
        bar.Margin = new Padding(0);

        var stack = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, AutoSize = true, Margin = new Padding(0) };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        stack.Controls.Add(row, 0, 0);
        stack.Controls.Add(bar, 0, 1);
        stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        return stack;
    }

    void ToggleLog()
    {
        logShown = !logShown;
        log.Visible = logShown;
        journal.Text = logShown ? "Masquer le journal" : "Journal";
        var height = S(logShown ? 318 + 170 : 318);
        MinimumSize = new Size(S(620), height);
        ClientSize = new Size(ClientSize.Width, height);
    }

    void Init()
    {
        SetPackages(Remembered(PackagesStateFile, Directory.Exists) ?? DefaultPackagesDir);
        var game = Remembered(StateFile, GameLocator.IsGameDir) ?? GameLocator.Find(SteamRoots(), []);
        if (game is null)
            Log("jeu introuvable : clique sur Choisir et donne le dossier qui contient " + GameLocator.ExeName);
        SetGame(game);
    }

    void Browse()
    {
        using var dialog = new FolderBrowserDialog { Description = "Dossier qui contient " + GameLocator.ExeName };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (!GameLocator.IsGameDir(dialog.SelectedPath))
        {
            MessageBox.Show(this, $"{GameLocator.ExeName} et {GameLocator.DataFolder} sont absents de ce dossier.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        SetGame(dialog.SelectedPath);
    }

    void BrowsePackages()
    {
        using var dialog = new FolderBrowserDialog { Description = "Dossier où le package FR a été dézippé" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        SetPackages(dialog.SelectedPath);
        if (package is not null)
            Remember(PackagesStateFile, dialog.SelectedPath);
        UpdateState(gamePath.Text.Length == 0 ? null : gamePath.Text);
    }

    void SetPackages(string dir)
    {
        var (found, rejected) = PackageLocator.Pick(dir);
        foreach (var r in rejected)
            Log("package ignoré : " + r);
        package = found;
        packageLabel.Text = found is null ? $"aucun package dans {dir}" : $"{found.Package.Version}";
        packageLabel.ForeColor = found is null ? Bad : Ink;
        if (found is null) Log("aucun package dans " + dir);
    }

    void SetGame(string? dir)
    {
        gamePath.Text = dir ?? "";
        if (dir is not null)
            Remember(StateFile, dir);
        UpdateState(dir);
    }

    static void Remember(string file, string value)
    {
        Directory.CreateDirectory(StateDir);
        File.WriteAllText(file, value);
    }

    bool canInstall, canRestore;

    void UpdateState(string? dir)
    {
        canInstall = canRestore = false;
        if (dir is null || package is null)
        {
            install.Enabled = restore.Enabled = false;
            stateDot.Text = "";
            stateLabel.Text = "—";
            stateLabel.ForeColor = Muted;
            return;
        }
        var states = NewPatcher(dir).Status().Values.ToList();
        var (text, colour) =
            states.All(s => s == FileState.Installed) ? ("à jour", Ok)
            : states.All(s => s is FileState.Original or FileState.Installed) ? ("prêt", Warn)
            : ("version du jeu non reconnue : vérifie l'intégrité dans Steam", Bad);
        stateDot.Text = "●";
        stateDot.ForeColor = colour;
        stateLabel.Text = text;
        stateLabel.ForeColor = colour;
        canInstall = states.Any(s => s == FileState.Original) && states.All(s => s is FileState.Original or FileState.Installed);
        canRestore = Directory.Exists(Path.Combine(dir, Patcher.BackupDir));
        install.Enabled = canInstall;
        restore.Enabled = canRestore;
    }

    Patcher NewPatcher(string dir) => new(dir, package!.Dir, package.Package);

    async Task Run(string title, Func<Patcher, IReadOnlyList<string>> action)
    {
        var dir = gamePath.Text;
        if (title == "Installation" && !canInstall)
        {
            stateLabel.Text = "déjà à jour";
            stateLabel.ForeColor = Ok;
            stateDot.Text = "●";
            stateDot.ForeColor = Ok;
            Log("rien à installer : le jeu porte déjà ce package.");
            return;
        }
        if (title == "Désinstallation" && !canRestore)
        {
            stateLabel.Text = "rien à désinstaller";
            stateLabel.ForeColor = Muted;
            stateDot.Text = "●";
            stateDot.ForeColor = Muted;
            Log("aucune sauvegarde de l'installation précédente à restaurer.");
            return;
        }
        bar.Visible = true;
        stateDot.Text = "●";
        stateDot.ForeColor = Accent;
        stateLabel.Text = title.ToLowerInvariant() + " en cours…";
        stateLabel.ForeColor = Accent;
        Log($"{title}…");
        try
        {
            var done = await Task.Run(() => action(NewPatcher(dir)));
            Log($"{title} terminée : {done.Count} fichier(s).");
        }
        catch (PatchException e)
        {
            Log("REFUS : " + e.Message);
            MessageBox.Show(this, e.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log("ERREUR : " + e.Message);
            MessageBox.Show(this, e.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        bar.Visible = false;
        UpdateState(dir);
    }

    void Log(string message)
    {
        if (InvokeRequired) { BeginInvoke((Action)(() => Log(message))); return; }
        log.AppendText(message + Environment.NewLine);
    }

    static string? Remembered(string file, Func<string, bool> valid)
    {
        try
        {
            var dir = File.ReadAllText(file).Trim();
            return valid(dir) ? dir : null;
        }
        catch (IOException) { return null; }
    }

    static IEnumerable<string> SteamRoots()
    {
        (RegistryKey hive, string key)[] keys =
        [
            (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam"),
            (Registry.LocalMachine, @"SOFTWARE\Valve\Steam"),
            (Registry.CurrentUser, @"SOFTWARE\Valve\Steam"),
        ];
        foreach (var (hive, key) in keys)
        {
            using var k = hive.OpenSubKey(key);
            if (k?.GetValue("InstallPath") is string p) yield return p;
            if (k?.GetValue("SteamPath") is string q) yield return q.Replace('/', '\\');
        }
    }
}
