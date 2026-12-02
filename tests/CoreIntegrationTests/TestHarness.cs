using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Numerics;
using MathApp.Core;
using MathApp.Helpers;
using MathApp.Models;

namespace CoreIntegrationTests
{
    internal static class TestHarness
    {
        private static int passed;
        private static int failed;
        private static readonly List<string> failures = new List<string>();

        private static void Main()
        {
            Run("FFT/IFFT: точность и валидация", TestFourier);
            Run("Генераторы сигналов", TestGenerators);
            Run("Инженерный парсер", TestEngineeringParser);
            Run("Валидация неизвестной единицы", TestUnknownEngineeringUnit);
            Run("Математические операции и состояния", TestMathOperations);
            Run("Валидация нулевого опорного напряжения АЦП", TestAdcReferenceVoltage);
            Run("Файловый блок и нелинейный фильтр", TestFileAndFilter);
            Run("Соединения, ветви и неподключённые блоки", TestConnectionsAndParallelChains);
            Run("Подсистема и обратная связь", TestSubsystemAndFeedback);
            Run("Комплексная антенная цепочка", TestAntennaSimulation);
            Run("Антенна внутри подсистемы", TestAntennaSubsystem);
            Run("Частотные характеристики и неверные входы", TestAntennaCharacteristicsAndInvalidInputs);
            Run("Нагрузочная проверка FFT и антенн", TestPerformanceAndRepeatedRuns);

            Console.WriteLine("RESULT: passed={0}; failed={1}", passed, failed);
            foreach (string failure in failures) Console.WriteLine("FAIL: " + failure);
            Environment.ExitCode = failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action action)
        {
            try
            {
                action();
                passed++;
                Console.WriteLine("PASS: " + name);
            }
            catch (Exception ex)
            {
                failed++;
                failures.Add(name + " :: " + ex.GetType().Name + " :: " + ex.Message);
                Console.WriteLine("FAIL: " + name + " :: " + ex);
            }
        }

        private static void TestFourier()
        {
            var impulse = new Complex[8]; impulse[0] = Complex.One;
            FourierTransform.FFT(impulse);
            for (int i = 0; i < impulse.Length; i++) Close(impulse[i], Complex.One, 1e-12, "FFT импульса");

            var values = new[]
            {
                new Complex(1.25, -2), new Complex(-1, 3), new Complex(0, 0.5), new Complex(4, -1),
                new Complex(2, 2), new Complex(-3, 0), new Complex(0.25, -0.75), new Complex(5, 1)
            };
            var original = (Complex[])values.Clone();
            FourierTransform.FFT(values); FourierTransform.IFFT(values);
            for (int i = 0; i < values.Length; i++) Close(values[i], original[i], 1e-11, "FFT/IFFT round-trip " + i);
            Equal(FourierTransform.NextPowerOfTwo(9), 16, "NextPowerOfTwo");
            True(FourierTransform.IsPowerOfTwo(1024) && !FourierTransform.IsPowerOfTwo(0) && !FourierTransform.IsPowerOfTwo(12), "IsPowerOfTwo");
            Throws<ArgumentException>(() => FourierTransform.FFT(new Complex[3]), "FFT не-степени-двойки");
            Throws<ArgumentOutOfRangeException>(() => FourierTransform.NextPowerOfTwo(0), "NextPowerOfTwo(0)");
        }

