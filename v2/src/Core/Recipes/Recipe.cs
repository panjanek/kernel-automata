using System.Text.Json.Serialization;

namespace KernelAutomata.Core.Recipes;

/// <summary>A complete description of a simulation. All lengths are in world units, not pixels.</summary>
public sealed class Recipe
{
    public const int CurrentSchema = 1;

    [JsonRequired] public int Schema { get; set; }

    [JsonRequired] public string Name { get; set; } = "";

    public string? Notes { get; set; }

    [JsonRequired] public WorldSpec World { get; set; } = new();

    [JsonRequired] public string[] Channels { get; set; } = [];

    [JsonRequired] public Dictionary<string, KernelSpec> Kernels { get; set; } = [];

    /// <summary>Weighted sums of kernels applied to channels. These are the inputs of the growth formulas.</summary>
    [JsonRequired] public Dictionary<string, TermSpec[]> Potentials { get; set; } = [];

    public Dictionary<string, double> Params { get; set; } = [];

    /// <summary>One formula per channel: its rate of change per unit of time. Channels that flow may go without.</summary>
    public Dictionary<string, string> Growth { get; set; } = [];

    /// <summary>Further things kernels can see: formulas of the channels and of what matter carries, one value per cell.</summary>
    public Dictionary<string, string>? Signals { get; set; }

    /// <summary>Makes matter move instead of appearing and vanishing, so that its amount stays the same.</summary>
    public FlowSpec? Flow { get; set; }

    /// <summary>
    /// Kinds of matter, each with its own values for some params. Flowing matter takes them along, so every cell follows
    /// the rule of the matter in it. A param that a species does not mention has its usual value.
    /// </summary>
    public Dictionary<string, Dictionary<string, double>>? Species { get; set; }

    [JsonRequired] public InitSpec Init { get; set; } = new NoiseInit();
}

public sealed class WorldSpec
{
    /// <summary>Width and height, and depth for a world with three dimensions. The world wraps around at its edges.</summary>
    [JsonRequired] public int[] Size { get; set; } = [];

    [JsonRequired] public double Dt { get; set; }

    [JsonIgnore] public bool IsVolume => Size.Length == 3;
}

/// <summary>Matter hops from cell to cell at random, more often towards places it finds attractive.</summary>
public sealed class FlowSpec
{
    /// <summary>How fast matter spreads without any attraction: a diffusion constant in square units per unit of time.</summary>
    [JsonRequired] public double Spread { get; set; }

    /// <summary>
    /// One formula per channel that flows. Matter moves up its slope: a difference of 1 per unit of length gives a speed
    /// of 1. Channels that are not mentioned stay in place and only grow. A formula sees flowing channels only through
    /// kernels, so to keep matter from piling up, let a small kernel measure how crowded a place is.
    /// </summary>
    [JsonRequired] public Dictionary<string, string> Attraction { get; set; } = [];

    /// <summary>
    /// When matter of different species meets in a cell, one of them takes all of it, by chance. The chance grows with its
    /// mass and its strength. Strength is a growth rate: where two species are mixed, the share p of one changes by about
    /// (difference in strength) * p * (1 - p) per unit of time. Default: 0.
    /// </summary>
    public string? Strength { get; set; }
}

/// <summary>A kernel is a sum of rings or a formula of the distance r, optionally direction-dependent.</summary>
public sealed class KernelSpec
{
    public RingSpec[]? Rings { get; set; }

    /// <summary>Formula of r, as an alternative to rings. Needs a cutoff.</summary>
    public string? Profile { get; set; }

    /// <summary>Radius beyond which a profile is zero.</summary>
    public double? Cutoff { get; set; }

    /// <summary>
    /// 0: plain number. m >= 1: a vector that rotates m times around the circle; for m = 1 it points towards matter.
    /// In three dimensions only 0 and 1.
    /// </summary>
    public int Angular { get; set; }

    /// <summary>Makes the kernel look further in one fixed direction. Breaks rotational symmetry of the world.</summary>
    public SkewSpec? Skew { get; set; }
}

public sealed class RingSpec
{
    [JsonRequired] public double R { get; set; }

    [JsonRequired] public double Width { get; set; }

    /// <summary>Total weight of the ring; its shape is normalised to a sum of 1 first.</summary>
    public double Weight { get; set; } = 1;

    /// <summary>Above 1: steeper towards the centre. Below 1: flatter.</summary>
    public double InnerSlope { get; set; } = 1;

    /// <summary>Above 1: steeper towards the outside. Below 1: flatter.</summary>
    public double OuterSlope { get; set; } = 1;

    /// <summary>Radius beyond which the ring is zero. Default: where it has faded out.</summary>
    public double? Cutoff { get; set; }

    [JsonIgnore] public double EffectiveCutoff => Cutoff ?? R + 4 * Width / Math.Sqrt(OuterSlope);
}

