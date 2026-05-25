using Task_1.Models;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Image = System.Windows.Controls.Image;

namespace Task_1;

public partial class MainWindow : Window
{
    private const int FrameCount = 12;
    private const int TargetFrameMilliseconds = 40;
    private const double TrackWidth = 1800;
    private const double TrackHeight = 520;
    private const double StartX = 34;
    private const double FinishLineX = TrackWidth - 78;

    private readonly ObservableCollection<Horse> _horses = [];
    private readonly Dictionary<Horse, Image> _horseImages = [];
    private readonly Dictionary<Horse, TextBlock> _horseLabels = [];
    private readonly Dictionary<Horse, BitmapSource[]> _spriteFrames = [];
    private readonly Stopwatch _raceWatch = new();

    private readonly (string Name, Color Color)[] _colorPalette =
    [
        ("Червоний", Colors.Crimson),
        ("Синій", Colors.RoyalBlue),
        ("Зелений", Colors.SeaGreen),
        ("Жовтий", Colors.Goldenrod),
        ("Фіолетовий", Colors.MediumOrchid),
        ("Бірюзовий", Colors.DarkTurquoise),
        ("Помаранчевий", Colors.OrangeRed),
        ("Рожевий", Colors.DeepPink)
    ];

    private readonly string[] _horseNames =
    [
        "Lucky",
        "Ranger",
        "Willow",
        "Tucker",
        "Flash"
    ];

    private CancellationTokenSource? _raceCancellation;
    private bool _isRaceRunning;
    private int _finishCounter;
    private double _balance = 1000;
    private Horse? _pendingBetHorse;
    private double _pendingStake;
    private Horse? _activeBetHorse;
    private double _activeStake;
    private double _activeCoefficient;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = this;

        ParticipantCountListBox.ItemsSource = Enumerable.Range(2, 4).ToArray();
        ParticipantCountListBox.SelectedItem = 4;

        if (_horses.Count == 0)
        {
            CreateParticipants(4);
        }

