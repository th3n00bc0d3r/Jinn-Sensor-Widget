using System.IO;
using HidSharp;

namespace SensorWidget;

/// <summary>
/// Read-only access to a Corsair HXi or RMi power supply over USB HID.
/// Only sends "read value" requests. It never selects a rail or changes the fan,
/// because iCUE talks to the same device and those commands share state with it.
/// </summary>
public sealed class CorsairPsuReader : IDisposable
{
    private const int VendorId = 0x1B1C;
    // HX550i to HX1500i and RM550i to RM1000i. They share the same requests. Only the HX1200i (2023, 0x1C23) was tested.
    private static readonly int[] ProductIds =
        [0x1C03, 0x1C04, 0x1C05, 0x1C06, 0x1C07, 0x1C08, 0x1C09, 0x1C0A, 0x1C0B, 0x1C0C, 0x1C0D, 0x1C1E, 0x1C1F, 0x1C23, 0x1C27];

    private const byte CmdInputVolts = 0x88;
    private const byte CmdTempVrm = 0x8D;
    private const byte CmdTempCase = 0x8E;
    private const byte CmdFanRpm = 0x90;
    private const byte CmdTotalWatts = 0xEE;

    private readonly HidStream _stream;
    private readonly int _outputLength;

    private CorsairPsuReader(HidDevice device, HidStream stream)
    {
        _stream = stream;
        _stream.ReadTimeout = 100;
        _stream.WriteTimeout = 250;
        _outputLength = device.GetMaxOutputReportLength();
    }

    public static CorsairPsuReader? TryOpen(out string message)
    {
        HidDevice? device = DeviceList.Local.GetHidDevices(VendorId).FirstOrDefault(d => ProductIds.Contains(d.ProductID));
        if (device == null)
        {
            message = "power supply not found on USB";
            return null;
        }

        if (!device.TryOpen(out HidStream stream))
        {
            message = "power supply found, but it could not be opened";
            return null;
        }

        message = "opened";
        return new CorsairPsuReader(device, stream);
    }

    public double? InputVolts() => Read(CmdInputVolts);
    public double? VrmTemperature() => Read(CmdTempVrm);
    public double? CaseTemperature() => Read(CmdTempCase);
    public double? FanRpm() => Read(CmdFanRpm);
    public double? TotalWatts() => Read(CmdTotalWatts);

    private double? Read(byte command)
    {
        // Byte 0 is the HID report ID, then: length, command, parameter.
        byte[] request = new byte[_outputLength];
        request[1] = 3;
        request[2] = command;

        try
        {
            _stream.Write(request);

            // Replies to iCUE's requests can arrive here too, so match the echoed command.
            long deadline = Environment.TickCount64 + 400;
            while (Environment.TickCount64 < deadline)
            {
                byte[] reply;
                try { reply = _stream.Read(); }
                catch (TimeoutException) { continue; }

                if (reply.Length >= 5 && reply[1] == 3 && reply[2] == command)
                    return Linear11((ushort)(reply[3] | (reply[4] << 8)));
            }
        }
        catch (Exception ex) when (ex is IOException or TimeoutException)
        {
            return null;
        }

        return null;
    }

    /// <summary>SMBus LINEAR11: 5-bit signed exponent, 11-bit signed mantissa.</summary>
    private static double Linear11(ushort raw)
    {
        int exponent = (short)raw >> 11;
        int mantissa = (short)((raw & 0x7FF) << 5) >> 5;
        return mantissa * Math.Pow(2, exponent);
    }

    public void Dispose() => _stream.Dispose();
}
