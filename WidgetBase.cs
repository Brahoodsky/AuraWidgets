using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace AuraWidgets
{
    public abstract class WidgetBase : Window
    {
        protected readonly Border CardBorder;
        protected readonly DropShadowEffect CardShadow;
        protected readonly Grid CardContentRoot;
        protected ThemePalette Palette;

        private bool _isLocked;
        private bool _alwaysOnTop;
        private bool _isInitializedNative;

        public Action<double, double> PositionChanged;
        public Func<IList<IntPtr>> ResolveSiblingHandles;

        protected WidgetBase(double width, double height, WidgetLayout layout)
        {
            Width = width;
            Height = height;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Background = Brushes.Transparent;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            FontFamily = new FontFamily("Segoe UI");

            if (layout != null)
            {
                Left = layout.Left;
                Top = layout.Top;
            }

            Grid outerGrid = new Grid();
            outerGrid.Margin = new Thickness(14);

            CardShadow = new DropShadowEffect();
            CardShadow.BlurRadius = 22;
            CardShadow.ShadowDepth = 5;
            CardShadow.Direction = 270;
            CardShadow.RenderingBias = RenderingBias.Performance;

            CardBorder = new Border();
            CardBorder.CornerRadius = new CornerRadius(22);
            CardBorder.BorderThickness = new Thickness(1.2);
            CardBorder.Padding = new Thickness(16, 14, 16, 14);
            CardBorder.Effect = CardShadow;
            CardBorder.MouseLeftButtonDown += OnCardMouseLeftButtonDown;

            CardContentRoot = new Grid();
            CardBorder.Child = CardContentRoot;
            outerGrid.Children.Add(CardBorder);
            Content = outerGrid;

            Palette = ThemeManager.GetPalette("LightFrosted");

            SourceInitialized += OnWidgetSourceInitialized;
            Loaded += OnWidgetLoaded;
            StateChanged += OnWidgetStateChanged;
            Activated += OnWidgetActivated;
        }

        public IntPtr GetHwnd()
        {
            return new WindowInteropHelper(this).Handle;
        }

        public void SyncDesktopZOrder()
        {
            if (!_isInitializedNative) return;
            IList<IntPtr> siblings = ResolveSiblingHandles != null ? ResolveSiblingHandles() : null;
            NativeDesktop.PlaceAboveDesktop(this, _alwaysOnTop, siblings);
        }

        private void OnWidgetSourceInitialized(object sender, EventArgs e)
        {
            _isInitializedNative = true;
            NativeDesktop.ApplyToolWindowStyle(this);
            SyncDesktopZOrder();
            ClampToWorkArea();
        }

        private void OnWidgetLoaded(object sender, RoutedEventArgs e)
        {
            ClampToWorkArea();
            SyncDesktopZOrder();
        }

        private void OnWidgetStateChanged(object sender, EventArgs e)
        {
            if (WindowState == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
                SyncDesktopZOrder();
            }
        }

        private void OnWidgetActivated(object sender, EventArgs e)
        {
            if (!_alwaysOnTop && _isInitializedNative)
            {
                Dispatcher.BeginInvoke(new Action(delegate()
                {
                    SyncDesktopZOrder();
                }), DispatcherPriority.Background);
            }
        }

        public void SetLocked(bool locked)
        {
            _isLocked = locked;
        }

        public void SetAlwaysOnTop(bool alwaysOnTop)
        {
            _alwaysOnTop = alwaysOnTop;
            SyncDesktopZOrder();
        }

        public void SetWidgetOpacity(double opacity)
        {
            Opacity = Math.Max(0.45, Math.Min(1.0, opacity));
        }

        public void ApplyTheme(ThemePalette palette)
        {
            if (palette == null) return;
            Palette = palette;
            CardBorder.Background = palette.CardBackground;
            CardBorder.BorderBrush = palette.CardBorder;
            CardShadow.Color = palette.ShadowColor;
            CardShadow.Opacity = palette.ShadowOpacity;
            OnThemeApplied(palette);
        }

        protected virtual void OnThemeApplied(ThemePalette palette)
        {
        }

        public void ClampToWorkArea()
        {
            Rect wa = SystemParameters.WorkArea;
            double maxLeft = Math.Max(wa.Left, wa.Right - Width);
            double maxTop = Math.Max(wa.Top, wa.Bottom - Height);

            if (double.IsNaN(Left) || Left < wa.Left - 8) Left = wa.Left;
            if (Left > maxLeft + 8) Left = maxLeft;
            if (double.IsNaN(Top) || Top < wa.Top - 8) Top = wa.Top;
            if (Top > maxTop + 8) Top = maxTop;
        }

        private void OnCardMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_isLocked) return;
            DependencyObject src = e.OriginalSource as DependencyObject;
            if (IsInteractiveElement(src)) return;

            try
            {
                DragMove();
                ClampToWorkArea();
                if (PositionChanged != null)
                {
                    PositionChanged(Left, Top);
                }
            }
            catch
            {
            }
        }

        private static bool IsInteractiveElement(DependencyObject current)
        {
            while (current != null)
            {
                if (current is ButtonBase ||
                    current is TextBoxBase ||
                    current is Slider ||
                    current is Thumb ||
                    current is ScrollBar)
                {
                    return true;
                }

                FrameworkElement fe = current as FrameworkElement;
                if (fe != null && fe.Tag as string == "NoDrag")
                {
                    return true;
                }

                if (current is Visual || current is Visual3D)
                {
                    current = VisualTreeHelper.GetParent(current);
                }
                else
                {
                    current = LogicalTreeHelper.GetParent(current);
                }
            }
            return false;
        }

        public static TextBlock CreateMdl2Icon(string glyph, double fontSize, Brush brush)
        {
            TextBlock tb = new TextBlock();
            tb.FontFamily = new FontFamily("Segoe MDL2 Assets");
            tb.Text = glyph;
            tb.FontSize = fontSize;
            tb.Foreground = brush;
            tb.VerticalAlignment = VerticalAlignment.Center;
            tb.HorizontalAlignment = HorizontalAlignment.Center;
            return tb;
        }

        public static Button CreateFlatButton(UIElement content, double cornerRadius, Thickness padding)
        {
            Button btn = new Button();
            btn.Content = content;
            btn.Padding = padding;
            btn.Cursor = Cursors.Hand;
            btn.BorderThickness = new Thickness(1);
            btn.Focusable = false;

            FrameworkElementFactory borderFactory = new FrameworkElementFactory(typeof(Border));
            borderFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            borderFactory.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            borderFactory.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(cornerRadius));
            borderFactory.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));

            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            borderFactory.AppendChild(presenter);

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            tpl.VisualTree = borderFactory;
            btn.Template = tpl;
            return btn;
        }

        public static Slider CreateStyledSlider(Brush trackColor, Brush fillColor, Brush thumbBorderColor)
        {
            Slider slider = new Slider();
            slider.Minimum = 0;
            slider.Maximum = 100;
            slider.IsMoveToPointEnabled = true;
            slider.Cursor = Cursors.Hand;
            slider.VerticalAlignment = VerticalAlignment.Center;
            slider.Focusable = false;
            slider.Resources["AuraSliderTrack"] = trackColor;
            slider.Resources["AuraSliderFill"] = fillColor;
            slider.Resources["AuraSliderThumbStroke"] = thumbBorderColor;

            string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'>" +
                "<Grid Height='22' Background='Transparent'>" +
                "<Track x:Name='PART_Track'>" +
                "<Track.DecreaseRepeatButton>" +
                "<RepeatButton Command='{x:Static Slider.DecreaseLarge}'>" +
                "<RepeatButton.Template><ControlTemplate TargetType='RepeatButton'>" +
                "<Grid Height='22' Background='Transparent'>" +
                "<Border Height='5' CornerRadius='2.5' VerticalAlignment='Center' Background='{DynamicResource AuraSliderFill}'/>" +
                "</Grid></ControlTemplate></RepeatButton.Template></RepeatButton>" +
                "</Track.DecreaseRepeatButton>" +
                "<Track.IncreaseRepeatButton>" +
                "<RepeatButton Command='{x:Static Slider.IncreaseLarge}'>" +
                "<RepeatButton.Template><ControlTemplate TargetType='RepeatButton'>" +
                "<Grid Height='22' Background='Transparent'>" +
                "<Border Height='5' CornerRadius='2.5' VerticalAlignment='Center' Background='{DynamicResource AuraSliderTrack}'/>" +
                "</Grid></ControlTemplate></RepeatButton.Template></RepeatButton>" +
                "</Track.IncreaseRepeatButton>" +
                "<Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>" +
                "<Ellipse Width='14' Height='14' Fill='#FFFFFF' Stroke='{DynamicResource AuraSliderThumbStroke}' StrokeThickness='2.2'/>" +
                "</ControlTemplate></Thumb.Template></Thumb></Track.Thumb>" +
                "</Track></Grid></ControlTemplate>";

            slider.Template = (ControlTemplate)XamlReader.Parse(xaml);
            return slider;
        }
    }

    public class CircularGaugeControl
    {
        public Grid Root { get; private set; }
        public TextBlock PercentText { get; private set; }
        public TextBlock TitleText { get; private set; }
        public TextBlock SubText { get; private set; }

        private readonly Ellipse _trackEllipse;
        private readonly Path _arcPath;
        private readonly double _size;
        private readonly double _stroke;

        public CircularGaugeControl(double size, double stroke, string title)
        {
            _size = size;
            _stroke = stroke;

            Root = new Grid();

            StackPanel stack = new StackPanel();
            stack.HorizontalAlignment = HorizontalAlignment.Center;

            Grid ringGrid = new Grid();
            ringGrid.Width = size;
            ringGrid.Height = size;
            ringGrid.HorizontalAlignment = HorizontalAlignment.Center;

            _trackEllipse = new Ellipse();
            _trackEllipse.Width = size;
            _trackEllipse.Height = size;
            _trackEllipse.StrokeThickness = stroke;

            _arcPath = new Path();
            _arcPath.StrokeThickness = stroke;
            _arcPath.StrokeStartLineCap = PenLineCap.Round;
            _arcPath.StrokeEndLineCap = PenLineCap.Round;

            PercentText = new TextBlock();
            PercentText.Text = "0%";
            PercentText.FontSize = 15;
            PercentText.FontWeight = FontWeights.SemiBold;
            PercentText.HorizontalAlignment = HorizontalAlignment.Center;
            PercentText.VerticalAlignment = VerticalAlignment.Center;

            ringGrid.Children.Add(_trackEllipse);
            ringGrid.Children.Add(_arcPath);
            ringGrid.Children.Add(PercentText);

            TitleText = new TextBlock();
            TitleText.Text = title;
            TitleText.FontSize = 11.5;
            TitleText.FontWeight = FontWeights.SemiBold;
            TitleText.HorizontalAlignment = HorizontalAlignment.Center;
            TitleText.Margin = new Thickness(0, 6, 0, 1);

            SubText = new TextBlock();
            SubText.Text = "";
            SubText.FontSize = 10;
            SubText.HorizontalAlignment = HorizontalAlignment.Center;

            stack.Children.Add(ringGrid);
            stack.Children.Add(TitleText);
            stack.Children.Add(SubText);

            Root.Children.Add(stack);
        }

        public void Update(int percent, string subLabel, ThemePalette palette)
        {
            int clamped = Math.Max(0, Math.Min(100, percent));
            PercentText.Text = clamped + "%";
            SubText.Text = subLabel;

            _trackEllipse.Stroke = palette.RingTrack;
            PercentText.Foreground = palette.TextPrimary;
            TitleText.Foreground = palette.TextPrimary;
            SubText.Foreground = palette.TextMuted;

            if (clamped >= 88)
            {
                _arcPath.Stroke = palette.DangerBrush;
            }
            else if (clamped >= 70)
            {
                _arcPath.Stroke = palette.WarningBrush;
            }
            else
            {
                _arcPath.Stroke = palette.AccentBrush;
            }

            if (clamped <= 0)
            {
                _arcPath.Data = null;
                return;
            }

            double cx = _size / 2.0;
            double cy = _size / 2.0;
            double radius = (_size - _stroke) / 2.0;
            double sweepAngle = (clamped >= 100) ? 359.5 : (clamped / 100.0) * 359.5;
            double endRad = (-90.0 + sweepAngle) * (Math.PI / 180.0);

            Point startPt = new Point(cx, cy - radius);
            Point endPt = new Point(cx + radius * Math.Cos(endRad), cy + radius * Math.Sin(endRad));

            ArcSegment arc = new ArcSegment();
            arc.Point = endPt;
            arc.Size = new Size(radius, radius);
            arc.IsLargeArc = sweepAngle > 180.0;
            arc.SweepDirection = SweepDirection.Clockwise;

            PathFigure figure = new PathFigure();
            figure.StartPoint = startPt;
            figure.IsClosed = false;
            figure.Segments.Add(arc);

            PathGeometry geom = new PathGeometry();
            geom.Figures.Add(figure);
            _arcPath.Data = geom;
        }
    }

    public static class WeatherIconFactory
    {
        public static UIElement Create(string category, double size)
        {
            Viewbox vb = new Viewbox();
            vb.Width = size;
            vb.Height = size;
            vb.Stretch = Stretch.Uniform;

            Canvas c = new Canvas();
            c.Width = 64;
            c.Height = 64;
            vb.Child = c;

            if (category == "ClearDay")
            {
                DrawSun(c, 32, 32, 14, true);
            }
            else if (category == "ClearNight")
            {
                DrawMoon(c);
            }
            else if (category == "PartlyCloudy")
            {
                DrawSun(c, 22, 22, 10, false);
                DrawCloud(c, 12, 24, 1.0, false);
            }
            else if (category == "Fog")
            {
                DrawCloud(c, 10, 14, 0.95, false);
                DrawFogLines(c);
            }
            else if (category == "Rain")
            {
                DrawCloud(c, 10, 12, 0.95, false);
                DrawRainDrops(c);
            }
            else if (category == "Snow")
            {
                DrawCloud(c, 10, 12, 0.95, false);
                DrawSnowflakes(c);
            }
            else if (category == "Storm")
            {
                DrawCloud(c, 10, 10, 0.95, true);
                DrawLightning(c);
            }
            else
            {
                DrawCloud(c, 9, 20, 1.05, false);
            }

            return vb;
        }

        private static void DrawSun(Canvas c, double cx, double cy, double r, bool withRays)
        {
            Ellipse glow = new Ellipse();
            glow.Width = r * 2.7;
            glow.Height = r * 2.7;
            glow.Fill = new SolidColorBrush(Color.FromArgb(65, 251, 191, 36));
            Canvas.SetLeft(glow, cx - glow.Width / 2);
            Canvas.SetTop(glow, cy - glow.Height / 2);
            c.Children.Add(glow);

            if (withRays)
            {
                for (int i = 0; i < 8; i++)
                {
                    double ang = i * Math.PI / 4.0;
                    Line ray = new Line();
                    ray.X1 = cx + Math.Cos(ang) * (r + 3);
                    ray.Y1 = cy + Math.Sin(ang) * (r + 3);
                    ray.X2 = cx + Math.Cos(ang) * (r + 8.5);
                    ray.Y2 = cy + Math.Sin(ang) * (r + 8.5);
                    ray.Stroke = new SolidColorBrush(Color.FromRgb(245, 158, 11));
                    ray.StrokeThickness = 2.8;
                    ray.StrokeStartLineCap = PenLineCap.Round;
                    ray.StrokeEndLineCap = PenLineCap.Round;
                    c.Children.Add(ray);
                }
            }

            Ellipse sun = new Ellipse();
            sun.Width = r * 2;
            sun.Height = r * 2;
            sun.Fill = new LinearGradientBrush(
                Color.FromRgb(253, 224, 71),
                Color.FromRgb(245, 158, 11),
                new Point(0, 0),
                new Point(1, 1));
            Canvas.SetLeft(sun, cx - r);
            Canvas.SetTop(sun, cy - r);
            c.Children.Add(sun);
        }

        private static void DrawMoon(Canvas c)
        {
            Ellipse outer = new Ellipse();
            outer.Width = 30;
            outer.Height = 30;
            Ellipse inner = new Ellipse();
            inner.Width = 26;
            inner.Height = 26;

            EllipseGeometry gOuter = new EllipseGeometry(new Point(31, 32), 15, 15);
            EllipseGeometry gInner = new EllipseGeometry(new Point(38, 27), 13, 13);
            CombinedGeometry crescent = new CombinedGeometry(GeometryCombineMode.Exclude, gOuter, gInner);

            Path moonPath = new Path();
            moonPath.Data = crescent;
            moonPath.Fill = new LinearGradientBrush(
                Color.FromRgb(253, 230, 138),
                Color.FromRgb(251, 191, 36),
                new Point(0, 0),
                new Point(1, 1));
            c.Children.Add(moonPath);

            DrawStar(c, 45, 18, 3.5);
            DrawStar(c, 49, 32, 2.5);
        }

        private static void DrawStar(Canvas c, double cx, double cy, double r)
        {
            Ellipse star = new Ellipse();
            star.Width = r * 2;
            star.Height = r * 2;
            star.Fill = new SolidColorBrush(Color.FromRgb(254, 240, 138));
            Canvas.SetLeft(star, cx - r);
            Canvas.SetTop(star, cy - r);
            c.Children.Add(star);
        }

        private static void DrawCloud(Canvas c, double x, double y, double scale, bool darkStorm)
        {
            Color cTop = darkStorm ? Color.FromRgb(148, 163, 184) : Color.FromRgb(255, 255, 255);
            Color cBot = darkStorm ? Color.FromRgb(100, 116, 139) : Color.FromRgb(191, 219, 254);
            Color strokeCol = darkStorm ? Color.FromArgb(180, 71, 85, 105) : Color.FromArgb(215, 148, 163, 184);

            LinearGradientBrush fill = new LinearGradientBrush(cTop, cBot, new Point(0, 0), new Point(0, 1));
            SolidColorBrush stroke = new SolidColorBrush(strokeCol);

            GeometryGroup grp = new GeometryGroup();
            grp.FillRule = FillRule.Nonzero;
            grp.Children.Add(new EllipseGeometry(new Point(14 * scale, 18 * scale), 10 * scale, 9 * scale));
            grp.Children.Add(new EllipseGeometry(new Point(25 * scale, 12 * scale), 12 * scale, 11 * scale));
            grp.Children.Add(new EllipseGeometry(new Point(35 * scale, 18 * scale), 9 * scale, 8.5 * scale));
            grp.Children.Add(new RectangleGeometry(new Rect(13 * scale, 17 * scale, 22 * scale, 10 * scale), 4, 4));

            Path cloud = new Path();
            cloud.Data = grp;
            cloud.Fill = fill;
            cloud.Stroke = stroke;
            cloud.StrokeThickness = 1.2;
            Canvas.SetLeft(cloud, x);
            Canvas.SetTop(cloud, y);
            c.Children.Add(cloud);
        }

        private static void DrawFogLines(Canvas c)
        {
            double[] ys = new double[] { 44, 50, 56 };
            double[] xs = new double[] { 14, 18, 12 };
            double[] ws = new double[] { 36, 30, 38 };
            SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(148, 163, 184));

            for (int i = 0; i < 3; i++)
            {
                Line l = new Line();
                l.X1 = xs[i];
                l.Y1 = ys[i];
                l.X2 = xs[i] + ws[i];
                l.Y2 = ys[i];
                l.Stroke = brush;
                l.StrokeThickness = 2.8;
                l.StrokeStartLineCap = PenLineCap.Round;
                l.StrokeEndLineCap = PenLineCap.Round;
                c.Children.Add(l);
            }
        }

        private static void DrawRainDrops(Canvas c)
        {
            double[] xs = new double[] { 20, 31, 42 };
            double[] ys = new double[] { 42, 45, 42 };
            SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(59, 130, 246));

            for (int i = 0; i < 3; i++)
            {
                Line drop = new Line();
                drop.X1 = xs[i];
                drop.Y1 = ys[i];
                drop.X2 = xs[i] - 3;
                drop.Y2 = ys[i] + 9;
                drop.Stroke = brush;
                drop.StrokeThickness = 3.0;
                drop.StrokeStartLineCap = PenLineCap.Round;
                drop.StrokeEndLineCap = PenLineCap.Round;
                c.Children.Add(drop);
            }
        }

        private static void DrawSnowflakes(Canvas c)
        {
            double[] xs = new double[] { 20, 31, 42 };
            double[] ys = new double[] { 45, 49, 45 };
            SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(56, 189, 248));

            for (int i = 0; i < 3; i++)
            {
                Ellipse dot = new Ellipse();
                dot.Width = 5.5;
                dot.Height = 5.5;
                dot.Fill = brush;
                Canvas.SetLeft(dot, xs[i] - 2.75);
                Canvas.SetTop(dot, ys[i] - 2.75);
                c.Children.Add(dot);
            }
        }

        private static void DrawLightning(Canvas c)
        {
            Polygon bolt = new Polygon();
            bolt.Fill = new SolidColorBrush(Color.FromRgb(250, 204, 21));
            bolt.Stroke = new SolidColorBrush(Color.FromRgb(217, 119, 6));
            bolt.StrokeThickness = 0.8;
            bolt.Points = new PointCollection(new Point[]
            {
                new Point(33, 35),
                new Point(25, 47),
                new Point(32, 47),
                new Point(28, 59),
                new Point(40, 44),
                new Point(33, 44)
            });
            c.Children.Add(bolt);
        }

        public static UIElement CreateRaindrop(double size, Brush fill)
        {
            Viewbox vb = new Viewbox();
            vb.Width = size;
            vb.Height = size;
            vb.Stretch = Stretch.Uniform;

            Canvas c = new Canvas();
            c.Width = 16;
            c.Height = 16;

            Path drop = new Path();
            drop.Data = Geometry.Parse("M 8,1.5 C 8,1.5 3,7.5 3,10.8 C 3,13.6 5.2,15.2 8,15.2 C 10.8,15.2 13,13.6 13,10.8 C 13,7.5 8,1.5 8,1.5 Z");
            drop.Fill = fill;
            c.Children.Add(drop);

            vb.Child = c;
            return vb;
        }
    }
}
