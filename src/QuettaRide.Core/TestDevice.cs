using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace QuettaRide;

public sealed record TestDevice(Guid Id, string Number)
{
    public static TestDevice Identify(string role, string secret)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(role + ":" + secret));
        var number = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16)).ToString("D10", CultureInfo.InvariantCulture);
        return new TestDevice(new Guid(bytes.AsSpan(0, 16)), (role == "Partner" ? "92" : "91") + number);
    }
}
