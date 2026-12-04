using PostaPrint.Core.Calibration;
using PostaPrint.Core.Geometry;

namespace PostaPrint.Tests;

public class GeometryTests
{
    [Theory]
    [InlineData(25.4, 72)]
    [InlineData(210, 595.2756)]
    [InlineData(0, 0)]
    public void MmToPt(double mm, double pt) => Assert.Equal(pt, Units.MmToPt(mm), 3);

    [Fact]
    public void UnitRoundTrips()
    {
        Assert.Equal(96, Units.MmToDip(25.4), 9);
        Assert.Equal(123.4, Units.PtToMm(Units.MmToPt(123.4)), 9);
        Assert.Equal(55.5, Units.DipToMm(Units.MmToDip(55.5)), 9);
        Assert.Equal(1.2, Units.RoundTenth(1.25 - 0.06), 9);
        Assert.Equal(-0.1, Units.RoundTenth(-0.05), 9);
    }

    [Fact]
    public void AffineThenAppliesInOrder()
    {
        var m = Affine.Translation(10, 0).Then(Affine.Scaling(2, 2));
        var p = m.Transform(new PointMm(1, 1));
        Assert.Equal(22, p.X, 9);
        Assert.Equal(2, p.Y, 9);
        var inv = m.Invert().Transform(p);
        Assert.Equal(1, inv.X, 9);
        Assert.Equal(1, inv.Y, 9);
    }

    [Fact]
    public void RotationIsExactAtRightAngles()
    {
        var p = Affine.Rotation(90).Transform(new PointMm(10, 0));
        Assert.Equal(0, p.X);
        Assert.Equal(10, p.Y);
    }

    [Theory]
    [InlineData(0, 10, 20, 10, 20)]
    [InlineData(90, 10, 20, 100, 10)]
    [InlineData(180, 10, 20, 210, 100)]
    [InlineData(270, 10, 20, 20, 210)]
    public void PageRotationMapsPoints(int deg, double x, double y, double ex, double ey)
    {
        var logical = new SizeMm(220, 120);
        var m = PageRotation.LogicalToPhysical(logical, PageRotation.Normalize(deg));
        var p = m.Transform(new PointMm(x, y));
        Assert.Equal(ex, p.X, 9);
        Assert.Equal(ey, p.Y, 9);
        // A teljes lap a fizikai lapon belül marad.
        var phys = PageRotation.RotatedSize(logical, PageRotation.Normalize(deg));
        var b = m.TransformBounds(new RectMm(0, 0, logical.Width, logical.Height));
        Assert.Equal(0, b.X, 9); Assert.Equal(0, b.Y, 9);
        Assert.Equal(phys.Width, b.Width, 9); Assert.Equal(phys.Height, b.Height, 9);
    }

    [Fact]
    public void CalibrationOffsetMovesContent()
    {
        var c = new CalibrationProfile { OffsetXMm = 1.5, OffsetYMm = -0.7 };
        var p = c.ToTransform(new SizeMm(210, 297)).Transform(new PointMm(20, 20));
        Assert.Equal(21.5, p.X, 9);
        Assert.Equal(19.3, p.Y, 9);
    }

    [Fact]
    public void CalibrationFromMeasurementsCorrectsSimulatedPrinter()
    {
        // Szimulált nyomtató: 1 % nagyítás a lapközépről, majd +0,8 / −1,2 mm eltolás.
        var sheet = new SizeMm(210, 297);
        var c = new PointMm(105, 148.5);
        PointMm Printer(PointMm p) => new(c.X + (p.X - c.X) * 1.01 + 0.8, c.Y + (p.Y - c.Y) * 0.995 - 1.2);

        var refA = new PointMm(20, 20);
        var refB = new PointMm(120, 20);
        var refC = new PointMm(20, 120);
        var mA = Printer(refA);
        var profile = CalibrationCalculator.FromMeasurements(sheet,
            refA.X, mA.X, refA.Y, mA.Y,
            100, Printer(refB).X - mA.X,
            100, Printer(refC).Y - mA.Y);

        var t = profile.ToTransform(sheet);
        foreach (var p in new[] { refA, refB, refC, new PointMm(190, 280) })
        {
            var printed = Printer(t.Transform(p));
            Assert.Equal(p.X, printed.X, 6);
            Assert.Equal(p.Y, printed.Y, 6);
        }
    }

    [Fact]
    public void CalibrationRejectsAbsurdValues()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new CalibrationProfile { ScaleX = 1.5 }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new CalibrationProfile { OffsetXMm = 80 }.Validate());
    }

    [Fact]
    public void CalibrationKeySeparatesTrayAndFeed()
    {
        var a = new CalibrationKey("Xerox", "drv", "Bypass", "C5", "tpl", FeedEdge.ShortEdge);
        var b = a with { Tray = "Tray1" };
        var c = a with { Feed = FeedEdge.LongEdge };
        Assert.NotEqual(a.ToStorageKey(), b.ToStorageKey());
        Assert.NotEqual(a.ToStorageKey(), c.ToStorageKey());
    }
}

public class CalibrationRotationTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void LogicalCorrectionEqualsPhysicalAfterRotation(int deg)
    {
        var logical = new SizeMm(229, 162);
        var rot = PageRotation.Normalize(deg);
        var physical = PageRotation.RotatedSize(logical, rot);
        var cLog = new CalibrationProfile { OffsetXMm = 1.3, OffsetYMm = -0.6, ScaleX = 1.004, ScaleY = 0.997, RotationDeg = 0.3 };
        var cPhys = CalibrationCalculator.LogicalToPhysical(cLog, rot);
        var r = PageRotation.LogicalToPhysical(logical, rot);
        foreach (var p in new[] { new PointMm(0, 0), new PointMm(20, 20), new PointMm(200, 150), new PointMm(114.5, 81) })
        {
            var a = r.Transform(cLog.ToTransform(logical).Transform(p));
            var b = cPhys.ToTransform(physical).Transform(r.Transform(p));
            Assert.Equal(a.X, b.X, 6);
            Assert.Equal(a.Y, b.Y, 6);
        }
    }
}
