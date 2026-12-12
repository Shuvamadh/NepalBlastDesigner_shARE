using System.Diagnostics;
using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Core.Geometry;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Engine.Geometry;
using NepalBlastDesigner.Simulation;

namespace NepalBlastDesigner.UI;

/// <summary>
/// The single "Simulation" tab. Without a finite-element result it plays the firing order of the design delays
/// (<see cref="FiringSequenceBuilder"/>); after a run of the OpenCourant backend (<see cref="SimulationPipeline"/>) it shows the
/// deformed mesh coloured by damage or velocity. This control only draws and steps through time; every number comes from the
/// engine or the simulation backend. OpenCourant and Gmsh are separate programs the user installs.
/// </summary>
internal sealed class SimulationViewControl : UserControl
{
    internal const string FiringFooterNote = "Firing order from design delays. PPV from the site scaled-distance law; indicative unless site constants are calibrated.";
    internal static bool GmshBundled => File.Exists(Path.Combine(AppContext.BaseDirectory, "tools", "gmsh", "gmsh.exe"));

    internal static string MissingToolsMessage =>
        "Blast simulation needs two free programs: Gmsh (mesher, GPL)" + (GmshBundled ? ", which comes with TUNDRA," : " (https://gmsh.info/)") +
        " and OpenCourant (solver, AGPL, https://opencourant.org/). OpenCourant is not bundled: open Details > Tools and press " +
        "Install OpenCourant to download it from its official release, or pick a copy you already have.";

    private const double RingDurationMs = 25;   // display-only firing flash length
    private const double TailMs = 100;          // display-only tail after the last hole
    private const float RingGrowPx = 16f;

    private enum HoleState { Waiting, Firing, Fired, Relief }

