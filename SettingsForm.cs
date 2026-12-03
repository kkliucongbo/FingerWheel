namespace WheelMenu;

internal sealed class SettingsForm : Form
{
    private const string SaveHint = "更改将在保存后生效";
    private static readonly Color Ink = Color.FromArgb(23, 44, 44);
    private static readonly Color Muted = Color.FromArgb(73, 99, 96);
    private static readonly Color Error = Color.FromArgb(161, 47, 51);
    private static readonly Color Background = Color.FromArgb(243, 246, 245);
    private static readonly Color Surface = Color.White;
    private static readonly Color Divider = Color.FromArgb(216, 227, 224);
    private static readonly Color Canvas = Color.FromArgb(13, 48, 52);
    private static readonly Color CanvasText = Color.FromArgb(183, 210, 208);
    private readonly ComboBox trigger = Picker("触发键", ["鼠标右键", "鼠标中键", "侧键 · 后退", "侧键 · 前进"]);
    private readonly ComboBox program = Picker("场景", []);
    private readonly SettingsToggle startup = new("开机启动");
    private readonly SettingsToggle administrator = new("以管理员身份运行");
    private readonly SettingsToggle outerRing = new("默认显示最外圈");
    private readonly TrackBar transparency = new()
    {
        AccessibleName = "背景透明度", Minimum = 0, Maximum = 100, SmallChange = 1, LargeChange = 10,
        TickStyle = TickStyle.None, AutoSize = false, Dock = DockStyle.Fill, Margin = new Padding(0, 3, 5, 3)
    };
    private readonly Label selectedSlot = Caption("", Ink);
    private readonly ComboBox kind = Picker("动作类型", ["留空", "模拟快捷键", "打开或运行", "模拟输入"]);
    private readonly ComboBox launchMode = Picker("执行方式", ["打开目标", "运行命令"]);
    private readonly TextBox label = new() { AccessibleName = "动作名称", MaxLength = 24 };
    private readonly Label valueCaption = Caption("", Ink);
    private readonly TextBox value = new();
    private readonly RowStyle valueRowHeight = new(SizeType.Absolute, 32);
    private readonly Label help = Caption("", Muted);
    private readonly Label status = Caption(SaveHint, Muted);
    private readonly Button pickValue = MakeButton("浏览…", 78);
    private readonly Button removeProgram = MakeButton("删除场景", 90);
    private readonly Button restore = MakeButton("恢复预设", 132);
    private readonly Button resetSkin = MakeButton("恢复默认", 88);
    private readonly ContextMenuStrip browseMenu = new();
    private readonly ToolTip tips = new();
    private readonly WheelPreview preview;
    private readonly WheelSettingsStore settingsStore;
    private readonly List<ProgramWheel> profiles;
    private WheelAction[] defaultActions;
    private string[] blockedPrograms;
    private byte[]? skinImage;
    private readonly bool startupInitiallyEnabled;
    private readonly bool administratorInitiallyEnabled;
    private WheelAction[] CurrentActions => ActionsAt(program.SelectedIndex);
    private WheelSlots CurrentWheel => program.SelectedIndex > 0
        ? new(profiles[program.SelectedIndex - 1], defaultActions)
        : new(defaultActions);
    private int index;
    private bool loading;

    public WheelSettings? Saved { get; private set; }

