using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace ImageDownscaler;

public sealed partial class ProgressForm : Form
{
    private readonly ProgressBar bar = new() { Minimum = 0, Maximum = 100, Dock = DockStyle.Top, Height = 26 };
    private readonly Label lbl = new() { Text = "Working...", Dock = DockStyle.Top, Height = 24, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Button btnCancel = new() { Text = "Cancel", Dock = DockStyle.Bottom, Height = 36 };

    private readonly CancellationTokenSource cts;

    public ProgressForm(CancellationTokenSource cts)
    {
        this.cts = cts;

        Text = "Resizing...";
        Width = 420;
        Height = 150;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ControlBox = false;
        StartPosition = FormStartPosition.CenterParent;

        btnCancel.Click += (_, _) => cts.Cancel();

        var pad = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12) };
        pad.Controls.Add(btnCancel);
        pad.Controls.Add(lbl);
        pad.Controls.Add(bar);

        Controls.Add(pad);
    }

    public void SetProgress(int percent)
    {
        if (IsDisposed || !IsHandleCreated) return;

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(new Action(() => SetProgress(percent)));
            }
            catch
            {
            }
            return;
        }

        percent = Math.Clamp(percent, 0, 100);
        bar.Value = percent;
        lbl.Text = $"Progress: {percent}%";
    }
}
