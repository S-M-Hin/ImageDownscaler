using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ImageDownscaler;

public partial class MainForm : Form
{
    private Button btnOpen;
    private Button btnResize;
    private Button btnSave;
    private Button btnBenchmark;

    private TextBox txtFactor;
    private Label lblFactor;

    private ComboBox cmbMode; // Sequential / parallel
    private ComboBox cmbAlgo; // WeightedAverageBox / bicubic
    private Label lblAlgo;

    private PictureBox pictureBox;
    private TextBox txtLog;
    private Label lblError;

    private Bitmap? loadedImage;     // original
    private Bitmap? resizedImage;    // result
    private string? lastSuggestedName;

    public MainForm()
    {
        InitializeComponent();
        InitializeUI();
    }

    private void InitializeUI()
    {
        Text = "Image Downscaler";
        Width = 1000;
        Height = 700;
        StartPosition = FormStartPosition.CenterScreen;

        lblAlgo = new Label
        {
            Text = "Algo",
            Location = new Point(270, 17),
            AutoSize = true
        };

        cmbAlgo = new ComboBox
        {
            Location = new Point(310, 14),
            Width = 150,
            DropDownStyle = ComboBoxStyle.DropDownList
        };
        cmbAlgo.Items.Add("WeightedAverageBox");
        cmbAlgo.Items.Add("Bicubic");
        cmbAlgo.SelectedIndex = 0;

        lblError = new Label
        {
            ForeColor = Color.DarkRed,
            Location = new Point(150, 40),
            AutoSize = true
        };
        Controls.Add(lblError);

        btnOpen = new Button
        {
            Text = "Open",
            Location = new Point(10, 10),
            Size = new Size(100, 30)
        };
        btnOpen.Click += BtnOpen_Click;

        lblFactor = new Label
        {
            Text = "Factor (%)",
            Location = new Point(130, 17),
            AutoSize = true
        };

        txtFactor = new TextBox
        {
            Location = new Point(200, 14),
            Width = 60,
            Text = "50"
        };

        cmbMode = new ComboBox
        {
            Location = new Point(470, 14),
            Width = 110,
            DropDownStyle = ComboBoxStyle.DropDownList
        };
        cmbMode.Items.Add("Sequential");
        cmbMode.Items.Add("Parallel");
        cmbMode.SelectedIndex = 0;

        btnResize = new Button
        {
            Text = "Resize",
            Location = new Point(590, 10),
            Size = new Size(100, 30)
        };
        btnResize.Click += BtnResize_Click;

        btnSave = new Button
        {
            Text = "Save",
            Location = new Point(700, 10),
            Size = new Size(100, 30),
            Enabled = false
        };
        btnSave.Click += BtnSave_Click;

        btnBenchmark = new Button
        {
            Text = "Benchmark",
            Location = new Point(810, 10),
            Size = new Size(120, 30)
        };
        btnBenchmark.Click += BtnBenchmark_Click;

        pictureBox = new PictureBox
        {
            Location = new Point(10, 50),
            Size = new Size(650, 600),
            BorderStyle = BorderStyle.FixedSingle,
            SizeMode = PictureBoxSizeMode.Zoom
        };

        txtLog = new TextBox
        {
            Location = new Point(670, 50),
            Size = new Size(300, 600),
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical
        };

        Controls.AddRange(new Control[]
        {
            btnOpen, lblFactor, txtFactor,
            lblAlgo, cmbAlgo,
            cmbMode,
            btnResize, btnSave, btnBenchmark,
            pictureBox, txtLog
        });
    }

    private void Log(string msg)
    {
        if (IsDisposed) return;

        string line = $"[{DateTime.Now:HH:mm:ss}] {msg}{Environment.NewLine}";

        if (txtLog.InvokeRequired)
        {
            try { txtLog.BeginInvoke(new Action(() => txtLog.AppendText(line))); }
            catch { }
            return;
        }

        txtLog.AppendText(line);
    }

    private void ShowError(string msg)
    {
        lblError.Text = msg;
        Log("⚠ " + msg);
    }

    private void ClearError() => lblError.Text = "";

