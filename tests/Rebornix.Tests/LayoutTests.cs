using Xunit;
using Rebornix.Controls;

namespace Rebornix.Tests;

public class LayoutTests
{
    [Theory]
    [InlineData(250, 1)]   // tek kart tam sığar
    [InlineData(511, 1)]   // iki kart + boşluk için 1 piksel eksik
    [InlineData(512, 2)]
    [InlineData(1036, 4)]
    [InlineData(90, 1)]    // karttan dar pencerede bile en az bir sütun
    [InlineData(0, 1)]
    [InlineData(double.PositiveInfinity, 1)]
    public void FluidGrid_ColumnCount(double width, int expected) =>
        Assert.Equal(expected, FluidGrid.Columns(width, 250, 12));
}
