namespace KernelAutomata.Core.Analysis;

public enum Birth { Start, Split, Appeared }

public enum End { Alive, Died, Merged }

/// <summary>A creature at one moment. Position in world units, not wrapped, so paths stay continuous.</summary>
/// <param name="Jumped">It split or merged since the last sighting, which moves its centre without any motion.</param>
public readonly record struct Sighting(long Step, double X, double Y, double Area, double Elongation, double Stretch, int Holes, bool Spans, bool Jumped);

/// <summary>How a creature moved recently. Times are in units of simulated time, not steps.</summary>
/// <param name="Speed">Average speed along its path.</param>
/// <param name="Drift">Speed in a straight line from start to end; far below the speed for circling creatures.</param>
/// <param name="Turning">Degrees per unit of time, positive is clockwise in the picture; 0 when there is no steady turn.</param>
public readonly record struct Motion(double Speed, double Drift, double Turning);

/// <summary>One individual and its history.</summary>
public sealed class Creature(int id, Birth bornBy, int? parent)
{
    private const int MotionSightings = 21;
    private const double StillSpeed = 0.05; // world units per unit of time; slower movement has no direction
    private const double SteadyTurn = 0.7; // 1: every turn is the same, 0: turns are random

    public int Id { get; } = id;

    public Birth BornBy { get; } = bornBy;

    public int? Parent { get; } = parent;

    public End EndedBy { get; internal set; }

    public int? MergedInto { get; internal set; }

    /// <summary>Has existed long enough to count as an individual rather than a passing fragment.</summary>
    public bool Established { get; internal set; }

    public List<Sighting> Sightings { get; } = [];

    public Sighting Last => Sightings[^1];

    /// <summary>Motion over the last sightings, or over the whole life.</summary>
    public Motion MotionOf(double dt, bool wholeLife = false)
    {
        if (Last.Spans) return default;
        return MotionBetween(wholeLife ? 0 : Math.Max(0, Sightings.Count - MotionSightings), Sightings.Count, dt);
    }

    /// <summary>Motion in every stretch of the usual length, from the given sighting on.</summary>
    public IEnumerable<Motion> Motions(double dt, int from)
    {
        for (int end = from + MotionSightings; end <= Sightings.Count; end += MotionSightings - 1)
            yield return MotionBetween(end - MotionSightings, end, dt);
    }

    private Motion MotionBetween(int first, int end, double dt)
    {

        double time = 0, path = 0, driftX = 0, driftY = 0, cos = 0, sin = 0, turningTime = 0;
        int turns = 0;
        (double X, double Y, double Middle)? before = null;
        for (int i = first + 1; i < end; i++)
        {
            Sighting a = Sightings[i - 1], b = Sightings[i];
            if (a.Spans || b.Spans || b.Jumped)
            {
                before = null;
                continue;
            }
            double x = b.X - a.X, y = b.Y - a.Y, length = Math.Sqrt(x * x + y * y), duration = (b.Step - a.Step) * dt;
            time += duration;
            path += length;
            driftX += x;
            driftY += y;
            if (length / duration < StillSpeed)
            {
                before = null;
                continue;
            }
            double middle = (a.Step + b.Step) * dt / 2;
            if (before is var (px, py, previous))
            {
                double angle = Math.Atan2(px * y - py * x, px * x + py * y);
                cos += Math.Cos(angle);
                sin += Math.Sin(angle);
                turningTime += middle - previous;
                turns++;
            }
            before = (x, y, middle);
        }

        if (time <= 0) return default;
        double turning = turns >= 3 && Math.Sqrt(cos * cos + sin * sin) >= SteadyTurn * turns
            ? Math.Atan2(sin, cos) * 180 / Math.PI / (turningTime / turns) : 0;
        return new Motion(path / time, Math.Sqrt(driftX * driftX + driftY * driftY) / time, turning);
    }
}
