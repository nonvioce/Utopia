using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using DataEditor.Core.Blueprint;

namespace DataEditor.App.Controls
{
    /// <summary>城镇蓝图网格画布：建筑矩形、NPC 点、选中/拖动/缩放。</summary>
    public sealed class BlueprintCanvas : Control
    {
        private static readonly Color[] Palette =
        {
            Color.FromRgb(196, 164, 132), Color.FromRgb(150, 150, 150),
            Color.FromRgb(120, 170, 220), Color.FromRgb(160, 200, 130),
            Color.FromRgb(230, 190, 120), Color.FromRgb(210, 130, 130),
            Color.FromRgb(180, 150, 210), Color.FromRgb(140, 200, 190),
        };

        private enum DragMode { None, Move, Resize }

        private DragMode _dragMode;
        private BlueprintBuilding? _dragBuilding;
        private BlueprintNpc? _dragNpc;
        private int _dragStartX;
        private int _dragStartY;
        private int _originalX;
        private int _originalY;
        private int _originalW;
        private int _originalH;
        private bool _mutationNotified;
        private bool _dragging;
        private Layout? _frozenLayout;

        public BlueprintCanvas()
        {
            ClipToBounds = true;
            Focusable = true;
        }

        public BlueprintModel? Model { get; set; }
        public BlueprintBuilding? SelectedBuilding { get; private set; }
        public BlueprintNpc? SelectedNpc { get; private set; }
        public int SelectedBlockId { get; set; } = 5;

        public event EventHandler? BeforeMutation;
        public event EventHandler? SelectionChanged;

        public override void Render(DrawingContext context)
        {
            base.Render(context);
            context.FillRectangle(Brushes.White, new Rect(Bounds.Size));
            if (Model == null)
                return;
            // 拖拽期间渲染与命中测试必须共用按下时冻结的坐标系,否则模型变化会让图形跳离光标。
            Layout layout = _frozenLayout ?? ComputeLayout();
            DrawGrid(context, layout);
            DrawCenter(context, layout);
            DrawBuildings(context, layout);
            DrawNpcs(context, layout);
        }

        private readonly struct Layout
        {
            public Layout(double cell, double ox, double oy, int minX, int minY, int maxX, int maxY)
            {
                Cell = cell; Ox = ox; Oy = oy; MinX = minX; MinY = minY; MaxX = maxX; MaxY = maxY;
            }

            public double Cell { get; }
            public double Ox { get; }
            public double Oy { get; }
            public int MinX { get; }
            public int MinY { get; }
            public int MaxX { get; }
            public int MaxY { get; }
        }

        private Layout ComputeLayout()
        {
            int minX = 0, minY = 0, maxX = 0, maxY = 0;
            if (Model != null)
            {
                foreach (BlueprintBuilding b in Model.Buildings)
                {
                    minX = Math.Min(minX, b.X);
                    minY = Math.Min(minY, b.Y);
                    maxX = Math.Max(maxX, b.X + b.W);
                    maxY = Math.Max(maxY, b.Y + b.H);
                }
                foreach (BlueprintNpc npc in Model.Npcs)
                {
                    minX = Math.Min(minX, npc.Dx);
                    minY = Math.Min(minY, npc.Dy);
                    maxX = Math.Max(maxX, npc.Dx + 1);
                    maxY = Math.Max(maxY, npc.Dy + 1);
                }
            }
            int spanX = Math.Max(4, maxX - minX + 2);
            int spanY = Math.Max(4, maxY - minY + 2);
            double cell = Math.Min(Bounds.Width / spanX, Bounds.Height / spanY);
            cell = Math.Clamp(cell, 5, 28);
            double ox = (Bounds.Width - spanX * cell) / 2 - minX * cell;
            double oy = (Bounds.Height - spanY * cell) / 2 - minY * cell;
            return new Layout(cell, ox, oy, minX - 1, minY - 1, maxX + 1, maxY + 1);
        }

