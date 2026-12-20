using System;
using System.Collections.Generic;
using System.Net;

namespace H1R0.Network;

internal static class ClientChecks
{
    internal static bool LanGateway(IPAddress ip) => ip.GetAddressBytes() is
        [10, _, _, _] or [172, >= 16 and <= 31, _, _] or [192, 168, _, _];

    internal static double Median(IReadOnlyList<long> sorted) =>
        (sorted[(sorted.Count-1)/2] + sorted[sorted.Count/2]) / 2d;

    internal static double WindowScale(double width, double height) =>
        Math.Min(1.22, .97 * Math.Min(width / 450, height / 836));
}