        private static void TestGenerators()
        {
            var t = new MathTool { Waveform = GeneratorWaveform.Sine, Amplitude = 2, Frequency = 10, Phase = 90, SignalDuration = 1 };
            Close(SignalGenerator.Calculate(t, 0, 1), 2, 1e-12, "синус с фазой");
            t.Delay = .1; Close(SignalGenerator.Calculate(t, .09, 1), 0, 0, "задержка");
            Close(SignalGenerator.Calculate(t, 1.0, 1), 0, 0, "обрезание длительности");

            t = new MathTool { Waveform = GeneratorWaveform.Constant, Amplitude = -3, SignalDuration = 0 };
            Close(SignalGenerator.Calculate(t, 100, .001), -3, 0, "константа вне окна");
            t = new MathTool { Waveform = GeneratorWaveform.Step, Amplitude = 5, SignalDuration = .4 };
            Close(SignalGenerator.Calculate(t, .2, 1), 5, 0, "ступень"); Close(SignalGenerator.Calculate(t, .4, 1), 0, 0, "граница ступени");
            t = new MathTool { Waveform = GeneratorWaveform.Trapezoid, Amplitude = 4, SignalDuration = 1, RiseTime = .2, FallTime = .3 };
            Close(SignalGenerator.Calculate(t, .1, 1), 2, 1e-12, "фронт трапеции"); Close(SignalGenerator.Calculate(t, .5, 1), 4, 1e-12, "полка трапеции"); Close(SignalGenerator.Calculate(t, .85, 1), 2, 1e-12, "спад трапеции");
            t = new MathTool { Waveform = GeneratorWaveform.Square, Amplitude = 6, SignalDuration = 1, RiseTime = .2, FallTime = .2 };
            Close(SignalGenerator.Calculate(t, .1, 1), 3, 1e-12, "фронт прямоугольника"); Close(SignalGenerator.Calculate(t, .4, 1), 6, 1e-12, "полка прямоугольника"); Close(SignalGenerator.Calculate(t, .6, 1), 3, 1e-12, "спад прямоугольника"); Close(SignalGenerator.Calculate(t, .8, 1), 0, 1e-12, "низ прямоугольника");
            t = new MathTool { Waveform = GeneratorWaveform.Sawtooth, Amplitude = 10, SignalDuration = 1, RiseTime = .4, FallTime = .4 };
            Close(SignalGenerator.Calculate(t, .2, 1), 5, 1e-12, "фронт треугольника"); Close(SignalGenerator.Calculate(t, .6, 1), 5, 1e-12, "спад треугольника");
            t.Frequency = 0; t.Waveform = GeneratorWaveform.Sine; Close(SignalGenerator.Calculate(t, .2, 1), 0, 0, "некорректная частота");
        }

        private static void TestEngineeringParser()
        {
            double value;
            True(EngineeringParser.TryParse("500 ms", out value), "ms распознан"); Close(value, .5, 1e-12, "500 ms");
            True(EngineeringParser.TryParse("2.5 kHz", out value), "kHz распознан"); Close(value, 2500, 1e-12, "2.5 kHz");
            True(EngineeringParser.TryParse("100 µs", out value), "µs распознан"); Close(value, 100e-6, 1e-16, "100 µs");
            True(EngineeringParser.TryParse("-1.2e3", out value), "экспонента распознана"); Close(value, -1200, 1e-12, "-1.2e3");
            True(!EngineeringParser.TryParse("NaN", out value) && !EngineeringParser.TryParse("--10", out value), "нечисловые значения отклонены");
            string formatted = EngineeringParser.ToEngineeringString(.0005, "s");
            True(formatted.EndsWith(" us") && formatted.StartsWith("500"), "формат времени");
        }

        private static void TestUnknownEngineeringUnit()
        {
            double value;
            True(!EngineeringParser.TryParse("10 QHz", out value), "неизвестная единица QHz должна отклоняться");
        }

