using System.Numerics;
using PicoGK;
using static System.MathF;

namespace GenerativeModeling;

public enum View { Body, Section, Passages }

public record Design(int Outlets, float Inlet, float Spread, float Height, float Twist, float Wall)
{
    public static readonly Dictionary<string, Design> Presets = new()
    {
        ["fork"]  = new(3, 36, 44, 88, 0, 2.4f),
        ["swirl"] = new(5, 38, 42, 98, 76, 2.4f),
        ["crown"] = new(8, 42, 46, 86, -40, 2.2f)
    };

    // Match the sum of the circular exit areas to the entry area.
    // This says nothing about pressure drop or the split of actual flow.
    public float OutletDiameter => Inlet / Sqrt(Outlets);

    public void Validate()
    {
        static void Check(float value, float min, float max, string name)
        {
            if (!float.IsFinite(value) || value < min || value > max)
                throw new ArgumentException($"{name} must be between {min} and {max}.");
        }
        Check(Outlets, 2, 8, nameof(Outlets));
        Check(Inlet, 26, 44, nameof(Inlet));
        Check(Spread, 36, 56, nameof(Spread));
        Check(Height, 84, 128, nameof(Height));
        Check(Twist, -100, 100, nameof(Twist));
        Check(Wall, 1.8f, 3.2f, nameof(Wall));
    }
}

public static class Manifold
{
    static Vector3 Radial(float r, float angle, float z) =>
        new(r * Cos(angle), r * Sin(angle), z);

    // Advance along a helix with vertical tangents at the two collars.
    public static Vector3 Point(Design d, int branch, float t)
    {
        float s = t * t * (3 - 2 * t);
        float start = (d.Inlet - d.OutletDiameter) / 2;
        float radius = start + (d.Spread - start) * s;
        float angle = Tau * branch / d.Outlets + (s - 1) * d.Twist * PI / 180;
        return Radial(radius, angle, 21 + (d.Height - 34) * t);
    }

    static Voxels Passages(Library lib, Design d)
    {
        using var paths = new Lattice(lib);
        // Extend through the trim planes so the subtraction opens every port.
        paths.AddBeam(new Vector3(0, 0, -8), new Vector3(0, 0, 19), d.Inlet / 2, d.Inlet / 2, true);
        float r = d.OutletDiameter / 2;
        for (int i = 0; i < d.Outlets; i++)
        {
            var a = Point(d, i, 0);
            const int segments = 48;
            for (int k = 1; k <= segments; k++)
            {
                var b = Point(d, i, k / (float)segments);
                paths.AddBeam(a, b, r, r, true);
                a = b;
            }
            paths.AddBeam(a, a with { Z = d.Height + 8 }, r, r, true);
        }
        var air = new Voxels(paths);
        air.Fillet(2.5f);
        return air;
    }

    static void AddFittings(Library lib, Design d, Voxels body)
    {
        using var rims = new Lattice(lib);
        using var drills = new Lattice(lib);
        float inlet = d.Inlet / 2;
        float collar = inlet + d.Wall;
        rims.AddBeam(new Vector3(0, 0, -2), new Vector3(0, 0, 6), inlet + 16, inlet + 16, false);
        rims.AddBeam(new Vector3(0, 0, 5), new Vector3(0, 0, 12), collar + 4, collar, false);
        for (int i = 0; i < 4; i++)
        {
            var p = Radial(inlet + 11, Tau * (i + 0.5f) / 4, -4);
            drills.AddBeam(p, p with { Z = 12 }, 2.4f, 2.4f, false);
        }

        float tube = d.OutletDiameter / 2 + d.Wall;
        for (int i = 0; i < d.Outlets; i++)
        {
            var p = Point(d, i, 1);
            Vector3 Below(float mm) => p with { Z = d.Height - mm };
            rims.AddBeam(Below(9), Below(6), tube - 0.2f, tube + 1.6f, false);
            rims.AddBeam(Below(6.5f), Below(1), tube + 1.6f, tube + 1.6f, false);
            rims.AddBeam(Below(2), Below(0), tube + 1.6f, tube + 0.6f, false);
        }
        using var fittings = new Voxels(rims);
        using var holes = new Voxels(drills);
        body.BoolAdd(fittings);
        body.BoolSubtract(holes);
    }

    public static float Generate(Design d, View view, float pitch, string? stlPath = null)
    {
        d.Validate();
        if (pitch is not (0.6f or 0.3f) || !Enum.IsDefined(view))
            throw new ArgumentException("Unsupported voxel size or view.");

        using var lib = new Library(pitch);
        using var air = Passages(lib, d);
        using var body = view == View.Passages ? air.voxDuplicate() : air.voxOffset(d.Wall);
        if (view != View.Passages)
        {
            AddFittings(lib, d, body);
            body.BoolSubtract(air);
        }

        var min = new Vector3(-90, view == View.Section ? 0 : -90, 0);
        body.Trim(new BBox3(min, new Vector3(90, 90, d.Height)));
        body.CalculateProperties(out float cubicMm, out _);
        if (stlPath is not null)
        {
            using var mesh = body.mshAsMesh();
            mesh.SaveToStlFile(stlPath);
        }
        return cubicMm / 1000;
    }
}
