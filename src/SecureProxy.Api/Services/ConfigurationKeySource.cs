namespace SecureProxy.Api.Services;

// Reads encryption keys from configuration, not from the database.
public class ConfigurationKeySource
{
    private readonly IConfiguration _configuration;

    public ConfigurationKeySource(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public byte[]? GetKey(string keyName)
    {
        var value = _configuration[$"EncryptionKeys:{keyName}"];
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        try
        {
            return Convert.FromBase64String(value);
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
