static class AppConfig
{
    public const string DiscordInviteUrl = "";
#if DEBUG && PORTABLE_TEST
    public static readonly string LicenseServerUrl = Environment.GetEnvironmentVariable("MK_TEST_URL") ?? "";
    public static readonly string LicensePublicKey = Environment.GetEnvironmentVariable("MK_TEST_PUBLIC") ?? "";
#else
    public const string LicenseServerUrl = "";
    public const string LicensePublicKey = "";
#endif
}
