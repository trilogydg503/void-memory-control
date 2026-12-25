using System.Globalization;
using VoidMemoryControl.Core.Formatting;

namespace VoidMemoryControl.Tests;

[TestClass]
public sealed class ByteFormatterTests
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    [TestMethod]
    [DataRow(0UL, "0 B")]
    [DataRow(1UL, "1 B")]
    [DataRow(1023UL, "1023 B")]
    [DataRow(1024UL, "1.0 KiB")]
    [DataRow(1536UL, "1.5 KiB")]
    [DataRow(1048576UL, "1.0 MiB")]
    [DataRow(17179869184UL, "16.0 GiB")]
    [DataRow(1099511627776UL, "1.0 TiB")]
    public void Format_UsesIecUnits(ulong bytes, string expected)
    {
        Assert.AreEqual(expected, ByteFormatter.Format(bytes, Inv));
    }

    [TestMethod]
    public void Format_PromotesWhenRoundingReaches1024()
    {
        // 1 GiB - 1 byte is 1023.999... MiB, which would round to "1024.0 MiB".
        Assert.AreEqual("1.0 GiB", ByteFormatter.Format((1UL << 30) - 1, Inv));
    }

    [TestMethod]
    public void Format_MaxValueDoesNotOverflow()
    {
        Assert.AreEqual("16.0 EiB", ByteFormatter.Format(ulong.MaxValue, Inv));
    }

    [TestMethod]
    public void FormatOrUnavailable_NullIsUnavailableNotZero()
    {
        Assert.AreEqual("unavailable", ByteFormatter.FormatOrUnavailable(null, Inv));
        Assert.AreEqual("0 B", ByteFormatter.FormatOrUnavailable(0UL, Inv));
    }
}
