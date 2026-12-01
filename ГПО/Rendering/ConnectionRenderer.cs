using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using MathApp.Models;

namespace MathApp.Rendering
{
    public static class ConnectionRenderer
    {
        private static readonly Font _valueFont = new Font("Segoe UI", 9, FontStyle.Bold);
        private static readonly Pen _shadowPen = new Pen(Color.FromArgb(30, 0, 0, 0), 4);
        private static readonly Pen _connectionPen = new Pen(Color.Cyan, 3);
        private static readonly Pen _tempConnectionPen = new Pen(Color.OrangeRed, 2);

        /// <summary>
        /// Рисует соединение между двумя блоками
        /// </summary>
        public static void Draw(Graphics g, Connection conn, MathTool source, MathTool target)
        {
            if (source == null || target == null) return;

            Point start = GetOutputPoint(source, conn);
            Point end = GetInputPoint(target, conn);

            // Тень
            Point shadowStart = new Point(start.X + 2, start.Y + 2);
            Point shadowEnd = new Point(end.X + 2, end.Y + 2);

            _shadowPen.StartCap = LineCap.Round;
            _shadowPen.EndCap = LineCap.Round;
            var path = GetRoute(conn, source, target);
            var shadowPath = path.Select(p => new Point(p.X + 2, p.Y + 2)).ToArray();
            g.DrawLines(_shadowPen, shadowPath);

            // Основная линия
            _connectionPen.StartCap = LineCap.Round;
            _connectionPen.EndCap = LineCap.ArrowAnchor;
            g.DrawLines(_connectionPen, path);

            // Отображение значения
            if (conn.ComplexCurrentValue.HasValue)
                DrawValue(g, MathApp.Core.AntennaSignal.Display(conn.ComplexCurrentValue.Value), start, end);
            else if (conn.CurrentValue.HasValue)
                DrawValue(g, conn.CurrentValue.Value.ToString("F2"), start, end);
        }

        /// <summary>
        /// Рисует временное соединение при создании нового
        /// </summary>
        public static void DrawTemp(Graphics g, MathTool source, Point endPoint)
        {
            if (source == null) return;

            Point start = GetOutputPoint(source, null);
            _tempConnectionPen.DashStyle = DashStyle.Dash;
            _tempConnectionPen.StartCap = LineCap.Round;
            _tempConnectionPen.EndCap = LineCap.Round;

            var bendX = start.X + (endPoint.X - start.X) / 2;
            g.DrawLines(_tempConnectionPen, new [] {
                start, new Point(bendX, start.Y), new Point(bendX, endPoint.Y), endPoint
            });
        }

        /// <summary>
        /// Рисует все соединения для списка блоков
        /// </summary>
        public static void DrawAll(Graphics g, IEnumerable<Connection> connections,
                           IEnumerable<MathTool> tools)
        {
            foreach (var conn in connections)
            {
                var source = tools.FirstOrDefault(t => t.Id == conn.SourceToolId);
                var target = tools.FirstOrDefault(t => t.Id == conn.TargetToolId);

                if (source != null && target != null)
                {
                    Draw(g, conn, source, target);
                }
            }
        }

        public static Point[] GetRoute(Connection conn, MathTool source, MathTool target)
        {
            var start = GetOutputPoint(source, conn);
            var end = GetInputPoint(target, conn);
            int bendX = conn.BendX ?? (start.X + (end.X - start.X) / 2);
            return new[] {
                start,
                new Point(bendX, start.Y),
                new Point(bendX, end.Y),
                end
            };
        }

        private static void DrawValue(Graphics g, string valueText, Point start, Point end)
        {
            Point mid = new Point((start.X + end.X) / 2, (start.Y + end.Y) / 2 - 20);

            SizeF textSize = g.MeasureString(valueText, _valueFont);

            RectangleF textBg = new RectangleF(
                mid.X - textSize.Width / 2 - 3,
                mid.Y - 2,
                textSize.Width + 6,
                textSize.Height + 4
            );

            using (var bgBrush = new SolidBrush(Color.FromArgb(200, 30, 30, 35)))
            {
                g.FillRectangle(bgBrush, textBg);
            }

            g.DrawString(valueText, _valueFont, Brushes.Yellow,
                        mid.X - textSize.Width / 2, mid.Y);
        }