    public SettingsForm(WheelSettings settings, Icon appIcon, ShortcutRecorder shortcutRecorder, WheelSettingsStore settingsStore)
    {
        this.settingsStore = settingsStore;
        defaultActions = (WheelAction[])settings.Actions.Clone();
        blockedPrograms = settings.BlockedPrograms;
        administratorInitiallyEnabled = administrator.Checked = settings.RunAsAdministrator;
        outerRing.Checked = settings.ShowOuterRingByDefault;
        transparency.Value = settings.BackgroundTransparency;
        profiles = settings.Profiles.Select(profile => profile with { Actions = (WheelAction[])profile.Actions.Clone() }).ToList();
        preview = new WheelPreview(new WheelSlots(defaultActions))
        {
            Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Canvas
        };
        var initialSkin = WheelSkin.OpenBackdrop(settings.SkinImage);
        skinImage = initialSkin is null ? null : settings.SkinImage;
        preview.SetSkin(initialSkin);
        preview.SetTransparency(transparency.Value);
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Microsoft YaHei UI", 10, FontStyle.Regular);
        try
        {
            startup.Checked = StartupRegistration.IsEnabled;
            startupInitiallyEnabled = startup.Checked;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            startup.Enabled = false;
            tips.SetToolTip(startup, "无法读取 Windows 开机启动设置。" + Environment.NewLine + error.Message);
        }
        Text = "指尖轮盘 · 设置";
        Icon = appIcon;
        ForeColor = Ink;
        BackColor = Background;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(900, 714);
        ClientSize = new Size(1100, 970);
        MaximizeBox = false;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(20, 12, 20, 10),
            ColumnCount = 1, RowCount = 5
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 51));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 67));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        Controls.Add(root);

        var heading = Column();
        var title = Caption("指尖轮盘", Ink);
        title.Font = new Font(Font.FontFamily, 21, FontStyle.Bold);
        heading.Controls.Add(title);
        var instruction = Caption("按住触发键滑动。滚轮向上切主轮盘，向下切分轮盘。", Muted);
        instruction.Margin = new Padding(0, 4, 0, 0);
        heading.Controls.Add(instruction);
        root.Controls.Add(heading, 0, 0);

        var programs = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 6, RowCount = 1, Margin = new Padding(0, 0, 0, 9),
            Padding = new Padding(12, 0, 8, 0), BackColor = Surface
        };
        programs.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 53));
        programs.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 233));
        programs.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 115));
        programs.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 94));
        programs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        programs.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 136));
        programs.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var programLabel = Caption("场景", Ink);
        programLabel.Anchor = AnchorStyles.Left;
        programs.Controls.Add(programLabel, 0, 0);
        program.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        program.Margin = new Padding(0, 0, 8, 0);
        programs.Controls.Add(program, 1, 0);
        var addProgram = MakeButton("添加场景…", 110);
        addProgram.Anchor = AnchorStyles.Left;
        removeProgram.Anchor = AnchorStyles.Left;
        programs.Controls.Add(addProgram, 2, 0);
        programs.Controls.Add(removeProgram, 3, 0);
        restore.Anchor = AnchorStyles.Right;
        programs.Controls.Add(restore, 5, 0);
        root.Controls.Add(programs, 0, 1);

        var workspace = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 324));
        workspace.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(workspace, 0, 2);

        var canvas = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Margin = new Padding(0, 0, 16, 0),
            Padding = new Padding(14, 8, 14, 5), BackColor = Canvas
        };
        canvas.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        canvas.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        canvas.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        canvas.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        canvas.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        var canvasTitle = Caption("轮盘布局", Color.FromArgb(236, 248, 245));
        canvasTitle.Font = new Font(Font.FontFamily, 11, FontStyle.Bold);
        canvasTitle.Anchor = AnchorStyles.Left;
        canvas.Controls.Add(canvasTitle, 0, 0);
        var rings = Caption("100%  ·  内圈 8 · 中圈 16 · 外圈 24", CanvasText);
        rings.Anchor = AnchorStyles.Right;
        canvas.Controls.Add(rings, 1, 0);
        var viewport = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, AutoScroll = true };
        void UpdatePreviewExtent()
        {
            float scale = viewport.DeviceDpi / 96f;
            viewport.AutoScrollMinSize = new Size((int)Math.Ceiling(WheelGeometry.Width * scale),
                (int)Math.Ceiling(WheelGeometry.Height * scale));
        }
        viewport.HandleCreated += (_, _) => UpdatePreviewExtent();
        viewport.DpiChangedAfterParent += (_, _) => UpdatePreviewExtent();
        viewport.Controls.Add(preview);
        canvas.Controls.Add(viewport, 0, 1);
        canvas.SetColumnSpan(viewport, 2);
        var previewHint = Caption("点击扇区编辑。拖动动作可移动或交换位置。", CanvasText);
        previewHint.Anchor = AnchorStyles.Left;
        canvas.Controls.Add(previewHint, 0, 2);
        canvas.SetColumnSpan(previewHint, 2);
        workspace.Controls.Add(canvas, 0, 0);

        var edit = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 12, Margin = Padding.Empty,
            Padding = new Padding(16, 12, 16, 8), BackColor = Surface
        };
        edit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        edit.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        edit.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        for (int row = 0; row < 5; row++)
            edit.RowStyles.Add(new RowStyle(SizeType.Absolute, row % 2 == 0 ? 20 : 32));
        edit.RowStyles.Add(valueRowHeight);
        edit.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        edit.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        edit.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        edit.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        var inspectorTitle = Caption("扇区设置", Ink);
        inspectorTitle.Font = new Font(Font.FontFamily, 11, FontStyle.Bold);
        edit.Controls.Add(inspectorTitle, 0, 0);
        selectedSlot.Font = new Font(Font.FontFamily, 12, FontStyle.Bold);
        selectedSlot.ForeColor = Color.FromArgb(9, 104, 94);
        edit.Controls.Add(selectedSlot, 0, 1);
        var kindRow = new TableLayoutPanel { ColumnCount = 2, RowCount = 1 };
        kindRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        kindRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        kind.Dock = DockStyle.Top;
        kind.Margin = Padding.Empty;
        launchMode.Width = 116;
        launchMode.Dock = DockStyle.Top;
        launchMode.Margin = new Padding(6, 0, 0, 0);
        kindRow.Controls.Add(kind, 0, 0);
        kindRow.Controls.Add(launchMode, 1, 0);
        AddField(edit, 2, "动作类型", kindRow);
        kindRow.Height = 32;
        AddField(edit, 4, "动作名称", label);
        var targetRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty
        };
        targetRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        targetRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        value.Dock = DockStyle.Fill;
        value.Margin = Padding.Empty;
        pickValue.Margin = new Padding(6, 0, 0, 0);
        pickValue.Height = 30;
        targetRow.Controls.Add(value, 0, 0);
        targetRow.Controls.Add(pickValue, 1, 0);
        edit.Controls.Add(valueCaption, 0, 6);
        edit.Controls.Add(targetRow, 0, 7);
        help.AutoSize = false;
        help.Dock = DockStyle.Fill;
        edit.Controls.Add(help, 0, 8);
        var appearance = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty,
            Padding = new Padding(0, 9, 0, 4)
        };
        appearance.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        appearance.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 50));
        appearance.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        appearance.Paint += (_, e) =>
        {
            using var pen = new Pen(Divider);
            e.Graphics.DrawLine(pen, 0, 0, appearance.Width, 0);
        };
        var appearanceCopy = Column();
        var appearanceTitle = Caption("默认显示最外圈", Ink);
        appearanceTitle.Font = new Font(Font.FontFamily, 10, FontStyle.Bold);
        appearanceCopy.Controls.Add(appearanceTitle);
        var appearanceHelp = Caption("关闭后，移出中圈时展开。", Muted);
        appearanceHelp.Font = new Font(Font.FontFamily, 9);
        appearanceCopy.Controls.Add(appearanceHelp);
        appearance.Controls.Add(appearanceCopy, 0, 0);
        outerRing.Anchor = AnchorStyles.Right;
        outerRing.Margin = Padding.Empty;
        appearance.Controls.Add(outerRing, 1, 0);
        edit.Controls.Add(appearance, 0, 9);

        var skinRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
        skinRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        skinRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));
        skinRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
        skinRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var skinTitle = Caption("轮盘皮肤", Ink);
        skinTitle.Anchor = AnchorStyles.Left;
        skinTitle.Font = new Font(Font.FontFamily, 10, FontStyle.Bold);
        skinRow.Controls.Add(skinTitle, 0, 0);
        var chooseSkin = MakeButton("选择图片…", 96);
        chooseSkin.Anchor = AnchorStyles.Left;
        chooseSkin.Margin = Padding.Empty;
        chooseSkin.Height = 30;
        skinRow.Controls.Add(chooseSkin, 1, 0);
        resetSkin.Anchor = AnchorStyles.Left;
        resetSkin.Margin = Padding.Empty;
        resetSkin.Height = 30;
        resetSkin.AccessibleName = "恢复默认皮肤";
        resetSkin.Enabled = skinImage is not null;
        resetSkin.Click += (_, _) => SetSkinDraft(null, null);
        skinRow.Controls.Add(resetSkin, 2, 0);
        edit.Controls.Add(skinRow, 0, 10);

        var transparencyRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty
        };
        transparencyRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 82));
        transparencyRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        transparencyRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 47));
        transparencyRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var transparencyTitle = Caption("背景透明度", Ink);
        transparencyTitle.Anchor = AnchorStyles.Left;
        transparencyRow.Controls.Add(transparencyTitle, 0, 0);
        transparencyRow.Controls.Add(transparency, 1, 0);
        var percentage = Caption($"{transparency.Value}%", Muted);
        percentage.Anchor = AnchorStyles.Right;
        transparencyRow.Controls.Add(percentage, 2, 0);
        transparency.ValueChanged += (_, _) =>
        {
            percentage.Text = $"{transparency.Value}%";
            preview.SetTransparency(transparency.Value);
            SetStatus();
        };
        edit.Controls.Add(transparencyRow, 0, 11);
        workspace.Controls.Add(edit, 1, 0);

        var global = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 1, Margin = new Padding(0, 9, 0, 0),
            Padding = new Padding(12, 0, 12, 0), BackColor = Surface
        };
        global.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 83));
        global.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        global.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22));
        global.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 23));
        global.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        global.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var general = Caption("全局设置", Ink);
        general.Font = new Font(Font.FontFamily, 10, FontStyle.Bold);
        general.Anchor = AnchorStyles.Left;
        global.Controls.Add(general, 0, 0);

        var activation = GlobalGroup(2);
        activation.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 54));
        activation.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var triggerLabel = Caption("触发键", Ink);
        triggerLabel.Anchor = AnchorStyles.Left;
        activation.Controls.Add(triggerLabel, 0, 0);
        trigger.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        trigger.Margin = Padding.Empty;
        activation.Controls.Add(trigger, 1, 0);
        global.Controls.Add(activation, 1, 0);

        var blocked = GlobalGroup(2);
        blocked.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        blocked.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 84));
        var blockedLabel = Caption("屏蔽程序", Ink);
        blockedLabel.Anchor = AnchorStyles.Left;
        blocked.Controls.Add(blockedLabel, 0, 0);
        var blockPrograms = MakeButton("管理…", 84);
        blockPrograms.Height = 28;
        blockPrograms.Anchor = AnchorStyles.Right;
        blockPrograms.AccessibleName = "管理屏蔽程序";
        blockPrograms.Margin = Padding.Empty;
        blockPrograms.Click += (_, _) =>
        {
            using var dialog = new BlockedProgramsForm(Font, blockedPrograms);
            if (dialog.ShowDialog(this) == DialogResult.OK)
                blockedPrograms = dialog.BlockedPrograms;
        };
        blocked.Controls.Add(blockPrograms, 1, 0);
        global.Controls.Add(blocked, 2, 0);

        global.Controls.Add(GlobalToggle("开机启动", "登录后启动", startup), 3, 0);
        global.Controls.Add(GlobalToggle("以管理员身份运行", "保存后重启生效", administrator), 4, 0);
        administrator.CheckedChanged += (_, _) => SetStatus();
        tips.SetToolTip(administrator, "手动打开或开机启动时均需要确认 Windows 管理员授权。");
        root.Controls.Add(global, 0, 3);

        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 7, 0, 0),
            Padding = new Padding(12, 5, 10, 0), BackColor = Surface
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        status.AutoSize = false;
        status.Dock = DockStyle.Fill;
        status.TextAlign = ContentAlignment.MiddleLeft;
        footer.Controls.Add(status, 0, 0);
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false, Margin = Padding.Empty
        };
        var save = MakeButton("保存", 104, primary: true);
        var close = MakeButton("关闭", 78);
        tips.SetToolTip(close, "关闭设置窗口，放弃未保存的修改。");
        close.Click += (_, _) => Close();
        buttons.Controls.Add(save);
        buttons.Controls.Add(close);
        footer.Controls.Add(buttons, 1, 0);
        root.Controls.Add(footer, 0, 4);
        AcceptButton = save;
        CancelButton = close;
        chooseSkin.Click += async (_, _) => await SelectSkinImage(chooseSkin, save);

        trigger.SelectedIndex = (int)settings.Button;
        RefreshPrograms(0);
        program.SelectedIndexChanged += (_, _) =>
        {
            if (!loading)
                ShowProgram();
        };
        addProgram.Click += (_, _) => AddProgram();
        removeProgram.Click += (_, _) =>
        {
            if (program.SelectedIndex > 0)
            {
                profiles.RemoveAt(program.SelectedIndex - 1);
                RefreshPrograms(0);
            }
        };
        preview.SlotClicked += ShowAction;
        preview.SlotMoved += (source, target) =>
        {
            var actions = CurrentActions;
            (actions[source], actions[target]) = (actions[target], actions[source]);
            ShowAction(target);
        };
        kind.SelectedIndexChanged += (_, _) => ChangeActionType();
        launchMode.SelectedIndexChanged += (_, _) => ChangeActionType();
        label.TextChanged += (_, _) => UpdateDraft();
        value.TextChanged += (_, _) => UpdateDraft();
        browseMenu.Items.Add("程序或文件…", null, (_, _) =>
        {
            using var dialog = new OpenFileDialog { Title = "选择要打开的程序或文件" };
            if (dialog.ShowDialog(this) == DialogResult.OK)
                value.Text = dialog.FileName;
        });
        browseMenu.Items.Add("文件夹…", null, (_, _) =>
        {
            using var dialog = new FolderBrowserDialog { Description = "选择要打开的文件夹" };
            if (dialog.ShowDialog(this) == DialogResult.OK)
                value.Text = dialog.SelectedPath;
        });
        pickValue.Click += (_, _) =>
        {
            if (SelectedActionKind == ActionKind.Shortcut)
            {
                using var dialog = new ShortcutCaptureForm(Font, shortcutRecorder);
                if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Shortcut is { } shortcut)
                    value.Text = shortcut;
            }
            else
            {
                browseMenu.Show(pickValue, new Point(0, pickValue.Height));
            }
        };
        save.Click += (_, _) => Save();
        restore.Click += (_, _) =>
        {
            if (program.SelectedIndex == 0)
            {
                var defaults = WheelSettings.Default();
                defaultActions = defaults.Actions;
                trigger.SelectedIndex = (int)defaults.Button;
            }
            else
            {
                defaultActions.CopyTo(CurrentActions, 0);
            }
            ShowAction(index);
        };
        ResumeLayout(performLayout: true);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        var workArea = Screen.FromControl(this).WorkingArea;
        MinimumSize = new Size(Math.Min(MinimumSize.Width, workArea.Width),
            Math.Min(MinimumSize.Height, workArea.Height));
        int width = Math.Min(Width, workArea.Width);
        int height = Math.Min(Height, workArea.Height);
        SetBounds(Math.Clamp(Left, workArea.Left, workArea.Right - width),
            Math.Clamp(Top, workArea.Top, workArea.Bottom - height), width, height);
    }

    private WheelAction[] ActionsAt(int programIndex) => programIndex <= 0 ? defaultActions : profiles[programIndex - 1].Actions;

    private void RefreshPrograms(int selected)
    {
        loading = true;
        program.BeginUpdate();
        program.Items.Clear();
        program.Items.Add(WheelSlots.MainTitle);
        foreach (var profile in profiles)
            program.Items.Add(profile.Name);
        program.SelectedIndex = selected;
        program.EndUpdate();
        loading = false;
        ShowProgram();
    }

    private void ShowProgram()
    {
        bool isDefault = program.SelectedIndex <= 0;
        removeProgram.Enabled = !isDefault;
        restore.Text = isDefault ? "恢复预设" : "复制主轮盘动作";
        tips.SetToolTip(program, isDefault ? "其他程序使用主轮盘，分轮盘可继承同位置的动作。" :
            profiles[program.SelectedIndex - 1].ExecutablePath);
        loading = true;
        kind.Items[0] = isDefault ? "留空" : "继承主轮盘";
        ShowAction(index);
    }

    private void AddProgram()
    {
        using var dialog = new ProgramPicker(Font);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.ExecutablePath is not { } path)
            return;

        int existing = profiles.FindIndex(profile => WheelSettings.SameProgram(profile.ExecutablePath, path));
        if (existing >= 0)
        {
            program.SelectedIndex = existing + 1;
            return;
        }

        profiles.Add(new ProgramWheel(path, WheelSettings.EmptyWheel()));
        RefreshPrograms(profiles.Count);
    }

    private void ShowAction(int selected)
    {
        loading = true;
        index = selected;
        selectedSlot.Text = WheelGeometry.SlotNames[selected];
        WheelAction action = CurrentActions[selected];
        kind.SelectedIndex = action.Kind switch
        {
            ActionKind.Shortcut => 1,
            ActionKind.Open or ActionKind.Command => 2,
            ActionKind.Text => 3,
            _ => 0
        };
        launchMode.SelectedIndex = action.Kind == ActionKind.Command ? 1 : 0;
        UpdateEditor();
        label.Text = action.Label;
        value.Text = action.Value;
        loading = false;
        preview.UpdateActions(CurrentWheel, index);
        SetStatus();
    }

    private ActionKind SelectedActionKind => kind.SelectedIndex switch
    {
        1 => ActionKind.Shortcut,
        2 => launchMode.SelectedIndex == 1 ? ActionKind.Command : ActionKind.Open,
        3 => ActionKind.Text,
        _ => ActionKind.Empty
    };

    private void ChangeActionType()
    {
        if (loading)
            return;

        ActionKind previous = CurrentActions[index].Kind;
        ActionKind next = SelectedActionKind;
        bool switchingLaunchMode = IsLaunchAction(previous) && IsLaunchAction(next);
        loading = true;
        if (previous != next && !switchingLaunchMode &&
            (previous is ActionKind.Command or ActionKind.Text || next is ActionKind.Command or ActionKind.Text))
            value.Clear();
        UpdateEditor();
        loading = false;
        UpdateDraft();
    }

    private static bool IsLaunchAction(ActionKind type) => type is ActionKind.Open or ActionKind.Command;

    private void UpdateEditor()
    {
        ActionKind type = SelectedActionKind;
        bool multiline = type == ActionKind.Text;
        launchMode.Visible = IsLaunchAction(type);
        label.Enabled = type != ActionKind.Empty;
        value.Enabled = type != ActionKind.Empty;
        value.ReadOnly = type == ActionKind.Shortcut;
        value.Multiline = multiline;
        value.AcceptsReturn = multiline;
        value.ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None;
        valueRowHeight.Height = LogicalToDeviceUnits(multiline ? 56 : 32);
        valueCaption.Text = type switch
        {
            ActionKind.Open => "路径或网址",
            ActionKind.Command => "命令行",
            ActionKind.Text => "输入文本",
            _ => "快捷键"
        };
        value.AccessibleName = valueCaption.Text;
        pickValue.Visible = type is ActionKind.Shortcut or ActionKind.Open;
        pickValue.Text = type == ActionKind.Shortcut ? "捕获…" : "浏览…";
        value.PlaceholderText = type switch
        {
            ActionKind.Open => "C:\\文件夹 或 https://example.com",
            ActionKind.Command => "例如 echo Hello",
            _ => ""
        };
        help.Text = type switch
        {
            ActionKind.Shortcut => "点击「捕获…」，按下键盘快捷键或鼠标按键。",
            ActionKind.Open => "支持程序、文件、文件夹和网址。",
            ActionKind.Command => "通过 Windows 命令提示符在后台执行，可填写参数。",
            ActionKind.Text => "键入到当前焦点处，支持换行。",
            _ when program.SelectedIndex > 0 && defaultActions[index].Kind != ActionKind.Empty =>
                $"使用主轮盘同位置的「{defaultActions[index].Label}」。",
            _ when program.SelectedIndex > 0 => "主轮盘的这个位置也是空的。",
            _ => "在此扇区松开时不会执行动作。"
        };
    }

    private void UpdateDraft()
    {
        if (loading)
            return;
        ActionKind type = SelectedActionKind;
        CurrentActions[index] = new WheelAction(label.Text.Trim(), type,
            type == ActionKind.Text ? value.Text : value.Text.Trim());
        preview.UpdateActions(CurrentWheel, index);
        SetStatus();
    }

    private async Task SelectSkinImage(Button chooseSkin, Button save)
    {
        using var dialog = new OpenFileDialog
        {
            Title = "选择轮盘皮肤图片",
            Filter = "图片文件 (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        string fileName = dialog.FileName;
        chooseSkin.Enabled = resetSkin.Enabled = save.Enabled = false;
        status.Text = "正在读取皮肤图片…";
        try
        {
            var data = await Task.Run(() => WheelSkin.Import(fileName));
            if (IsDisposed)
                return;
            var backdrop = WheelSkin.OpenBackdrop(data) ?? throw new InvalidDataException("无法预览这张图片。");
            SetSkinDraft(data, backdrop);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            if (!IsDisposed)
            {
                SetStatus("皮肤图片未导入。");
                MessageBox.Show(this, error.Message, "无法读取皮肤图片", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                chooseSkin.Enabled = save.Enabled = true;
                resetSkin.Enabled = skinImage is not null;
            }
        }
    }

    private void SetSkinDraft(byte[]? data, Bitmap? backdrop)
    {
        skinImage = data;
        preview.SetSkin(backdrop);
        resetSkin.Enabled = data is not null;
        SetStatus();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            browseMenu.Dispose();
            tips.Dispose();
        }
        base.Dispose(disposing);
    }

    private void Save()
    {
        for (int profile = 0; profile <= profiles.Count; profile++)
        {
            var actions = ActionsAt(profile);
            for (int i = 0; i < actions.Length; i++)
            {
                string? error = ActionRunner.Validate(actions[i]);
                if (error is null)
                    continue;
                program.SelectedIndex = profile;
                ShowAction(i);
                SetStatus(error);
                return;
            }
        }

        var next = new WheelSettings((TriggerButton)trigger.SelectedIndex, defaultActions, profiles.ToArray(), blockedPrograms,
            outerRing.Checked, skinImage, transparency.Value, administrator.Checked);
        try
        {
            if (startup.Checked != startupInitiallyEnabled)
                StartupRegistration.SaveWithStartup(startup.Checked, () => settingsStore.Save(next));
            else
                settingsStore.Save(next);
            Saved = next;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            SetStatus("保存失败。");
            MessageBox.Show(this, exception.Message,
                "无法保存轮盘设置", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void SetStatus(string? error = null)
    {
        status.ForeColor = error is null ? Muted : Error;
        status.Text = error ?? (administrator.Checked != administratorInitiallyEnabled
            ? "保存后重启指尖轮盘，管理员设置才会生效。" : SaveHint);
    }

    private TableLayoutPanel GlobalToggle(string title, string description, SettingsToggle toggle)
    {
        var group = GlobalGroup(2);
        group.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        group.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 50));
        var captions = Column();
        captions.Padding = new Padding(0, 2, 0, 0);
        captions.Controls.Add(Caption(title, Ink));
        var hint = Caption(description, Muted);
        hint.Font = new Font(Font.FontFamily, 9);
        captions.Controls.Add(hint);
        group.Controls.Add(captions, 0, 0);
        toggle.Anchor = AnchorStyles.Right;
        toggle.Margin = Padding.Empty;
        group.Controls.Add(toggle, 1, 0);
        return group;
    }

    private static TableLayoutPanel GlobalGroup(int columns)
    {
        var group = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = columns, RowCount = 1, Margin = new Padding(0, 8, 0, 8),
            Padding = new Padding(12, 0, 6, 0)
        };
        group.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        group.Paint += (_, e) =>
        {
            using var pen = new Pen(Divider);
            e.Graphics.DrawLine(pen, 0, 1, 0, group.Height - 2);
        };
        return group;
    }

    private static void AddField(TableLayoutPanel panel, int row, string name, Control field)
    {
        panel.Controls.Add(Caption(name, Ink), 0, row);
        field.Dock = DockStyle.Top;
        field.Margin = Padding.Empty;
        panel.Controls.Add(field, 0, row + 1);
    }

    private static FlowLayoutPanel Column() => new()
    {
        Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty
    };

    private static Label Caption(string caption, Color color) => new()
    {
        Text = caption, AutoSize = true, ForeColor = color, Margin = Padding.Empty
    };

    private static ComboBox Picker(string name, string[] choices)
    {
        var picker = new ComboBox { AccessibleName = name, DropDownStyle = ComboBoxStyle.DropDownList };
        picker.Items.AddRange(choices);
        return picker;
    }

    private static Button MakeButton(string caption, int width, bool primary = false)
    {
        var button = new Button
        {
            Text = caption, Width = width, Height = 35, FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Color.FromArgb(9, 104, 94) : Color.White,
            ForeColor = primary ? Color.White : Ink,
            Margin = new Padding(4, 3, 0, 0), UseVisualStyleBackColor = false
        };
        button.FlatAppearance.BorderColor = primary ? button.BackColor : Color.FromArgb(188, 205, 202);
        button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(8, 89, 79) : Color.FromArgb(227, 243, 238);
        return button;
    }
}

