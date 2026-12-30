namespace KernelAutomata.Core.Analysis;

public enum Birth { Start, Split, Appeared }

public enum End { Alive, Died, Merged }

/// <summary>A creature at one moment. Position in world units, not wrapped, so paths stay continuous. In a volume Area is the volume.</summary>
/// <param name="Jumped">It split or merged since the last sighting, which moves its centre without any motion.</param>
public readonly record struct Sighting(long Step, double X, double Y, double Area, double Elongation, double Stretch, int Holes, bool Spans, bool Jumped)
{
    public double Z { get; init; }

    public int Meshes { get; init; }
}

/// <summary>How a creature moved recently. Times are in units of simulated time, not steps.</summary>
/// <param name="Speed">Average speed along its path.</param>
/// <param name="Drift">Speed in a straight line from start to end; far below the speed for circling creatures.</param>
/// <param name="Turning">
/// Degrees per unit of time; 0 when there is no steady turn. Positive is clockwise in the picture. In a volume there is no
/// clockwise; there positive means that it moves like a corkscrew for the right hand, or in a flat curve.
/// </param>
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

        double time = 0, path = 0, cos = 0, turningTime = 0;
        (double X, double Y, double Z) drift = default, sin = default; // the sine of a turn, as a vector along its axis
        int turns = 0;
        (double X, double Y, double Z, double Middle)? before = null;
        for (int i = first + 1; i < end; i++)
        {
            Sighting a = Sightings[i - 1], b = Sightings[i];
            if (a.Spans || b.Spans || b.Jumped)
            {
                before = null;
                continue;
            }
            double x = b.X - a.X, y = b.Y - a.Y, z = b.Z - a.Z, length = Length((x, y, z)), duration = (b.Step - a.Step) * dt;
            time += duration;
            path += length;
            drift = (drift.X + x, drift.Y + y, drift.Z + z);
            if (length / duration < StillSpeed)
            {
                before = null;
                continue;
            }
            double middle = (a.Step + b.Step) * dt / 2;
            if (before is var (px, py, pz, previous))
            {
                double lengths = length * Length((px, py, pz));
                cos += (px * x + py * y + pz * z) / lengths;
                sin = (sin.X + (py * z - pz * y) / lengths, sin.Y + (pz * x - px * z) / lengths, sin.Z + (px * y - py * x) / lengths);
                turningTime += middle - previous;
                turns++;
            }
            before = (x, y, z, middle);
        }

        if (time <= 0) return default;
        double sine = Length(sin);
        double turning = turns >= 3 && Math.Sqrt(cos * cos + sine * sine) >= SteadyTurn * turns
            ? Math.Atan2(sine, cos) * 180 / Math.PI / (turningTime / turns) : 0;
        bool flat = sin.X == 0 && sin.Y == 0;
        double hand = flat ? sin.Z : sin.X * drift.X + sin.Y * drift.Y + sin.Z * drift.Z;
        return new Motion(path / time, Length(drift) / time, hand < 0 ? -turning : turning);
    }

    private static double Length((double X, double Y, double Z) v) => Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);
}
