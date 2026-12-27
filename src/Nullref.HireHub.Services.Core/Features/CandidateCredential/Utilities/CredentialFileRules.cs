namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

/// <summary>
/// What may be stored in the credential wallet (MOBILE-APP-PLAN.md section 7.2): at most 15 MB, an allow-listed content type (PDF, JPEG, PNG, HEIC/HEIF) and, because the declared type is
/// only a claim, the file's own first bytes (the "magic bytes") must match it. The type that is stored is the one the bytes prove, never the client's word, so an executable renamed
/// to .pdf is refused and a file is never served back under a type it is not.
/// </summary>
public static class CredentialFileRules
{
    public const long MaxBytes = 15 * 1024 * 1024;

    public const string Pdf = "application/pdf";
    public const string Jpeg = "image/jpeg";
    public const string Png = "image/png";
    public const string Heic = "image/heic";
    public const string Heif = "image/heif";

    public static readonly IReadOnlySet<string> AllowedContentTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        Pdf, Jpeg, Png, Heic, Heif, "image/jpg", "image/pjpeg",
    };

    private static readonly string[] HeifBrands = ["heic", "heix", "hevc", "hevx", "heim", "heis", "mif1", "msf1"];

    /// <summary>The content type the bytes prove (one of the allowed canonical types), or null when they are none of them.</summary>
    public static string? DetectContentType(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 5 && bytes[0] == 0x25 && bytes[1] == 0x50 && bytes[2] == 0x44 && bytes[3] == 0x46 && bytes[4] == 0x2D)
            return Pdf;

        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return Jpeg;

        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47 && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A)
            return Png;

        // ISO base media: a 4-byte box size, "ftyp", then the major brand.
        if (bytes.Length >= 12 && bytes[4] == 0x66 && bytes[5] == 0x74 && bytes[6] == 0x79 && bytes[7] == 0x70)
        {
            var brand = System.Text.Encoding.ASCII.GetString(bytes.Slice(8, 4)).ToLowerInvariant();
            if (HeifBrands.Contains(brand))
                return brand is "mif1" or "msf1" or "heif" ? Heif : Heic;
        }

        return null;
    }

    /// <summary>Normalizes a declared content type ("IMAGE/JPG" and "image/pjpeg" are JPEG; parameters after ';' are dropped).</summary>
    public static string NormalizeDeclared(string? contentType)
    {
        var type = (contentType ?? string.Empty).Split(';')[0].Trim().ToLowerInvariant();
        return type is "image/jpg" or "image/pjpeg" ? Jpeg : type;
    }
}