        private static void TestMathOperations()
        {
            var e = new CalculationEngine { TimeStep = .1, SimulationDuration = 2 };
            var tool = new MathTool();
            Close(e.Calculate(MathOperation.Addition, 3, 4, tool), 7, 0, "сложение");
            Close(e.Calculate(MathOperation.Subtraction, 3, 4, tool), -1, 0, "вычитание");
            Close(e.Calculate(MathOperation.Multiplication, 3, 4, tool), 12, 0, "умножение");
            Close(e.Calculate(MathOperation.Division, 12, 4, tool), 3, 0, "деление");
            Close(e.Calculate(MathOperation.Division, 12, 0, tool), 0, 0, "деление на ноль");
            tool = new MathTool();
            Close(e.Calculate(MathOperation.Integrator, 1, 0, tool), .05, 1e-12, "интегратор 1");
            Close(e.Calculate(MathOperation.Integrator, 1, 0, tool), .15, 1e-12, "интегратор 2");
            tool = new MathTool();
            Close(e.Calculate(MathOperation.Differentiator, 0, 0, tool), 0, 0, "дифференциатор старт");
            Close(e.Calculate(MathOperation.Differentiator, .5, 0, tool), 5, 1e-12, "дифференциатор");
            tool = new MathTool { InterpolationPoints = new List<PointF> { new PointF(10, 100), new PointF(0, 0) } };
            Close(e.Calculate(MathOperation.Interpolator, 2.5, 0, tool), 25, 1e-10, "интерполятор");
            tool = new MathTool { Type = ToolType.ADC, BitResolution = 3, ReferenceVoltage = 1 };
            Close(e.ProcessSpecialTool(tool, .6), 4.0 / 7.0, 1e-12, "АЦП");
            tool = new MathTool { Type = ToolType.Amplifier, Gain = -2.5 }; Close(e.ProcessSpecialTool(tool, 2), -5, 1e-12, "усилитель");
            tool = new MathTool { Type = ToolType.Antenna, EffectiveArea = .2 }; Close(e.ProcessSpecialTool(tool, 5), 10, 1e-12, "обычная антенна");
            tool = new MathTool { Type = ToolType.Object, TimeConstant = 1, LastResult = 0 }; Close(e.ProcessSpecialTool(tool, 10), 1, 1e-12, "объект первого порядка");
            tool = new MathTool { Type = ToolType.Channel, Distance = 1000, Attenuation = .01 };
            double channel = e.ProcessSpecialTool(tool, 10); double expected = 10 * Math.Exp(-.01);
            True(channel >= expected - .025 && channel <= expected + .025, "канал: затухание и ограниченный шум");
        }

        private static void TestAdcReferenceVoltage()
        {
            var e = new CalculationEngine();
            var adc = new MathTool { Type = ToolType.ADC, BitResolution = 12, ReferenceVoltage = 0 };
            Throws<InvalidOperationException>(() => e.ProcessSpecialTool(adc, 1), "АЦП обязан отвергнуть нулевое опорное напряжение");
        }

        private static void TestFileAndFilter()
        {
            var e = new CalculationEngine { TimeStep = .1, CurrentTime = 0 };
            var file = new MathTool { IsReading = true, SignalDuration = .2, FileData = new List<double> { 7, 8 } };
            Close(e.Calculate(MathOperation.FileIO, 0, 0, file), 7, 0, "файл: первый отсчёт");
            Close(e.Calculate(MathOperation.FileIO, 0, 0, file), 8, 0, "файл: второй отсчёт");
            e.CurrentTime = .2; Close(e.Calculate(MathOperation.FileIO, 0, 0, file), 0, 0, "файл: конец длительности");
            file = new MathTool { IsReading = false }; Close(e.Calculate(MathOperation.FileIO, -4, 0, file), -4, 0, "файл: запись"); Equal(file.FileData.Count, 1, "файл: сохранён отсчёт");
            var filter = new MathTool
            {
                FilterKVH = new List<FilterPoint> { new FilterPoint(-1, -1), new FilterPoint(1, 1) },
                FilterVAH = new List<FilterPoint> { new FilterPoint(-1, -1), new FilterPoint(1, 1) }
            };
            Close(e.ProcessNonlinearFirstOrderFilter(filter, 1), .05, 1e-12, "нелинейный фильтр");
            Throws<InvalidOperationException>(() => e.ProcessNonlinearFirstOrderFilter(new MathTool(), 1), "фильтр без характеристик");
            filter.FilterKVH = new List<FilterPoint> { new FilterPoint(0, 0), new FilterPoint(0, 1) };
            Throws<InvalidOperationException>(() => e.ProcessNonlinearFirstOrderFilter(filter, 1), "фильтр с повтором X");
        }

