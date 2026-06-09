using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace ArchipelagoDashboard.Persistence;

public sealed class DpapiPersistedStringConverter : JsonConverter<string?>
{
    private const string Prefix = "DPAPI1:";

    public override void WriteJson(JsonWriter writer, string? value, JsonSerializer serializer)
    {
        if (string.IsNullOrEmpty(value))
        {
            writer.WriteNull();
            return;
        }

        byte[] plain = Encoding.UTF8.GetBytes(value);
        byte[] protectedBytes = ProtectedData.Protect(plain, optionalEntropy: null, DataProtectionScope.CurrentUser);
        writer.WriteValue(Prefix + Convert.ToBase64String(protectedBytes));
    }

    public override string? ReadJson(
        JsonReader reader,
        Type objectType,
        string? existingValue,
        bool hasExistingValue,
        JsonSerializer serializer)
    {
        if (reader.TokenType == JsonToken.Null)
            return null;

        if (reader.Value is not string s || s.Length == 0)
            return null;

        if (!s.StartsWith(Prefix, StringComparison.Ordinal))
            return s;

        string b64 = s[Prefix.Length..];
        try
        {
            byte[] blob = Convert.FromBase64String(b64);
            byte[] plain = ProtectedData.Unprotect(blob, optionalEntropy: null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plain);
        }
        catch (FormatException)
        {
            return null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