     private bool TryGetFactor(out double factor)
    {
        factor = 0;
        var s = txtFactor.Text.Trim().Replace(',', '.');

        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out factor)
               && factor > 0 && factor <= 100;
    }

    private void BtnOpen_Click(object? sender, EventArgs e)
    {
        using var ofd = new OpenFileDialog
        {
            Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff"
        };

        if (ofd.ShowDialog(this) != DialogResult.OK)
            return;

        pictureBox.Image?.Dispose();
        pictureBox.Image = null;

        loadedImage?.Dispose();
        resizedImage?.Dispose();
        resizedImage = null;

        btnSave.Enabled = false;

        loadedImage = new Bitmap(ofd.FileName);
        pictureBox.Image = (Bitmap)loadedImage.Clone();

        Log($"Loaded: {Path.GetFileName(ofd.FileName)}");
        Log($"Size: {loadedImage.Width} x {loadedImage.Height}");
    }

    private async void BtnResize_Click(object? sender, EventArgs e)
    {
        ClearError();

        if (loadedImage == null)
        {
            ShowError("Първо избери изображение.");
            return;
        }

        if (!TryGetFactor(out double factor))
        {
            ShowError("Невалиден процент.");
            return;
        }

        bool parallel = cmbMode.SelectedIndex == 1;

        btnOpen.Enabled = btnResize.Enabled = btnBenchmark.Enabled = btnSave.Enabled = false;

        resizedImage?.Dispose();
        resizedImage = null;

        using var cts = new CancellationTokenSource();
        using var progressForm = new ProgressForm(cts);

        var progress = new Progress<int>(p => progressForm.SetProgress(p));

        var algo = cmbAlgo.SelectedIndex == 1
            ? ImageResizer.DownscaleAlgo.Bicubic
            : ImageResizer.DownscaleAlgo.WeightedAverageBox;

        var task = Task.Run(() =>
        {
            using var srcClone = (Bitmap)loadedImage.Clone();
            return ImageResizer.Downscale(
                srcClone, factor, algo, parallel, progress, cts.Token);
        });

        Log($"Resize start ({(parallel ? "Parallel" : "Sequential")}) | Algo: {algo}");

        progressForm.Show(this);

        try
        {
            Bitmap? result = await task;

            if (result == null)
            {
                Log("Canceled.");
                return;
            }

            resizedImage = result;

            pictureBox.Image?.Dispose();
            pictureBox.Image = (Bitmap)resizedImage.Clone();

            lastSuggestedName = $"downscaled_{factor:0.##}pct.png";
            btnSave.Enabled = true;

            Log($"Resize done: {resizedImage.Width} x {resizedImage.Height}");
        }
        catch (OperationCanceledException)
        {
            Log("Canceled.");
        }
        catch (Exception ex)
        {
            ShowError("Грешка при resize.");
            Log("ERROR: " + ex.Message);
        }
        finally
        {
            try
            {
                if (!progressForm.IsDisposed) progressForm.Close();
            }
            catch { }

            btnOpen.Enabled = btnResize.Enabled = btnBenchmark.Enabled = true;
            btnSave.Enabled = resizedImage != null;
        }
    }

    private void BtnSave_Click(object? sender, EventArgs e)
    {
        if (resizedImage == null)
        {
            ShowError("Няма резултат за запис.");
            return;
        }

        using var sfd = new SaveFileDialog
        {
            Filter = "PNG|*.png|JPEG|*.jpg;*.jpeg|Bitmap|*.bmp",
            FileName = lastSuggestedName ?? "downscaled.png"
        };

        if (sfd.ShowDialog(this) != DialogResult.OK)
            return;

        resizedImage.Save(sfd.FileName);
        Log($"Saved: {Path.GetFileName(sfd.FileName)}");
    }

    private async void BtnBenchmark_Click(object? sender, EventArgs e)
    {
        ClearError();

        if (loadedImage == null)
        {
            ShowError("Първо избери изображение.");
            return;
        }

        double[] factors = { 10, 25, 50 };

        var algos = new[]
        {
            ImageResizer.DownscaleAlgo.WeightedAverageBox,
            ImageResizer.DownscaleAlgo.Bicubic
        };

        Log("=== BENCHMARK (by size) ===");
        Log($"Base image: {loadedImage.Width} x {loadedImage.Height}");

        using var full = (Bitmap)loadedImage.Clone();
        using var half = ImageResizer.CreateSampleByStride(loadedImage, step: 2, CancellationToken.None);
        using var quarter = ImageResizer.CreateSampleByStride(loadedImage, step: 4, CancellationToken.None);

        var samples = new (string Name, Bitmap Img)[]
        {
            ("Full", full),
            ("Half", half),
            ("Quarter", quarter)
        };

        foreach (var s in samples)
        {
            Log($"--- {s.Name} | {s.Img.Width} x {s.Img.Height} ---");

            foreach (var algo in algos)
            {
                Log($"Algorithm: {algo}");

                foreach (double factor in factors)
                {
                    using (var _ = ImageResizer.Downscale(
                               s.Img, factor, algo, false, null, CancellationToken.None))
                    {
                    }

                    long seq = await MeasureMs(s.Img, factor, parallel: false, algo);
                    long par = await MeasureMs(s.Img, factor, parallel: true, algo);

                    double speedup = par > 0 ? (double)seq / par : 0;
                    Log($"{factor}% | Sequential: {seq} ms | Parallel: {par} ms | Speedup: {speedup:0.00}x");
                }
            }
        }

        Log("=== END ===");
    }

    private async Task<long> MeasureMs(Bitmap src, double factor, bool parallel, ImageResizer.DownscaleAlgo algo)
    {
        return await Task.Run(() =>
        {
            var sw = Stopwatch.StartNew();

            using var _ = ImageResizer.Downscale(
                src, factor, algo, parallel, null, CancellationToken.None);

            sw.Stop();
            return sw.ElapsedMilliseconds;
        });
    }
}