public sealed class SkewSpec
{
    /// <summary>Degrees; 0 looks right, 90 looks down (image coordinates).</summary>
    [JsonRequired] public double Angle { get; set; }

    /// <summary>0: symmetric. 1: nothing is seen in the opposite direction.</summary>
    [JsonRequired] public double Amount { get; set; }
}

public sealed class TermSpec
{
    [JsonRequired] public string Kernel { get; set; } = "";

    [JsonRequired] public string From { get; set; } = "";

    public double Weight { get; set; } = 1;
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(NoiseInit), "noise")]
[JsonDerivedType(typeof(PatchesInit), "patches")]
[JsonDerivedType(typeof(SpotsInit), "spots")]
[JsonDerivedType(typeof(CreatureInit), "creature")]
public abstract class InitSpec
{
    public long Seed { get; set; } = 1;

    /// <summary>Species of the patches, spots or creatures in turn. Default: all species of the recipe.</summary>
    public string[]? Species { get; set; }
}

/// <summary>Noise over the whole world.</summary>
public sealed class NoiseInit : InitSpec
{
    /// <summary>Range of the maximum value; drawn once per channel.</summary>
    public double[] Density { get; set; } = [0.3, 1];

    /// <summary>Range of the size of a noise cell; drawn once per channel and rounded to whole units.</summary>
    public double[] Grain { get; set; } = [1, 1];

    /// <summary>Channels to fill. Default: all.</summary>
    public string[]? Channels { get; set; }
}

/// <summary>Randomly placed discs of noise.</summary>
public sealed class PatchesInit : InitSpec
{
    [JsonRequired] public int Count { get; set; }

    [JsonRequired] public double[] Radius { get; set; } = [];

    public double[] Density { get; set; } = [0.3, 1];

    public double[] Grain { get; set; } = [1, 5];

    public string[]? Channels { get; set; }
}

/// <summary>Uniform discs at fixed positions.</summary>
public sealed class SpotsInit : InitSpec
{
    [JsonRequired] public SpotSpec[] Spots { get; set; } = [];
}

/// <summary>Copies of creatures that were cut out of earlier runs, in an otherwise empty world.</summary>
public sealed class CreatureInit : InitSpec
{
    [JsonRequired] public PatchSpec Patch { get; set; } = new();

    /// <summary>Further creatures that live by the same recipe, by name; places refer to them.</summary>
    public Dictionary<string, PatchSpec>? Patches { get; set; }

    /// <summary>Default: one copy in the middle.</summary>
    public PlaceSpec[]? Places { get; set; }

    /// <summary>Every value is changed by a random share of up to this much, to test how robust a creature is.</summary>
    public double Noise { get; set; }
}

/// <summary>A saved piece of a state, see <see cref="Recipes.Patch"/>.</summary>
public sealed class PatchSpec
{
    /// <summary>Width and height in pixels, and depth in a volume.</summary>
    [JsonRequired] public int[] Size { get; set; } = [];

    /// <summary>Pixels per world unit.</summary>
    public double Scale { get; set; } = 1;

    /// <summary>The value that is stored as 255. Default: 1.</summary>
    public double? Peak { get; set; }

    /// <summary>Base64 of deflated bytes, one per value, in the order channel, z, y, x.</summary>
    [JsonRequired] public string Data { get; set; } = "";

    /// <summary>The species it consists of, the most frequent one first.</summary>
    public string[]? Species { get; set; }

    /// <summary>Which species is where, as positions in that list: base64 of deflated bytes, one per pixel. Only for mixtures.</summary>
    public string? Kinds { get; set; }
}

public sealed class PlaceSpec
{
    [JsonRequired] public double X { get; set; }

    [JsonRequired] public double Y { get; set; }

    /// <summary>Only for worlds with three dimensions.</summary>
    public double Z { get; set; }

    /// <summary>Degrees, clockwise in the picture. In a volume clockwise for someone who looks along the axis.</summary>
    public double Angle { get; set; }

    /// <summary>Direction [x, y, z] of the axis it is turned around, of any length. Only in volumes; default: [0, 0, 1].</summary>
    public double[]? Axis { get; set; }

    /// <summary>Left and right are exchanged before it is turned.</summary>
    public bool Mirror { get; set; }

    /// <summary>Which of <see cref="CreatureInit.Patches"/>; default is <see cref="CreatureInit.Patch"/>.</summary>
    public string? Creature { get; set; }

    /// <summary>Default: see <see cref="InitSpec.Species"/>.</summary>
    public string? Species { get; set; }
}

public sealed class SpotSpec
{
    [JsonRequired] public double X { get; set; }

    [JsonRequired] public double Y { get; set; }

    /// <summary>Only for worlds with three dimensions.</summary>
    public double Z { get; set; }

    [JsonRequired] public double Radius { get; set; }

    [JsonRequired] public Dictionary<string, double> Values { get; set; } = [];

    /// <summary>Default: see <see cref="InitSpec.Species"/>.</summary>
    public string? Species { get; set; }
}
