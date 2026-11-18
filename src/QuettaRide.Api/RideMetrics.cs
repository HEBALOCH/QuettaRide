using System.Diagnostics.Metrics;
namespace QuettaRide;
public static class RideMetrics
{
    public static readonly Meter Meter=new("QuettaRide.Dispatch");
    public static readonly Histogram<double> Nearby=Meter.CreateHistogram<double>("quettaride.nearby.duration","ms");
}