        private static Point GetInputPoint(MathTool tool, Connection conn)
        {
            if (tool.Type == ToolType.Operation && tool.Operation == MathOperation.Integrator)
            {
                return new Point(
                    tool.Flipped ? tool.Position.X + tool.Size.Width + 5 : tool.Position.X - 5,
                    tool.Position.Y + tool.Size.Height / 2);
            }
            if (tool.Type == ToolType.SubSystem && tool.SubSystemData != null)
            {
                int portIndex = conn.TargetPortIndex;

                // Для подсистемы при отзеркаливании входные порты справа
                if (tool.Flipped)
                {
                    return new Point(
                        tool.Position.X + tool.Size.Width + 5,
                        tool.Position.Y + 35 + (portIndex * 20)
                    );
                }
                else
                {
                    return new Point(
                        tool.Position.X - 5,
                        tool.Position.Y + 35 + (portIndex * 20)
                    );
                }
            }

            // Для остальных блоков
            if (tool.Type == ToolType.Chart || tool.Type == ToolType.Generator)
            {
                // При отзеркаливании вход справа
                if (tool.Flipped)
                {
                    return new Point(
                        tool.Position.X + tool.Size.Width + 5,
                        tool.Position.Y + tool.Size.Height / 2
                    );
                }
                else
                {
                    return new Point(
                        tool.Position.X - 5,
                        tool.Position.Y + tool.Size.Height / 2
                    );
                }
            }

            // Для Operation блоков
            int yOffset = tool.Type == ToolType.Operation
                ? (conn.TargetInput == InputType.A ? 20 : tool.Size.Height - 20)
                : tool.Size.Height / 2;

            if (tool.Flipped)
            {
                // При отзеркаливании входы справа
                return new Point(
                    tool.Position.X + tool.Size.Width + 5,
                    tool.Position.Y + yOffset
                );
            }
            else
            {
                return new Point(
                    tool.Position.X - 5,
                    tool.Position.Y + yOffset
                );
            }
        }

        private static Point GetOutputPoint(MathTool tool, Connection conn = null)
        {
            // Для подсистемы
            if (tool.Type == ToolType.SubSystem && tool.SubSystemData != null)
            {
                int outputCount = tool.SubSystemData.OutputPorts?.Count ?? 0;
                if (outputCount > 0 && conn != null)
                {
                    int portIndex = conn.SourcePortIndex;
                    int yOffset = 35 + portIndex * 20;

                    // При отзеркаливании выходные порты слева
                    if (tool.Flipped)
                    {
                        return new Point(
                            tool.Position.X - 5,
                            tool.Position.Y + yOffset
                        );
                    }
                    else
                    {
                        return new Point(
                            tool.Position.X + tool.Size.Width + 5,
                            tool.Position.Y + yOffset
                        );
                    }
                }

                // fallback
                if (tool.Flipped)
                {
                    return new Point(
                        tool.Position.X - 5,
                        tool.Position.Y + tool.Size.Height / 2
                    );
                }
                else
                {
                    return new Point(
                        tool.Position.X + tool.Size.Width + 5,
                        tool.Position.Y + tool.Size.Height / 2
                    );
                }
            }

            // Для обычных блоков
            if (tool.Flipped)
            {
                // При отзеркаливании выход слева
                return new Point(
                    tool.Position.X - 5,
                    tool.Position.Y + tool.Size.Height / 2
                );
            }
            else
            {
                return new Point(
                    tool.Position.X + tool.Size.Width + 5,
                    tool.Position.Y + tool.Size.Height / 2
                );
            }
        }
    }
}