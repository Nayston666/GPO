using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using MathApp;
using MathApp.Models;
using MathApp.Rendering;
using MathApp.UI;

namespace UiSmokeTests
{
    internal static class UiSmokeTests
    {
        private static int failed;

        [STAThread]
        private static void Main()
        {
            Run("Добавление, соединение, удаление и отрисовка блоков", TestCanvasHandlers);
            Run("Окна графиков, интерполяция и ресемплинг", TestGraphForm);
            Run("Объединение рассчитанных графиков", TestCombinedGraph);
            Run("Повторное открытие и закрытие графиков", TestGraphWindowLifecycle);
            Console.WriteLine("RESULT: failed=" + failed);
            Environment.ExitCode = failed == 0 ? 0 : 1;
        }

        private static void Run(string title, Action test)
        {
            try { test(); Console.WriteLine("PASS: " + title); }
            catch (Exception ex) { failed++; Console.WriteLine("FAIL: " + title + " :: " + ex); }
        }

        private static void TestCanvasHandlers()
        {
            Application.EnableVisualStyles();
            using (var form = new Form1())
            {
                form.Show();
                Application.DoEvents();
                Panel canvas = Get<Panel>(form, "workArea");
                Invoke(form, "WorkArea_DragDrop", canvas, Drop("Генератор синусоиды", canvas, 40, 40));
                Invoke(form, "WorkArea_DragDrop", canvas, Drop("График", canvas, 320, 40));
                Invoke(form, "WorkArea_DragDrop", canvas, Drop("Постоянный сигнал", canvas, 40, 200));
                var tools = Get<List<MathTool>>(form, "whiteboardTools");
                Equal(tools.Count, 3, "создано три блока через обработчик DragDrop");
                True(tools.Exists(t => t.Type == ToolType.Generator && t.Waveform == GeneratorWaveform.Sine), "создана синусоида");
                True(tools.Exists(t => t.Type == ToolType.Chart), "создан график");
                True(tools.Exists(t => t.Type == ToolType.Generator && t.Waveform == GeneratorWaveform.Constant), "создана константа");

                MathTool source = tools.Find(t => t.Type == ToolType.Generator && t.Waveform == GeneratorWaveform.Sine);
                MathTool chart = tools.Find(t => t.Type == ToolType.Chart);
                source.Position = new Point(40, 40); chart.Position = new Point(320, 40);
                var renderer = Get<BlockRenderer>(form, "blockRenderer");
                Point outPoint = renderer.GetOutputPoint(source);
                Point inPoint = renderer.GetInputPoint(chart, InputType.A);
                Invoke(form, "WorkArea_MouseDown", canvas, Mouse(MouseButtons.Left, outPoint));
                Invoke(form, "WorkArea_MouseDown", canvas, Mouse(MouseButtons.Left, inPoint));
                var connections = Get<List<Connection>>(form, "connections");
                Equal(connections.Count, 1, "соединение создано обработчиком мыши");
                Equal(connections[0].SourceToolId, source.Id, "правильный источник соединения");
                Equal(connections[0].TargetToolId, chart.Id, "правильный приёмник соединения");

                using (var bitmap = new Bitmap(Math.Max(1, canvas.Width), Math.Max(1, canvas.Height)))
                    canvas.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));

                Set(form, "contextMenuTool", source);
                Invoke(form, "DeleteTool_Click", null, EventArgs.Empty);
                Equal(tools.Count, 2, "блок удалён обработчиком контекстного меню");
                Equal(connections.Count, 0, "связи удалённого блока очищены");
                form.Close();
            }
        }

        private static void TestGraphForm()
        {
            using (var graph = new GraphForm("Тестовый график"))
            {
                graph.SetSignal(new List<double> { 0, 10, 20 }, 0.5, 1.5);
                Equal(graph.TimeValues.Count, 3, "переданы координаты времени");
                Close(graph.GetValueAt(0.25), 5, 1e-12, "линейная интерполяция графика");
                graph.ResampleWithInterpolation(0.25);
                Equal(graph.Values.Count, 5, "ресемплинг графика");
                bool thrown = false;
                try { graph.SetSignal(new List<double> { 1, 2 }, 0); }
                catch (ArgumentOutOfRangeException) { thrown = true; }
                True(thrown, "график отвергает нулевой шаг");
            }
        }

        private static void TestCombinedGraph()
        {
            using (var form = new Form1())
            {
                form.Show(); Application.DoEvents();
                var tools = Get<List<MathTool>>(form, "whiteboardTools");
                var first = new MathTool { Id = Guid.NewGuid(), Type = ToolType.Chart, Name = "График A", BlockId = 1, ValueHistory = new List<double> { 1, 2, 3 } };
                var second = new MathTool { Id = Guid.NewGuid(), Type = ToolType.Chart, Name = "График B", BlockId = 2, ValueHistory = new List<double> { 3, 2, 1 } };
                var combined = new MathTool { Id = Guid.NewGuid(), Type = ToolType.CombinedChart, Name = "Сводный", BlockId = 3, CombinedChartIds = new List<Guid> { first.Id, second.Id } };
                tools.Add(first); tools.Add(second); tools.Add(combined);
                Invoke(form, "ShowCombinedChart", combined, false);
                var windows = Get<Dictionary<Guid, GraphForm>>(form, "graphWindows");
                True(windows.ContainsKey(combined.Id), "окно объединённого графика создано");
                Equal(windows[combined.Id].Values.Count, 3, "данные объединённого графика переданы");
                windows[combined.Id].Close(); form.Close();
            }
        }

        private static void TestGraphWindowLifecycle()
        {
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            int before = Process.GetCurrentProcess().HandleCount;
            for (int i = 0; i < 30; i++)
            {
                using (var graph = new GraphForm("Цикл " + i))
                {
                    graph.Show();
                    graph.SetSignal(new List<double> { 0, 1, 0, -1 }, .001, .004);
                    Application.DoEvents();
                    graph.Close();
                    Application.DoEvents();
                }
            }
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            int after = Process.GetCurrentProcess().HandleCount;
            Console.WriteLine("METRIC: graph_handle_delta=" + (after - before));
            Equal(GraphForm.GetOpenWindows().Count, 0, "реестр открытых графиков очищен");
            True(after - before < 16, "число Win32-дескрипторов не растёт при повторном закрытии графиков");
        }


        private static DragEventArgs Drop(string name, Control canvas, int x, int y)
        {
            Point screen = canvas.PointToScreen(new Point(x, y));
            return new DragEventArgs(new DataObject("ToolType", name), 0, screen.X, screen.Y,
                DragDropEffects.Copy, DragDropEffects.Copy);
        }

        private static MouseEventArgs Mouse(MouseButtons button, Point point)
        { return new MouseEventArgs(button, 1, point.X, point.Y, 0); }

        private static T Get<T>(object obj, string field)
        { return (T)obj.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(obj); }
        private static void Set(object obj, string field, object value)
        { obj.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(obj, value); }
        private static object Invoke(object obj, string method, params object[] args)
        { return obj.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(obj, args); }
        private static void Equal<T>(T actual, T expected, string message)
        { if (!EqualityComparer<T>.Default.Equals(actual, expected)) throw new Exception(message + ": ожидалось " + expected + ", получено " + actual); }
        private static void True(bool value, string message) { if (!value) throw new Exception(message); }
        private static void Close(double actual, double expected, double eps, string message)
        { if (Math.Abs(actual - expected) > eps) throw new Exception(message + ": ожидалось " + expected + ", получено " + actual); }
    }
}
