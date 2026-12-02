using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace MathApp.UI
{
    /// <summary>
    /// Совместимость с текущим САПР.
    /// Внешний вид и поведение реализованы в SignalGraphForm.
    /// </summary>
    public class GraphForm : SignalGraphForm
    {
        public GraphForm(string sourceName) : base(sourceName)
        {
        }
    }

    /// <summary>
    /// Окно графика:
    /// - dt приходит извне и не изменяется;
    /// - t = index * dt;
    /// - колесо мыши = масштабирование;
    /// - ЛКМ = перемещение;
    /// - двойной щелчок = полный диапазон;
    /// - автоматические единицы времени СИ;
    /// - X: до двух знаков;
    /// - Y: G10 без принудительного округления;
    /// - большие массивы рисуются Min/Max по пикселям.
    /// </summary>
    public class SignalGraphForm : Form
    {
        private readonly SignalGraphPanel _graphPanel;
        private readonly string _sourceName;

        private List<double> _values = new List<double>();
        private List<double> _timeValues = new List<double>();
        private double _dt = 1.0;
        private bool _stepStyle = false;

        private static readonly List<GraphForm> _openGraphForms = new List<GraphForm>();

        public List<double> TimeValues => new List<double>(_timeValues);
        public List<double> Values => new List<double>(_values);
        public string SourceName => _sourceName;

        public SignalGraphForm(string sourceName)
        {
            _sourceName = string.IsNullOrWhiteSpace(sourceName) ? "Сигнал" : sourceName;

            Text = _sourceName;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1000, 600);
            MinimumSize = new Size(600, 400);
            BackColor = Color.White;

            _graphPanel = new SignalGraphPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White
            };

            Controls.Add(_graphPanel);

            DoubleBuffered = true;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);

            if (this is GraphForm graphForm && !_openGraphForms.Contains(graphForm))
                _openGraphForms.Add(graphForm);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (this is GraphForm graphForm)
                _openGraphForms.Remove(graphForm);

            base.OnFormClosed(e);
        }

        public static List<GraphForm> GetOpenWindows()
        {
            return new List<GraphForm>(_openGraphForms);
        }

        /// <summary>
        /// Основной способ передачи данных.
        /// dt не корректируется и не пересчитывается внутри графика.
        /// </summary>
        public void SetSignal(
            IReadOnlyList<double> signal,
            double dt,
            bool stepStyle = false)
        {
            double windowDuration =
                signal != null && signal.Count > 1
                    ? signal.Count * dt
                    : dt;

            SetSignal(
                signal,
                dt,
                windowDuration,
                stepStyle);
        }

        public void SetSignal(
            IReadOnlyList<double> signal,
            double dt,
            double windowDuration,
            bool stepStyle = false)
        {
            if (signal == null)
                return;

            if (dt <= 0 || double.IsNaN(dt) || double.IsInfinity(dt))
                throw new ArgumentOutOfRangeException(nameof(dt), "dt должен быть положительным конечным числом.");

            if (windowDuration <= 0 ||
                double.IsNaN(windowDuration) ||
                double.IsInfinity(windowDuration))
                throw new ArgumentOutOfRangeException(nameof(windowDuration), "Длительность окна должна быть положительным конечным числом.");

            _dt = dt;
            _stepStyle = stepStyle;
            _values = new List<double>(signal);

            _timeValues.Clear();
            _timeValues.Capacity = _values.Count;

            for (int i = 0; i < _values.Count; i++)
                _timeValues.Add(i * _dt);

            _graphPanel.SetSignal(
                _values,
                _dt,
                windowDuration,
                _stepStyle);
        }

        public void SetComplexSignal(IReadOnlyList<System.Numerics.Complex> signal,
            double dt, double duration, bool stepStyle = false)
        {
            if (signal == null || signal.Count == 0) return;
            var real = signal.Select(v => v.Real).ToList();
            SetSignal(real, dt, duration, stepStyle);
            if (MathApp.Core.AntennaSignal.HasImaginary(signal))
            {
                var imag = signal.Select(v => v.Imaginary).ToList();
                _graphPanel.SetMultipleSignals(new List<IReadOnlyList<double>> { real, imag }, new[] { "Re", "Im" });
            }
        }

        public void SetMultipleSignals(IReadOnlyList<IReadOnlyList<double>> signals,
            IReadOnlyList<string> labels, double dt, double duration)
        {
            if (signals == null || signals.Count == 0) return;
            SetSignal(signals[0], dt, duration);
            _graphPanel.SetMultipleSignals(signals, labels);
        }

        /// <summary>
        /// Совместимость со старым кодом САПР.
        /// </summary>
        public void SetDataDirectly(List<double> timeValues, List<double> values)
        {
            if (values == null)
                return;

            double dt = _dt;

            if (timeValues != null && timeValues.Count >= 2)
            {
                double candidate = timeValues[1] - timeValues[0];

                if (candidate > 0 &&
                    !double.IsNaN(candidate) &&
                    !double.IsInfinity(candidate))
                {
                    dt = candidate;
                }
            }

            SetSignal(values, dt);
        }

        public void SetRange(double start, double end)
        {
            _graphPanel.SetRange(start, end);
        }

        public (double start, double end) GetRange()
        {
            return _graphPanel.GetRange();
        }

        public double GetValueAt(double x)
        {
            if (_values.Count == 0)
                throw new InvalidOperationException("Нет данных.");

            if (_values.Count == 1)
                return _values[0];

            if (x <= 0)
                return _values[0];

            double endTime = (_values.Count - 1) * _dt;

            if (x >= endTime)
                return _values[_values.Count - 1];

            int leftIndex = (int)Math.Floor(x / _dt);
            leftIndex = Math.Max(0, Math.Min(_values.Count - 2, leftIndex));

            double leftTime = leftIndex * _dt;
            double k = (x - leftTime) / _dt;

            return _values[leftIndex] +
                   (_values[leftIndex + 1] - _values[leftIndex]) * k;
        }

        public void ResampleWithInterpolation(double newStep)
        {
            if (_values.Count < 2)
                return;

            if (newStep <= 0 ||
                double.IsNaN(newStep) ||
                double.IsInfinity(newStep))
                return;

            double endTime = (_values.Count - 1) * _dt;
            var resampled = new List<double>();

            for (double t = 0; t <= endTime + newStep * 0.5; t += newStep)
                resampled.Add(GetValueAt(t));

            SetSignal(resampled, newStep);
        }
    }

    internal sealed class SignalGraphPanel : Panel
    {
        private IReadOnlyList<double> _signal = Array.Empty<double>();
        private readonly List<IReadOnlyList<double>> _series = new List<IReadOnlyList<double>>();
        private readonly List<string> _seriesNames = new List<string>();
        private static readonly Color[] TraceColors = {
            Color.RoyalBlue, Color.DeepPink, Color.DarkOrange, Color.ForestGreen,
            Color.DarkViolet, Color.DarkCyan, Color.Firebrick, Color.Goldenrod,
            Color.SlateBlue, Color.DarkTurquoise
        };
        private Color _traceColor = Color.RoyalBlue;

        private double _dt = 1.0;
        private double _totalTime = 1.0;
        private bool _stepStyle = false;

        private double _viewStart = 0.0;
        private double _viewEnd = 1.0;

        private bool _isPanning = false;
        private int _lastMouseX;

        private const int LeftMargin = 88;
        private const int RightMargin = 26;
        private const int TopMargin = 26;
        private const int BottomMargin = 58;
        private int _leftMargin = LeftMargin;

        private readonly Font _axisFont = new Font("Segoe UI", 8f);
        private readonly Font _infoFont = new Font("Segoe UI", 8f);

        public SignalGraphPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            TabStop = true;

            MouseWheel += GraphPanel_MouseWheel;
            MouseDown += GraphPanel_MouseDown;
            MouseMove += GraphPanel_MouseMove;
            MouseUp += GraphPanel_MouseUp;
            MouseDoubleClick += GraphPanel_MouseDoubleClick;
        }

        public void SetSignal(
            IReadOnlyList<double> signal,
            double dt,
            bool stepStyle = false)
        {
            double windowDuration =
                signal != null && signal.Count > 1
                    ? signal.Count * dt
                    : dt;

            SetSignal(
                signal,
                dt,
                windowDuration,
                stepStyle);
        }

        public void SetSignal(
            IReadOnlyList<double> signal,
            double dt,
            double windowDuration,
            bool stepStyle = false)
        {
            _signal = signal ?? Array.Empty<double>();
            _series.Clear();
            _seriesNames.Clear();
            _traceColor = Color.RoyalBlue;
            _dt = dt;
            _stepStyle = stepStyle;

            _totalTime =
                Math.Max(
                    windowDuration,
                    _dt);

            ResetView();
        }

        public void SetMultipleSignals(IReadOnlyList<IReadOnlyList<double>> signals,
            IReadOnlyList<string> names)
        {
            _series.Clear();
            _seriesNames.Clear();
            if (signals != null)
            {
                for (int i = 0; i < signals.Count; i++)
                {
                    _series.Add(signals[i] ?? Array.Empty<double>());
                    _seriesNames.Add(names != null && i < names.Count ? names[i] : "Сигнал " + (i + 1));
                }
            }
            Invalidate();
        }

        public void ResetView()
        {
            _viewStart = 0.0;
            _viewEnd = Math.Max(_totalTime, _dt);

            Invalidate();
        }

        public void SetRange(double start, double end)
        {
            if (end <= start)
                return;

            double total = Math.Max(_totalTime, _dt);

            start = Math.Max(0.0, start);
            end = Math.Min(total, end);

            if (end <= start)
                return;

            _viewStart = start;
            _viewEnd = end;

            Invalidate();
        }

        public (double start, double end) GetRange()
        {
            return (_viewStart, _viewEnd);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);

            Graphics g = e.Graphics;
            g.Clear(Color.White);

            _leftMargin = LeftMargin;
            Rectangle plot = GetPlotRectangle();

            if (plot.Width <= 2 || plot.Height <= 2)
                return;

            if (_signal.Count == 0)
            {
                DrawEmpty(g, plot);
                return;
            }

            GetVisibleIndices(out int firstIndex, out int lastIndex);
            GetVisibleYRange(firstIndex, lastIndex, out double yMin, out double yMax);
            if (_series.Count > 1)
            {
                double low = double.PositiveInfinity;
                double high = double.NegativeInfinity;
                foreach (var trace in _series)
                {
                    if (trace == null || trace.Count == 0) continue;
                    for (int i = firstIndex; i <= lastIndex && i < trace.Count; i++)
                    {
                        if (i < 0) continue;
                        double v = trace[i];
                        if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                        low = Math.Min(low, v);
                        high = Math.Max(high, v);
                    }
                }
                if (!double.IsInfinity(low))
                {
                    double margin = Math.Max(1e-10, (high - low) * 0.08);
                    yMin = low - margin;
                    yMax = high + margin;
                }
            }

            // Reserve enough room for engineering-notation tick labels.
            float widestLabel = 0;
            foreach (string label in FormatYTicks(yMin, yMax, 8))
                widestLabel = Math.Max(widestLabel, g.MeasureString(label, _axisFont).Width);
            _leftMargin = Math.Min(Math.Max(LeftMargin, ClientSize.Width / 3),
                Math.Max(LeftMargin, (int)Math.Ceiling(widestLabel) + 12));
            plot = GetPlotRectangle();
            if (plot.Width <= 2 || plot.Height <= 2) return;

            DrawGrid(g, plot, yMin, yMax);
            if (_series.Count > 1)
            {
                var previousSignal = _signal;
                bool previousStep = _stepStyle;
                try
                {
                    for (int j = 0; j < _series.Count; j++)
                    {
                        if (_series[j] == null || _series[j].Count < 2) continue;
                        _signal = _series[j];
                        _stepStyle = false;
                        _traceColor = TraceColors[j % TraceColors.Length];
                        int end = Math.Min(lastIndex, _signal.Count - 1);
                        int start = Math.Min(firstIndex, end);
                        DrawSignal(g, plot, start, end, yMin, yMax);
                    }
                }
                finally
                {
                    _signal = previousSignal;
                    _stepStyle = previousStep;
                    _traceColor = Color.RoyalBlue;
                }
                DrawSeriesLegend(g, plot);
            }
            else
            {
                _traceColor = Color.RoyalBlue;
                DrawSignal(g, plot, firstIndex, lastIndex, yMin, yMax);
            }
            DrawVisibleMinMax(g, plot, firstIndex, lastIndex);
        }

        private void DrawSeriesLegend(Graphics g, Rectangle plot)
        {
            using (var font = new Font("Segoe UI", 8f))
            {
                int x = plot.Right - 225;
                int y = plot.Top + 6;
                int visible = Math.Min(_seriesNames.Count, Math.Max(1, (plot.Height - 20) / 19));
                for (int i = 0; i < visible; i++)
                {
                    string name = _seriesNames[i] ?? ("Сигнал " + (i + 1));
                    if (name.Length > 31) name = name.Substring(0, 28) + "...";
                    using (var pen = new Pen(TraceColors[i % TraceColors.Length], 2.5f))
                    using (var brush = new SolidBrush(Color.FromArgb(45, 45, 45)))
                    {
                        g.DrawLine(pen, x, y + 7, x + 20, y + 7);
                        g.DrawString(name, font, brush, x + 25, y);
                    }
                    y += 19;
                }
                if (_seriesNames.Count > visible)
                    g.DrawString("Ещё: " + (_seriesNames.Count - visible), font, Brushes.Gray, x + 25, y);
            }
        }

        private Rectangle GetPlotRectangle()
        {
            return new Rectangle(
                _leftMargin,
                TopMargin,
                Math.Max(1, ClientSize.Width - _leftMargin - RightMargin),
                Math.Max(1, ClientSize.Height - TopMargin - BottomMargin));
        }

        private void DrawEmpty(Graphics g, Rectangle plot)
        {
            using (var brush = new SolidBrush(Color.Gray))
            using (var font = new Font("Segoe UI", 11f))
            {
                string text = "Нет данных";
                SizeF size = g.MeasureString(text, font);

                g.DrawString(
                    text,
                    font,
                    brush,
                    plot.Left + (plot.Width - size.Width) / 2f,
                    plot.Top + (plot.Height - size.Height) / 2f);
            }
        }

        private void GetVisibleIndices(out int firstIndex, out int lastIndex)
        {
            firstIndex = Math.Max(
                0,
                (int)Math.Floor(_viewStart / _dt));

            lastIndex = Math.Min(
                _signal.Count - 1,
                (int)Math.Ceiling(_viewEnd / _dt));

            if (lastIndex < firstIndex)
                lastIndex = firstIndex;
        }

        private void GetVisibleYRange(
            int firstIndex,
            int lastIndex,
            out double yMin,
            out double yMax)
        {
            yMin = double.PositiveInfinity;
            yMax = double.NegativeInfinity;

            for (int i = firstIndex; i <= lastIndex; i++)
            {
                double value = _signal[i];

                if (value < yMin) yMin = value;
                if (value > yMax) yMax = value;
            }

            if (double.IsInfinity(yMin) ||
                double.IsInfinity(yMax))
            {
                yMin = -1.0;
                yMax = 1.0;
                return;
            }

            if (Math.Abs(yMax - yMin) < 1e-30)
            {
                double margin = Math.Abs(yMax) > 0.0
                    ? Math.Abs(yMax) * 0.1
                    : 1.0;

                yMin -= margin;
                yMax += margin;
            }
            else
            {
                double margin = (yMax - yMin) * 0.08;
                yMin -= margin;
                yMax += margin;
            }
        }

        private void DrawGrid(
            Graphics g,
            Rectangle plot,
            double yMin,
            double yMax)
        {
            const int xDivisions = 10;
            const int yDivisions = 8;

            using (var gridPen = new Pen(Color.FromArgb(225, 225, 225), 1f))
            using (var borderPen = new Pen(Color.FromArgb(155, 155, 155), 1f))
            using (var textBrush = new SolidBrush(Color.FromArgb(70, 70, 70)))
            {
                TimeUnit unit = SelectTimeUnit(
                    Math.Max(_viewEnd - _viewStart, _dt));

                for (int i = 0; i <= xDivisions; i++)
                {
                    float x =
                        plot.Left +
                        plot.Width * i / (float)xDivisions;

                    g.DrawLine(
                        gridPen,
                        x,
                        plot.Top,
                        x,
                        plot.Bottom);

                    double time =
                        _viewStart +
                        (_viewEnd - _viewStart) *
                        i / xDivisions;

                    string label = FormatXAxis(time, unit);

                    SizeF size =
                        g.MeasureString(label, _axisFont);

                    g.DrawString(
                        label,
                        _axisFont,
                        textBrush,
                        x - size.Width / 2f,
                        plot.Bottom + 6f);
                }

                string axisTitle = "Время, " + unit.Symbol;
                SizeF titleSize =
                    g.MeasureString(axisTitle, _axisFont);

                g.DrawString(
                    axisTitle,
                    _axisFont,
                    textBrush,
                    plot.Left + plot.Width / 2f - titleSize.Width / 2f,
                    plot.Bottom + 30f);

                string[] yLabels = FormatYTicks(yMin, yMax, yDivisions);
                for (int i = 0; i <= yDivisions; i++)
                {
                    float y =
                        plot.Top +
                        plot.Height * i / (float)yDivisions;

                    g.DrawLine(
                        gridPen,
                        plot.Left,
                        y,
                        plot.Right,
                        y);

                    string label = yLabels[i];

                    SizeF size =
                        g.MeasureString(label, _axisFont);

                    g.DrawString(
                        label,
                        _axisFont,
                        textBrush,
                        plot.Left - size.Width - 7f,
                        y - size.Height / 2f);
                }

                g.DrawRectangle(borderPen, plot);
            }
        }

        private void DrawSignal(
            Graphics g,
            Rectangle plot,
            int firstIndex,
            int lastIndex,
            double yMin,
            double yMax)
        {
            int visibleCount =
                lastIndex - firstIndex + 1;

            if (visibleCount <= 1)
                return;

            if (_stepStyle)
            {
                DrawStepSignal(
                    g,
                    plot,
                    firstIndex,
                    lastIndex,
                    yMin,
                    yMax);

                return;
            }

            if (visibleCount <= plot.Width * 2)
            {
                DrawNormalSignal(
                    g,
                    plot,
                    firstIndex,
                    lastIndex,
                    yMin,
                    yMax);
            }
            else
            {
                DrawLargeSignal(
                    g,
                    plot,
                    firstIndex,
                    lastIndex,
                    yMin,
                    yMax);
            }
        }

        /// <summary>
        /// Ступенчатая отрисовка идеального прямоугольного импульса.
        /// Меняется только способ соединения отсчётов; dt и значения не меняются.
        /// </summary>
        private void DrawStepSignal(
            Graphics g,
            Rectangle plot,
            int firstIndex,
            int lastIndex,
            double yMin,
            double yMax)
        {
            if (lastIndex <= firstIndex)
                return;

            using (var pen = new Pen(_traceColor, 1.5f))
            {
                for (int i = firstIndex; i < lastIndex; i++)
                {
                    double t1 = i * _dt;
                    double t2 = (i + 1) * _dt;

                    double value1 = _signal[i];
                    double value2 = _signal[i + 1];

                    float x1 = TimeToScreenX(t1, plot);
                    float x2 = TimeToScreenX(t2, plot);

                    float y1 = ValueToScreenY(value1, plot, yMin, yMax);
                    float y2 = ValueToScreenY(value2, plot, yMin, yMax);

                    if (Math.Abs(value2 - value1) > 1e-15)
                    {
                        g.DrawLine(pen, x1, y1, x1, y2);
                        g.DrawLine(pen, x1, y2, x2, y2);
                    }
                    else
                    {
                        g.DrawLine(pen, x1, y1, x2, y1);
                    }
                }
            }
        }

        private void DrawNormalSignal(
            Graphics g,
            Rectangle plot,
            int firstIndex,
            int lastIndex,
            double yMin,
            double yMax)
        {
            using (var pen = new Pen(_traceColor, 1.5f))
            {
                PointF? previous = null;

                for (int i = firstIndex; i <= lastIndex; i++)
                {
                    double time = i * _dt;
                    double value = _signal[i];

                    var current = new PointF(
                        TimeToScreenX(time, plot),
                        ValueToScreenY(value, plot, yMin, yMax));

                    if (previous.HasValue)
                    {
                        g.DrawLine(
                            pen,
                            previous.Value,
                            current);
                    }

                    previous = current;
                }
            }
        }

        /// <summary>
        /// Для больших массивов один экранный столбец хранит min/max
        /// всех отсчётов, попавших в этот пиксель.
        /// </summary>
        private void DrawLargeSignal(
            Graphics g,
            Rectangle plot,
            int firstIndex,
            int lastIndex,
            double yMin,
            double yMax)
        {
            double samplesPerPixel =
                (lastIndex - firstIndex + 1) /
                (double)Math.Max(1, plot.Width);

            using (var rangePen = new Pen(_traceColor, 1f))
            using (var linePen = new Pen(_traceColor, 1.5f))
            {
                PointF? previousCenter = null;

                for (int px = 0; px < plot.Width; px++)
                {
                    int startIndex =
                        firstIndex +
                        (int)Math.Floor(px * samplesPerPixel);

                    int endIndex =
                        firstIndex +
                        (int)Math.Ceiling((px + 1) * samplesPerPixel) - 1;

                    if (startIndex > lastIndex)
                        break;

                    endIndex =
                        Math.Min(
                            lastIndex,
                            Math.Max(startIndex, endIndex));

                    double localMin = double.PositiveInfinity;
                    double localMax = double.NegativeInfinity;
                    double sum = 0.0;
                    int count = 0;

                    for (int i = startIndex; i <= endIndex; i++)
                    {
                        double value = _signal[i];

                        if (value < localMin)
                            localMin = value;

                        if (value > localMax)
                            localMax = value;

                        sum += value;
                        count++;
                    }

                    float x = plot.Left + px;

                    float yMinScreen =
                        ValueToScreenY(
                            localMin,
                            plot,
                            yMin,
                            yMax);

                    float yMaxScreen =
                        ValueToScreenY(
                            localMax,
                            plot,
                            yMin,
                            yMax);

                    // Сохраняем пики/выбросы.
                    if (Math.Abs(yMinScreen - yMaxScreen) >= 0.5f)
                    {
                        g.DrawLine(
                            rangePen,
                            x,
                            yMinScreen,
                            x,
                            yMaxScreen);
                    }

                    // И одновременно рисуем непрерывную линию.
                    // Это необходимо для горизонтальных участков:
                    // при localMin == localMax Min/Max-линия имеет нулевую длину.
                    double centerValue =
                        count > 0
                            ? sum / count
                            : localMin;

                    var centerPoint = new PointF(
                        x,
                        ValueToScreenY(
                            centerValue,
                            plot,
                            yMin,
                            yMax));

                    if (previousCenter.HasValue)
                    {
                        g.DrawLine(
                            linePen,
                            previousCenter.Value,
                            centerPoint);
                    }
                    else
                    {
                        // Первый пиксель тоже должен быть видим,
                        // даже если это идеально горизонтальный участок.
                        g.DrawEllipse(
                            linePen,
                            centerPoint.X,
                            centerPoint.Y,
                            0.5f,
                            0.5f);
                    }

                    previousCenter = centerPoint;
                }
            }
        }

        private void DrawVisibleMinMax(
            Graphics g,
            Rectangle plot,
            int firstIndex,
            int lastIndex)
        {
            double min = double.PositiveInfinity;
            double max = double.NegativeInfinity;

            for (int i = firstIndex; i <= lastIndex; i++)
            {
                double value = _signal[i];

                if (value < min) min = value;
                if (value > max) max = value;
            }

            if (double.IsInfinity(min) ||
                double.IsInfinity(max))
                return;

            using (var brush = new SolidBrush(Color.FromArgb(55, 55, 55)))
            {
                string maxText = "MAX: " + FormatY(max);
                string minText = "MIN: " + FormatY(min);

                g.DrawString(
                    maxText,
                    _infoFont,
                    brush,
                    plot.Left + 8,
                    plot.Top + 8);

                g.DrawString(
                    minText,
                    _infoFont,
                    brush,
                    plot.Left + 8,
                    plot.Top + 25);
            }
        }

        private float TimeToScreenX(
            double time,
            Rectangle plot)
        {
            double range = _viewEnd - _viewStart;

            if (range <= 0)
                return plot.Left;

            return
                plot.Left +
                (float)(
                    (time - _viewStart) /
                    range *
                    plot.Width);
        }

        private float ValueToScreenY(
            double value,
            Rectangle plot,
            double yMin,
            double yMax)
        {
            double range = yMax - yMin;

            if (range <= 0)
                return plot.Top + plot.Height / 2f;

            return
                plot.Bottom -
                (float)(
                    (value - yMin) /
                    range *
                    plot.Height);
        }

        private void GraphPanel_MouseWheel(
            object sender,
            MouseEventArgs e)
        {
            Rectangle plot =
                GetPlotRectangle();

            if (!plot.Contains(e.Location))
                return;

            double currentWidth =
                _viewEnd - _viewStart;

            if (currentWidth <= 0)
                return;

            double mouseTime =
                _viewStart +
                (e.X - plot.Left) /
                (double)Math.Max(1, plot.Width) *
                currentWidth;

            double factor =
                e.Delta > 0
                    ? 0.8
                    : 1.25;

            double total =
                Math.Max(_totalTime, _dt);

            double newWidth =
                Math.Max(
                    _dt * 2,
                    Math.Min(
                        total,
                        currentWidth * factor));

            double ratio =
                (mouseTime - _viewStart) /
                currentWidth;

            double newStart =
                mouseTime -
                newWidth * ratio;

            double newEnd =
                newStart +
                newWidth;

            ClampView(
                ref newStart,
                ref newEnd);

            _viewStart = newStart;
            _viewEnd = newEnd;

            Invalidate();
        }

        private void GraphPanel_MouseDown(
            object sender,
            MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
                return;

            if (!GetPlotRectangle().Contains(e.Location))
                return;

            Focus();

            _isPanning = true;
            _lastMouseX = e.X;
            Capture = true;
        }

        private void GraphPanel_MouseMove(
            object sender,
            MouseEventArgs e)
        {
            if (!_isPanning)
                return;

            Rectangle plot =
                GetPlotRectangle();

            int dx =
                e.X - _lastMouseX;

            _lastMouseX =
                e.X;

            double width =
                _viewEnd -
                _viewStart;

            double shift =
                -dx /
                (double)Math.Max(1, plot.Width) *
                width;

            double newStart =
                _viewStart +
                shift;

            double newEnd =
                _viewEnd +
                shift;

            ClampView(
                ref newStart,
                ref newEnd);

            _viewStart =
                newStart;

            _viewEnd =
                newEnd;

            Invalidate();
        }

        private void GraphPanel_MouseUp(
            object sender,
            MouseEventArgs e)
        {
            _isPanning = false;
            Capture = false;
        }

        private void GraphPanel_MouseDoubleClick(
            object sender,
            MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
                ResetView();
        }

        private void ClampView(
            ref double start,
            ref double end)
        {
            double total =
                Math.Max(_totalTime, _dt);

            double width =
                end - start;

            if (width >= total)
            {
                start = 0;
                end = total;
                return;
            }

            if (start < 0)
            {
                end -= start;
                start = 0;
            }

            if (end > total)
            {
                start -= end - total;
                end = total;
            }

            if (start < 0)
                start = 0;
        }

        internal struct TimeUnit
        {
            public string Symbol;
            public double Scale;

            public TimeUnit(
                string symbol,
                double scale)
            {
                Symbol = symbol;
                Scale = scale;
            }
        }

        internal static TimeUnit SelectTimeUnit(
            double seconds)
        {
            double a =
                Math.Abs(seconds);

            if (a >= 1.0)
                return new TimeUnit("с", 1.0);

            if (a >= 1e-3)
                return new TimeUnit("мс", 1e3);

            if (a >= 1e-6)
                return new TimeUnit("мкс", 1e6);

            if (a >= 1e-9)
                return new TimeUnit("нс", 1e9);

            if (a >= 1e-12)
                return new TimeUnit("пс", 1e12);

            if (a >= 1e-15)
                return new TimeUnit("фс", 1e15);

            return new TimeUnit("ас", 1e18);
        }

        /// <summary>
        /// X: максимум два знака после запятой.
        /// </summary>
        internal static string FormatXAxis(
            double seconds,
            TimeUnit unit)
        {
            double value =
                seconds * unit.Scale;

            return value.ToString(
                "0.##",
                CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Формат подписей Y и MIN/MAX: обычные числа или инженерная запись.
        /// </summary>
        internal static string FormatY(double value)
        {
            return FormatGraphNumber(value, 6);
        }

        private static string FormatGraphNumber(double value, int digits)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                return value.ToString(CultureInfo.InvariantCulture);
            if (value == 0.0) return "0";

            double abs = Math.Abs(value);
            string precision = digits.ToString(CultureInfo.InvariantCulture);
            string ordinary = value.ToString("G" + precision, CultureInfo.InvariantCulture);
            if (abs >= 0.01 && abs < 1e6 && ordinary.IndexOf('E') < 0 && ordinary.IndexOf('e') < 0)
                return ordinary;

            // Start from a rounded scientific representation, then move its
            // decimal point to obtain an exponent divisible by three. This
            // also avoids overflow/underflow from scaling extreme doubles.
            string scientific = value.ToString("E" + (digits - 1).ToString(CultureInfo.InvariantCulture),
                CultureInfo.InvariantCulture);
            int e = scientific.IndexOf('E');
            int exponent = int.Parse(scientific.Substring(e + 1), CultureInfo.InvariantCulture);
            int engineeringExponent = (int)Math.Floor(exponent / 3.0) * 3;
            int decimalPosition = 1 + exponent - engineeringExponent;
            string mantissa = scientific.Substring(0, e).TrimStart('-').Replace(".", "");
            if (mantissa.Length < decimalPosition)
                mantissa = mantissa.PadRight(decimalPosition, '0');
            if (mantissa.Length > decimalPosition)
                mantissa = mantissa.Insert(decimalPosition, ".").TrimEnd('0').TrimEnd('.');
            if (value < 0) mantissa = "-" + mantissa;
            if (engineeringExponent == 0) return mantissa;

            const string superscripts = "⁰¹²³⁴⁵⁶⁷⁸⁹";
            string power = "";
            foreach (char c in engineeringExponent.ToString(CultureInfo.InvariantCulture))
                power += c == '-' ? '⁻' : superscripts[c - '0'];
            return mantissa + "×10" + power;
        }

        private static string[] FormatYTicks(double yMin, double yMax, int divisions)
        {
            var values = new double[divisions + 1];
            var labels = new string[divisions + 1];
            for (int i = 0; i <= divisions; i++)
                values[i] = yMax - (yMax - yMin) * i / divisions;

            // Increase precision only when neighbouring distinct ticks would
            // otherwise have the same label (e.g. a small ripple on a DC offset).
            for (int digits = 6; digits <= 17; digits++)
            {
                bool distinct = true;
                for (int i = 0; i < values.Length; i++)
                {
                    labels[i] = FormatGraphNumber(values[i], digits);
                    if (i > 0 && values[i] != values[i - 1] && labels[i] == labels[i - 1])
                        distinct = false;
                }
                if (distinct) break;
            }
            return labels;
        }
    }
}


