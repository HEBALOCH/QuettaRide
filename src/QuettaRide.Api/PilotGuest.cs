using System.Security.Cryptography;
using System.Text;

namespace QuettaRide;

internal sealed record GuestRequest(string Share, string Browser);

internal static class PilotGuest
{
    // Both operator invitations contribute to the share link. Neither individual invite grants it.
    private static byte[] DeriveKey(IConfiguration config, string purpose)
    {
        var keys = config["Testing:CustomerInviteHash"] + config["Testing:RiderInviteHash"];
        return HMACSHA256.HashData(Convert.FromHexString(keys), Encoding.ASCII.GetBytes(purpose));
    }

    internal static IResult Issue(GuestRequest request, IConfiguration config)
    {
        if (!IsHex(request.Share, 64) ||
            !CryptographicOperations.FixedTimeEquals(DeriveKey(config, "QuettaRide/pilot-share/v1"), Convert.FromHexString(request.Share)))
            throw new RuleError("Open the full test link your host shared.", 403);
        if (!IsHex(request.Browser, 24)) throw new RuleError("Reload the test page.", 400);

        var nonce = request.Browser.ToLowerInvariant();
        return Results.Ok(new {
            customer = Code(config, "Customer", nonce),
            rider = Code(config, "Partner", nonce),
            endsAt = DateTimeOffset.Parse(config["Testing:EndsAt"]!)
        });
    }

    private static bool IsHex(string? value, int length) =>
        value?.Length == length && value.All(Uri.IsHexDigit);

    private static string Code(IConfiguration config, string role, string nonce)
    {
        var signature = HMACSHA256.HashData(DeriveKey(config, "QuettaRide/guest-device/v1/" + role),
            Encoding.ASCII.GetBytes(nonce));
        return nonce + Convert.ToHexString(signature.AsSpan(0, 16)).ToLowerInvariant();
    }

    internal static string BindingKey(IConfiguration config, string role, string? input)
    {
        var roleKey = config[role == "Partner" ? "Testing:RiderInviteHash" : "Testing:CustomerInviteHash"];
        var code = input?.Trim();
        if (roleKey is { Length: 64 } && code is { Length: > 0 and <= 128 })
        {
            var supplied = Accounts.Hash(code);
            if (CryptographicOperations.FixedTimeEquals(Convert.FromHexString(roleKey), Convert.FromHexString(supplied)))
                return roleKey; // Preserve the original operator invitation's existing device binding.
            if (IsHex(code, 56))
            {
                var canonical = code.ToLowerInvariant();
                if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(canonical),
                        Encoding.ASCII.GetBytes(Code(config, role, canonical[..24]))))
                    return Accounts.Hash(canonical);
            }
        }
        throw new RuleError("Enter the code for this app from your test link.", 403);
    }
}
