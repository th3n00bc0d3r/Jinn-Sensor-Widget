using SensorWidget;
using Xunit;

public class MemoryServiceTests
{
    [Fact]
    public void Parts_add_up_to_the_total()
    {
        MemoryReading m = MemoryService.Read()!;
        Assert.InRange(m.Percent, 1, 100);
        Assert.True(m.Cached >= 0 && m.Free >= 0);
        Assert.Equal(m.Total, m.InUse + m.Cached + m.Free, 1.0);
        Assert.InRange(m.Committed, 1, m.CommitLimit);
    }
}