    private static readonly Color Ink = Color.FromArgb(35, 43, 52);
    private static readonly Color Muted = Color.FromArgb(91, 103, 116);
    private static readonly Color Accent = Color.FromArgb(43, 111, 145);
    private static readonly Color BannerColour = Color.FromArgb(255, 235, 150);
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly Button _run = new() { Text = "Run simulation", Width = 130, Height = 30, FlatStyle = FlatStyle.Flat, BackColor = Accent, ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 9.5f), Margin = new Padding(0, 2, 8, 2) };
    private readonly ProgressBar _bar = new() { Width = 150, Height = 16, Minimum = 0, Maximum = 1000, Margin = new Padding(0, 9, 8, 0) };
    private readonly Label _status = new() { Text = "Ready", Width = 260, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Ink, Margin = new Padding(0, 2, 8, 2), Height = 30 };
    private readonly ComboBox _show = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100, Margin = new Padding(0, 5, 8, 0) };
    private readonly Button _play = new() { Text = "Play", Width = 70, Height = 28, Margin = new Padding(0, 3, 8, 0) };
    private readonly TrackBar _slider = new() { TickStyle = TickStyle.None, Minimum = 0, Maximum = 1, Width = 220, Margin = new Padding(0, 2, 8, 0), AutoSize = false, Height = 30 };
    private readonly Label _time = new() { Text = "0.0 ms", Width = 90, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Ink, Margin = new Padding(0, 2, 8, 2), Height = 30 };
    private readonly LinkLabel _details = new() { Text = "Details", AutoSize = true, Margin = new Padding(8, 8, 0, 0) };
    private readonly Canvas _canvas = new();
    private readonly Label _banner = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 16 };
    private readonly Stopwatch _clock = new();
    private readonly Dictionary<int, SolidBrush> _brushCache = [];

    private BlastDesign? _design;
    private SimulationDetail _detail = SimulationDetail.Normal;
    private FiringSequence? _sequence;
    private IReadOnlyList<ProfilePoint> _boundary = [];
    private double _endMs;
    private double _timeMs;
    private double _clockOriginMs;
    private bool _stale;
    private bool _updatingSlider;

    private SimulationResult? _result;
    private SimulationGeometry? _geometry;
    private bool _geometryTried;
    private int _frame;
    private float _maxVelocity = 1f;
    private CancellationTokenSource? _cts;
    private Form? _detailsForm;
    private readonly TextBox _ocFolder = new();
    private readonly TextBox _gmshExe = new();

    public SimulationViewControl()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        Font = new Font("Segoe UI", 9f);

        _run.FlatAppearance.BorderColor = Accent;
        _show.Items.AddRange(["Firing order", "Damage", "Velocity"]);
        _show.SelectedIndex = 0;
        _details.LinkColor = Accent;

        FlowLayoutPanel bar = new()
        {
            Dock = DockStyle.Top, Height = 38, Padding = new Padding(6, 3, 6, 2), WrapContents = false,
            BackColor = Color.FromArgb(236, 239, 243)
        };
        Label showCaption = new() { Text = "Show:", AutoSize = true, Margin = new Padding(8, 8, 4, 0), ForeColor = Muted };
        foreach (Control c in new Control[] { _run, _bar, _status, showCaption, _show, _play, _slider, _time, _details }) bar.Controls.Add(c);

        _banner.Dock = DockStyle.Bottom;
        _banner.Height = 24;
        _banner.BackColor = BannerColour;
        _banner.ForeColor = Ink;
        _banner.Padding = new Padding(8, 0, 8, 0);
        _banner.TextAlign = ContentAlignment.MiddleLeft;
        _banner.Font = new Font("Segoe UI", 8.5f);
        _banner.Text = FiringFooterNote;

        _canvas.Dock = DockStyle.Fill;
        _canvas.Paint += (_, e) => DrawCurrent(e.Graphics, _canvas.ClientSize);

        Controls.Add(_canvas);
        Controls.Add(_banner);
        Controls.Add(bar);

        _run.Click += async (_, _) => await OnRunClickAsync().ConfigureAwait(true);
        _play.Click += (_, _) => TogglePlay();
        _timer.Tick += (_, _) => Advance();
        _show.SelectedIndexChanged += (_, _) => OnShowChanged();
        _slider.ValueChanged += (_, _) =>
        {
            if (_updatingSlider) return;
            if (FemActive) SetFrame(_slider.Value);
            else
            {
                SetFiringTime(_slider.Value);
                if (_timer.Enabled) RestartClock();
            }
        };
        _details.LinkClicked += (_, _) => ShowDetails();
        ConfigureSlider();
        UpdateTimeLabel();
    }

    /// <summary>True when a finite-element result is shown (Damage or Velocity with a result loaded).</summary>
    private bool FemActive => _result is not null && _result.Frames.Count > 0 && _show.SelectedIndex > 0;
    private bool Running => _cts is not null;

    internal FiringSequence? Sequence => _sequence;
    internal double EndMs => _endMs;
    internal int FrameCount => _result?.Frames.Count ?? 0;

    // ---- design / state -------------------------------------------------------------------------------------------

    public void LoadDesign(BlastDesign design)
    {
        _cts?.Cancel();
        StopPlay();
        _design = design;
        _detail = design.Input.SimulationDetail;
        _sequence = FiringSequenceBuilder.Build(design);
        _boundary = TunnelSectionCatalog.Build(design.Input).SampledBoundary;
        _endMs = _sequence.LastEventTimeMs + TailMs;
        _result = null;
        _geometry = null;
        _geometryTried = false;
        _frame = 0;
        _show.SelectedIndex = 0;
        _bar.Value = 0;
        _run.Enabled = true;
        _timeMs = 0;
        ConfigureSlider();
        SetStatus(ReadyText());
        UpdateBanner();
        UpdateTimeLabel();
        _canvas.Invalidate();
    }

    public void SetStale(bool stale)
    {
        _stale = stale;
        SetStatus(Running ? _status.Text : _result is not null ? "Done" : ReadyText());
    }

    /// <summary>The Simulation detail input changed (Design Basis panel). It changes no design output, so the loaded
    /// design stays valid; a result already on screen keeps the detail it was run with until Run is pressed again.</summary>
    public void SetDetail(SimulationDetail detail)
    {
        _detail = detail;
        if (!Running && _result is null) SetStatus(ReadyText());
    }

    /// <summary>Another simulation option changed (Design Basis panel). Applied to the loaded design's input copy; no design output depends on it.</summary>
    public void EditOptions(Action<DesignInput> edit)
    {
        if (_design is not null) edit(_design.Input);
    }

    // Rough run times on a typical laptop; indicative only (Fine is about 4x Normal).
    private string ReadyText() => $"Ready - {_detail} detail, about {_detail switch { SimulationDetail.Coarse => "3", SimulationDetail.Fine => "40", _ => "10" }} min";

    private void SetStatus(string text)
    {
        text = text.Replace(" (stale design - recompute)", "");
        _status.Text = _stale ? text + " (stale design - recompute)" : text;
    }

    private void UpdateBanner() => _banner.Text = FemActive ? SimulationResult.IndicativeLabel : FiringFooterNote;

    private void ConfigureSlider()
    {
        _updatingSlider = true;
        if (FemActive)
        {
            _slider.Maximum = Math.Max(1, _result!.Frames.Count - 1);
            _slider.TickFrequency = Math.Max(1, _slider.Maximum / 20);
            _slider.Value = Math.Clamp(_frame, 0, _slider.Maximum);
        }
        else
        {
            _slider.Maximum = Math.Max(1, (int)Math.Ceiling(_endMs));
            _slider.TickFrequency = Math.Max(1, _slider.Maximum / 20);
            _slider.Value = Math.Clamp((int)Math.Round(_timeMs), 0, _slider.Maximum);
        }
        _updatingSlider = false;
    }

    private void OnShowChanged()
    {
        StopPlay();
        UpdateBanner();
        ConfigureSlider();
        UpdateTimeLabel();
        _canvas.Invalidate();
    }

    private void UpdateTimeLabel()
    {
        double ms = FemActive ? _result!.Frames[Math.Clamp(_frame, 0, _result.Frames.Count - 1)].TimeMs : _timeMs;
        _time.Text = ms.ToString("0.0", Inv) + " ms";
    }

    // ---- playback -------------------------------------------------------------------------------------------------

    // Display-only: plays the whole firing order in about ten seconds.
    private double FiringSpeed => Math.Clamp(_endMs / 10000.0, 0.1, 1.0);

    private void RestartClock()
    {
        _clockOriginMs = _timeMs;
        _clock.Restart();
    }

    private void TogglePlay()
    {
        if (_timer.Enabled) { StopPlay(); return; }
        if (FemActive)
        {
            if (_frame >= _result!.Frames.Count - 1) SetFrame(0);
            _timer.Interval = 60;
        }
        else
        {
            if (_design is null) return;
            if (_timeMs >= _endMs) SetFiringTime(0);
            RestartClock();
            _timer.Interval = 16;
        }
        _timer.Start();
        _play.Text = "Pause";
    }

    private void StopPlay()
    {
        _timer.Stop();
        _clock.Stop();
        _play.Text = "Play";
    }

    private void Advance()
    {
        if (FemActive)
        {
            if (_frame >= _result!.Frames.Count - 1) { StopPlay(); return; }
            SetFrame(_frame + 1);
            return;
        }
        double t = _clockOriginMs + _clock.Elapsed.TotalMilliseconds * FiringSpeed;
        if (t >= _endMs) { t = _endMs; StopPlay(); }
        SetFiringTime(t);
    }

    internal void SetFiringTime(double ms)
    {
        _timeMs = Math.Clamp(ms, 0, _endMs);
        _updatingSlider = true;
        if (!FemActive) _slider.Value = Math.Clamp((int)Math.Round(_timeMs), _slider.Minimum, _slider.Maximum);
        _updatingSlider = false;
        UpdateTimeLabel();
        _canvas.Invalidate();
    }

    private void SetFrame(int index)
    {
        if (_result is null || _result.Frames.Count == 0) return;
        _frame = Math.Clamp(index, 0, _result.Frames.Count - 1);
        _updatingSlider = true;
        if (_slider.Value != _frame && _frame <= _slider.Maximum) _slider.Value = _frame;
        _updatingSlider = false;
        UpdateTimeLabel();
        _canvas.Invalidate();
    }

    // ---- run ------------------------------------------------------------------------------------------------------

    private static bool ToolsExist(string oc, string gmsh) => Directory.Exists(oc?.Trim() ?? "") && File.Exists(gmsh?.Trim() ?? "");

    private SimulationToolPaths? ResolveTools()
    {
        string oc = UserPreferences.OpenCourantFolder, gmsh = UserPreferences.GmshExecutable;
        if (ToolsExist(oc, gmsh)) return new SimulationToolPaths(oc.Trim(), gmsh.Trim());
        SimulationToolPaths? found = null;
        try { found = SimulationPipeline.DetectTools(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        if (found is null || !ToolsExist(found.OpenCourantRoot, found.GmshExecutable)) return null;
        UserPreferences.OpenCourantFolder = found.OpenCourantRoot;
        UserPreferences.GmshExecutable = found.GmshExecutable;
        return found;
    }

    private async Task OnRunClickAsync()
    {
        if (Running) { _cts?.Cancel(); return; }
        if (_design is null) return;
        SimulationToolPaths? tools = ResolveTools();
        if (tools is null)
        {
            MessageBox.Show(this, MissingToolsMessage, "Blast simulation", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        StopPlay();
        BlastDesign design = _design;
        _bar.Value = 0;
        SetStatus("Starting...");
        _run.Text = "Cancel";
        _cts = new CancellationTokenSource();
        CancellationToken token = _cts.Token;
        Progress<SimulationProgress> progress = new(OnProgress);
        SimulationSettings settings = SimulationSettings.FromDesign(DesignWithDetail(design));
        try
        {
            SimulationResult result = await Task.Run(() => SimulationPipeline.RunAsync(design, settings, tools, progress, token), token).ConfigureAwait(true);
            if (!IsDisposed && ReferenceEquals(design, _design))
            {
                LoadResult(result);
                _bar.Value = 1000;
                SetStatus("Done");
            }
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed) SetStatus("Cancelled");
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                SetStatus("Failed");
                MessageBox.Show(this, ex.Message, "Blast simulation failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            if (!IsDisposed) _run.Text = "Run simulation";
        }
    }

    private static double OverallFraction(SimulationProgress pr)
    {
        (double a, double b) = pr.Stage switch
        {
            SimulationStage.Geometry => (0.0, 0.05),
            SimulationStage.Mesh => (0.05, 0.20),
            SimulationStage.Setup => (0.20, 0.25),
            SimulationStage.Starter => (0.25, 0.30),
            SimulationStage.Engine => (0.30, 0.90),
            SimulationStage.Results => (0.90, 1.0),
            SimulationStage.Done => (1.0, 1.0),
            _ => (0.0, 0.0)
        };
        return a + (b - a) * Math.Clamp(pr.Fraction, 0, 1);
    }

    private void OnProgress(SimulationProgress pr)
    {
        if (IsDisposed) return;
        if (pr.Stage is SimulationStage.Failed or SimulationStage.Cancelled) return;
        _bar.Value = (int)Math.Clamp(OverallFraction(pr) * 1000, 0, 1000);
        SetStatus($"{pr.Stage}: {pr.Message}");
    }

    private void LoadResult(SimulationResult result)
    {
        StopPlay();
        _result = result;
        _frame = 0;
        _maxVelocity = 1f;
        foreach (SimulationFrame f in result.Frames)
            foreach (float v in f.CellVelocity) if (v > _maxVelocity) _maxVelocity = v;
        EnsureGeometry();
        if (result.Frames.Count > 0 && _show.SelectedIndex == 0) _show.SelectedIndex = 1;   // fires OnShowChanged
        else OnShowChanged();
    }

    // The detail level can be changed after the design was computed without recomputing it, so it comes from _detail.
    private DesignInput DesignWithDetail(BlastDesign design)
    {
        DesignInput input = design.Input.Clone();
        input.SimulationDetail = _detail;
        return input;
    }

    private void EnsureGeometry()
    {
        if (_geometryTried || _design is null) return;
        _geometryTried = true;
        try { _geometry = SimulationGeometryBuilder.Build(_design, SimulationSettings.FromDesign(DesignWithDetail(_design))); }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or NotSupportedException) { _geometry = null; }
    }

    // ---- smoke hooks ----------------------------------------------------------------------------------------------

    /// <summary>Smoke hook: loads a result without running the external tools and switches to Damage.</summary>
    internal void LoadResultForSmoke(SimulationResult result)
    {
        LoadResult(result);
        ShowMode = "Damage";
    }

    internal string ShowMode
    {
        get => _show.SelectedItem as string ?? "Firing order";
        set => _show.SelectedItem = value;
    }

    /// <summary>Smoke hook: renders the current view to a bitmap.</summary>
    internal Bitmap Render(Size size)
    {
        Bitmap bmp = new(size.Width, size.Height);
        using Graphics g = Graphics.FromImage(bmp);
        DrawCurrent(g, size);
        return bmp;
    }

    /// <summary>Small synthetic result (10 x 10 quad mesh, 3 frames, some eroded cells) for the smoke and screenshots.</summary>
    internal static SimulationResult CreateSyntheticResult()
    {
        const int n = 10;
        int nodeCount = (n + 1) * (n + 1);
        int[][] cells = new int[n * n][];
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int a = j * (n + 1) + i;
                cells[j * n + i] = [a, a + 1, a + n + 2, a + n + 1];
            }
        List<SimulationFrame> frames = [];
        for (int k = 0; k < 3; k++)
        {
            float[] x = new float[nodeCount], y = new float[nodeCount];
            for (int j = 0; j <= n; j++)
                for (int i = 0; i <= n; i++)
                {
                    int id = j * (n + 1) + i;
                    float dx = i - n / 2f, dy = j - n / 2f;
                    float push = 1f + 0.03f * k * (1f / (1f + dx * dx + dy * dy)) * 10f;
                    x[id] = i * 0.4f + dx * 0.02f * k * push;
                    y[id] = j * 0.4f + dy * 0.02f * k * push;
                }
            float[] dmg = new float[n * n], vel = new float[n * n];
            bool[] eroded = new bool[n * n];
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    float r = MathF.Sqrt((i - 4.5f) * (i - 4.5f) + (j - 4.5f) * (j - 4.5f));
                    int c = j * n + i;
                    dmg[c] = Math.Clamp((1f - r / 7f) * (k + 1) / 3f, 0f, 1f);
                    vel[c] = 80f * k / (1f + r);
                    eroded[c] = k >= 1 && r < 1.2f * k;
                }
            frames.Add(new SimulationFrame(k * 2.0, x, y, dmg, eroded, vel));
        }
        SimulationCase c0 = new("", "", "", nodeCount, n * n, 4.0, 1.0,
            [new SimulationTraceItem("Rock density", 2700, "kg/m3", "Design input", "DesignInput")], ["Synthetic result for the smoke test."]);
        return new SimulationResult(c0, cells, frames, [])
        {
            CrackCheck = new SimulationCrackCheck(1.2, 1.5, 4, 12, [], [])
        };
    }

    // ---- drawing --------------------------------------------------------------------------------------------------

    private void DrawCurrent(Graphics g, Size size)
    {
        g.Clear(Color.White);
        if (_design is null)
        {
            using Font f = new("Segoe UI", 10f);
            g.DrawString("Compute a blast design to see the simulation.", f, Brushes.DimGray, 12, 12);
            return;
        }
        if (FemActive) DrawFem(g, size, _frame);
        else DrawFiring(g, size, _timeMs);
    }

    private static Func<double, double, PointF> MakeMap(double minX, double minY, double maxX, double maxY, Size size, int rightReserve, out float scale)
    {
        const int pad = 24;
        double w = Math.Max(1e-6, maxX - minX), h = Math.Max(1e-6, maxY - minY);
        double availW = Math.Max(10, size.Width - rightReserve - 2 * pad), availH = Math.Max(10, size.Height - 2 * pad);
        float s = (float)Math.Max(1e-3, Math.Min(availW / w, availH / h));
        float ox = (float)(pad + (availW - w * s) / 2), oy = (float)(pad + (availH - h * s) / 2);
        scale = s;
        return (x, y) => new PointF(ox + (float)((x - minX) * s), oy + (float)((maxY - y) * s));
    }

    private void DrawFiring(Graphics g, Size size, double t)
    {
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        if (_design is null || _sequence is null || size.Width < 40 || size.Height < 40) return;
        List<BlastHole> holes = _design.Pattern.Holes;

        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        IEnumerable<(double X, double Y)> extent = _boundary.Count > 0 ? _boundary.Select(p => (p.X, p.Y)) : holes.Select(h => (h.X, h.Y));
        foreach ((double x, double y) in extent)
        {
            minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
            minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
        }
        if (minX > maxX) return;
        Func<double, double, PointF> map = MakeMap(minX, minY, maxX, maxY, size, 0, out float scale);

        if (_boundary.Count > 1)
        {
            using Pen profile = new(Accent, 1.6f);
            g.DrawPolygon(profile, _boundary.Select(p => map(p.X, p.Y)).ToArray());
        }

        HoleState[] state = new HoleState[holes.Count];
        double[] firedAt = new double[holes.Count];
        foreach (int i in _sequence.NonFiringHoleIndices) state[i] = HoleState.Relief;
        foreach (FiringEvent e in _sequence.Events)
            foreach (int i in e.HoleIndices)
            {
                firedAt[i] = e.TimeMs;
                state[i] = e.TimeMs > t ? HoleState.Waiting : t - e.TimeMs < RingDurationMs ? HoleState.Firing : HoleState.Fired;
            }

        using Pen waiting = new(Color.FromArgb(150, 156, 164), 1.2f);
        using Pen reliefPen = new(Color.FromArgb(60, 70, 82), 1.4f);
        using SolidBrush fired = new(Color.FromArgb(70, 78, 90));
        using SolidBrush bright = new(Color.FromArgb(255, 170, 30));
        for (int i = 0; i < holes.Count; i++)
        {
            BlastHole h = holes[i];
            PointF c = map(h.X, h.Y);
            float r = Math.Max(3.5f, (float)(h.Diameter / 2000.0 * scale));
            switch (state[i])
            {
                case HoleState.Relief: g.DrawEllipse(reliefPen, c.X - r, c.Y - r, 2 * r, 2 * r); break;
                case HoleState.Waiting: g.DrawEllipse(waiting, c.X - r, c.Y - r, 2 * r, 2 * r); break;
                case HoleState.Fired: g.FillEllipse(fired, c.X - r, c.Y - r, 2 * r, 2 * r); break;
                case HoleState.Firing:
                    double p = Math.Clamp((t - firedAt[i]) / RingDurationMs, 0, 1);
                    float rr = r + RingGrowPx * (float)p;
                    using (Pen ring = new(Color.FromArgb((int)(220 * (1 - p)), 255, 140, 0), 2f))
                        g.DrawEllipse(ring, c.X - rr, c.Y - rr, 2 * rr, 2 * rr);
                    g.FillEllipse(bright, c.X - r, c.Y - r, 2 * r, 2 * r);
                    break;
            }
        }
        DrawFiringOverlay(g, t);
    }

    private void DrawFiringOverlay(Graphics g, double t)
    {
        if (_sequence is null) return;
        FiringEvent? current = null;
        foreach (FiringEvent e in _sequence.Events)
        {
            if (e.TimeMs <= t) current = e; else break;
        }
        string delay = current is null ? "-" : $"{current.DelayNumber}" + (string.IsNullOrEmpty(current.DetonatorLabel) ? "" : " / " + current.DetonatorLabel);
        string[] lines =
        [
            $"Delay: {delay}",
            $"Charge this delay: {(current is null ? "-" : current.ChargeKg.ToString("0.00", Inv) + " kg")}",
            $"Cumulative charge: {(current?.CumulativeChargeKg ?? 0).ToString("0.00", Inv)} kg",
            $"PPV: {(current is not null && current.PpvMmPerS > 0 ? current.PpvMmPerS.ToString("0.0", Inv) + " mm/s" : "n/a")}"
        ];
        DrawOverlayBox(g, lines);
    }

    private static void DrawOverlayBox(Graphics g, string[] lines)
    {
        using Font f = new("Segoe UI", 9f);
        float w = 0;
        foreach (string l in lines) w = Math.Max(w, g.MeasureString(l, f).Width);
        float lineH = f.GetHeight(g) + 2;
        RectangleF box = new(10, 10, w + 16, lineH * lines.Length + 10);
        using SolidBrush bg = new(Color.FromArgb(225, 255, 255, 255));
        using Pen border = new(Color.FromArgb(205, 211, 218));
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
        g.FillRectangle(bg, box);
        g.DrawRectangle(border, box.X, box.Y, box.Width, box.Height);
        using SolidBrush ink = new(Ink);
        for (int i = 0; i < lines.Length; i++) g.DrawString(lines[i], f, ink, box.X + 8, box.Y + 5 + i * lineH);
    }

    private static Color Ramp(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        (float r, float g, float b) = t switch
        {
            < 0.25f => (0f, t / 0.25f, 1f),
            < 0.5f => (0f, 1f, 1f - (t - 0.25f) / 0.25f),
            < 0.75f => ((t - 0.5f) / 0.25f, 1f, 0f),
            _ => (1f, 1f - (t - 0.75f) / 0.25f, 0f)
        };
        return Color.FromArgb((int)(r * 255), (int)(g * 230), (int)(b * 255));
    }

    private SolidBrush BrushFor(float t)
    {
        int bin = (int)Math.Round(Math.Clamp(t, 0f, 1f) * 63);
        if (!_brushCache.TryGetValue(bin, out SolidBrush? b)) _brushCache[bin] = b = new SolidBrush(Ramp(bin / 63f));
        return b;
    }

    private void DrawFem(Graphics g, Size size, int frameIndex)
    {
        if (_result is null || _result.Frames.Count == 0) return;
        SimulationFrame fr = _result.Frames[Math.Clamp(frameIndex, 0, _result.Frames.Count - 1)];
        SimulationFrame first = _result.Frames[0];

        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (SimulationFrame frame in new[] { first, fr })
            for (int i = 0; i < frame.NodeX.Length; i++)
            {
                minX = Math.Min(minX, frame.NodeX[i]); maxX = Math.Max(maxX, frame.NodeX[i]);
                minY = Math.Min(minY, frame.NodeY[i]); maxY = Math.Max(maxY, frame.NodeY[i]);
            }
        if (minX > maxX) return;
        const int legendW = 90;
        Func<double, double, PointF> map = MakeMap(minX, minY, maxX, maxY, size, legendW, out float scale);

        bool vel = _show.SelectedIndex == 2;
        PointF[] poly = new PointF[4];
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
        for (int c = 0; c < _result.Cells.Length; c++)
        {
            if (c < fr.CellEroded.Length && fr.CellEroded[c]) continue;
            int[] cell = _result.Cells[c];
            if (cell.Length < 3) continue;
            if (poly.Length != cell.Length) poly = new PointF[cell.Length];
            for (int k = 0; k < cell.Length; k++) poly[k] = map(fr.NodeX[cell[k]], fr.NodeY[cell[k]]);
            float v = vel ? (c < fr.CellVelocity.Length ? fr.CellVelocity[c] / _maxVelocity : 0f) : (c < fr.CellDamage.Length ? fr.CellDamage[c] : 0f);
            g.FillPolygon(BrushFor(v), poly);
        }

        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        if (_geometry is not null)
        {
            using Pen holePen = new(Color.FromArgb(35, 43, 52), 1.2f);
            foreach (SimulationHole h in _geometry.Holes)
            {
                PointF c = map(h.X, h.Y);
                float r = Math.Max(2f, (float)h.RadiusM * scale);
                g.DrawEllipse(holePen, c.X - r, c.Y - r, 2 * r, 2 * r);
            }
        }

        DrawLegend(g, size, legendW, vel);
        SimulationCrackCheck? cc = _result.CrackCheck;
        if (cc is not null)
            DrawOverlayBox(g, [$"Crack reach (p90) {cc.CrackReachP90M.ToString("0.00", Inv)} m vs design damage radius {cc.DesignDamageRadiusM.ToString("0.00", Inv)} m"]);
    }

    private void DrawLegend(Graphics g, Size size, int legendW, bool vel)
    {
        using Font f = new("Segoe UI", 9f);
        using Font small = new("Segoe UI", 8f);
        int x = size.Width - legendW + 8, top = 60, h = Math.Max(40, size.Height - 120);
        for (int i = 0; i < h; i++)
        {
            using Pen p = new(Ramp(1f - i / (float)(h - 1)));
            g.DrawLine(p, x, top + i, x + 16, top + i);
        }
        g.DrawRectangle(Pens.Gray, x, top, 16, h);
        double max = vel ? _maxVelocity : 1.0;
        g.DrawString(vel ? "Velocity, m/s" : "Damage", f, Brushes.Black, x - 4, top - 24);
        g.DrawString(max.ToString(vel ? "0" : "0.0", Inv), f, Brushes.Black, x + 20, top - 6);
        g.DrawString((max / 2).ToString(vel ? "0" : "0.0", Inv), f, Brushes.Black, x + 20, top + h / 2 - 8);
        g.DrawString("0", f, Brushes.Black, x + 20, top + h - 10);
        g.DrawString("Eroded cells hidden", small, Brushes.DimGray, x - 6, top + h + 8);
    }

    // ---- details popup --------------------------------------------------------------------------------------------

    private void ShowDetails()
    {
        if (_detailsForm is { IsDisposed: false }) { _detailsForm.Activate(); return; }
        _ocFolder.Text = UserPreferences.OpenCourantFolder;
        _gmshExe.Text = UserPreferences.GmshExecutable;

        Form form = new()
        {
            Text = "Simulation details", ClientSize = new Size(760, 480), MinimumSize = new Size(560, 360),
            StartPosition = FormStartPosition.CenterParent, Font = new Font("Segoe UI", 9f), BackColor = Color.FromArgb(245, 246, 248),
            ShowInTaskbar = false
        };
        TabControl tabs = new() { Dock = DockStyle.Fill };
        EngineeringTabs.Apply(tabs);

        TabPage trace = new("Trace") { BackColor = Color.White, Padding = new Padding(4) };
        DataGridView grid = new() { Dock = DockStyle.Fill };
        EngineeringGrid.Apply(grid, readOnly: true);
        foreach ((string key, string title) in new[] { ("name", "Name"), ("value", "Value"), ("unit", "Unit"), ("basis", "Basis"), ("source", "Source") })
            grid.Columns.Add(key, title);
        if (_result is not null)
            foreach (SimulationTraceItem t in _result.Case.Trace)
                grid.Rows.Add(t.Name, t.Value.ToString("G6", Inv), t.Unit, t.Basis, t.Source);
        Label noTrace = new() { Text = "Run the simulation to see the traced inputs.", Dock = DockStyle.Top, Height = 26, ForeColor = Muted, Visible = _result is null };
        trace.Controls.Add(grid);
        trace.Controls.Add(noTrace);

        TabPage warn = new("Warnings") { BackColor = Color.White, Padding = new Padding(4) };
        TextBox warnBox = new()
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            Text = _result is null ? "No warnings yet." : string.Join(Environment.NewLine, _result.Case.Warnings.Concat(_result.Warnings).Distinct())
        };
        warn.Controls.Add(warnBox);

        TabPage toolsPage = new("Tools") { BackColor = Color.White, Padding = new Padding(10) };
        toolsPage.Controls.Add(BuildToolsPanel());

        tabs.TabPages.Add(trace);
        tabs.TabPages.Add(warn);
        tabs.TabPages.Add(toolsPage);

        Button close = new() { Text = "Close", DialogResult = DialogResult.Cancel, Width = 80, Height = 28, Dock = DockStyle.Bottom };
        form.CancelButton = close;
        form.Controls.Add(tabs);
        form.Controls.Add(close);
        form.FormClosing += (_, _) => SaveTools();
        form.FormClosed += (_, _) => _detailsForm = null;
        _detailsForm = form;
        form.Show(FindForm());
    }

    private Control BuildToolsPanel()
    {
        Panel p = new() { Dock = DockStyle.Fill };
        Label info = new()
        {
            Dock = DockStyle.Top, Height = LogicalToDeviceUnits(96), ForeColor = Muted,
            Text = "The simulation uses two separate open-source programs. TUNDRA starts them as separate processes and exchanges files with them:\r\n" +
                   (GmshBundled ? "  Gmsh (mesher, GPL) - comes with TUNDRA, unmodified, in the tools\\gmsh folder - https://gmsh.info/\r\n"
                                : "  Gmsh (mesher, GPL) - install it yourself - https://gmsh.info/\r\n") +
                   "  OpenCourant (solver, AGPL) - not bundled; Install OpenCourant downloads its official Windows release - https://opencourant.org/\r\n" +
                   "Their licences apply to them, not to TUNDRA."
        };
        LinkLabel l1 = new() { Text = "Open opencourant.org", AutoSize = true, Margin = new Padding(0, 6, 12, 0) };
        LinkLabel l2 = new() { Text = "Open gmsh.info", AutoSize = true, Margin = new Padding(0, 6, 12, 0) };
        l1.LinkClicked += (_, _) => OpenUrl("https://opencourant.org/");
        l2.LinkClicked += (_, _) => OpenUrl("https://gmsh.info/");
        Button detect = new() { Text = "Detect again", Width = 110, Height = 26 };
        detect.Click += (_, _) =>
        {
            SimulationToolPaths? found = null;
            try { found = SimulationPipeline.DetectTools(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            if (found is not null) { _ocFolder.Text = found.OpenCourantRoot; _gmshExe.Text = found.GmshExecutable; SaveTools(); }
        };
        Button install = new() { Text = $"Install OpenCourant ({OpenCourantInstaller.ApproximateBytes / 1_000_000} MB)...", AutoSize = true, Height = 26 };
        Label progress = new() { AutoSize = true, ForeColor = Muted, Margin = new Padding(8, 8, 0, 0) };
        install.Click += async (_, _) => await InstallOpenCourantAsync(install, progress);
        FlowLayoutPanel links = new() { Dock = DockStyle.Top, Height = 34, FlowDirection = FlowDirection.LeftToRight, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        links.Controls.Add(install);
        links.Controls.Add(detect);
        links.Controls.Add(l1);
        links.Controls.Add(l2);
        links.Controls.Add(progress);
        TableLayoutPanel t = EngineeringDialogStyle.CreateInputTable();
        EngineeringDialogStyle.AddInputRow(t, "OpenCourant folder", PathRow(_ocFolder, () => BrowseFolder(_ocFolder)));
        EngineeringDialogStyle.AddInputRow(t, "Gmsh executable", PathRow(_gmshExe, () => BrowseFile(_gmshExe)));
        p.Controls.Add(links);
        p.Controls.Add(t);
        p.Controls.Add(info);
        return p;
    }

    /// <summary>INF-42: downloads the pinned official OpenCourant build to %LOCALAPPDATA%\OpenCourant after the user agrees.</summary>
    private async Task InstallOpenCourantAsync(Button install, Label progress)
    {
        string question =
            $"Download OpenCourant ({OpenCourantInstaller.ApproximateBytes / 1_000_000} MB) from its official GitHub release and install it in\r\n" +
            $"{OpenCourantInstaller.InstallRoot}?\r\n\r\n" +
            $"Source: {OpenCourantInstaller.ReleasePage}\r\n\r\n" +
            (Directory.Exists(OpenCourantInstaller.InstallRoot) ? "This replaces the copy already there.\r\n\r\n" : "") +
            "OpenCourant is free software under the GNU AGPL v3. Its Windows package also contains Siemens' closed hm_reader library " +
            "under its own licence (licenses\\hm_reader_license.txt in the package); read it before you use the solver.";
        if (MessageBox.Show(this, question, "Install OpenCourant", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        install.Enabled = false;
        try
        {
            Progress<(long Done, long Total)> report = new(p => { if (!progress.IsDisposed) progress.Text = $"{p.Done / 1_000_000} of {p.Total / 1_000_000} MB"; });
            string root = await OpenCourantInstaller.InstallAsync(report, CancellationToken.None);
            UserPreferences.OpenCourantFolder = root;
            if (progress.IsDisposed) return;
            _ocFolder.Text = root;
            if (string.IsNullOrWhiteSpace(_gmshExe.Text) && SimulationPipeline.DetectGmsh() is { } gmsh) _gmshExe.Text = gmsh;
            SaveTools();
            progress.Text = "Installed.";
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException or TaskCanceledException or FileNotFoundException)
        {
            if (progress.IsDisposed) return;
            progress.Text = "Not installed.";
            MessageBox.Show(this, "OpenCourant could not be installed: " + ex.Message, "Install OpenCourant", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally { if (!install.IsDisposed) install.Enabled = true; }
    }

    private static Control PathRow(TextBox box, Action browse)
    {
        Panel row = new() { Height = 28, MinimumSize = new Size(0, 28) };
        Button b = new() { Text = "Browse...", Dock = DockStyle.Right, Width = 90 };
        b.Click += (_, _) => browse();
        box.Dock = DockStyle.Fill;
        row.Controls.Add(box);
        row.Controls.Add(b);
        return row;
    }

    private void BrowseFolder(TextBox target)
    {
        using FolderBrowserDialog d = new() { Description = "Select the OpenCourant folder (it contains exec, hm_cfg_files and extlib)", UseDescriptionForTitle = true };
        if (Directory.Exists(target.Text)) d.InitialDirectory = target.Text;
        if (d.ShowDialog(this) == DialogResult.OK) { target.Text = d.SelectedPath; SaveTools(); }
    }

    private void BrowseFile(TextBox target)
    {
        using OpenFileDialog d = new() { Title = "Select the Gmsh executable", Filter = "Executables|*.exe|All files|*.*" };
        if (d.ShowDialog(this) == DialogResult.OK) { target.Text = d.FileName; SaveTools(); }
    }

    private void SaveTools()
    {
        UserPreferences.OpenCourantFolder = _ocFolder.Text.Trim();
        UserPreferences.GmshExecutable = _gmshExe.Text.Trim();
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cts?.Cancel();
            _timer.Stop();
            _timer.Dispose();
            _detailsForm?.Dispose();
            foreach (SolidBrush b in _brushCache.Values) b.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed class Canvas : Panel
    {
        public Canvas()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.White;
        }
    }
}