        private static void TestConnectionsAndParallelChains()
        {
            var connections = new List<Connection>(); var manager = new ConnectionManager(connections);
            var a = Guid.NewGuid(); var b = Guid.NewGuid(); var c = Guid.NewGuid();
            True(!manager.CreateConnection(new ConnectionPoint(a, ConnectionPointType.Input), new ConnectionPoint(b, ConnectionPointType.Input)), "запрещено input-input");
            True(manager.CreateConnection(new ConnectionPoint(a, ConnectionPointType.Output), new ConnectionPoint(b, ConnectionPointType.Input, InputType.A)), "соединение A");
            True(manager.CreateConnection(new ConnectionPoint(c, ConnectionPointType.Output), new ConnectionPoint(b, ConnectionPointType.Input, InputType.A)), "замена соединения A");
            Equal(connections.Count, 1, "вход A имеет одного источника"); Equal(connections[0].SourceToolId, c, "источник заменён");

            var g1 = Tool(ToolType.Generator, 0); g1.Waveform = GeneratorWaveform.Constant; g1.Amplitude = 2;
            var amp = Tool(ToolType.Amplifier, 50); amp.Gain = 3;
            var g2 = Tool(ToolType.Generator, 10); g2.Waveform = GeneratorWaveform.Constant; g2.Amplitude = 4;
            var plus = Tool(ToolType.Operation, 100); plus.Operation = MathOperation.Addition;
            var orphan = Tool(ToolType.Operation, 200); orphan.Operation = MathOperation.Multiplication; orphan.CustomValueA = 11; orphan.CustomValueB = 2;
            var cs = new List<Connection>
            {
                Wire(g1, amp), Wire(amp, plus, InputType.A), Wire(g2, plus, InputType.B)
            };
            var results = new CalculationEngine().CalculateAll(new List<MathTool> { orphan, plus, amp, g2, g1 }, cs);
            Close(results[amp.Id], 6, 0, "ветка усилителя"); Close(results[plus.Id], 10, 0, "параллельная ветка"); Close(results[orphan.Id], 22, 0, "неподключённый блок рассчитывается из параметров");
            True(cs.All(x => x.CurrentValue.HasValue), "провода завершённой цепочки обновлены");
        }

        private static void TestSubsystemAndFeedback()
        {
            var inputPort = new SubSystemPort { Name = "in", Index = 0 };
            var outputPort = new SubSystemPort { Name = "out", Index = 0 };
            var innerAmp = Tool(ToolType.Amplifier, 10); innerAmp.Gain = 4;
            var data = new SubSystemData
            {
                InputPorts = new List<SubSystemPort> { inputPort },
                OutputPorts = new List<SubSystemPort> { outputPort },
                InternalTools = new List<MathTool> { innerAmp },
                InternalConnections = new List<Connection>
                {
                    new Connection { SourceToolId = inputPort.Id, TargetToolId = innerAmp.Id },
                    new Connection { SourceToolId = innerAmp.Id, TargetToolId = outputPort.Id }
                }
            };
            var g = Tool(ToolType.Generator, 0); g.Waveform = GeneratorWaveform.Constant; g.Amplitude = 3;
            var sub = Tool(ToolType.SubSystem, 50); sub.SubSystemData = data;
            var sink = Tool(ToolType.Amplifier, 100); sink.Gain = 2;
            var wires = new List<Connection>
            {
                new Connection { SourceToolId = g.Id, TargetToolId = sub.Id, TargetPortIndex = 0 },
                new Connection { SourceToolId = sub.Id, SourcePortIndex = 0, TargetToolId = sink.Id }
            };
            var values = new CalculationEngine().CalculateAll(new List<MathTool> { sink, sub, g }, wires);
            Close(values[sub.Id], 12, 1e-12, "выход подсистемы"); Close(values[sink.Id], 24, 1e-12, "цепь после подсистемы");

            var one = Tool(ToolType.Generator, 0); one.Waveform = GeneratorWaveform.Constant; one.Amplitude = 1;
            var delay = Tool(ToolType.FeedbackDelay, 20);
            var sum = Tool(ToolType.Operation, 40); sum.Operation = MathOperation.Addition;
            wires = new List<Connection> { Wire(one, sum, InputType.A), Wire(delay, sum, InputType.B), Wire(sum, delay) };
            var engine = new CalculationEngine(); values = engine.CalculateAll(new List<MathTool> { one, delay, sum }, wires);
            Close(values[sum.Id], 1, 0, "обратная связь: первый отсчёт");
            values = engine.CalculateAll(new List<MathTool> { one, delay, sum }, wires);
            Close(values[sum.Id], 2, 0, "обратная связь: второй отсчёт");
        }

