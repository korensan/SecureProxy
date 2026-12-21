namespace SecureProxy.Api.Entities;

// Points to a key name. The real key is not stored in the database.
public class EncryptionProfile
{
    public int Id { get; set; }

    public required string Name { get; set; }

    // Looks up EncryptionKeys:{KeyName} in configuration.
    public required string KeyName { get; set; }
}