        UpdateBalanceText();
        UpdateBetInfo();
    }

    public ObservableCollection<RaceRow> RankingRows { get; } = [];

    private double HorseHeight => Math.Clamp((TrackHeight - 165) / Math.Max(_horses.Count, 1) * 0.92, 52, 84);

    private double HorseWidth => HorseHeight * 1.53;

    private double FinishX => FinishLineX - HorseWidth + 6;

    private void CreateParticipants(int count)
    {
        if (_isRaceRunning)
        {
            return;
        }

        _horses.Clear();
        _pendingBetHorse = null;
        _pendingStake = 0;
        _activeBetHorse = null;
        _activeStake = 0;
        _activeCoefficient = 0;

        for (var index = 0; index < count; index++)
        {
            var speed = NextDouble(7.0, 8.1);
            var coefficient = Math.Round(NextDouble(1.45, 4.80), 2);
            var colorInfo = _colorPalette[index % _colorPalette.Length];

            _horses.Add(new Horse(
                _horseNames[index % _horseNames.Length],
                colorInfo.Color,
                speed,
                coefficient));
        }

        ResetHorsePositions();
        RebuildTrack();
        RefreshRanking();

        BetHorseComboBox.ItemsSource = _horses;
        BetHorseComboBox.SelectedIndex = _horses.Count > 0 ? 0 : -1;

        RaceStateTextBlock.Text = $"Готово до старту: {_horses.Count} учасників.";
        UpdateBetInfo();
    }

    private async void StartButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isRaceRunning)
        {
            return;
        }

        await RunRaceAsync();
    }

    private async Task RunRaceAsync()
    {
        if (_pendingStake > _balance)
        {
            MessageBox.Show("Сума ставки більша за поточний баланс.", "Ставка", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _isRaceRunning = true;
        _finishCounter = 0;
        _raceCancellation?.Cancel();
        _raceCancellation = new CancellationTokenSource();

        StartButton.IsEnabled = false;
        ParticipantCountListBox.IsEnabled = false;
        SetBetControlsEnabled(false);

        _activeBetHorse = _pendingBetHorse;
        _activeStake = _pendingStake;
        _activeCoefficient = _activeBetHorse?.Coefficient ?? 0;

        foreach (var horse in _horses)
        {
            horse.SetBetExpense(horse == _activeBetHorse ? _activeStake : 0);
        }

        if (_activeBetHorse is not null && _activeStake > 0)
        {
            _balance -= _activeStake;
        }

        ResetHorsePositions();
        RebuildTrack();
        UpdateBalanceText();
        UpdateBetInfo();
        RaceStateTextBlock.Text = "Гонка триває...";

        _raceWatch.Restart();

        try
        {
            while (_horses.Any(horse => !horse.IsFinished))
            {
                var frameStart = Stopwatch.GetTimestamp();
                var leaderPosition = _horses
                    .Where(horse => !horse.IsFinished)
                    .Select(horse => horse.PositionX)
                    .DefaultIfEmpty(FinishX)
                    .Max();
                var accelerationTasks = _horses
                    .Select(horse => horse.ChangeAccelerationAsync(leaderPosition, FinishX, _raceCancellation.Token))
                    .ToArray();

                await Task.WhenAll(accelerationTasks);

                RenderSimulationFrame();
                RefreshRanking();

                var elapsedMilliseconds = Stopwatch.GetElapsedTime(frameStart).TotalMilliseconds;
                var delay = TargetFrameMilliseconds - (int)elapsedMilliseconds;

                if (delay > 0)
                {
                    await Task.Delay(delay, _raceCancellation.Token);
                }
            }
        }
        catch (OperationCanceledException)
        {
            RaceStateTextBlock.Text = "Гонку зупинено.";
        }
        finally
        {
            _raceWatch.Stop();
            _isRaceRunning = false;
            StartButton.IsEnabled = true;
            ParticipantCountListBox.IsEnabled = true;
            SetBetControlsEnabled(true);

            if (_horses.All(horse => horse.IsFinished))
            {
                CompleteRace();
            }
        }
    }

    private void CompleteRace()
    {
        var winner = _horses.OrderBy(horse => horse.FinishPlace).First();
        var betResult = "Ставок на цю гонку не було.";

        if (_activeBetHorse is not null && _activeStake > 0)
        {
            if (_activeBetHorse == winner)
            {
                var payout = Math.Round(_activeStake * _activeCoefficient, 2);
                _balance += payout;
                betResult = $"Ставка зіграла: +{payout.ToString("0.00", CultureInfo.InvariantCulture)} грн.";
            }
            else
            {
                betResult = $"Ставка на {_activeBetHorse.Name} не зіграла.";
            }
        }

        foreach (var horse in _horses)
        {
            horse.RecalculateCoefficientAfterRace(_horses.Count);
        }

        _pendingBetHorse = null;
        _pendingStake = 0;
        _activeBetHorse = null;
        _activeStake = 0;
        _activeCoefficient = 0;

        RefreshRanking();
        UpdateBalanceText();
        BetInfoTextBlock.Text = betResult;
        RaceStateTextBlock.Text = $"Переміг {winner.Name}. Час: {FormatTime(winner.RaceTime)}. {betResult}";
    }

    private void RenderSimulationFrame()
    {
        foreach (var horse in _horses)
        {
            if (horse.Advance(FinishX, _raceWatch.Elapsed))
            {
                horse.MarkFinished(++_finishCounter, _raceWatch.Elapsed);
            }
        }
        RenderHorses();
        ApplyCamera();
    }

    private void ResetHorsePositions()
    {
        for (var index = 0; index < _horses.Count; index++)
        {
            _horses[index].ResetForRace(StartX, GetLaneY(index));
        }
    }

    private void RebuildTrack()
    {
        RaceCanvas.Children.Clear();
        _horseImages.Clear();
        _horseLabels.Clear();
        _spriteFrames.Clear();

        RaceCanvas.Width = TrackWidth;
        RaceCanvas.Height = TrackHeight;

        RaceCanvas.Children.Add(new Image
        {
            Source = LoadBitmap("Images/Background/Track.png"),
            Width = TrackWidth,
            Height = TrackHeight,
            Stretch = Stretch.Fill
        });

        AddLaneLines();
        AddFinishLine();

        foreach (var horse in _horses)
        {
            var frames = CreateTintedFrames(horse.Color);
            _spriteFrames[horse] = frames;

            var image = new Image
            {
                Width = HorseWidth,
                Height = HorseHeight,
                Source = frames[0],
                Stretch = Stretch.Uniform
            };

            var labelBrush = new SolidColorBrush(Color.FromArgb(225, horse.Color.R, horse.Color.G, horse.Color.B));
            var label = new TextBlock
            {
                Text = horse.Name,
                Background = labelBrush,
                Foreground = Brushes.White,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(6, 2, 6, 2)
            };

            RaceCanvas.Children.Add(label);
            RaceCanvas.Children.Add(image);
            _horseImages[horse] = image;
            _horseLabels[horse] = label;
        }

        RenderHorses();
        ApplyCamera();
    }

    private void AddLaneLines()
    {
        for (var index = 0; index < _horses.Count; index++)
        {
            var lineY = GetLaneY(index) + HorseHeight - 3;
            RaceCanvas.Children.Add(new Line
            {
                X1 = 0,
                X2 = TrackWidth,
                Y1 = lineY,
                Y2 = lineY,
                Stroke = Brushes.White,
                StrokeThickness = 2,
                Opacity = 0.45
            });
        }
    }

    private void AddFinishLine()
    {
        var finishLine = new Rectangle
        {
            Width = 6,
            Height = TrackHeight,
            Fill = new SolidColorBrush(Color.FromArgb(210, 255, 255, 255))
        };

        RaceCanvas.Children.Add(finishLine);
        Canvas.SetLeft(finishLine, FinishLineX);
        Canvas.SetTop(finishLine, 0);

        var finishText = new TextBlock
        {
            Text = "FINISH",
            Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.FromArgb(170, 25, 25, 25)),
            Padding = new Thickness(8, 3, 8, 3),
            FontWeight = FontWeights.Bold,
            RenderTransform = new RotateTransform(-90)
        };

        RaceCanvas.Children.Add(finishText);
        Canvas.SetLeft(finishText, FinishLineX + 14);
        Canvas.SetTop(finishText, TrackHeight / 2 + 36);
    }

    private void RenderHorses()
    {
        foreach (var horse in _horses)
        {
            if (!_horseImages.TryGetValue(horse, out var image) ||
                !_horseLabels.TryGetValue(horse, out var label) ||
                !_spriteFrames.TryGetValue(horse, out var frames))
            {
                continue;
            }

            image.Width = HorseWidth;
            image.Height = HorseHeight;
            image.Source = frames[horse.FrameIndex % frames.Length];

            Canvas.SetLeft(image, horse.PositionX);
            Canvas.SetTop(image, horse.LaneY);

            Canvas.SetLeft(label, horse.PositionX + 4);
            Canvas.SetTop(label, Math.Max(4, horse.LaneY - 24));
        }
    }

    private double GetLaneY(int index)
    {
        const double top = 168;
        var bottom = TrackHeight - HorseHeight - 26;

        if (_horses.Count <= 1)
        {
            return top;
        }

        return top + ((bottom - top) / (_horses.Count - 1) * index);
    }

    private void RefreshRanking()
    {
        var orderedRows = _horses
            .OrderByDescending(horse => horse.PositionX)
            .ThenBy(horse => horse.FinishPlace == 0 ? int.MaxValue : horse.FinishPlace)
            .Select((horse, index) => new RaceRow
            {
                Place = horse.FinishPlace > 0 ? horse.FinishPlace : index + 1,
                PositionX = (int)Math.Round(horse.PositionX),
                ColorBrush = CreateFrozenBrush(horse.Color),
                ColorName = GetColorName(horse.Color),
                Name = horse.Name,
                RaceTime = horse.RaceTime,
                Coefficient = horse.Coefficient,
            BetExpense = horse.BetExpense
            })
            .ToList();

        RankingRows.Clear();

        foreach (var row in orderedRows)
        {
            RankingRows.Add(row);
        }
    }

    private void ParticipantCountListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ParticipantCountListBox.SelectedItem is int count)
        {
            CreateParticipants(count);
        }
    }



    private Horse? GetCameraTargetHorse()
    {
        return _horses
            .OrderByDescending(horse => horse.PositionX)
            .ThenBy(horse => horse.FinishPlace == 0 ? int.MaxValue : horse.FinishPlace)
            .FirstOrDefault();
    }

    private void ApplyCamera()
    {
        if (!IsLoaded || TrackViewport.ActualWidth <= 1)
        {
            return;
        }

        var horse = GetCameraTargetHorse();

        if (horse is null)
        {
            TrackScrollViewer.ScrollToHorizontalOffset(0);
            return;
        }

        var targetOffset = horse.PositionX - ((TrackViewport.ActualWidth - HorseWidth) / 2);
        var maxOffset = Math.Max(0, TrackWidth - TrackViewport.ActualWidth);
        TrackScrollViewer.ScrollToHorizontalOffset(Math.Clamp(targetOffset, 0, maxOffset));
    }

    private void PlaceBetButton_Click(object sender, RoutedEventArgs e)
    {
        TryPlaceBet();
    }

    private void TryPlaceBet()
    {
        if (_isRaceRunning)
        {
            MessageBox.Show("Ставки можна змінювати тільки до старту гонки.", "Ставка", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (BetHorseComboBox.SelectedItem is not Horse selectedHorse)
        {
            return;
        }

        if (!TryReadMoney(BetAmountTextBox.Text, out var stake) || stake <= 0)
        {
            MessageBox.Show("Введіть коректну суму ставки.", "Ставка", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (stake > _balance)
        {
            MessageBox.Show("Сума ставки більша за поточний баланс.", "Ставка", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _pendingBetHorse = selectedHorse;
        _pendingStake = Math.Round(stake, 2);

        foreach (var horse in _horses)
        {
            horse.SetBetExpense(horse == _pendingBetHorse ? _pendingStake : 0);
        }

        RefreshRanking();
        UpdateBetInfo();
    }


    private void SetBetControlsEnabled(bool isEnabled)
    {
        BetHorseComboBox.IsEnabled = isEnabled;
        BetAmountTextBox.IsEnabled = isEnabled;
        PlaceBetButton.IsEnabled = isEnabled;
    }

    private void UpdateBalanceText()
    {
        BalanceTextBlock.Text = $"{_balance.ToString("0.00", CultureInfo.InvariantCulture)} грн";
    }

    private void UpdateBetInfo()
    {
        if (_isRaceRunning && _activeBetHorse is not null && _activeStake > 0)
        {
            BetInfoTextBlock.Text =
                $"{_activeStake.ToString("0.00", CultureInfo.InvariantCulture)} грн на {_activeBetHorse.Name} " +
                $"(x{_activeCoefficient.ToString("0.00", CultureInfo.InvariantCulture)}).";
            return;
        }

        if (_pendingBetHorse is not null && _pendingStake > 0)
        {
            BetInfoTextBlock.Text =
                $"{_pendingStake.ToString("0.00", CultureInfo.InvariantCulture)} грн на {_pendingBetHorse.Name} " +
                $"(x{_pendingBetHorse.Coefficient.ToString("0.00", CultureInfo.InvariantCulture)}). " +
                "Сума буде списана після старту.";
            return;
        }

        BetInfoTextBlock.Text = "Ставку ще не вибрано.";
    }

    private static bool TryReadMoney(string text, out double value)
    {
        var normalized = text.Trim().Replace(',', '.');
        return double.TryParse(normalized, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
    }

    private static string FormatTime(TimeSpan time)
    {
        return time.ToString(@"mm\:ss\.ff", CultureInfo.InvariantCulture);
    }

    private string GetColorName(Color color)
    {
        return _colorPalette.FirstOrDefault(item => item.Color == color).Name ?? "Колір";
    }

    private static Brush CreateFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static BitmapSource[] CreateTintedFrames(Color tint)
    {
        var frames = new BitmapSource[FrameCount];

        for (var index = 0; index < FrameCount; index++)
        {
            var baseFrame = LoadBitmap($"Images/Horses/WithOutBorder_{index:0000}.png");
            var maskFrame = LoadBitmap($"Images/HorsesMask/mask_{index:0000}.png");
            frames[index] = CreateTintedFrame(baseFrame, maskFrame, tint);
        }

        return frames;
    }

    private static BitmapImage LoadBitmap(string resourcePath)
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.UriSource = new Uri($"pack://application:,,,/{resourcePath}", UriKind.Absolute);
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private static BitmapSource CreateTintedFrame(BitmapSource baseFrame, BitmapSource maskFrame, Color tint)
    {
        var source = ConvertToBgra32(baseFrame);
        var mask = ConvertToBgra32(maskFrame);
        var width = source.PixelWidth;
        var height = source.PixelHeight;
        var stride = width * 4;
        var pixels = new byte[stride * height];
        var maskPixels = new byte[stride * height];

        source.CopyPixels(pixels, stride, 0);
        mask.CopyPixels(maskPixels, stride, 0);

        for (var index = 0; index < pixels.Length; index += 4)
        {
            var maskAlpha = maskPixels[index + 3];

            if (maskAlpha == 0)
            {
                continue;
            }

            var tintAmount = maskAlpha / 255.0;
            pixels[index] = Blend(pixels[index], tint.B, tintAmount);
            pixels[index + 1] = Blend(pixels[index + 1], tint.G, tintAmount);
            pixels[index + 2] = Blend(pixels[index + 2], tint.R, tintAmount);
        }

        var result = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
        result.Freeze();
        return result;
    }

    private static BitmapSource ConvertToBgra32(BitmapSource source)
    {
        if (source.Format == PixelFormats.Bgra32)
        {
            return source;
        }

        var converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        converted.Freeze();
        return converted;
    }

    private static byte Blend(byte original, byte tint, double amount)
    {
        return (byte)Math.Round((original * (1 - amount)) + (tint * amount));
    }


    private static double NextDouble(double min, double max)
    {
        return min + Random.Shared.NextDouble() * (max - min);
    }
}
