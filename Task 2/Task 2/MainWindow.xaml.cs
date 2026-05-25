using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Task_2
{
    public partial class MainWindow : Window
    {
        const int CanvasWidth = 520;
        const int CanvasHeight = 480;

        List<Point> sites = new List<Point>();
        WriteableBitmap? bitmap = null;
        Random rng = new Random();
        Stopwatch sw = new Stopwatch();
        object bitmapLock = new object();
        Image? drawArea;
        TextBlock? tbSitesCount, tbElapsed, tbCpu, tbMemory;
        TextBox? tbGenerateCount, tbRemovePercent;
        RadioButton? rbSingle;
        ComboBox? cbMetric;
        ItemsControl? icCounts;

        public MainWindow()
        {
            try
            {
                InitializeComponent();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to initialize MainWindow XAML:\n" + ex.ToString(), "Initialization error", MessageBoxButton.OK, MessageBoxImage.Error);
                throw;
            }
            drawArea = (Image)FindName("DrawArea");
            tbSitesCount = (TextBlock)FindName("TbSitesCount");
            tbElapsed = (TextBlock)FindName("TbElapsed");
            tbCpu = (TextBlock)FindName("TbCpu");
            tbMemory = (TextBlock)FindName("TbMemory");
            tbGenerateCount = (TextBox)FindName("TbGenerateCount");
            tbRemovePercent = (TextBox)FindName("TbRemovePercent");
            rbSingle = (RadioButton)FindName("RbSingle");
            cbMetric = (ComboBox)FindName("CbMetric");
            icCounts = (ItemsControl)FindName("IcCounts");
            EnsureBitmap();
            Redraw();
        }

        void EnsureBitmap()
        {
            lock (bitmapLock)
            {
                if (bitmap != null) return;
                if (drawArea == null) drawArea = (Image)FindName("DrawArea");
                if (!Dispatcher.CheckAccess())
                {
                    Dispatcher.Invoke(() =>
                    {
                        if (bitmap == null)
                        {
                            bitmap = new WriteableBitmap(CanvasWidth, CanvasHeight, 96, 96, PixelFormats.Bgra32, null);
                            if (drawArea != null) drawArea.Source = bitmap;
                        }
                    });
                }
                else
                {
                    bitmap = new WriteableBitmap(CanvasWidth, CanvasHeight, 96, 96, PixelFormats.Bgra32, null);
                    if (drawArea != null) drawArea.Source = bitmap;
                }
            }
        }

        void DrawArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            var p = e.GetPosition(drawArea);
            sites.Add(new Point(p.X, p.Y));
            if (tbSitesCount != null) tbSitesCount.Text = "Sites: " + sites.Count;
            Redraw();
        }

        void DrawArea_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            var p = e.GetPosition(drawArea);
            Point? found = null;
            double best = double.MaxValue;
            foreach (var s in sites)
            {
                double d = Distance(s, p);
                if (d < best) { best = d; found = s; }
            }
            if (found.HasValue && best < 8)
            {
                sites.Remove(found.Value);
                if (tbSitesCount != null) tbSitesCount.Text = "Sites: " + sites.Count;
                Redraw();
            }
        }

        void BtnGenerate_Click(object sender, RoutedEventArgs e)
        {
            if (!int.TryParse(tbGenerateCount?.Text, out int n)) n = 50;
            for (int i = 0; i < n; i++)
            {
                sites.Add(new Point(rng.Next(0, CanvasWidth), rng.Next(0, CanvasHeight)));
            }
            if (tbSitesCount != null) tbSitesCount.Text = "Sites: " + sites.Count;
            Redraw();
        }

        void BtnClear_Click(object sender, RoutedEventArgs e)
        {
            sites.Clear();
            if (tbSitesCount != null) tbSitesCount.Text = "Sites: 0";
            Redraw();
        }

        void BtnRedraw_Click(object sender, RoutedEventArgs e) => Redraw();

        void CbMetric_SelectionChanged(object sender, SelectionChangedEventArgs e) => Redraw();

        void BtnCounts_Click(object sender, RoutedEventArgs e)
        {
            var counts = ComputeCounts();
            if (icCounts == null) return;
            icCounts.Items.Clear();
            var localSites = sites.ToArray();
            for (int i = 0; i < counts.Length; i++)
            {
                var color = ColorFromIndex(i);
                var panel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2) };
                var rect = new Rectangle { Width = 18, Height = 14, Fill = new SolidColorBrush(color), Stroke = Brushes.Black, StrokeThickness = 0.5, Margin = new Thickness(0,0,6,0) };
                var tb = new TextBlock { Text = $"#{i}: {counts[i]}", VerticalAlignment = VerticalAlignment.Center };
                panel.Children.Add(rect);
                panel.Children.Add(tb);
                icCounts.Items.Add(panel);
            }
        }

        void BtnRemovePct_Click(object sender, RoutedEventArgs e)
        {
            if (!int.TryParse(tbRemovePercent?.Text, out int pct)) pct = 20;
            var counts = ComputeCounts();
            int keep = (int)Math.Ceiling(sites.Count * (100 - pct) / 100.0);
            var indexed = sites.Select((s, i) => new { s, i, count = counts[i] }).OrderByDescending(x => x.count).Take(keep).Select(x => x.s).ToList();
            sites = indexed;
            if (tbSitesCount != null) tbSitesCount.Text = "Sites: " + sites.Count;
            Redraw();
        }

        int[] ComputeCounts()
        {
            int m = sites.Count;
            var cnt = new int[m];
            if (m == 0) return cnt;
            for (int y = 0; y < CanvasHeight; y++)
            for (int x = 0; x < CanvasWidth; x++)
            {
                int best = -1; double bd = double.MaxValue;
                var p = new Point(x + 0.5, y + 0.5);
                for (int i = 0; i < m; i++)
                {
                    double d = Distance(sites[i], p);
                    if (d < bd) { bd = d; best = i; }
                }
                if (best >= 0) cnt[best]++;
            }
            return cnt;
        }

        void Redraw()
        {
            EnsureBitmap();
            var cpuBefore = Process.GetCurrentProcess().TotalProcessorTime;
            sw.Restart();
            if (rbSingle != null && rbSingle.IsChecked == true)
            {
                RenderSingle();
            }
            else
            {
                RenderMulti();
            }
            sw.Stop();
            if (tbElapsed != null) tbElapsed.Text = "Час виконання: " + sw.Elapsed.ToString();
            var cpuAfter = Process.GetCurrentProcess().TotalProcessorTime;
            var cpuElapsed = cpuAfter - cpuBefore;
            if (tbCpu != null) tbCpu.Text = "Час CPU: " + cpuElapsed.ToString();
            if (tbMemory != null) tbMemory.Text = "Memory: " + (Process.GetCurrentProcess().PrivateMemorySize64 / 1024 / 1024) + " MB";
            if (tbSitesCount != null) tbSitesCount.Text = "Sites: " + sites.Count;
        }

        double Distance(Point a, Point b)
        {
            if (cbMetric != null && cbMetric.SelectedIndex == 1)
                return Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);
            double dx = a.X - b.X, dy = a.Y - b.Y; return Math.Sqrt(dx * dx + dy * dy);
        }

        void RenderSingle()
        {
            EnsureBitmap();
            int pixels = CanvasWidth * CanvasHeight;
            int[] colors = new int[pixels];
            var localSites = sites.ToArray();
            bool useManhattan = (cbMetric != null && cbMetric.SelectedIndex == 1);
            var siteColors = Enumerable.Range(0, localSites.Length).Select(i => ColorToInt(ColorFromIndex(i))).ToArray();
            Parallel.For(0, CanvasHeight, y =>
            {
                for (int x = 0; x < CanvasWidth; x++)
                {
                    int best = -1; double bd = double.MaxValue;
                    double px = x + 0.5, py = y + 0.5;
                    for (int i = 0; i < localSites.Length; i++)
                    {
                        double d;
                        if (useManhattan)
                            d = Math.Abs(localSites[i].X - px) + Math.Abs(localSites[i].Y - py);
                        else
                        {
                            double dx = localSites[i].X - px, dy = localSites[i].Y - py;
                            d = Math.Sqrt(dx * dx + dy * dy);
                        }
                        if (d < bd) { bd = d; best = i; }
                    }
                    colors[y * CanvasWidth + x] = (best >= 0) ? siteColors[best] : ColorToInt(Colors.White);
                }
            });

            Dispatcher.Invoke(() =>
            {
                EnsureBitmap();
                bitmap.Lock();
                IntPtr pBack = bitmap.BackBuffer;
                System.Runtime.InteropServices.Marshal.Copy(colors, 0, pBack, colors.Length);
                bitmap.AddDirtyRect(new Int32Rect(0, 0, CanvasWidth, CanvasHeight));
                bitmap.Unlock();
            });
        }

        void RenderMulti()
        {
            EnsureBitmap();
            int tiles = Environment.ProcessorCount * 2;
            int tileH = CanvasHeight / tiles;
            int[] colors = new int[CanvasWidth * CanvasHeight];
            var localSites = sites.ToArray();
            bool useManhattan = (cbMetric != null && cbMetric.SelectedIndex == 1);
            var siteColors = Enumerable.Range(0, localSites.Length).Select(i => ColorToInt(ColorFromIndex(i))).ToArray();
            Parallel.For(0, tiles, t =>
            {
                int y0 = t * tileH;
                int y1 = (t == tiles - 1) ? CanvasHeight : y0 + tileH;
                for (int y = y0; y < y1; y++)
                for (int x = 0; x < CanvasWidth; x++)
                {
                    int best = -1; double bd = double.MaxValue;
                    double px = x + 0.5, py = y + 0.5;
                    for (int i = 0; i < localSites.Length; i++)
                    {
                        double d;
                        if (useManhattan)
                            d = Math.Abs(localSites[i].X - px) + Math.Abs(localSites[i].Y - py);
                        else
                        {
                            double dx = localSites[i].X - px, dy = localSites[i].Y - py;
                            d = Math.Sqrt(dx * dx + dy * dy);
                        }
                        if (d < bd) { bd = d; best = i; }
                    }
                    colors[y * CanvasWidth + x] = (best >= 0) ? siteColors[best] : ColorToInt(Colors.White);
                }
            });

            Dispatcher.Invoke(() =>
            {
                EnsureBitmap();
                bitmap.Lock();
                System.Runtime.InteropServices.Marshal.Copy(colors, 0, bitmap.BackBuffer, colors.Length);
                bitmap.AddDirtyRect(new Int32Rect(0, 0, CanvasWidth, CanvasHeight));
                bitmap.Unlock();
            });
        }

        Color ColorFromIndex(int i)
        {
            int x = i * 9973 + 12345;
            byte r = (byte)((x >> 0) & 0xFF);
            byte g = (byte)((x >> 8) & 0xFF);
            byte b = (byte)((x >> 16) & 0xFF);
            r = (byte)(40 + r % 190);
            g = (byte)(40 + g % 190);
            b = (byte)(40 + b % 190);
            return Color.FromArgb(255, r, g, b);
        }

        int ColorToInt(Color c)
        {
            return (c.A << 24) | (c.R << 16) | (c.G << 8) | c.B;
        }
    }
}