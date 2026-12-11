namespace TightLines.Web.Data;

/// <summary>Identity role names and the authorization policies built on them.</summary>
public static class AppRoles
{
    public const string Member = "Member";
    public const string Admin = "Admin";

    public static readonly string[] All = [Member, Admin];
}

public static class AuthPolicies
{
    public const string Admin = "Admin";
}
