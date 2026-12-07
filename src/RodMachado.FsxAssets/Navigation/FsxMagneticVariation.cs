namespace RodMachado.FsxAssets.Navigation;

/// <summary>
/// The magnetic variation FSX used (scenery\BASE\Scenery\magdec.bgl, a 1-degree world grid from the 2006 model).
/// The lessons were built on it: Rod's headings, the runway and localizer headings the scripts compare with nYaw
/// (acMe.Heading - posHere.MagneticVariation), and the "fly heading 360 = track radial 360" geometry around the VORs,
/// whose station declination (about 20 E near Seattle) is close to FSX's variation (17.1-17.4 E). MSFS 2024 uses the
/// current model (about 15 E there): the same magnetic heading is a different true course.
/// Layout (decoded 19/11/2026): 0x80 uint16 longitude count (360), uint16 latitude count (181), 4 bytes date;
/// from 0x88 int16 values, longitude-major (index = lon * 181 + lat + 90, lon 0..359 east), unit 360/65536 degrees,
/// east positive. Checked: Seattle 17.1 E (Private 3 flight: true 17.36 with the heading bug on 000), London 1.8 W,
/// New York 13.8 W, Sydney 12.9 E, Tokyo 6.8 W.
/// </summary>
public sealed class FsxMagneticVariation
{
    private const int DataOffset = 0x88;
    private readonly short[] _values;
    private readonly int _lonCount, _latCount;

    private FsxMagneticVariation(short[] values, int lonCount, int latCount)
    {
        _values = values;
        _lonCount = lonCount;
        _latCount = latCount;
    }

    public static FsxMagneticVariation Parse(byte[] data)
    {
        if (data.Length < DataOffset) throw new InvalidDataException("magdec.bgl too short");
        int lonCount = BitConverter.ToUInt16(data, 0x80), latCount = BitConverter.ToUInt16(data, 0x82);
        if (lonCount != 360 || latCount != 181 || data.Length < DataOffset + 2 * lonCount * latCount)
            throw new InvalidDataException($"unexpected magdec.bgl grid {lonCount}x{latCount}, {data.Length} bytes");
        var values = new short[lonCount * latCount];
        Buffer.BlockCopy(data, DataOffset, values, 0, values.Length * 2);
        return new FsxMagneticVariation(values, lonCount, latCount);
    }

    /// <summary>Reads magdec.bgl from an FSX installation, or null when it is not there.</summary>
    public static FsxMagneticVariation? Load(string fsxRoot)
    {
        var path = FsxInstallation.ResolveCaseInsensitive(fsxRoot, Path.Combine("scenery", "BASE", "Scenery", "magdec.bgl"));
        return path is null ? null : Parse(File.ReadAllBytes(path));
    }

    /// <summary>FSX magnetic variation in degrees, east positive (magnetic = true - variation), bilinear in the grid.</summary>
    public double At(double latitude, double longitude)
    {
        var y = Math.Clamp(latitude + 90, 0, _latCount - 1);
        var x = ((longitude % 360) + 360) % 360;
        int i0 = (int)Math.Floor(y), j0 = (int)Math.Floor(x) % _lonCount;
        int i1 = Math.Min(i0 + 1, _latCount - 1), j1 = (j0 + 1) % _lonCount;
        double fy = y - i0, fx = x - Math.Floor(x);
        double V(int lon, int lat) => _values[lon * _latCount + lat] * 360.0 / 65536;
        // interpolate on the circle (values near +/-180 do not average to 0)
        double a = V(j0, i0), b = Near(a, V(j1, i0)), c = Near(a, V(j0, i1)), d = Near(a, V(j1, i1));
        var v = a * (1 - fx) * (1 - fy) + b * fx * (1 - fy) + c * (1 - fx) * fy + d * fx * fy;
        return ((v + 540) % 360) - 180;
    }

    private static double Near(double reference, double value) => reference + (((value - reference + 540) % 360) - 180);
}
