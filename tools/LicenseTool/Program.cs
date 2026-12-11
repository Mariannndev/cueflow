using System.Security.Cryptography;
using Cueflow.License;

// Cueflow licence tool (for the author, never shipped):
//   LicenseTool newkeys [folder]                  → private.pem (keep secret) + public key line for LicenseService.cs
//   LicenseTool issue "Name" [pro] [days] [folder] → prints a licence key
//   LicenseTool verify <key> [folder]             → checks a key against the public key
var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Cueflow-license-keys");
string Arg(int i, string def) => args.Length > i ? args[i] : def;

switch (Arg(0, "help"))
{
    case "newkeys":
    {
        folder = Arg(1, folder);
        Directory.CreateDirectory(folder);
        var pem = Path.Combine(folder, "private.pem");
        if (File.Exists(pem)) { Console.Error.WriteLine($"{pem} already exists: delete it first if you really want new keys (old licences stop working)."); return 1; }
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        File.WriteAllText(pem, key.ExportPkcs8PrivateKeyPem());
        var pub = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
        File.WriteAllText(Path.Combine(folder, "public.txt"), pub);
        Console.WriteLine($"Private key: {pem}  (back it up, never commit it)");
        Console.WriteLine("Put this in src/Cueflow.App/License/LicenseService.cs → PublicKey:");
        Console.WriteLine(pub);
        return 0;
    }
    case "issue":
    {
        var name = Arg(1, "");
        if (name.Length == 0) { Console.Error.WriteLine("issue \"Name\" [edition=pro] [days=0 (no expiry; negative = already expired, for tests)] [folder]"); return 1; }
        var edition = Arg(2, "pro");
        int days = int.TryParse(Arg(3, "0"), out var d) ? d : 0;
        folder = Arg(4, folder);
        using var key = ECDsa.Create();
        key.ImportFromPem(File.ReadAllText(Path.Combine(folder, "private.pem")));
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var payload = new LicensePayload(Convert.ToHexString(RandomNumberGenerator.GetBytes(6)), name, edition, today.AddDays(Math.Min(0, days)), days != 0 ? today.AddDays(days) : null);
        Console.WriteLine(LicenseFormat.Issue(payload, key));
        return 0;
    }
    case "verify":
    {
        folder = Arg(2, folder);
        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(File.ReadAllText(Path.Combine(folder, "public.txt")).Trim()), out _);
        var p = LicenseFormat.Verify(Arg(1, ""), key);
        Console.WriteLine(p is null ? "INVALID" : $"OK {p}");
        return p is null ? 2 : 0;
    }
    default:
        Console.WriteLine("LicenseTool newkeys [folder] | issue \"Name\" [edition] [days] [folder] | verify <key> [folder]");
        return 0;
}