        private void DrawGrid(DrawingContext ctx, Layout layout)
        {
            var pen = new Pen(new SolidColorBrush(Color.FromRgb(235, 235, 235)), 1);
            int c0 = (int)Math.Floor((0 - layout.Ox) / layout.Cell);
            int r0 = (int)Math.Floor((0 - layout.Oy) / layout.Cell);
            int c1 = (int)Math.Ceiling((Bounds.Width - layout.Ox) / layout.Cell);
            int r1 = (int)Math.Ceiling((Bounds.Height - layout.Oy) / layout.Cell);
            for (int c = c0; c <= c1; c++)
            {
                double x = layout.Ox + c * layout.Cell;
                ctx.DrawLine(pen, new Point(x, 0), new Point(x, Bounds.Height));
            }
            for (int r = r0; r <= r1; r++)
            {
                double y = layout.Oy + r * layout.Cell;
                ctx.DrawLine(pen, new Point(0, y), new Point(Bounds.Width, y));
            }
        }

        private static void DrawCenter(DrawingContext ctx, Layout layout)
        {
            double cx = layout.Ox;
            double cy = layout.Oy;
            var pen = new Pen(Brushes.OrangeRed, 2);
            ctx.DrawLine(pen, new Point(cx - 6, cy), new Point(cx + 6, cy));
            ctx.DrawLine(pen, new Point(cx, cy - 6), new Point(cx, cy + 6));
        }

        private void DrawBuildings(DrawingContext ctx, Layout layout)
        {
            if (Model == null)
                return;
            foreach (BlueprintBuilding b in Model.Buildings)
            {
                Rect rect = new Rect(layout.Ox + b.X * layout.Cell, layout.Oy + b.Y * layout.Cell,
                    b.W * layout.Cell, b.H * layout.Cell);
                Color color = Palette[(int)((uint)b.Block % (uint)Palette.Length)];
                ctx.FillRectangle(new SolidColorBrush(color) { Opacity = 0.55 }, rect);
                bool selected = ReferenceEquals(b, SelectedBuilding);
                ctx.DrawRectangle(null, new Pen(selected ? Brushes.Red : Brushes.DimGray, selected ? 2 : 1), rect);
                if (b.W * layout.Cell >= 22 && b.H * layout.Cell >= 14)
                {
                    var text = new FormattedText("#" + b.Block, CultureInfo.CurrentCulture,
                        FlowDirection.LeftToRight, new Typeface("Consolas"), 10, Brushes.Black);
                    ctx.DrawText(text, new Point(rect.X + 2, rect.Y + 1));
                }
            }
        }

