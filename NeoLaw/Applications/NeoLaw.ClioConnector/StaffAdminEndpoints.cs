using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Npgsql;

public static partial class AuthEndpoints
{
    public sealed record StaffCommand(string? Action, long StaffId, string? Username, string? DisplayName, string? Role, string? Password);
    public sealed record ChangePassword(string? Username, string? CurrentPassword, string? NewPassword);
    private static bool GoodPassword(string? p) => p is { Length: >=15 and <=128 };
    public static void MapNeoLawStaffAdmin(this WebApplication app)
    {
        bool dev=app.Environment.IsDevelopment();
        app.MapPost("/auth/staff", async (StaffCommand r,HttpContext h,IConfiguration c,CancellationToken ct) =>
        {
            if(!Allowed(h,c,dev,out string cs)) return Results.StatusCode(403);
            var d=Digest(h); if(d is null) return Results.Unauthorized();
            string action=r.Action??"";
            if(action is not ("list" or "create" or "role" or "disable" or "enable" or "reset")) return Results.BadRequest();
            if((action is "create" or "reset") && !GoodPassword(r.Password)) return Results.BadRequest("Password must be 15–128 characters.");
            try {
                await using var db=new NpgsqlConnection(cs); await db.OpenAsync(ct);
                var session=await Scalar(db,null,"SELECT neolaw_auth.session_info_v1(@d)::text",ct,("d",d));
                if(session is not string json) return Results.Unauthorized();
                using var doc=JsonDocument.Parse(json);
                if(!doc.RootElement.GetProperty("permissions").EnumerateArray().Any(x=>x.GetString()=="staff.manage")) return Results.StatusCode(403);
                string hash=action is "create" or "reset" ? Hasher.HashPassword(HashUser,r.Password!) : "";
                await using var tx=await db.BeginTransactionAsync(ct);
                var result=await Scalar(db,tx,"SELECT neolaw_auth.staff_admin_v1(@d,@a,@id,@u,@n,@r,@h)::text",ct,("d",d),("a",action),("id",r.StaffId),("u",(r.Username??"").Trim().ToLowerInvariant()),("n",r.DisplayName??""),("r",r.Role??""),("h",hash));
                await tx.CommitAsync(ct); return Results.Content((string)result!,"application/json");
            } catch(PostgresException ex) when(ex.SqlState=="42501") { return Results.StatusCode(403); }
            catch(PostgresException ex) when(ex.SqlState is "22023" or "23505" or "23514") { return Results.BadRequest("Invalid or duplicate staff operation."); }
            catch(Exception) { return Unavailable(); }
        });
        app.MapPost("/auth/password", async (ChangePassword r,HttpContext h,IConfiguration c,CancellationToken ct) =>
        {
            if(!Allowed(h,c,dev,out string cs)) return Results.StatusCode(403);
            var d=Digest(h); if(d is null) return Results.Unauthorized();
            string u=(r.Username??"").Trim().ToLowerInvariant();
            if(!Regex.IsMatch(u,@"\A[a-z0-9][a-z0-9._-]{0,63}\z") || r.CurrentPassword is not {Length:>=1 and <=256} || !GoodPassword(r.NewPassword) || r.CurrentPassword==r.NewPassword) return Results.BadRequest();
            try {
                await using var db=new NpgsqlConnection(cs); await db.OpenAsync(ct); await using var tx=await db.BeginTransactionAsync(ct);
                // Acquire login lock before touching the session to preserve lock order.
                var raw=await Scalar(db,tx,"SELECT neolaw_auth.login_candidate_v1(@u)::text",ct,("u",u));
                using var doc=JsonDocument.Parse((string)raw!); var root=doc.RootElement; string? status=root.GetProperty("status").GetString();
                if(status is "busy" or "throttled") return Results.StatusCode(429);
                var info=await Scalar(db,tx,"SELECT neolaw_auth.session_info_v1(@d)::text",ct,("d",d));
                if(info is not string json) return Results.Unauthorized();
                using var session=JsonDocument.Parse(json);
                bool candidate=status=="candidate";
                string hash=candidate?root.GetProperty("passwordHash").GetString()!:DummyHash;
                if(Hasher.VerifyHashedPassword(HashUser,hash,r.CurrentPassword)==PasswordVerificationResult.Failed || !candidate || !root.GetProperty("eligible").GetBoolean()) {
                    await Scalar(db,tx,"SELECT neolaw_auth.record_login_failure_v1(@u,@w)",ct,("u",u),("w",session.RootElement.GetProperty("workstation").GetString()!)); await tx.CommitAsync(ct); return Results.Unauthorized(); }
                var changed=await Scalar(db,tx,"SELECT neolaw_auth.self_password_v1(@d,@i,@v,@h)",ct,("d",d),("i",root.GetProperty("identityId").GetInt64()),("v",root.GetProperty("authVersion").GetInt64()),("h",Hasher.HashPassword(HashUser,r.NewPassword!)));
                if(changed is not true) return Results.StatusCode(403);
                await tx.CommitAsync(ct); return Results.NoContent();
            } catch(Exception) { return Unavailable(); }
        });
    }
}
