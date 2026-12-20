namespace Architecture4D.Core.Licensing;

/// <summary>
/// Where activation happens, and the key that proves a pass came from there. The contract is
/// <c>web/docs/ACTIVATION.md</c>; the website's signing side is <c>web/src/lib/licence-token.ts</c>.
/// </summary>
public static class LicenceConfig
{
    /// <summary>The website that sells and activates licences.</summary>
    public const string Server = "https://architecture-4d.com";

    /// <summary>
    /// The website's PUBLIC signing key: 32 raw bytes, base64, as printed by <c>npm run licence:keygen</c>
    /// in <c>web/</c>. Public by design: it can check a pass but never make one, so it is safe in source
    /// and in the shipped program. Its private half is LICENCE_SIGNING_KEY in Vercel.
    ///
    /// Made 20 Dec 2026. Changing it means every installed copy stops accepting new passes, so it changes
    /// only if the private key leaks. An empty value switches the licence check off entirely.
    /// </summary>
    public const string PublicKeyBase64 = "AWO55fer/tO1a8AqZX0OD1rGAbF/GR0a5UeH0bEBHkQ=";

    public static byte[] PublicKey => Convert.FromBase64String(PublicKeyBase64);

    /// <summary>Set by the program for runs that must not stop at a dialog: the CI smoke run.</summary>
    public static bool Suspended { get; set; }

    /// <summary>
    /// Whether this build insists on a licence before it runs: Release builds only, once the public key
    /// is in place. Debug builds never stop at the licence window, so development is unaffected;
    /// <c>A4D_REQUIRE_LICENCE=1</c> turns the check on in a Debug build, to try the window.
    /// </summary>
    public static bool Enforced
    {
        get
        {
            if (string.IsNullOrEmpty(PublicKeyBase64) || Suspended) return false;
#if DEBUG
            return Environment.GetEnvironmentVariable("A4D_REQUIRE_LICENCE") == "1";
#else
            return true;
#endif
        }
    }
}
