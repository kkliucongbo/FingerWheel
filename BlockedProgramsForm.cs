namespace WheelMenu;

internal sealed class BlockedProgramsForm : Form
{
    private readonly ListBox entries = new()
    {
        Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true,
        AccessibleName = "屏蔽程序列表", DisplayMember = nameof(Entry.DisplayName)
    };
    private readonly Label details = new() { Dock = DockStyle.Fill, AutoEllipsis = true, ForeColor = SystemColors.GrayText };
    private readonly Button remove = new() { Text = "移除", Width = 76, Height = 31 };

    public string[] BlockedPrograms => entries.Items.Cast<Entry>().Select(entry => entry.Path).ToArray();

    public BlockedProgramsForm(Font font, string[] paths)
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = font;
        Text = "屏蔽程序";
        ClientSize = new Size(570, 345);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;

        var description = new Label
        {
            Text = "下列程序在前台时停用轮盘，触发键保留原有操作。", AutoSize = true,
            Anchor = AnchorStyles.Left
        };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(14, 9, 14, 9), ColumnCount = 1, RowCount = 4
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        layout.Controls.Add(description, 0, 0);
        layout.Controls.Add(entries, 0, 1);
        layout.Controls.Add(details, 0, 2);

        var add = new Button { Text = "添加程序…", Width = 105, Height = 31 };
        var cancel = new Button { Text = "取消", Width = 76, Height = 31, DialogResult = DialogResult.Cancel };
        var ok = new Button { Text = "确定", Width = 76, Height = 31, DialogResult = DialogResult.OK };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(remove);
        buttons.Controls.Add(add);
        layout.Controls.Add(buttons, 0, 3);
        Controls.Add(layout);

        entries.Items.AddRange(paths.Select(path => new Entry(path)).ToArray());
        entries.SelectedIndexChanged += (_, _) => UpdateDetails();
        add.Click += (_, _) => AddProgram();
        remove.Click += (_, _) =>
        {
            int selected = entries.SelectedIndex;
            if (selected < 0)
                return;
            entries.Items.RemoveAt(selected);
            entries.SelectedIndex = Math.Min(selected, entries.Items.Count - 1);
            UpdateDetails();
        };
        AcceptButton = ok;
        CancelButton = cancel;
        if (entries.Items.Count > 0)
            entries.SelectedIndex = 0;
        UpdateDetails();
        ResumeLayout(performLayout: true);
    }

    private void AddProgram()
    {
        using var picker = new ProgramPicker(Font, "选择屏蔽程序");
        if (picker.ShowDialog(this) != DialogResult.OK || picker.ExecutablePath is not { } path)
            return;

        for (int i = 0; i < entries.Items.Count; i++)
        {
            if (entries.Items[i] is Entry entry && WheelSettings.SameProgram(entry.Path, path))
            {
                entries.SelectedIndex = i;
                return;
            }
        }
        entries.SelectedIndex = entries.Items.Add(new Entry(path));
    }

    private void UpdateDetails()
    {
        var selected = entries.SelectedItem as Entry;
        remove.Enabled = selected is not null;
        details.Text = selected?.Path ?? "尚未屏蔽任何程序。";
    }

    private sealed record Entry(string Path)
    {
        public string DisplayName => $"{System.IO.Path.GetFileName(Path)}  ·  {System.IO.Path.GetDirectoryName(Path)}";
    }
}
