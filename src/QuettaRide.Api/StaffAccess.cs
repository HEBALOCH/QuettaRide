using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace QuettaRide;

public sealed class StaffPermission { public string Code { get; set; } = ""; }
public sealed class StaffRolePermission
{
    public string RoleId { get; set; } = "";
    public string Code { get; set; } = "";
}
public sealed class StaffUserPermission
{
    public string UserId { get; set; } = "";
    public string Code { get; set; } = "";
}
public sealed class ServiceSwitch
{
    public string Code { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public int Version { get; set; }
}

public static class StaffAccess
{
    public const string Owner = "Administrator";
    public const string Scoped = "ScopedAdmin";
    public const string Claim = "qr.staff.permission";
    public sealed record Module(string Code, string Label, string Url, string Icon, params string[] Roles);
    public static readonly Module[] Modules = [
        new("bookings","Booking timelines","/admin/dispatch","dispatch","Dispatcher","Finance","Support"),
        new("dispatch","Dispatch actions","/admin/dispatch","dispatch","Dispatcher"),
        new("riders","Rider approvals","/admin/riders","riders","Dispatcher"),
        new("merchants","Shop catalogue","/admin/merchants","dispatch","Dispatcher"),
        new("catalogue","Edit shops and products","/admin/merchants","settings"),
        new("orders","Shop orders","/admin/shop-orders","dispatch","Dispatcher"),
        new("commutes","Scheduled commutes","/admin/commutes","clock","Dispatcher"),
        new("support","Support cases","/admin/support","support","Support"),
        new("finance","Cash and settlements","/admin/finance","finance","Finance"),
        new("wallet","Wallet transfers","/admin/wallet","finance","Finance"),
        new("companies","Company billing","/admin/companies","finance","Finance"),
        new("bonuses","Partner bonuses","/admin/bonuses","finance","Finance"),
        new("instalments","Instalment referrals","/admin/instalments","finance","Finance"),
        new("settings","Fares and coverage","/admin/settings","settings"),
        new("zones","Map zones","/admin/zones","dispatch"),
        new("features","Service switches","/admin/features","settings")
    ];
    public static bool Has(ClaimsPrincipal user,string code) => user.IsInRole(Owner) || user.HasClaim(Claim,code);
    public static IQueryable<StaffUserPermission> EffectiveGrants(RideDb db)
    {
        var inherited = from membership in db.UserRoles join grant in db.Set<StaffRolePermission>()
                        on membership.RoleId equals grant.RoleId select new { membership.UserId, grant.Code };
        var direct = db.Set<StaffUserPermission>().Select(g => new { g.UserId, g.Code });
        return inherited.Union(direct).Select(g => new StaffUserPermission { UserId=g.UserId, Code=g.Code });
    }
    public static void Configure(ModelBuilder model)
    {
        model.Entity<StaffPermission>().ToTable("StaffPermissions").HasKey(x => x.Code);
        var roles = model.Entity<StaffRolePermission>();
        roles.ToTable("StaffRolePermissions").HasKey(x => new { x.RoleId, x.Code });
        roles.HasOne<IdentityRole>().WithMany().HasForeignKey(x => x.RoleId);
        roles.HasOne<StaffPermission>().WithMany().HasForeignKey(x => x.Code);
        var users = model.Entity<StaffUserPermission>();
        users.ToTable("StaffUserPermissions").HasKey(x => new { x.UserId, x.Code });
        users.HasOne<IdentityUser>().WithMany().HasForeignKey(x => x.UserId);
        users.HasOne<StaffPermission>().WithMany().HasForeignKey(x => x.Code);
        model.Entity<ServiceSwitch>().ToTable("ServiceSwitches").HasKey(x => x.Code);
    }
    public const string SqliteSchema = """
        CREATE TABLE IF NOT EXISTS StaffPermissions (Code TEXT PRIMARY KEY NOT NULL);
        CREATE TABLE IF NOT EXISTS StaffRolePermissions (RoleId TEXT NOT NULL REFERENCES AspNetRoles(Id) ON DELETE CASCADE, Code TEXT NOT NULL REFERENCES StaffPermissions(Code) ON DELETE CASCADE, PRIMARY KEY(RoleId,Code));
        CREATE INDEX IF NOT EXISTS IX_StaffRolePermissions_Code ON StaffRolePermissions(Code);
        CREATE TABLE IF NOT EXISTS StaffUserPermissions (UserId TEXT NOT NULL REFERENCES AspNetUsers(Id) ON DELETE CASCADE, Code TEXT NOT NULL REFERENCES StaffPermissions(Code) ON DELETE CASCADE, PRIMARY KEY(UserId,Code));
        CREATE INDEX IF NOT EXISTS IX_StaffUserPermissions_Code ON StaffUserPermissions(Code);
        CREATE TABLE IF NOT EXISTS ServiceSwitches (Code TEXT PRIMARY KEY NOT NULL, Enabled INTEGER NOT NULL, Version INTEGER NOT NULL);
        """;
    public static async Task Seed(RideDb db)
    {
        var roles = await db.Roles.ToDictionaryAsync(x => x.Name!);
        foreach (var name in Setup.Roles.Where(name => !roles.ContainsKey(name)))
        {
            var role = new IdentityRole(name) { NormalizedName = name.ToUpperInvariant() };
            db.Add(role);
            roles.Add(name, role);
        }
        var existing = await db.Set<StaffPermission>().Select(x => x.Code).ToListAsync();
        foreach (var module in Modules.Where(m => !existing.Contains(m.Code)))
        {
            db.Add(new StaffPermission { Code = module.Code });
            foreach (var role in module.Roles)
                db.Add(new StaffRolePermission { RoleId = roles[role].Id, Code = module.Code });
        }
        var switches = await db.Set<ServiceSwitch>().Select(x => x.Code).ToListAsync();
        foreach(var feature in ServiceControls.Features.Where(f => !switches.Contains(f.Code)))
            db.Add(new ServiceSwitch { Code = feature.Code });
    }
}

public sealed class StaffPrincipal(UserManager<IdentityUser> users,RoleManager<IdentityRole> roles,
    IOptions<IdentityOptions> options,RideDb db) : UserClaimsPrincipalFactory<IdentityUser,IdentityRole>(users,roles,options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(IdentityUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        var grants=StaffAccess.EffectiveGrants(db).Where(g=>g.UserId==user.Id).Select(g=>g.Code);
        foreach (var code in await grants.ToListAsync())
            identity.AddClaim(new Claim(StaffAccess.Claim, code));
        return identity;
    }
}
