using System.Globalization;
using System.Text.RegularExpressions;

namespace QuettaRide;

public sealed class RuleError(string message, int status = 409) : Exception(message)
{
    public int Status { get; } = status;
}
public record Place(string Name, double Lat, double Lng, string? Area = null)
{
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 160 || !double.IsFinite(Lat) || !double.IsFinite(Lng) || Math.Abs(Lat)>90 || Math.Abs(Lng)>180)
            throw new RuleError("Choose a valid map location.",400);
    }
}
public static class Rules
{
    public static string Phone(string? input)
    {
        var value=Regex.Replace(input ?? "", @"[\s()-]", "");
        if(value.StartsWith("03")) value="+92"+value[1..];
        else if(value.StartsWith("3") && value.Length==10) value="+92"+value;
        else if(value.StartsWith("923")) value="+"+value;
        if(!Regex.IsMatch(value,@"^\+923[0-9]{9}$")) throw new RuleError("Enter a Pakistani mobile number.",400);
        return value;
    }
    public static string Required(string? value,int max=160)
    {
        if(string.IsNullOrWhiteSpace(value)||value.Trim().Length>max) throw new RuleError($"Enter text of 1 to {max} characters.",400);
        return value.Trim();
    }
    public static double Km(double a,double b,double c,double d)
    {
        const double rad=Math.PI/180;
        var h=Math.Pow(Math.Sin((c-a)*rad/2),2)+Math.Cos(a*rad)*Math.Cos(c*rad)*Math.Pow(Math.Sin((d-b)*rad/2),2);
        return 12742*Math.Asin(Math.Sqrt(Math.Clamp(h,0,1)));
    }
    // Monetary amounts are integer paisa throughout storage and transport.
    public static long Fare(long basis,long perKm,long perMinute,long minimum,long roundTo,int metres,int seconds)
        => checked((long)Math.Ceiling(Math.Max(minimum,basis+perKm*(metres/1000m)+perMinute*(seconds/60m))/roundTo)*roundTo);
    public static long Commission(long fare,int bps) => (long)Math.Round(fare*bps/10000m,MidpointRounding.AwayFromZero);
    public static string Pkr(long paisa) => "PKR "+(paisa/100m).ToString("0.##",CultureInfo.InvariantCulture);
    public static bool Active(string state) => state is "Searching" or "Assigned" or "Arrived" or "InProgress";
    public static bool Assigned(string state) => state is "Assigned" or "Arrived" or "InProgress";
}
