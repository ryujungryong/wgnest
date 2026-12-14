namespace Wgnest.Tunnel;

public static class WireGuardKeyCodec
{
    public const int KeyLength = 32;

    public static byte[] Decode(string value, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new WireGuardConfigurationException(
                $"{fieldName} is required.",
                fieldName);
        }

        byte[] key;
        try
        {
            key = Convert.FromBase64String(value.Trim());
        }
        catch (FormatException exception)
        {
            throw new WireGuardConfigurationException(
                $"{fieldName} must be valid base64.",
                fieldName,
                exception);
        }

        if (key.Length != KeyLength)
        {
            throw new WireGuardConfigurationException(
                $"{fieldName} must decode to exactly {KeyLength} bytes; " +
                $"decoded length was {key.Length}.",
                fieldName);
        }

        return key;
    }
}