internal sealed class WheelPreview : Control
{
    private WheelSlots wheel;
    private Bitmap? skin;
    private int backgroundTransparency = WheelSettings.DefaultBackgroundTransparency;
    private int selected;
    private Point pressPoint;
    private int pressed = -1;
    private int dropTarget = -1;
    private bool dragging;

    public event Action<int>? SlotClicked;
    public event Action<int, int>? SlotMoved;

    public WheelPreview(WheelSlots wheel)
    {
        this.wheel = wheel;
        BackColor = Color.FromArgb(15, 33, 39);
        AccessibleName = "轮盘预览";
        SetStyle(ControlStyles.Selectable, true);
        TabStop = true;
        DoubleBuffered = true;
        ResizeRedraw = true;
    }

    private float ScaleFactor => DeviceDpi / 96f;

    public void SetSkin(Bitmap? backdrop)
    {
        skin?.Dispose();
        skin = backdrop;
        Invalidate();
    }

    public void SetTransparency(int value)
    {
        backgroundTransparency = value;
        Invalidate();
    }

    public void UpdateActions(WheelSlots next, int selection)
    {
        wheel = next;
        selected = selection;
        AccessibleDescription = $"{wheel.Title}的{WheelGeometry.SlotNames[selection]}。可用左右键切换扇区，上下键切换圈层。";
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var state = e.Graphics.Save();
        e.Graphics.TranslateTransform(Width / 2f, Height / 2f);
        e.Graphics.ScaleTransform(ScaleFactor, ScaleFactor);
        WheelPainter.Draw(e.Graphics, wheel, dragging ? dropTarget : selected, preview: true, backgroundTransparency,
            dragSource: dragging ? pressed : -1, skin: skin);
        e.Graphics.Restore(state);
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -3, -3));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            skin?.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
        int spacing = Math.Max(1, 24 * DeviceDpi / 96);
        using var grid = new Pen(Color.FromArgb(68, 49, 94, 97));
        for (int x = Width / 2 % spacing; x < Width; x += spacing)
            e.Graphics.DrawLine(grid, x, 0, x, Height);
        for (int y = Height / 2 % spacing; y < Height; y += spacing)
            e.Graphics.DrawLine(grid, 0, y, Width, y);
    }

    private int Hit(Point point) => WheelGeometry.Hit((point.X - Width / 2f) / ScaleFactor,
        (point.Y - Height / 2f) / ScaleFactor);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int target = Hit(e.Location);
        if (pressed >= 0 && e.Button == MouseButtons.Left)
        {
            Size threshold = SystemInformation.DragSize;
            if (!dragging && (Math.Abs(e.X - pressPoint.X) >= threshold.Width / 2 ||
                Math.Abs(e.Y - pressPoint.Y) >= threshold.Height / 2))
            {
                dragging = true;
                Invalidate();
            }
            if (dragging && target != dropTarget)
            {
                dropTarget = target;
                Invalidate();
            }
        }
        Cursor = dragging ? (target < 0 ? Cursors.No : Cursors.SizeAll) :
            (target < 0 ? Cursors.Default : Cursors.Hand);
        base.OnMouseMove(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        int hit = Hit(e.Location);
        if (e.Button == MouseButtons.Left && hit >= 0)
        {
            Focus();
            SlotClicked?.Invoke(hit);
            if (wheel.Actions[hit].Kind != ActionKind.Empty)
            {
                pressed = hit;
                pressPoint = e.Location;
                Capture = true;
            }
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && pressed >= 0)
        {
            int source = pressed;
            int target = dragging ? Hit(e.Location) : -1;
            EndDrag();
            if (target >= 0 && target != source)
                SlotMoved?.Invoke(source, target);
        }
        base.OnMouseUp(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (pressed >= 0 && !Capture && IsHandleCreated && !Disposing)
            BeginInvoke(() => { if (pressed >= 0 && !Capture) EndDrag(); });
        base.OnMouseCaptureChanged(e);
    }

    private void EndDrag()
    {
        pressed = -1;
        dropTarget = -1;
        dragging = false;
        Capture = false;
        Cursor = Hit(PointToClient(Cursor.Position)) < 0 ? Cursors.Default : Cursors.Hand;
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && pressed >= 0)
        {
            EndDrag();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Left or Keys.Right or Keys.Up or Keys.Down)
        {
            int next = WheelGeometry.Navigate(selected, e.KeyCode);
            if (pressed < 0 && selected != next)
                SlotClicked?.Invoke(next);
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }
}
