using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace Task_1.Models;

public sealed class Horse : INotifyPropertyChanged
{
    private const double MinAccelerationFactor = 0.72;
    private const double MaxAccelerationFactor = 1.24;

    private double _positionX;
    private double _acceleration;
    private double _raceSpeed;
    private double _paceModifier = 1;
    private int _paceFramesLeft;
    private TimeSpan _raceTime;
    private double _coefficient;
    private double _betExpense;
    private int _finishPlace;

    public Horse(string name, Color color, double baseSpeed, double coefficient)
    {
        Name = name;
        Color = color;
        BaseSpeed = baseSpeed;
        Coefficient = coefficient;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Name { get; private set; }

    public Color Color { get; private set; }

    public TimeSpan RaceTime
    {
        get => _raceTime;
        private set => SetField(ref _raceTime, value);
    }

    public double BaseSpeed { get; }

    public double RaceSpeed
    {
        get => _raceSpeed;
        private set => SetField(ref _raceSpeed, value);
    }

    public double PositionX
    {
        get => _positionX;
        private set => SetField(ref _positionX, value);
    }

    public double Acceleration
    {
        get => _acceleration;
        private set => _acceleration = value;
    }

    public double Coefficient
    {
        get => _coefficient;
        private set => SetField(ref _coefficient, value);
    }

    public double BetExpense
    {
        get => _betExpense;
        private set => SetField(ref _betExpense, value);
    }

    public int FinishPlace
    {
        get => _finishPlace;
        private set => SetField(ref _finishPlace, value);
    }

    public double LaneY { get; private set; }

    public int FrameIndex { get; private set; }

    public bool IsFinished => FinishPlace > 0;

    public Task ChangeAccelerationAsync(double leaderPositionX, double finishX, CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (IsFinished)
            {
                Acceleration = 0;
                return;
            }

            if (_paceFramesLeft <= 0)
            {
                _paceFramesLeft = Random.Shared.Next(8, 24);
                _paceModifier = NextDouble(0.72, 1.34);
            }

            _paceFramesLeft--;

            var factor = MinAccelerationFactor + Random.Shared.NextDouble() * (MaxAccelerationFactor - MinAccelerationFactor);
            var sprintBonus = Random.Shared.NextDouble() < 0.16
                ? NextDouble(0.45, 2.20)
                : 0;
            var stumbleModifier = Random.Shared.NextDouble() < 0.10
                ? NextDouble(0.45, 0.82)
                : 1;
            var leaderGap = Math.Max(0, leaderPositionX - PositionX);
            var comebackModifier = 1 + Math.Clamp(leaderGap / finishX, 0, 0.30);

            Acceleration = Math.Max(2.4, RaceSpeed * _paceModifier * factor * stumbleModifier * comebackModifier + sprintBonus);
        }, cancellationToken);
    }

    public void ResetForRace(double startX, double laneY)
    {
        PositionX = startX;
        LaneY = laneY;
        RaceTime = TimeSpan.Zero;
        FinishPlace = 0;
        Acceleration = 0;
        RaceSpeed = Math.Round(Math.Clamp(BaseSpeed * NextDouble(0.84, 1.18), 5.4, 10.4), 2);
        _paceModifier = NextDouble(0.85, 1.15);
        _paceFramesLeft = Random.Shared.Next(4, 16);
        FrameIndex = 0;
        OnPropertyChanged(nameof(IsFinished));
        OnPropertyChanged(nameof(LaneY));
        OnPropertyChanged(nameof(FrameIndex));
    }

    public void SetLane(double laneY)
    {
        LaneY = laneY;
        OnPropertyChanged(nameof(LaneY));
    }

    public bool Advance(double finishX, TimeSpan elapsed)
    {
        if (IsFinished)
        {
            return false;
        }

        PositionX = Math.Min(finishX, PositionX + Acceleration);
        RaceTime = elapsed;
        FrameIndex = (FrameIndex + 1) % 12;
        OnPropertyChanged(nameof(FrameIndex));

        return PositionX >= finishX;
    }

    public void MarkFinished(int place, TimeSpan elapsed)
    {
        FinishPlace = place;
        RaceTime = elapsed;
        Acceleration = 0;
        OnPropertyChanged(nameof(IsFinished));
    }

    public void SetBetExpense(double value)
    {
        BetExpense = Math.Max(0, value);
    }

    public void RecalculateCoefficientAfterRace(int totalParticipants)
    {
        if (FinishPlace <= 0)
        {
            return;
        }

        var middlePlace = (totalParticipants + 1) / 2.0;
        var placeInfluence = (FinishPlace - middlePlace) * 0.20;
        var marketNoise = NextDouble(-0.35, 0.35);
        Coefficient = Math.Round(Math.Clamp(Coefficient + placeInfluence + marketNoise, 1.20, 6.50), 2);
    }

    private static double NextDouble(double min, double max)
    {
        return min + Random.Shared.NextDouble() * (max - min);
    }

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        OnPropertyChanged(propertyName);
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}