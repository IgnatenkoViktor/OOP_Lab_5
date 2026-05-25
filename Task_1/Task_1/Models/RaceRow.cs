using System.Windows.Media;

namespace Task_1.Models;

public sealed class RaceRow
{
    public int Place { get; init; }

    public int PositionX { get; init; }

    public Brush ColorBrush { get; init; } = Brushes.Transparent;

    public string ColorName { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public TimeSpan RaceTime { get; init; }

    public double Coefficient { get; init; }

    public double BetExpense { get; init; }

    public string Status { get; init; } = string.Empty;
}