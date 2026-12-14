using System.Security.Cryptography;
using System.Text.Json;

public record Token(string payload, string signature)
{
    public string Verify(string publicKey, string machine)
    {
        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);
        var data = Convert.FromBase64String(payload);
        if (key.ExportParameters(false).Curve.Oid.Value != "1.2.840.10045.3.1.7" ||
           !key.VerifyData(data, Convert.FromBase64String(signature), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
            throw new InvalidDataException("Invalid license signature.");
        using var doc = JsonDocument.Parse(data);
        var root = doc.RootElement;
        if (root.GetProperty("hwid").GetString() != machine) throw new InvalidDataException("License belongs to another PC.");
        return root.GetProperty("keyHash").GetString()!;
    }
}
