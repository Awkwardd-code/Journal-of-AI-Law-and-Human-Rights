namespace Journal.Web.Security;

public static class AuthSchemes
{
    public const string Cookie = "JournalCookie";
    public const string ExternalCookie = "JournalExternal";
    public const string Google = "Google";
}

public static class AuthClaims
{
    public const string SessionId = "session_id";
    public const string SecurityVersion = "security_version";
    public const string ProfileImageUrl = "profile_image_url";
}
