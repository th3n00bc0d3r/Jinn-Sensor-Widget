using SensorWidget;
using Xunit;

public class VolumeServiceTests
{
    // Only reads, so running the tests never changes the sound. Build machines may have no playback device.
    [Fact]
    public void Volume_is_a_percentage_or_missing()
    {
        VolumeReading? v = VolumeService.Read();
        if (v != null) Assert.InRange(v.Percent, 0, 100);
    }
}