        private static void TestAntennaSimulation()
        {
            const int count = 64; const double dt = .001;
            var e = new CalculationEngine { TimeStep = dt, SimulationDuration = count * dt };
            var source = Tool(ToolType.Generator, 0); source.Waveform = GeneratorWaveform.Sine; source.Amplitude = 1; source.Frequency = 62.5; source.Phase = 90; source.SignalDuration = count * dt;
            var tx = Tool(ToolType.TransmittingAntenna, 30); tx.AntennaResistance = 60;
            var rx = Tool(ToolType.ReceivingAntenna, 60); rx.AntennaResistance = 60;
            var chart = Tool(ToolType.Chart, 90);
            var orphanAntenna = Tool(ToolType.TransmittingAntenna, 10); orphanAntenna.AntennaResistance = 0;
            var wires = new List<Connection> { Wire(source, tx), Wire(tx, rx), Wire(rx, chart) };
            AntennaSimulation.Run(e, new List<MathTool> { source, orphanAntenna, tx, rx, chart }, wires, count);
            Equal(chart.ComplexHistory.Count, count, "комплексная история графика"); Equal(chart.ValueHistory.Count, count, "проекция графика");
            True(chart.ComplexHistory.All(x => !double.IsNaN(x.Real) && !double.IsNaN(x.Imaginary)), "антенная цепь конечна");
            True(wires.All(w => w.ComplexCurrentValue.HasValue), "комплексные значения соединений");
            Close(tx.ComplexLastResult.Value.Imaginary, 0, 1e-10, "передатчик сохраняет реальный временной сигнал");
            True(chart.ValueHistory.Any(x => Math.Abs(x) > 1e-6), "приёмник выдаёт ненулевой сигнал");
        }

        private static void TestAntennaSubsystem()
        {
            const int count = 32; const double dt = .001;
            var e = new CalculationEngine { TimeStep = dt, SimulationDuration = count * dt };
            var input = new SubSystemPort { Index = 0, Name = "Вход" };
            var output = new SubSystemPort { Index = 0, Name = "Выход" };
            var tx = Tool(ToolType.TransmittingAntenna, 20); tx.AntennaResistance = 60;
            var data = new SubSystemData
            {
                InputPorts = new List<SubSystemPort> { input }, OutputPorts = new List<SubSystemPort> { output },
                InternalTools = new List<MathTool> { tx },
                InternalConnections = new List<Connection>
                {
                    new Connection { SourceToolId = input.Id, TargetToolId = tx.Id },
                    new Connection { SourceToolId = tx.Id, TargetToolId = output.Id }
                }
            };
            var g = Tool(ToolType.Generator, 0); g.Waveform = GeneratorWaveform.Sine; g.Frequency = 62.5; g.Amplitude = 1; g.SignalDuration = count * dt;
            var sub = Tool(ToolType.SubSystem, 40); sub.SubSystemData = data;
            var chart = Tool(ToolType.Chart, 80);
            var wires = new List<Connection>
            {
                new Connection { SourceToolId = g.Id, TargetToolId = sub.Id, TargetPortIndex = 0 },
                new Connection { SourceToolId = sub.Id, SourcePortIndex = 0, TargetToolId = chart.Id }
            };
            AntennaSimulation.Run(e, new List<MathTool> { g, sub, chart }, wires, count);
            Equal(chart.ComplexHistory.Count, count, "график за подсистемой содержит все отсчёты");
            True(sub.ComplexOutputPortResults.ContainsKey(0), "подсистема сохранила комплексный выход");
            True(wires[1].ComplexCurrentValue.HasValue, "внешний провод подсистемы получил комплексное значение");
        }

