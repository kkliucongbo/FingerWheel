namespace WheelMenu;

internal sealed class ShortcutCaptureForm : Form
{
    private readonly ShortcutRecorder recorder;
    private nint captureHandle;

    public string? Shortcut { get; private set; }

    public ShortcutCaptureForm(Font font, ShortcutRecorder recorder)
    {
        this.recorder = recorder;
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = font;
        Text = "捕获快捷键";
        ClientSize = new Size(365, 136);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ControlBox = false;
        ShowInTaskbar = false;

        var layout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(20, 16, 20, 14),
            FlowDirection = FlowDirection.TopDown, WrapContents = false
        };
        layout.Controls.Add(new Label
        {
            Text = "按下一个键盘键或鼠标按键", AutoSize = true,
            Font = new Font(font.FontFamily, 12, FontStyle.Bold)
        });
        layout.Controls.Add(new Label
        {
            Text = "先按住 Ctrl、Shift、Alt 或 Win，再按目标键。",
            AutoSize = true, Margin = new Padding(3, 8, 3, 3)
        });
        layout.Controls.Add(new Label
        {
            Text = "按 Esc 退出捕获。", AutoSize = true, ForeColor = SystemColors.GrayText,
            Margin = new Padding(3, 8, 3, 3)
        });
        Controls.Add(layout);
        ResumeLayout(performLayout: true);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        captureHandle = Handle;
        recorder.Start(captureHandle, shortcut => BeginInvoke(() =>
        {
            if (IsDisposed || DialogResult != DialogResult.None)
                return;
            Shortcut = shortcut;
            DialogResult = shortcut is null ? DialogResult.Cancel : DialogResult.OK;
        }));
    }

    protected override void OnDeactivate(EventArgs e)
    {
        if (captureHandle != 0 && DialogResult == DialogResult.None)
        {
            recorder.Stop(captureHandle);
            DialogResult = DialogResult.Cancel;
        }
        base.OnDeactivate(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        recorder.Stop(captureHandle);
        base.OnFormClosed(e);
    }
}
