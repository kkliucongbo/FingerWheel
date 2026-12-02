using System.Runtime.InteropServices;

namespace WheelMenu;

internal sealed class ProgramPicker : Form
{
    private readonly ComboBox applications = new()
    {
        Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList,
        MaxDropDownItems = 14, DisplayMember = nameof(RunningProgram.DisplayName), AccessibleName = "应用程序"
    };
    private readonly Label details = new() { Dock = DockStyle.Fill, AutoEllipsis = true, ForeColor = SystemColors.GrayText };
    private readonly Button crosshair = new() { Text = "准星", Dock = DockStyle.Top, Height = 29, AccessibleName = "拖动准星选择窗口" };
    private readonly Button add = new() { Text = "添加", Width = 76, Height = 31 };
    private readonly System.Windows.Forms.Timer tracker = new() { Interval = 42 };
    private readonly WindowOutline outline = new();
    private bool picking;
    private Point? lastPoint;
    private readonly List<(Form Window, double Opacity)> fadedWindows = [];

    public string? ExecutablePath { get; private set; }

    public ProgramPicker(Font font, string title = "添加场景")
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = font;
        Text = title;
        ClientSize = new Size(566, 190);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;

        var applicationLabel = new Label
        {
            Text = "应用程序", AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Left,
            Margin = new Padding(3, 8, 3, 0)
        };
        var hint = new Label { Text = "选择运行中的应用，或按住准星拖到窗口后松开。", AutoSize = true, Anchor = AnchorStyles.Left };
        var cancel = new Button { Text = "取消", Width = 76, Height = 31, DialogResult = DialogResult.Cancel };
        var browse = new Button { Text = "浏览 .exe…", Width = 98, Height = 31 };
        var refresh = new Button { Text = "刷新列表", Width = 87, Height = 31 };
        crosshair.Image = DrawCrosshair();
        crosshair.TextImageRelation = TextImageRelation.ImageBeforeText;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(15, 11, 15, 9), ColumnCount = 3, RowCount = 4
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 87));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.Controls.Add(hint, 0, 0);
        layout.SetColumnSpan(hint, 3);
        layout.Controls.Add(applicationLabel, 0, 1);
        layout.Controls.Add(applications, 1, 1);
        layout.Controls.Add(crosshair, 2, 1);
        layout.Controls.Add(details, 1, 2);
        layout.SetColumnSpan(details, 2);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        buttons.Controls.Add(add);
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(browse);
        buttons.Controls.Add(refresh);
        layout.Controls.Add(buttons, 0, 3);
        layout.SetColumnSpan(buttons, 3);
        Controls.Add(layout);

        applications.SelectedIndexChanged += (_, _) => UpdateDetails();
        add.Click += (_, _) =>
        {
            if (applications.SelectedItem is RunningProgram program)
                Finish(program.ExecutablePath);
        };
        browse.Click += (_, _) =>
        {
            using var open = new OpenFileDialog
            {
                Title = "选择应用程序", Filter = "Windows 程序 (*.exe)|*.exe", CheckFileExists = true
            };
            if (open.ShowDialog(this) == DialogResult.OK && WheelSettings.IsProgramPath(open.FileName))
                Finish(open.FileName);
        };
        refresh.Click += (_, _) => RefreshApplications();
        crosshair.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) BeginPick(); };
        crosshair.MouseUp += (_, e) => { if (e.Button == MouseButtons.Left && picking) CompletePick(); };
        crosshair.MouseCaptureChanged += (_, _) =>
        {
            if (picking && !crosshair.Capture && IsHandleCreated && !Disposing)
                BeginInvoke(() => { if (picking && !crosshair.Capture) EndPick(); });
        };
        tracker.Tick += (_, _) => TrackPointer();
        AcceptButton = add;
        CancelButton = cancel;
        RefreshApplications();
        ResumeLayout(performLayout: true);
    }

    private void Finish(string executable)
    {
        ExecutablePath = executable;
        DialogResult = DialogResult.OK;
    }

    private void RefreshApplications()
    {
        var previous = applications.SelectedItem as RunningProgram;
        applications.BeginUpdate();
        applications.Items.Clear();
        applications.Items.AddRange(WindowPrograms.OpenPrograms());
        if (previous is not null && SelectApplication(previous, addIfMissing: false))
        {
            applications.EndUpdate();
            return;
        }
        applications.SelectedIndex = applications.Items.Count == 0 ? -1 : 0;
        applications.EndUpdate();
        UpdateDetails();
    }

    private bool SelectApplication(RunningProgram program, bool addIfMissing)
    {
        for (int i = 0; i < applications.Items.Count; i++)
        {
            if (applications.Items[i] is RunningProgram current &&
                WheelSettings.SameProgram(current.ExecutablePath, program.ExecutablePath))
            {
                applications.SelectedIndex = i;
                return true;
            }
        }
        if (!addIfMissing)
            return false;
        applications.SelectedIndex = applications.Items.Add(program);
        return true;
    }

    private void UpdateDetails()
    {
        var selected = applications.SelectedItem as RunningProgram;
        details.Text = selected?.ExecutablePath ?? "没有发现应用窗口，可使用准星或浏览文件。";
        add.Enabled = selected is not null;
    }

    private void BeginPick()
    {
        if (picking)
            return;
        if (applications.DroppedDown)
            applications.DroppedDown = false;
        picking = true;
        lastPoint = Cursor.Position;
        for (Form? window = this; window is not null; window = window.Owner)
        {
            fadedWindows.Add((window, window.Opacity));
            window.Opacity = .16;
        }
        // Changing the layered window style can release mouse capture.
        crosshair.Capture = true;
        crosshair.Cursor = Cursors.Cross;
        Cursor.Current = Cursors.Cross;
        tracker.Start();
    }

    private void TrackPointer()
    {
        if (!picking || Cursor.Position == lastPoint)
            return;
        Point pointer = Cursor.Position;
        lastPoint = pointer;
        Cursor.Current = Cursors.Cross;
        if (WindowPrograms.At(pointer) is { } target)
            outline.Mark(target.Bounds);
        else
            outline.Clear();
    }

    private void CompletePick()
    {
        var target = WindowPrograms.At(Cursor.Position);
        EndPick();
        if (target is not null)
        {
            SelectApplication(target.Program, addIfMissing: true);
            UpdateDetails();
        }
        else
            details.Text = "没有选中应用窗口。请把准星拖到窗口后松开。";
    }

    private void EndPick()
    {
        if (!picking)
            return;
        picking = false;
        tracker.Stop();
        outline.Clear();
        crosshair.Capture = false;
        crosshair.Cursor = Cursors.Default;
        Cursor.Current = Cursors.Default;
        foreach (var (window, opacity) in fadedWindows)
            if (!window.IsDisposed)
                window.Opacity = opacity;
        fadedWindows.Clear();
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        if (picking && keyData == Keys.Escape)
        {
            EndPick();
            return true;
        }
        return base.ProcessCmdKey(ref message, keyData);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            EndPick();
            tracker.Dispose();
            outline.Dispose();
            crosshair.Image?.Dispose();
        }
        base.Dispose(disposing);
    }

    private static Bitmap DrawCrosshair()
    {
        var bitmap = new Bitmap(18, 18);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var line = new Pen(Color.FromArgb(34, 83, 81), 1.35f);
        graphics.DrawEllipse(line, 3, 3, 12, 12);
        graphics.DrawLine(line, 9, 0, 9, 6);
        graphics.DrawLine(line, 9, 12, 9, 18);
        graphics.DrawLine(line, 0, 9, 6, 9);
        graphics.DrawLine(line, 12, 9, 18, 9);
        return bitmap;
    }
}

internal sealed class WindowOutline : Form
{
    public WindowOutline()
    {
        Text = "指尖轮盘 · 窗口定位";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(55, 231, 178);
        Opacity = .88;
        _ = Handle;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= 0x08000000 | 0x00000080 | 0x00000020;
            return parameters;
        }
    }

    public void Mark(Rectangle target)
    {
        if (Bounds != target || Region is null)
        {
            Bounds = target;
            int border = Math.Max(3, DeviceDpi / 24);
            var shape = new Region(new Rectangle(0, 0, Width, Height));
            if (Width > border * 2 && Height > border * 2)
                shape.Exclude(new Rectangle(border, border, Width - border * 2, Height - border * 2));
            Region = shape;
        }
        // Showing through Form.Show can release the capture held by the picker.
        SetWindowPos(Handle, new nint(-1), 0, 0, 0, 0, 0x0053);
    }

    public void Clear()
    {
        if (IsHandleCreated)
            ShowWindow(Handle, 0);
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint window, int command);
}