        private static void TestAntennaCharacteristicsAndInvalidInputs()
        {
            string path = Path.Combine(Path.GetTempPath(), "gpo_characteristic_" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                File.WriteAllText(path, "f_Hz;Re;Im\n0;1;0\n100;0;1\n500;1;0\n");
                var h = AntennaCharacteristic.Load(path); h.Validate(400);
                Close(h.GetFunc(1, 8, 100), new Complex(0, 1), 1e-12, "Характеристика на +f");
                Close(h.GetFunc(7, 8, 100), new Complex(0, -1), 1e-12, "сопряжённая симметрия -f");
                Throws<InvalidOperationException>(() => h.Validate(600), "недостаточная полоса характеристики");
                File.WriteAllText(path, "0;1;0\n10;1;0\n10;1;0\n");
                Throws<FormatException>(() => AntennaCharacteristic.Load(path), "дублированная частота");
            }
            finally { if (File.Exists(path)) File.Delete(path); }
            var tx = new MathTool { AntennaResistance = 0 };
            Throws<InvalidOperationException>(() => TransmittingAntenna.Process(tx, new[] { Complex.One, Complex.Zero }, .1, null, out _), "нулевое сопротивление антенны");
            var e = new CalculationEngine { TimeStep = 0 };
            Throws<InvalidOperationException>(() => AntennaSimulation.Run(e, new List<MathTool>(), new List<Connection>(), 1), "некорректный пакетный расчёт");
            e = new CalculationEngine { TimeStep = .001, SimulationDuration = 5000 };
            var source = Tool(ToolType.Generator, 0); source.Waveform = GeneratorWaveform.Constant; source.Amplitude = 1;
            var largeTx = Tool(ToolType.TransmittingAntenna, 10); largeTx.AntennaResistance = 60;
            Throws<InvalidOperationException>(() => AntennaSimulation.Run(e, new List<MathTool> { source, largeTx }, new List<Connection> { Wire(source, largeTx) }, 5000000), "защита от слишком большого антеннного расчёта");
        }

        private static void TestPerformanceAndRepeatedRuns()
        {
            const int n = 1 << 16;
            var signal = new Complex[n]; for (int i = 0; i < n; i++) signal[i] = new Complex(Math.Sin(2 * Math.PI * i / 127), 0);
            var watch = Stopwatch.StartNew(); FourierTransform.FFT(signal); FourierTransform.IFFT(signal); watch.Stop();
            True(watch.ElapsedMilliseconds < 10000, "FFT 65536 отсчётов завершён за 10 секунд");
            long before = GC.GetTotalMemory(true);
            for (int k = 0; k < 12; k++)
            {
                var e = new CalculationEngine { TimeStep = .001, SimulationDuration = .032 };
                var g = Tool(ToolType.Generator, 0); g.Waveform = GeneratorWaveform.Sine; g.Frequency = 31.25; g.SignalDuration = .032;
                var tx = Tool(ToolType.TransmittingAntenna, 10); tx.AntennaResistance = 60;
                var graph = Tool(ToolType.Chart, 20);
                AntennaSimulation.Run(e, new List<MathTool> { g, tx, graph }, new List<Connection> { Wire(g, tx), Wire(tx, graph) }, 32);
                Equal(graph.ComplexHistory.Count, 32, "серия " + k);
            }
            long after = GC.GetTotalMemory(true);
            Console.WriteLine("METRIC: FFT_65536_ms={0}; managed_memory_delta_bytes={1}", watch.ElapsedMilliseconds, after - before);
            True(after - before < 16L * 1024 * 1024, "память после повторов ограничена");
        }

        private static MathTool Tool(ToolType type, int x)
        { return new MathTool { Type = type, Name = type.ToString(), Position = new Point(x, 0), Size = new Size(80, 40) }; }

        private static Connection Wire(MathTool source, MathTool target, InputType targetInput = InputType.A)
        { return new Connection { SourceToolId = source.Id, TargetToolId = target.Id, TargetInput = targetInput }; }

        private static void True(bool condition, string name) { if (!condition) throw new Exception("Проверка не пройдена: " + name); }
        private static void Equal<T>(T actual, T expected, string name) { if (!EqualityComparer<T>.Default.Equals(actual, expected)) throw new Exception(name + ": ожидалось " + expected + ", получено " + actual); }
        private static void Close(double actual, double expected, double eps, string name) { if (double.IsNaN(actual) || Math.Abs(actual - expected) > eps) throw new Exception(name + ": ожидалось " + expected + ", получено " + actual); }
        private static void Close(Complex actual, Complex expected, double eps, string name) { if (Complex.Abs(actual - expected) > eps) throw new Exception(name + ": ожидалось " + expected + ", получено " + actual); }
        private static void Throws<T>(Action action, string name) where T : Exception { try { action(); } catch (T) { return; } throw new Exception(name + ": ожидаемое исключение " + typeof(T).Name + " не возникло"); }
    }
}
