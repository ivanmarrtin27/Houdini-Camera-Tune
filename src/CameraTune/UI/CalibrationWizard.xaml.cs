using System.Windows;
using System.Windows.Threading;
using CameraTune.Vision;
using CameraTune.Vision.Calibration;

namespace CameraTune.UI;

public partial class CalibrationWizard : Window
{
    private enum Step
    {
        Closed,
        Open,
        Done
    }

    private const int TargetSamples = 18;
    private const double SampleIntervalMs = 50;

    private readonly HandLandmarkEngine _engine;
    private readonly bool _allowSkip;
    private readonly DispatcherTimer _timer;
    private readonly List<float> _closedSamples = [];
    private readonly List<float> _openSamples = [];

    private Step _step = Step.Closed;
    private bool _capturing;
    private DateTime _lastSampleUtc = DateTime.MinValue;

    public CalibrationWizard(HandLandmarkEngine engine, bool allowSkip)
    {
        InitializeComponent();
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _allowSkip = allowSkip;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _timer.Tick += Timer_Tick;

        Loaded += (_, _) =>
        {
            SkipButton.Visibility = _allowSkip ? Visibility.Visible : Visibility.Collapsed;
            ApplyStepUi();
            _timer.Start();
        };
        Closed += (_, _) => _timer.Stop();
    }

    public CalibrationData? Result { get; private set; }

    private void Timer_Tick(object? sender, EventArgs e)
    {
        var raw = _engine.LatestRawOpenness;
        var present = _engine.HandPresent;
        LiveRawText.Text = present ? raw.ToString("0.00") : "—";

        if (!_capturing || _step is Step.Done)
            return;

        if (!present)
        {
            CaptureStatus.Text = Loc("CalibrateNeedHand");
            return;
        }

        var now = DateTime.UtcNow;
        if ((now - _lastSampleUtc).TotalMilliseconds < SampleIntervalMs)
            return;
        _lastSampleUtc = now;

        var list = _step == Step.Closed ? _closedSamples : _openSamples;
        list.Add(raw);

        var progress = Math.Min(100.0, list.Count * 100.0 / TargetSamples);
        CaptureProgress.Value = progress;
        CaptureStatus.Text = Loc("CalibrateCapturing");

        if (list.Count >= TargetSamples)
        {
            _capturing = false;
            CaptureStatus.Text = Loc("CalibrateCaptureDone");
            PrimaryButton.IsEnabled = true;

            if (_step == Step.Closed)
            {
                PrimaryButton.Content = Loc("CalibrateNext");
            }
            else if (_step == Step.Open)
            {
                FinishAndClose();
            }
        }
    }

    private void Primary_Click(object sender, RoutedEventArgs e)
    {
        if (_step == Step.Closed)
        {
            if (_closedSamples.Count < TargetSamples)
            {
                StartCapture();
                return;
            }

            _step = Step.Open;
            _openSamples.Clear();
            ApplyStepUi();
            return;
        }

        if (_step == Step.Open)
        {
            if (_openSamples.Count < TargetSamples)
            {
                StartCapture();
                return;
            }

            FinishAndClose();
        }
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (_step != Step.Open)
            return;

        _step = Step.Closed;
        _capturing = false;
        _openSamples.Clear();
        ApplyStepUi();
    }

    private void Skip_Click(object sender, RoutedEventArgs e)
    {
        Result = null;
        DialogResult = false;
        Close();
    }

    private void StartCapture()
    {
        if (_step == Step.Closed)
            _closedSamples.Clear();
        else
            _openSamples.Clear();

        _capturing = true;
        _lastSampleUtc = DateTime.MinValue;
        CaptureProgress.Value = 0;
        CaptureStatus.Text = Loc("CalibrateHoldHint");
        PrimaryButton.IsEnabled = false;
        PrimaryButton.Content = Loc("CalibrateCapturing");
    }

    private void FinishAndClose()
    {
        var closed = Median(_closedSamples);
        var open = Median(_openSamples);

        // Ensure open > closed with a small margin; swap if user reversed poses
        if (open < closed)
            (closed, open) = (open, closed);

        if (open - closed < 0.08f)
        {
            MessageBox.Show(
                Loc("CalibrateTooSimilar"),
                Loc("CalibrateWizardTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            _step = Step.Closed;
            _closedSamples.Clear();
            _openSamples.Clear();
            _capturing = false;
            ApplyStepUi();
            return;
        }

        // Expand range slightly for stability
        var margin = (open - closed) * 0.05f;
        var data = new CalibrationData
        {
            Version = 1,
            ClosedOpennessRaw = closed + margin,
            OpenOpennessRaw = open - margin,
            Deadzone = 0.05f,
            SmoothingMs = 80f,
            UpdatedAt = DateTimeOffset.UtcNow.ToString("O")
        };

        if (!data.IsValid)
        {
            data.ClosedOpennessRaw = closed;
            data.OpenOpennessRaw = open;
        }

        CalibrationStore.Save(data);
        _engine.Calibration = data;
        Result = data;
        DialogResult = true;
        Close();
    }

    private void ApplyStepUi()
    {
        CaptureProgress.Value = 0;
        CaptureStatus.Text = string.Empty;
        PrimaryButton.IsEnabled = true;
        _capturing = false;

        if (_step == Step.Closed)
        {
            StepTitle.Text = Loc("CalibrateStepClosedTitle");
            StepDetail.Text = Loc("CalibrateStepClosedDetail");
            HintText.Text = Loc("CalibrateHoldHint");
            PrimaryButton.Content = Loc("CalibrateCaptureClosed");
            BackButton.Visibility = Visibility.Collapsed;
        }
        else
        {
            StepTitle.Text = Loc("CalibrateStepOpenTitle");
            StepDetail.Text = Loc("CalibrateStepOpenDetail");
            HintText.Text = Loc("CalibrateHoldHint");
            PrimaryButton.Content = Loc("CalibrateCaptureOpen");
            BackButton.Visibility = Visibility.Visible;
        }
    }

    private static float Median(List<float> values)
    {
        if (values.Count == 0)
            return 0f;
        var sorted = values.OrderBy(v => v).ToArray();
        var mid = sorted.Length / 2;
        return sorted.Length % 2 == 0
            ? (sorted[mid - 1] + sorted[mid]) * 0.5f
            : sorted[mid];
    }

    private static string Loc(string key)
    {
        try
        {
            return Application.Current.TryFindResource(key) as string ?? key;
        }
        catch
        {
            return key;
        }
    }
}