        private void DrawNpcs(DrawingContext ctx, Layout layout)
        {
            if (Model == null)
                return;
            foreach (BlueprintNpc npc in Model.Npcs)
            {
                double cx = layout.Ox + (npc.Dx + 0.5) * layout.Cell;
                double cy = layout.Oy + (npc.Dy + 0.5) * layout.Cell;
                double r = Math.Max(3, layout.Cell * 0.3);
                bool selected = ReferenceEquals(npc, SelectedNpc);
                ctx.DrawEllipse(selected ? Brushes.Red : Brushes.SteelBlue, new Pen(Brushes.Black, 1),
                    new Point(cx, cy), r, r);
            }
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (Model == null)
                return;
            Point point = e.GetPosition(this);
            _frozenLayout = ComputeLayout();
            (int x, int y) = CellAt(point);
            BlueprintNpc? npc = Model.HitNpc(x, y);
            if (npc != null)
            {
                SelectedNpc = npc;
                SelectedBuilding = null;
                _dragNpc = npc;
                _dragBuilding = null;
                _dragMode = DragMode.Move;
                _dragStartX = x;
                _dragStartY = y;
                _originalX = npc.Dx;
                _originalY = npc.Dy;
                _dragging = true;
                _mutationNotified = false;
                e.Pointer.Capture(this);
                SelectionChanged?.Invoke(this, EventArgs.Empty);
                InvalidateVisual();
                return;
            }
            BlueprintBuilding? building = Model.HitBuilding(x, y);
            if (building != null)
            {
                SelectedBuilding = building;
                SelectedNpc = null;
                bool resize = (building.W > 1 || building.H > 1) &&
                              x == building.X + building.W - 1 && y == building.Y + building.H - 1;
                _dragBuilding = building;
                _dragNpc = null;
                _dragMode = resize ? DragMode.Resize : DragMode.Move;
                _dragStartX = x;
                _dragStartY = y;
                _originalX = building.X;
                _originalY = building.Y;
                _originalW = building.W;
                _originalH = building.H;
                _dragging = true;
                _mutationNotified = false;
                e.Pointer.Capture(this);
                SelectionChanged?.Invoke(this, EventArgs.Empty);
                InvalidateVisual();
                return;
            }
            SelectedBuilding = null;
            SelectedNpc = null;
            SelectionChanged?.Invoke(this, EventArgs.Empty);
            InvalidateVisual();
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (!_dragging || Model == null)
                return;
            Point point = e.GetPosition(this);
            (int x, int y) = CellAt(point);
            int dx = x - _dragStartX;
            int dy = y - _dragStartY;
            if (dx == 0 && dy == 0)
                return;
            if (!_mutationNotified)
            {
                BeforeMutation?.Invoke(this, EventArgs.Empty);
                _mutationNotified = true;
            }
            if (_dragBuilding != null)
            {
                if (_dragMode == DragMode.Resize)
                {
                    _dragBuilding.W = Math.Max(1, _originalW + dx);
                    _dragBuilding.H = Math.Max(1, _originalH + dy);
                }
                else
                {
                    _dragBuilding.X = _originalX + dx;
                    _dragBuilding.Y = _originalY + dy;
                }
            }
            else if (_dragNpc != null)
            {
                _dragNpc.Dx = _originalX + dx;
                _dragNpc.Dy = _originalY + dy;
            }
            InvalidateVisual();
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            _dragging = false;
            _dragMode = DragMode.None;
            _frozenLayout = null;
            e.Pointer.Capture(null);
        }

        private (int X, int Y) CellAt(Point point)
        {
            Layout layout = _frozenLayout ?? ComputeLayout();
            int x = (int)Math.Floor((point.X - layout.Ox) / layout.Cell);
            int y = (int)Math.Floor((point.Y - layout.Oy) / layout.Cell);
            return (x, y);
        }

        public void AddBuilding(int block, int x, int y)
        {
            if (Model == null)
                return;
            BeforeMutation?.Invoke(this, EventArgs.Empty);
            Model.AddBuilding(block, x, y, 1, 1);
            SelectedBuilding = Model.Buildings[^1];
            SelectedNpc = null;
            SelectionChanged?.Invoke(this, EventArgs.Empty);
            InvalidateVisual();
        }

        public void AddNpc(int role, int dx, int dy, int name)
        {
            if (Model == null)
                return;
            BeforeMutation?.Invoke(this, EventArgs.Empty);
            Model.AddNpc(role, dx, dy, name);
            SelectedNpc = Model.Npcs[^1];
            SelectedBuilding = null;
            SelectionChanged?.Invoke(this, EventArgs.Empty);
            InvalidateVisual();
        }

        public void DeleteSelected()
        {
            if (Model == null)
                return;
            if (SelectedBuilding != null)
            {
                BeforeMutation?.Invoke(this, EventArgs.Empty);
                Model.Buildings.Remove(SelectedBuilding);
                SelectedBuilding = null;
            }
            else if (SelectedNpc != null)
            {
                BeforeMutation?.Invoke(this, EventArgs.Empty);
                Model.Npcs.Remove(SelectedNpc);
                SelectedNpc = null;
            }
            SelectionChanged?.Invoke(this, EventArgs.Empty);
            InvalidateVisual();
        }
    }
}
