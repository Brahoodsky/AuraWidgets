using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace AuraWidgets
{
    public static class OcrService
    {
        private static Task<T> WinRtToTask<T>(IAsyncOperation<T> operation)
        {
            TaskCompletionSource<T> tcs = new TaskCompletionSource<T>();
            if (operation == null)
            {
                tcs.TrySetResult(default(T));
                return tcs.Task;
            }
            try
            {
                operation.Completed = delegate(IAsyncOperation<T> asyncInfo, AsyncStatus status)
                {
                    if (status == AsyncStatus.Completed)
                    {
                        try { tcs.TrySetResult(asyncInfo.GetResults()); }
                        catch (Exception ex) { tcs.TrySetException(ex); }
                    }
                    else if (status == AsyncStatus.Canceled)
                    {
                        tcs.TrySetCanceled();
                    }
                    else
                    {
                        tcs.TrySetException(new Exception("WinRT OCR failed: " + status));
                    }
                };
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
            return tcs.Task;
        }

        private static OcrEngine CreateEngine()
        {
            OcrEngine engine = OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine != null) return engine;

            try
            {
                Language tr = new Language("tr");
                if (OcrEngine.IsLanguageSupported(tr))
                {
                    engine = OcrEngine.TryCreateFromLanguage(tr);
                    if (engine != null) return engine;
                }
            }
            catch
            {
            }

            IReadOnlyList<Language> langs = OcrEngine.AvailableRecognizerLanguages;
            if (langs != null && langs.Count > 0)
            {
                return OcrEngine.TryCreateFromLanguage(langs[0]);
            }
            return null;
        }

        public static async Task<string> RecognizeBitmapAsync(Bitmap source)
        {
            if (source == null) return "";

            OcrEngine engine = CreateEngine();
            if (engine == null) return "";

            Bitmap workBmp = null;
            try
            {
                Bitmap target = source;
                if (source.Width < 200 || source.Height < 120)
                {
                    int nw = Math.Max(source.Width * 2, 16);
                    int nh = Math.Max(source.Height * 2, 16);
                    workBmp = new Bitmap(nw, nh);
                    using (Graphics g = Graphics.FromImage(workBmp))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(source, 0, 0, nw, nh);
                    }
                    target = workBmp;
                }

                byte[] pngBytes;
                using (MemoryStream ms = new MemoryStream())
                {
                    target.Save(ms, ImageFormat.Png);
                    pngBytes = ms.ToArray();
                }

                using (InMemoryRandomAccessStream ras = new InMemoryRandomAccessStream())
                {
                    using (DataWriter writer = new DataWriter(ras.GetOutputStreamAt(0)))
                    {
                        writer.WriteBytes(pngBytes);
                        await WinRtToTask<uint>(writer.StoreAsync());
                    }
                    ras.Seek(0);

                    Windows.Graphics.Imaging.BitmapDecoder decoder = await WinRtToTask<Windows.Graphics.Imaging.BitmapDecoder>(Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(ras));
                    using (SoftwareBitmap sb = await WinRtToTask<SoftwareBitmap>(decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied)))
                    {
                        OcrResult res = await WinRtToTask<OcrResult>(engine.RecognizeAsync(sb));
                        if (res == null) return "";
                        if (res.Lines == null || res.Lines.Count == 0)
                        {
                            return (res.Text ?? "").Trim();
                        }

                        StringBuilder output = new StringBuilder();
                        for (int i = 0; i < res.Lines.Count; i++)
                        {
                            string line = (res.Lines[i].Text ?? "").Trim();
                            if (line.Length == 0) continue;
                            if (output.Length > 0) output.Append(Environment.NewLine);
                            output.Append(line);
                        }
                        return output.ToString().Trim();
                    }
                }
            }
            finally
            {
                if (workBmp != null) workBmp.Dispose();
            }
        }
    }

    public class ScreenOcrOverlayWindow : Window
    {
        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeleteObject(IntPtr hObject);

        private Bitmap _screenBitmap;
        private readonly Action<Bitmap> _onCaptured;
        private readonly Canvas _canvas;
        private readonly System.Windows.Shapes.Rectangle _dimTop;
        private readonly System.Windows.Shapes.Rectangle _dimBottom;
        private readonly System.Windows.Shapes.Rectangle _dimLeft;
        private readonly System.Windows.Shapes.Rectangle _dimRight;
        private readonly Border _selectionBox;
        private System.Windows.Point _startPt;
        private bool _isDragging;
        private bool _completed;

        public ScreenOcrOverlayWindow(Bitmap screenBitmap, Action<Bitmap> onCaptured)
        {
            _screenBitmap = screenBitmap;
            _onCaptured = onCaptured;

            Title = "AuraWidgets Ekran OCR";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            Left = 0;
            Top = 0;
            Width = SystemParameters.PrimaryScreenWidth;
            Height = SystemParameters.PrimaryScreenHeight;
            Cursor = Cursors.Cross;

            Grid root = new Grid();
            System.Windows.Controls.Image bgImg = new System.Windows.Controls.Image
            {
                Stretch = Stretch.Fill,
                Source = CreateBitmapSource(screenBitmap)
            };
            root.Children.Add(bgImg);

            _canvas = new Canvas { ClipToBounds = true };
            System.Windows.Media.SolidColorBrush dimBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(128, 8, 12, 22));
            dimBrush.Freeze();

            _dimTop = new System.Windows.Shapes.Rectangle { Fill = dimBrush, IsHitTestVisible = false };
            _dimBottom = new System.Windows.Shapes.Rectangle { Fill = dimBrush, IsHitTestVisible = false };
            _dimLeft = new System.Windows.Shapes.Rectangle { Fill = dimBrush, IsHitTestVisible = false };
            _dimRight = new System.Windows.Shapes.Rectangle { Fill = dimBrush, IsHitTestVisible = false };

            _canvas.Children.Add(_dimTop);
            _canvas.Children.Add(_dimBottom);
            _canvas.Children.Add(_dimLeft);
            _canvas.Children.Add(_dimRight);

            System.Windows.Media.SolidColorBrush accentStroke = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 189, 248));
            accentStroke.Freeze();
            _selectionBox = new Border
            {
                BorderBrush = accentStroke,
                BorderThickness = new Thickness(1.8),
                Background = System.Windows.Media.Brushes.Transparent,
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            _canvas.Children.Add(_selectionBox);

            Border tipPill = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(220, 15, 23, 42)),
                BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(120, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 6, 14, 6),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 18, 0, 0),
                IsHitTestVisible = false
            };
            tipPill.Child = new TextBlock
            {
                Text = "Metni kopyalamak için alanı sürükleyip seçin  •  İptal: Esc / Sağ Tık",
                Foreground = System.Windows.Media.Brushes.White,
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold
            };

            root.Children.Add(_canvas);
            root.Children.Add(tipPill);
            Content = root;

            Loaded += delegate(object s, RoutedEventArgs e)
            {
                UpdateDimRects(0, 0, 0, 0);
                Activate();
                Focus();
            };

            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    CancelAndClose();
                    e.Handled = true;
                }
            };

            MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                CancelAndClose();
                e.Handled = true;
            };

            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                _startPt = e.GetPosition(_canvas);
                _isDragging = true;
                CaptureMouse();
                _selectionBox.Visibility = Visibility.Visible;
                UpdateSelection(_startPt, _startPt);
            };

            MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!_isDragging) return;
                UpdateSelection(_startPt, e.GetPosition(_canvas));
            };

            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (!_isDragging) return;
                _isDragging = false;
                ReleaseMouseCapture();

                System.Windows.Point endPt = e.GetPosition(_canvas);
                double x = Math.Min(_startPt.X, endPt.X);
                double y = Math.Min(_startPt.Y, endPt.Y);
                double w = Math.Abs(endPt.X - _startPt.X);
                double h = Math.Abs(endPt.Y - _startPt.Y);

                if (w < 8 || h < 8 || _screenBitmap == null)
                {
                    CancelAndClose();
                    return;
                }

                double aw = ActualWidth > 1 ? ActualWidth : Width;
                double ah = ActualHeight > 1 ? ActualHeight : Height;
                double rx = Math.Max(0.0, Math.Min(1.0, x / aw));
                double ry = Math.Max(0.0, Math.Min(1.0, y / ah));
                double rw = Math.Max(0.0, Math.Min(1.0 - rx, w / aw));
                double rh = Math.Max(0.0, Math.Min(1.0 - ry, h / ah));

                int px = (int)Math.Round(rx * _screenBitmap.Width);
                int py = (int)Math.Round(ry * _screenBitmap.Height);
                int pw = Math.Max(1, Math.Min(_screenBitmap.Width - px, (int)Math.Round(rw * _screenBitmap.Width)));
                int ph = Math.Max(1, Math.Min(_screenBitmap.Height - py, (int)Math.Round(rh * _screenBitmap.Height)));

                Bitmap cropped = new Bitmap(pw, ph);
                using (Graphics g = Graphics.FromImage(cropped))
                {
                    g.DrawImage(_screenBitmap, new System.Drawing.Rectangle(0, 0, pw, ph), new System.Drawing.Rectangle(px, py, pw, ph), GraphicsUnit.Pixel);
                }

                _completed = true;
                Close();
                DisposeScreenBitmap();
                if (_onCaptured != null) _onCaptured(cropped);
            };

            Closed += delegate(object s, EventArgs e)
            {
                DisposeScreenBitmap();
            };
        }

        private void CancelAndClose()
        {
            if (_completed) return;
            _completed = true;
            Close();
            DisposeScreenBitmap();
            if (_onCaptured != null) _onCaptured(null);
        }

        private void DisposeScreenBitmap()
        {
            if (_screenBitmap != null)
            {
                try { _screenBitmap.Dispose(); } catch { }
                _screenBitmap = null;
            }
        }

        private void UpdateSelection(System.Windows.Point a, System.Windows.Point b)
        {
            double x = Math.Min(a.X, b.X);
            double y = Math.Min(a.Y, b.Y);
            double w = Math.Abs(b.X - a.X);
            double h = Math.Abs(b.Y - a.Y);

            Canvas.SetLeft(_selectionBox, x);
            Canvas.SetTop(_selectionBox, y);
            _selectionBox.Width = w;
            _selectionBox.Height = h;
            UpdateDimRects(x, y, w, h);
        }

        private void UpdateDimRects(double x, double y, double w, double h)
        {
            double aw = ActualWidth > 0 ? ActualWidth : Width;
            double ah = ActualHeight > 0 ? ActualHeight : Height;

            if (w <= 0 || h <= 0)
            {
                Canvas.SetLeft(_dimTop, 0);
                Canvas.SetTop(_dimTop, 0);
                _dimTop.Width = aw;
                _dimTop.Height = ah;
                _dimBottom.Width = 0; _dimBottom.Height = 0;
                _dimLeft.Width = 0; _dimLeft.Height = 0;
                _dimRight.Width = 0; _dimRight.Height = 0;
                return;
            }

            Canvas.SetLeft(_dimTop, 0); Canvas.SetTop(_dimTop, 0);
            _dimTop.Width = aw; _dimTop.Height = Math.Max(0, y);

            double botTop = y + h;
            Canvas.SetLeft(_dimBottom, 0); Canvas.SetTop(_dimBottom, botTop);
            _dimBottom.Width = aw; _dimBottom.Height = Math.Max(0, ah - botTop);

            Canvas.SetLeft(_dimLeft, 0); Canvas.SetTop(_dimLeft, y);
            _dimLeft.Width = Math.Max(0, x); _dimLeft.Height = h;

            double rightLeft = x + w;
            Canvas.SetLeft(_dimRight, rightLeft); Canvas.SetTop(_dimRight, y);
            _dimRight.Width = Math.Max(0, aw - rightLeft); _dimRight.Height = h;
        }

        private static BitmapSource CreateBitmapSource(Bitmap bmp)
        {
            IntPtr hBmp = bmp.GetHbitmap();
            try
            {
                BitmapSource src = Imaging.CreateBitmapSourceFromHBitmap(
                    hBmp,
                    IntPtr.Zero,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                return src;
            }
            finally
            {
                DeleteObject(hBmp);
            }
        }
    }

    public static class QrCodeEncoder
    {
        private static readonly int[] DataCodewordsM = new int[] { 0, 16, 28, 44, 64, 86, 108 };
        private static readonly int[] EccPerBlockM = new int[] { 0, 10, 16, 26, 18, 24, 16 };
        private static readonly int[] NumBlocksM = new int[] { 0, 1, 1, 1, 2, 2, 4 };
        private static readonly int[] AlignCoordV2to6 = new int[] { 0, 0, 18, 22, 26, 30, 34 };

        public static bool[,] Encode(string text)
        {
            byte[] utf8 = Encoding.UTF8.GetBytes(text ?? "");
            int version = -1;
            for (int v = 1; v <= 6; v++)
            {
                int capacityBits = DataCodewordsM[v] * 8;
                int neededBits = 4 + 8 + utf8.Length * 8;
                if (neededBits <= capacityBits)
                {
                    version = v;
                    break;
                }
            }
            if (version < 0)
            {
                version = 6;
                if (utf8.Length > 106)
                {
                    byte[] trimmed = new byte[106];
                    Array.Copy(utf8, trimmed, 106);
                    utf8 = trimmed;
                }
            }

            int totalData = DataCodewordsM[version];
            int blocks = NumBlocksM[version];
            int eccLen = EccPerBlockM[version];
            int dataPerBlock = totalData / blocks;

            List<int> bits = new List<int>();
            AppendBits(bits, 0x4, 4); // Byte mode
            AppendBits(bits, utf8.Length, 8);
            for (int i = 0; i < utf8.Length; i++)
            {
                AppendBits(bits, utf8[i], 8);
            }

            int maxBits = totalData * 8;
            int terminatorLen = Math.Min(4, maxBits - bits.Count);
            AppendBits(bits, 0, terminatorLen);
            while (bits.Count % 8 != 0) bits.Add(0);

            byte[] dataBytes = new byte[totalData];
            int byteIdx = 0;
            for (int i = 0; i < bits.Count; i += 8)
            {
                int val = 0;
                for (int b = 0; b < 8; b++) val = (val << 1) | bits[i + b];
                dataBytes[byteIdx++] = (byte)val;
            }
            int padToggle = 0;
            while (byteIdx < totalData)
            {
                dataBytes[byteIdx++] = (padToggle % 2 == 0) ? (byte)0xEC : (byte)0x11;
                padToggle++;
            }

            byte[] divisor = ComputeRsDivisor(eccLen);
            byte[][] dataBlocks = new byte[blocks][];
            byte[][] eccBlocks = new byte[blocks][];
            for (int b = 0; b < blocks; b++)
            {
                dataBlocks[b] = new byte[dataPerBlock];
                Array.Copy(dataBytes, b * dataPerBlock, dataBlocks[b], 0, dataPerBlock);
                eccBlocks[b] = ComputeRsRemainder(dataBlocks[b], divisor);
            }

            List<byte> allCodewords = new List<byte>();
            for (int i = 0; i < dataPerBlock; i++)
            {
                for (int b = 0; b < blocks; b++) allCodewords.Add(dataBlocks[b][i]);
            }
            for (int i = 0; i < eccLen; i++)
            {
                for (int b = 0; b < blocks; b++) allCodewords.Add(eccBlocks[b][i]);
            }

            int size = 17 + 4 * version;
            bool[,] modules = new bool[size, size];
            bool[,] isFunc = new bool[size, size];

            PlaceFunctionPatterns(version, size, modules, isFunc);
            PlaceDataBits(size, modules, isFunc, allCodewords);

            int bestMask = 0;
            int bestPenalty = int.MaxValue;
            for (int m = 0; m < 8; m++)
            {
                bool[,] trial = (bool[,])modules.Clone();
                ApplyMask(size, trial, isFunc, m);
                PlaceFormatInfo(size, trial, isFunc, m);
                int pen = ComputePenalty(size, trial);
                if (pen < bestPenalty)
                {
                    bestPenalty = pen;
                    bestMask = m;
                }
            }

            ApplyMask(size, modules, isFunc, bestMask);
            PlaceFormatInfo(size, modules, isFunc, bestMask);
            return modules;
        }

        public static BitmapSource RenderToBitmapSource(string text, int pixelsPerModule, int quietModules)
        {
            bool[,] mat = Encode(text);
            int n = mat.GetLength(0);
            int totalModules = n + quietModules * 2;
            int pxSize = totalModules * pixelsPerModule;
            byte[] pixels = new byte[pxSize * pxSize];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = 255;

            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    if (!mat[y, x]) continue;
                    int py0 = (y + quietModules) * pixelsPerModule;
                    int px0 = (x + quietModules) * pixelsPerModule;
                    for (int dy = 0; dy < pixelsPerModule; dy++)
                    {
                        int rowOffset = (py0 + dy) * pxSize + px0;
                        for (int dx = 0; dx < pixelsPerModule; dx++)
                        {
                            pixels[rowOffset + dx] = 0;
                        }
                    }
                }
            }

            WriteableBitmap wb = new WriteableBitmap(pxSize, pxSize, 96, 96, PixelFormats.Gray8, null);
            wb.WritePixels(new Int32Rect(0, 0, pxSize, pxSize), pixels, pxSize, 0);
            wb.Freeze();
            return wb;
        }

        private static void AppendBits(List<int> bits, int val, int count)
        {
            for (int i = count - 1; i >= 0; i--)
            {
                bits.Add((val >> i) & 1);
            }
        }

        private static byte[] ComputeRsDivisor(int degree)
        {
            byte[] result = new byte[degree];
            result[degree - 1] = 1;
            int root = 1;
            for (int i = 0; i < degree; i++)
            {
                for (int j = 0; j < degree; j++)
                {
                    result[j] = GfMultiply(result[j], (byte)root);
                    if (j + 1 < degree) result[j] ^= result[j + 1];
                }
                root = GfMultiply((byte)root, 0x02);
            }
            return result;
        }

        private static byte[] ComputeRsRemainder(byte[] data, byte[] divisor)
        {
            int degree = divisor.Length;
            byte[] rem = new byte[degree];
            for (int i = 0; i < data.Length; i++)
            {
                byte factor = (byte)(data[i] ^ rem[0]);
                Array.Copy(rem, 1, rem, 0, degree - 1);
                rem[degree - 1] = 0;
                for (int j = 0; j < degree; j++)
                {
                    rem[j] ^= GfMultiply(divisor[j], factor);
                }
            }
            return rem;
        }

        private static byte GfMultiply(byte x, byte y)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--)
            {
                z = (z << 1) ^ ((z >> 7) * 0x11D);
                z ^= ((y >> i) & 1) * x;
            }
            return (byte)z;
        }

        private static void PlaceFunctionPatterns(int version, int size, bool[,] modules, bool[,] isFunc)
        {
            PlaceFinder(0, 0, size, modules, isFunc);
            PlaceFinder(size - 7, 0, size, modules, isFunc);
            PlaceFinder(0, size - 7, size, modules, isFunc);

            for (int i = 0; i < size; i++)
            {
                if (!isFunc[6, i]) { isFunc[6, i] = true; modules[6, i] = (i % 2 == 0); }
                if (!isFunc[i, 6]) { isFunc[i, 6] = true; modules[i, 6] = (i % 2 == 0); }
            }

            if (version >= 2)
            {
                int ac = AlignCoordV2to6[version];
                int[] coords = new int[] { 6, ac };
                for (int iy = 0; iy < coords.Length; iy++)
                {
                    for (int ix = 0; ix < coords.Length; ix++)
                    {
                        int cy = coords[iy];
                        int cx = coords[ix];
                        if (isFunc[cy, cx]) continue;
                        for (int dy = -2; dy <= 2; dy++)
                        {
                            for (int dx = -2; dx <= 2; dx++)
                            {
                                isFunc[cy + dy, cx + dx] = true;
                                modules[cy + dy, cx + dx] = Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1;
                            }
                        }
                    }
                }
            }

            // Dark module
            isFunc[size - 8, 8] = true;
            modules[size - 8, 8] = true;

            // Reserve format info slots
            for (int i = 0; i <= 8; i++)
            {
                isFunc[8, i] = true;
                isFunc[i, 8] = true;
            }
            for (int i = size - 8; i < size; i++) isFunc[8, i] = true;
            for (int i = size - 7; i < size; i++) isFunc[i, 8] = true;
        }

        private static void PlaceFinder(int x0, int y0, int size, bool[,] modules, bool[,] isFunc)
        {
            for (int dy = -1; dy <= 7; dy++)
            {
                for (int dx = -1; dx <= 7; dx++)
                {
                    int x = x0 + dx;
                    int y = y0 + dy;
                    if (x < 0 || x >= size || y < 0 || y >= size) continue;
                    int dist = Math.Max(Math.Abs(dx - 3), Math.Abs(dy - 3));
                    isFunc[y, x] = true;
                    modules[y, x] = (dist != 2 && dist != 4);
                }
            }
        }

        private static void PlaceDataBits(int size, bool[,] modules, bool[,] isFunc, List<byte> codewords)
        {
            int bitIdx = 0;
            int totalBits = codewords.Count * 8;
            bool upward = true;
            for (int right = size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int step = 0; step < size; step++)
                {
                    int y = upward ? (size - 1 - step) : step;
                    for (int dx = 0; dx < 2; dx++)
                    {
                        int x = right - dx;
                        if (isFunc[y, x]) continue;
                        if (bitIdx < totalBits)
                        {
                            byte cw = codewords[bitIdx >> 3];
                            modules[y, x] = ((cw >> (7 - (bitIdx & 7))) & 1) == 1;
                            bitIdx++;
                        }
                    }
                }
                upward = !upward;
            }
        }

        private static void ApplyMask(int size, bool[,] modules, bool[,] isFunc, int mask)
        {
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    if (isFunc[y, x]) continue;
                    bool inv = false;
                    switch (mask)
                    {
                        case 0: inv = (y + x) % 2 == 0; break;
                        case 1: inv = y % 2 == 0; break;
                        case 2: inv = x % 3 == 0; break;
                        case 3: inv = (y + x) % 3 == 0; break;
                        case 4: inv = ((y / 2) + (x / 3)) % 2 == 0; break;
                        case 5: inv = ((y * x) % 2) + ((y * x) % 3) == 0; break;
                        case 6: inv = (((y * x) % 2) + ((y * x) % 3)) % 2 == 0; break;
                        case 7: inv = (((y + x) % 2) + ((y * x) % 3)) % 2 == 0; break;
                    }
                    if (inv) modules[y, x] = !modules[y, x];
                }
            }
        }

        private static void PlaceFormatInfo(int size, bool[,] modules, bool[,] isFunc, int mask)
        {
            int data = (0 << 3) | mask; // ECC Level M = 00
            int rem = data;
            for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            int fmt = ((data << 10) | rem) ^ 0x5412;

            for (int i = 0; i < 15; i++)
            {
                bool bit = ((fmt >> (14 - i)) & 1) == 1;

                if (i < 6) modules[8, i] = bit;
                else if (i < 8) modules[8, i + 1] = bit;
                else if (i == 8) modules[7, 8] = bit;
                else modules[14 - i, 8] = bit;

                if (i < 7) modules[size - 1 - i, 8] = bit;
                else modules[8, size - 15 + i] = bit;
            }
        }

        private static int ComputePenalty(int size, bool[,] m)
        {
            int penalty = 0;
            for (int y = 0; y < size; y++)
            {
                int run = 1;
                for (int x = 1; x < size; x++)
                {
                    if (m[y, x] == m[y, x - 1]) run++;
                    else
                    {
                        if (run >= 5) penalty += 3 + (run - 5);
                        run = 1;
                    }
                }
                if (run >= 5) penalty += 3 + (run - 5);
            }
            for (int x = 0; x < size; x++)
            {
                int run = 1;
                for (int y = 1; y < size; y++)
                {
                    if (m[y, x] == m[y - 1, x]) run++;
                    else
                    {
                        if (run >= 5) penalty += 3 + (run - 5);
                        run = 1;
                    }
                }
                if (run >= 5) penalty += 3 + (run - 5);
            }
            for (int y = 0; y < size - 1; y++)
            {
                for (int x = 0; x < size - 1; x++)
                {
                    bool v = m[y, x];
                    if (m[y, x + 1] == v && m[y + 1, x] == v && m[y + 1, x + 1] == v) penalty += 3;
                }
            }
            return penalty;
        }
    }

    public class QrBridgeServer : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly string _token;
        private readonly object _stateLock = new object();
        private volatile bool _stopped;
        private string _sharedText = "";
        private string _sharedFilePath = "";
        private string _sharedFileName = "";
        private long _sharedFileSize;

        public int Port { get; private set; }
        public string Token { get { return _token; } }
        public string LanIp { get; private set; }
        public string ShareUrl { get; private set; }

        public Action<string> OnTextReceivedFromPhone;
        public Action<string> OnFileDownloadedByPhone;

        public QrBridgeServer()
        {
            byte[] rngBytes = new byte[4];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(rngBytes);
            }
            _token = BitConverter.ToString(rngBytes).Replace("-", "").ToLowerInvariant();
            LanIp = DetectLanIpv4();

            _listener = new TcpListener(IPAddress.Any, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            ShareUrl = "http://" + LanIp + ":" + Port + "/" + _token + "/";

            Thread acceptThread = new Thread(AcceptLoop);
            acceptThread.IsBackground = true;
            acceptThread.Start();
        }

        public void SetTextPayload(string text)
        {
            lock (_stateLock)
            {
                _sharedText = text ?? "";
                _sharedFilePath = "";
                _sharedFileName = "";
                _sharedFileSize = 0;
            }
        }

        public void SetFilePayload(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return;
            FileInfo fi = new FileInfo(filePath);
            lock (_stateLock)
            {
                _sharedText = "";
                _sharedFilePath = fi.FullName;
                _sharedFileName = fi.Name;
                _sharedFileSize = fi.Length;
            }
        }

        public static string DetectLanIpv4()
        {
            string fallback = null;
            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < nics.Length; i++)
                {
                    NetworkInterface nic = nics[i];
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

                    string desc = (nic.Description ?? "").ToLowerInvariant();
                    if (desc.Contains("virtual") || desc.Contains("vmware") || desc.Contains("vbox") || desc.Contains("hyper-v")) continue;

                    IPInterfaceProperties props = nic.GetIPProperties();
                    bool hasGateway = props.GatewayAddresses != null && props.GatewayAddresses.Count > 0;
                    for (int j = 0; j < props.UnicastAddresses.Count; j++)
                    {
                        IPAddress ip = props.UnicastAddresses[j].Address;
                        if (ip.AddressFamily != AddressFamily.InterNetwork) continue;
                        string s = ip.ToString();
                        if (s.StartsWith("169.254.")) continue;
                        if (hasGateway && (s.StartsWith("192.168.") || s.StartsWith("10.") || s.StartsWith("172.")))
                        {
                            return s;
                        }
                        if (fallback == null) fallback = s;
                    }
                }
            }
            catch
            {
            }
            return fallback ?? "127.0.0.1";
        }

        private void AcceptLoop()
        {
            while (!_stopped)
            {
                try
                {
                    TcpClient client = _listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(delegate(object state) { HandleClient((TcpClient)state); }, client);
                }
                catch
                {
                    if (_stopped) break;
                }
            }
        }

        private void HandleClient(TcpClient client)
        {
            try
            {
                using (client)
                {
                    client.ReceiveTimeout = 10000;
                    client.SendTimeout = 20000;
                    NetworkStream ns = client.GetStream();

                    byte[] headBuf = new byte[16384];
                    int totalRead = 0;
                    int headerEnd = -1;
                    while (totalRead < headBuf.Length)
                    {
                        int n = ns.Read(headBuf, totalRead, headBuf.Length - totalRead);
                        if (n <= 0) break;
                        totalRead += n;
                        headerEnd = FindHeaderEnd(headBuf, totalRead);
                        if (headerEnd >= 0) break;
                    }
                    if (headerEnd < 0) return;

                    string headerStr = Encoding.ASCII.GetString(headBuf, 0, headerEnd);
                    string[] lines = headerStr.Split(new string[] { "\r\n" }, StringSplitOptions.None);
                    if (lines.Length == 0) return;
                    string[] reqParts = lines[0].Split(' ');
                    if (reqParts.Length < 2) return;

                    string method = reqParts[0].ToUpperInvariant();
                    string path = reqParts[1];
                    int qIdx = path.IndexOf('?');
                    if (qIdx >= 0) path = path.Substring(0, qIdx);

                    string baseRoute = "/" + _token;
                    if (!path.StartsWith(baseRoute, StringComparison.Ordinal))
                    {
                        WriteTextResponse(ns, "404 Not Found", "text/plain; charset=utf-8", "Not Found");
                        return;
                    }

                    int contentLength = 0;
                    for (int i = 1; i < lines.Length; i++)
                    {
                        if (lines[i].StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                        {
                            int.TryParse(lines[i].Substring(15).Trim(), out contentLength);
                        }
                    }

                    if (method == "POST" && path == baseRoute + "/send")
                    {
                        int bodyStart = headerEnd + 4;
                        int already = Math.Max(0, totalRead - bodyStart);
                        int maxCap = Math.Min(Math.Max(contentLength, already), 256 * 1024);
                        byte[] bodyBytes = new byte[maxCap];
                        int copyNow = Math.Min(already, maxCap);
                        if (copyNow > 0) Array.Copy(headBuf, bodyStart, bodyBytes, 0, copyNow);
                        int pos = copyNow;
                        while (pos < maxCap)
                        {
                            int r = ns.Read(bodyBytes, pos, maxCap - pos);
                            if (r <= 0) break;
                            pos += r;
                        }
                        string rawBody = Encoding.UTF8.GetString(bodyBytes, 0, pos);
                        string received = ExtractFormValue(rawBody, "text");
                        if (!string.IsNullOrEmpty(received) && OnTextReceivedFromPhone != null)
                        {
                            OnTextReceivedFromPhone(received);
                        }
                        string htmlDone = BuildPageHtml("✓ PC panosuna gönderildi!");
                        WriteTextResponse(ns, "200 OK", "text/html; charset=utf-8", htmlDone);
                        return;
                    }

                    if (method == "GET" && path == baseRoute + "/download")
                    {
                        string fPath, fName;
                        lock (_stateLock)
                        {
                            fPath = _sharedFilePath;
                            fName = _sharedFileName;
                        }
                        if (string.IsNullOrEmpty(fPath) || !File.Exists(fPath))
                        {
                            WriteTextResponse(ns, "404 Not Found", "text/plain; charset=utf-8", "Dosya yok");
                            return;
                        }
                        byte[] fileBytes = File.ReadAllBytes(fPath);
                        string safeName = fName.Replace("\"", "_");
                        string hdr = "HTTP/1.1 200 OK\r\n" +
                                     "Content-Type: application/octet-stream\r\n" +
                                     "Content-Disposition: attachment; filename=\"" + safeName + "\"\r\n" +
                                     "Content-Length: " + fileBytes.Length + "\r\n" +
                                     "Connection: close\r\n\r\n";
                        byte[] hdrBytes = Encoding.UTF8.GetBytes(hdr);
                        ns.Write(hdrBytes, 0, hdrBytes.Length);
                        ns.Write(fileBytes, 0, fileBytes.Length);
                        ns.Flush();
                        if (OnFileDownloadedByPhone != null) OnFileDownloadedByPhone(fName);
                        return;
                    }

                    if (method == "GET" && (path == baseRoute || path == baseRoute + "/"))
                    {
                        WriteTextResponse(ns, "200 OK", "text/html; charset=utf-8", BuildPageHtml(null));
                        return;
                    }

                    WriteTextResponse(ns, "404 Not Found", "text/plain; charset=utf-8", "Not Found");
                }
            }
            catch
            {
            }
        }

        private string BuildPageHtml(string banner)
        {
            string text, fName;
            long fSize;
            lock (_stateLock)
            {
                text = _sharedText;
                fName = _sharedFileName;
                fSize = _sharedFileSize;
            }

            StringBuilder sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html lang='tr'><head><meta charset='utf-8'>");
            sb.Append("<meta name='viewport' content='width=device-width,initial-scale=1'>");
            sb.Append("<title>AuraWidgets QR Köprüsü</title><style>");
            sb.Append("body{margin:0;padding:18px;font-family:-apple-system,Segoe UI,Roboto,sans-serif;background:#0f172a;color:#f8fafc}");
            sb.Append(".card{max-width:460px;margin:0 auto 14px;background:#1e293b;border:1px solid #334155;border-radius:16px;padding:16px}");
            sb.Append("h2{margin:0 0 10px;font-size:17px;color:#38bdf8}h3{margin:0 0 8px;font-size:14px;color:#cbd5e1}");
            sb.Append("pre{white-space:pre-wrap;word-break:break-word;background:#0f172a;padding:12px;border-radius:10px;border:1px solid #334155;font-size:14px}");
            sb.Append(".btn{display:inline-block;width:100%;box-sizing:border-box;text-align:center;background:#2563eb;color:#fff;padding:12px;border-radius:10px;border:0;font-weight:600;font-size:15px;text-decoration:none;cursor:pointer}");
            sb.Append("textarea{width:100%;box-sizing:border-box;min-height:84px;border-radius:10px;border:1px solid #475569;background:#0f172a;color:#f8fafc;padding:10px;font-size:14px;margin-bottom:10px}");
            sb.Append(".ok{background:#065f46;color:#d1fae5;padding:10px 12px;border-radius:10px;margin-bottom:12px;font-size:13px}");
            sb.Append("</style></head><body>");
            if (!string.IsNullOrEmpty(banner))
            {
                sb.Append("<div class='card ok'>").Append(HtmlEncode(banner)).Append("</div>");
            }
            sb.Append("<div class='card'><h2>AuraWidgets — PC ↔ Telefon</h2>");

            if (!string.IsNullOrEmpty(fName))
            {
                string sizeStr = fSize >= 1048576
                    ? string.Format(CultureInfo.InvariantCulture, "{0:F2} MB", fSize / (1024.0 * 1024.0))
                    : string.Format(CultureInfo.InvariantCulture, "{0:F1} KB", fSize / 1024.0);
                sb.Append("<h3>Paylaşılan Dosya</h3><p><b>").Append(HtmlEncode(fName)).Append("</b> (").Append(sizeStr).Append(")</p>");
                sb.Append("<a class='btn' href='/").Append(_token).Append("/download'>Dosyayı İndir</a>");
            }
            else if (!string.IsNullOrEmpty(text))
            {
                sb.Append("<h3>PC Panosu / Not</h3><pre id='pcText'>").Append(HtmlEncode(text)).Append("</pre>");
                sb.Append("<button class='btn' onclick='cp()'>Metni Kopyala</button>");
                sb.Append("<script>function cp(){var t=document.getElementById(\"pcText\").innerText;if(navigator.clipboard){navigator.clipboard.writeText(t).then(function(){alert(\"Kopyalandı\");});}else{var ta=document.createElement(\"textarea\");ta.value=t;document.body.appendChild(ta);ta.select();document.execCommand(\"copy\");document.body.removeChild(ta);alert(\"Kopyalandı\");}}</script>");
            }
            else
            {
                sb.Append("<p style='color:#94a3b8;font-size:13px'>PC'den henüz metin veya dosya seçilmedi.</p>");
            }
            sb.Append("</div>");

            sb.Append("<div class='card'><h3>Telefondan PC Panosuna Gönder</h3>");
            sb.Append("<form method='POST' action='/").Append(_token).Append("/send'>");
            sb.Append("<textarea name='text' placeholder='Buraya link veya metin yapıştırın...'></textarea>");
            sb.Append("<button class='btn' type='submit'>PC'ye Gönder</button></form></div>");
            sb.Append("</body></html>");
            return sb.ToString();
        }

        private static int FindHeaderEnd(byte[] buf, int len)
        {
            for (int i = 0; i <= len - 4; i++)
            {
                if (buf[i] == 13 && buf[i + 1] == 10 && buf[i + 2] == 13 && buf[i + 3] == 10) return i;
            }
            return -1;
        }

        private static string ExtractFormValue(string body, string key)
        {
            if (string.IsNullOrEmpty(body)) return "";
            string[] pairs = body.Split('&');
            for (int i = 0; i < pairs.Length; i++)
            {
                int eq = pairs[i].IndexOf('=');
                if (eq <= 0) continue;
                string k = pairs[i].Substring(0, eq);
                if (string.Equals(k, key, StringComparison.Ordinal))
                {
                    string raw = pairs[i].Substring(eq + 1).Replace("+", "%20");
                    try { return Uri.UnescapeDataString(raw); }
                    catch { return raw; }
                }
            }
            return "";
        }

        private static void WriteTextResponse(NetworkStream ns, string status, string contentType, string body)
        {
            byte[] bodyBytes = Encoding.UTF8.GetBytes(body ?? "");
            string hdr = "HTTP/1.1 " + status + "\r\n" +
                         "Content-Type: " + contentType + "\r\n" +
                         "Content-Length: " + bodyBytes.Length + "\r\n" +
                         "Connection: close\r\n\r\n";
            byte[] hdrBytes = Encoding.UTF8.GetBytes(hdr);
            ns.Write(hdrBytes, 0, hdrBytes.Length);
            ns.Write(bodyBytes, 0, bodyBytes.Length);
            ns.Flush();
        }

        private static string HtmlEncode(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }

        public void Dispose()
        {
            _stopped = true;
            try { _listener.Stop(); } catch { }
        }
    }

    public class QrBridgeWindow : Window
    {
        private readonly QrBridgeServer _server;
        private readonly ThemePalette _palette;
        private readonly TextBlock _payloadPreview;
        private readonly TextBlock _statusText;
        private readonly DispatcherTimer _autoCloseTimer;

        public QrBridgeWindow(ThemePalette palette, string initialText, Action<string> onPhoneText)
        {
            _palette = palette ?? ThemeManager.GetPalette("DarkGlass");
            _server = new QrBridgeServer();
            _server.OnTextReceivedFromPhone = delegate(string txt)
            {
                Dispatcher.BeginInvoke(new Action(delegate()
                {
                    _statusText.Foreground = _palette.SuccessBrush;
                    _statusText.Text = "✓ Telefondan metin panoya alındı";
                    if (onPhoneText != null) onPhoneText(txt);
                }));
            };
            _server.OnFileDownloadedByPhone = delegate(string name)
            {
                Dispatcher.BeginInvoke(new Action(delegate()
                {
                    _statusText.Foreground = _palette.SuccessBrush;
                    _statusText.Text = "✓ İndirildi: " + name;
                }));
            };

            Title = "AuraWidgets QR Köprüsü";
            Width = 342;
            Height = 446;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            AllowDrop = true;
            Background = System.Windows.Media.Brushes.Transparent;
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI");

            Left = Math.Round((SystemParameters.PrimaryScreenWidth - Width) / 2.0);
            Top = 58;

            Border card = new Border
            {
                CornerRadius = new CornerRadius(20),
                BorderThickness = new Thickness(1.2),
                Background = _palette.CardBackground,
                BorderBrush = _palette.CardBorder,
                Padding = new Thickness(16, 12, 16, 14),
                Margin = new Thickness(6)
            };

            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(20) });

            Grid hdr = new Grid();
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock titleTxt = new TextBlock
            {
                Text = "PC ↔ Telefon QR Köprüsü",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = _palette.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            };
            Button closeBtn = WidgetBase.CreateFlatButton(WidgetBase.CreateMdl2Icon("\uE711", 10, _palette.TextSecondary), 12, new Thickness(0));
            closeBtn.Width = 24;
            closeBtn.Height = 24;
            closeBtn.Background = _palette.ButtonBackground;
            closeBtn.BorderBrush = _palette.SubCardBorder;
            closeBtn.Click += delegate(object s, RoutedEventArgs e) { Close(); };
            Grid.SetColumn(titleTxt, 0);
            Grid.SetColumn(closeBtn, 1);
            hdr.Children.Add(titleTxt);
            hdr.Children.Add(closeBtn);
            Grid.SetRow(hdr, 0);
            root.Children.Add(hdr);

            Border qrFrame = new Border
            {
                Background = System.Windows.Media.Brushes.White,
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(10),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 8)
            };
            System.Windows.Controls.Image qrImg = new System.Windows.Controls.Image
            {
                Width = 186,
                Height = 186,
                Source = QrCodeEncoder.RenderToBitmapSource(_server.ShareUrl, 6, 3)
            };
            RenderOptions.SetBitmapScalingMode(qrImg, BitmapScalingMode.NearestNeighbor);
            qrFrame.Child = qrImg;
            Grid.SetRow(qrFrame, 1);
            root.Children.Add(qrFrame);

            Border infoBox = new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = _palette.InputBackground,
                BorderBrush = _palette.SubCardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 2, 0, 8)
            };
            StackPanel infoStack = new StackPanel();
            infoStack.Children.Add(new TextBlock
            {
                Text = _server.ShareUrl,
                FontSize = 10,
                Foreground = _palette.AccentBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            _payloadPreview = new TextBlock
            {
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = _palette.TextPrimary,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 3, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            infoStack.Children.Add(_payloadPreview);
            infoStack.Children.Add(new TextBlock
            {
                Text = "Dosyayı bu pencereye sürükleyip bırakabilirsiniz",
                FontSize = 9.5,
                Foreground = _palette.TextMuted,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0)
            });
            infoBox.Child = infoStack;
            Grid.SetRow(infoBox, 2);
            root.Children.Add(infoBox);

            Grid btnRow = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Button clipBtn = WidgetBase.CreateFlatButton(
                new TextBlock { Text = "Panodan Al", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = _palette.TextPrimary },
                9, new Thickness(8, 6, 8, 6));
            clipBtn.Background = _palette.ButtonBackground;
            clipBtn.BorderBrush = _palette.SubCardBorder;
            clipBtn.Click += delegate(object s, RoutedEventArgs e) { LoadFromClipboard(); };
            Grid.SetColumn(clipBtn, 0);
            btnRow.Children.Add(clipBtn);

            Button fileBtn = WidgetBase.CreateFlatButton(
                new TextBlock { Text = "Dosya Seç...", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = _palette.TextOnAccent },
                9, new Thickness(8, 6, 8, 6));
            fileBtn.Background = _palette.AccentBrush;
            fileBtn.BorderBrush = _palette.AccentBrush;
            fileBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                OpenFileDialog dlg = new OpenFileDialog();
                dlg.Title = "Telefona gönderilecek dosyayı seçin";
                if (dlg.ShowDialog() == true) SetSharedFile(dlg.FileName);
            };
            Grid.SetColumn(fileBtn, 2);
            btnRow.Children.Add(fileBtn);
            Grid.SetRow(btnRow, 3);
            root.Children.Add(btnRow);

            _statusText = new TextBlock
            {
                Text = "Aynı Wi-Fi üzerinden kamerayla okutun (5 dk)",
                FontSize = 9.5,
                Foreground = _palette.TextMuted,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(_statusText, 4);
            root.Children.Add(_statusText);

            card.Child = root;
            Content = card;

            DragOver += delegate(object s, DragEventArgs e)
            {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            Drop += delegate(object s, DragEventArgs e)
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (files != null && files.Length > 0) SetSharedFile(files[0]);
                }
            };
            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) Close();
            };

            if (!string.IsNullOrWhiteSpace(initialText))
            {
                SetSharedText(initialText);
            }
            else
            {
                LoadFromClipboard();
            }

            _autoCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
            _autoCloseTimer.Tick += delegate(object s, EventArgs e)
            {
                _autoCloseTimer.Stop();
                Close();
            };
            _autoCloseTimer.Start();

            Closed += delegate(object s, EventArgs e)
            {
                _autoCloseTimer.Stop();
                _server.Dispose();
            };
        }

        public void SetSharedText(string text)
        {
            _server.SetTextPayload(text);
            string clean = (text ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            if (clean.Length > 38) clean = clean.Substring(0, 35) + "...";
            _payloadPreview.Text = string.IsNullOrEmpty(clean) ? "Metin boş — dosya seçebilir veya telefondan atabilirsiniz" : ("Metin: " + clean);
        }

        public void SetSharedFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            _server.SetFilePayload(path);
            _payloadPreview.Text = "Dosya: " + Path.GetFileName(path);
            _statusText.Foreground = _palette.AccentBrush;
            _statusText.Text = "Dosya indirilmeye hazır";
        }

        private void LoadFromClipboard()
        {
            try
            {
                if (Clipboard.ContainsFileDropList())
                {
                    System.Collections.Specialized.StringCollection list = Clipboard.GetFileDropList();
                    if (list != null && list.Count > 0 && File.Exists(list[0]))
                    {
                        SetSharedFile(list[0]);
                        return;
                    }
                }
                if (Clipboard.ContainsText())
                {
                    SetSharedText(Clipboard.GetText());
                    return;
                }
            }
            catch
            {
            }
            SetSharedText("");
        }
    }
}
